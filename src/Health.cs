using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace SysMonApp
{
    class HealthAction { public string Label; public Action Run; public HealthAction(string l, Action r) { Label = l; Run = r; } }

    class HealthCheck
    {
        public string Title, Status = "info", Value = "", Detail = "";   // Status: good | warn | bad | info
        public List<HealthAction> Actions = new List<HealthAction>();
    }

    class BatteryInfo { public double DesignMWh, FullMWh, HealthPct; public int Cycles = -1; public string ReportPath; }

    /*
      Health checks (no admin rights needed) and the cleanups they offer. Every check is independent and
      returns an "info" result instead of failing when Windows doesn't allow reading something.
    */
    static class Health
    {
        static Settings S { get { return Program.S; } }
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;

        // security / management agents usually controlled by the employer: shown, but not "fix this"
        static readonly HashSet<string> Managed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "MsSense", "MsMpEng", "SenseNdr", "SenseCncProxy", "SenseIR", "SenseTVM", "MpDefenderCoreService", "NisSrv",
            "endpointprotection", "SecurityHealthService", "CSFalconService", "SentinelAgent", "TaniumClient", "AEMAgent", "ccmexec"
        };

        public static List<HealthCheck> RunAll()
        {
            var checks = new List<Func<HealthCheck>> { Storage, Cleanup, Memory, Stability, Restart, DiskHealth, Startup, Background, Battery, PowerMode, Anomalies };
            var list = new List<HealthCheck>();
            foreach (var c in checks)
            {
                HealthCheck r;
                try { r = c(); }
                catch (Exception ex) { r = new HealthCheck { Title = c.Method.Name, Value = "could not check", Detail = ex.Message }; }
                if (r != null) list.Add(r);
            }
            return list;
        }

        public static int Score(List<HealthCheck> l)
        {
            return Math.Max(0, Math.Min(100, 100 - l.Count(c => c.Status == "warn") * 8 - l.Count(c => c.Status == "bad") * 20));
        }

        static void Open(string target) { try { Process.Start(target); } catch (Exception ex) { Store.Log("open " + target + ": " + ex.Message); } }

        // ---------------------------------------------------------------- checks
        static HealthCheck Storage()
        {
            var c = new HealthCheck { Title = "Disk space" };
            var parts = new List<string>();
            double worst = 100;
            foreach (var d in DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.Fixed && x.IsReady))
            {
                double free = d.AvailableFreeSpace * 100.0 / d.TotalSize;
                worst = Math.Min(worst, free);
                parts.Add(d.Name.TrimEnd('\\') + " " + Fmt.Size(d.AvailableFreeSpace) + " free (" + free.ToString("0") + "%)");
            }
            c.Value = string.Join(",  ", parts);
            c.Status = worst < 8 ? "bad" : worst < 15 ? "warn" : "good";
            c.Detail = c.Status == "good" ? "Plenty of free space." : "Low free space slows Windows down and can make updates fail. The cleanup below and Storage Sense can help.";
            c.Actions.Add(new HealthAction("Storage settings", () => Open("ms-settings:storagesense")));
            return c;
        }

        static HealthCheck Cleanup()
        {
            var c = new HealthCheck { Title = "Cleanable files" };
            int tempFiles; long temp = ScanTemp(false, out tempFiles);
            long binBytes, binItems; RecycleBin(out binBytes, out binItems);
            int dlFiles; long dl = FolderSize(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), out dlFiles);
            long total = temp + binBytes;
            c.Value = Fmt.Size(total) + " can be freed";
            c.Status = total > 2L * 1024 * 1024 * 1024 ? "warn" : "info";
            c.Detail = "Temporary files older than a day: " + Fmt.Size(temp) + " (" + tempFiles.ToString("N0") + " files)\n" +
                       "Recycle Bin: " + Fmt.Size(binBytes) + " (" + binItems + " items)\n" +
                       "Downloads folder: " + Fmt.Size(dl) + " (" + dlFiles.ToString("N0") + " files) - worth reviewing yourself, SysMon never deletes these.";
            if (temp > 0) c.Actions.Add(new HealthAction("Clean temp files...", () => HealthWindow.ConfirmCleanTemp(temp, tempFiles)));
            if (binItems > 0) c.Actions.Add(new HealthAction("Empty Recycle Bin...", () => HealthWindow.ConfirmEmptyBin(binBytes, binItems)));
            c.Actions.Add(new HealthAction("Open Downloads", () => Open(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"))));
            return c;
        }

        static HealthCheck Memory()
        {
            var c = new HealthCheck { Title = "Memory" };
            var s = Program.LastSnap;
            var week = LogStore.Load(DateTime.Now.AddDays(-7), DateTime.Now, true).Where(r => !double.IsNaN(r.Ram)).ToList();
            double high = week.Count > 0 ? week.Count(r => r.Ram >= 90) * 100.0 / week.Count : 0;
            double peak = week.Count > 0 ? week.Max(r => r.Ram) : double.NaN;
            double commitPct = s != null && s.CommitLimitGB > 0 ? s.CommitGB / s.CommitLimitGB * 100 : 0;
            c.Value = (s != null ? Fmt.Pct(s.MemLoad) + " used now" : "") + (week.Count > 0 ? "  ·  over 90% for " + high.ToString("0") + "% of the logged time this week" : "");
            c.Status = high > 25 || commitPct >= 95 ? "bad" : high > 5 || commitPct >= 85 ? "warn" : "good";
            var top = s != null && s.TopMem != null ? s.TopMem.Select(x => x.Name + " " + Fmt.Size(x.Value)).ToList() : new List<string>();
            c.Detail = (s != null ? string.Format("{0:0.0} of {1:0.0} GB RAM in use; commit {2:0} of {3:0} GB (RAM + page file).", s.MemUsedGB, s.MemTotalGB, s.CommitGB, s.CommitLimitGB) : "") +
                       (double.IsNaN(peak) ? "" : " Peak this week: " + Fmt.Pct(peak) + ".") +
                       (top.Count > 0 ? "\nBiggest users now: " + string.Join(", ", top) + "." : "") +
                       (c.Status == "good" ? "" : "\nTips: close unused browser tabs, turn on Memory Saver in Chrome / Edge settings, and quit apps you aren't using. " +
                                                  "If memory is often full, more RAM would help most.");
            c.Actions.Add(new HealthAction("Task Manager", () => Open("taskmgr.exe")));
            return c;
        }

        static HealthCheck Stability()
        {
            var c = new HealthCheck { Title = "Stability" };
            var crashes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int n = 0;
            using (var rd = new EventLogReader(new EventLogQuery("Application", PathType.LogName,
                       "*[System[Provider[@Name='Application Error'] and (EventID=1000) and TimeCreated[timediff(@SystemTime) <= 604800000]]]")))
            {
                EventRecord e;
                while ((e = rd.ReadEvent()) != null)
                    using (e)
                    {
                        n++;
                        string app = e.Properties.Count > 0 ? Convert.ToString(e.Properties[0].Value) : "unknown";
                        int v; crashes.TryGetValue(app, out v); crashes[app] = v + 1;
                    }
            }
            int shutdowns = 0;
            using (var rd = new EventLogReader(new EventLogQuery("System", PathType.LogName,
                       "*[System[(EventID=41 or EventID=6008) and TimeCreated[timediff(@SystemTime) <= 2592000000]]]")))
            {
                EventRecord e;
                while ((e = rd.ReadEvent()) != null) using (e) shutdowns++;
            }
            c.Value = n + " app crash" + (n == 1 ? "" : "es") + " in 7 days  ·  " + shutdowns + " unexpected shutdown" + (shutdowns == 1 ? "" : "s") + " in 30 days";
            c.Status = shutdowns >= 2 || n >= 10 ? "bad" : shutdowns >= 1 || n >= 3 ? "warn" : "good";
            c.Detail = n == 0 ? "No programs crashed this week." :
                       "Crashed: " + string.Join(", ", crashes.OrderByDescending(kv => kv.Value).Take(6).Select(kv => kv.Key + (kv.Value > 1 ? " x" + kv.Value : ""))) + "." +
                       (crashes.Values.Any(v => v >= 3) ? " An app that crashes repeatedly usually needs an update or a reinstall." : "");
            if (shutdowns > 0) c.Detail += "\nUnexpected shutdowns (power loss, freezes, forced restarts) can point to driver, overheating or power problems.";
            c.Actions.Add(new HealthAction("Reliability history", () => Open("perfmon.exe /rel")));
            return c;
        }

        static HealthCheck Restart()
        {
            var c = new HealthCheck { Title = "Restart and updates" };
            double days = Native.GetTickCount64() / 86400000.0;
            bool pending = Exists(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired") ||
                           Exists(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending");
            c.Value = "Running for " + Fmt.Duration(days * 86400) + (pending ? "  ·  restart needed for updates" : "");
            c.Status = pending || days > 7 ? "warn" : "good";
            c.Detail = pending ? "Windows has installed updates that only finish after a restart." :
                       days > 7 ? "Restarting about once a week clears slow-downs that build up over time and lets updates finish." :
                       "Recently restarted, no restart pending.";
            c.Actions.Add(new HealthAction("Windows Update", () => Open("ms-settings:windowsupdate")));
            return c;
        }

        static bool Exists(RegistryKey root, string path) { try { using (var k = root.OpenSubKey(path)) return k != null; } catch { return false; } }

        static HealthCheck DiskHealth()
        {
            var c = new HealthCheck { Title = "Disk health" };
            var parts = new List<string>();
            int worst = 0;   // 0 healthy, 1 warning, 2 unhealthy
            using (var mos = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName, HealthStatus FROM MSFT_PhysicalDisk"))
                foreach (ManagementObject d in mos.Get())
                {
                    int h = Convert.ToInt32(d["HealthStatus"]);
                    string hs = h == 0 ? "healthy" : h == 1 ? "WARNING" : h == 2 ? "UNHEALTHY" : "unknown";
                    if (h == 1 || h == 2) worst = Math.Max(worst, h);
                    parts.Add(Convert.ToString(d["FriendlyName"]) + ": " + hs);
                }
            var day = LogStore.Load(DateTime.Now.AddHours(-24), DateTime.Now).Where(r => !double.IsNaN(r.DiskLat)).ToList();
            double lat = day.Count > 0 ? day.Average(r => r.DiskLat) : (Program.LastSnap != null ? Program.LastSnap.DiskLatencyMs : double.NaN);
            c.Value = string.Join(",  ", parts) + (double.IsNaN(lat) ? "" : "  ·  " + lat.ToString(lat < 10 ? "0.0" : "0") + " ms per operation");
            c.Status = worst == 2 ? "bad" : worst == 1 || (!double.IsNaN(lat) && lat > 20) ? "warn" : "good";
            c.Detail = worst > 0 ? "Windows reports a problem with a disk. Back up your files now and have the disk checked." :
                       !double.IsNaN(lat) && lat > 20 ? "The disk is slow to respond on average (under 10 ms is normal for SSDs). Heavy background activity or a failing disk can cause this." :
                       "The disk reports no problems and responds quickly.";
            return c;
        }

        static HealthCheck Startup()
        {
            var c = new HealthCheck { Title = "Startup apps" };
            var names = StartupApps();
            c.Value = names.Count + " app" + (names.Count == 1 ? "" : "s") + " start with Windows";
            c.Status = names.Count > 15 ? "warn" : names.Count > 8 ? "info" : "good";
            c.Detail = (names.Count > 0 ? string.Join(", ", names.Take(14)) + (names.Count > 14 ? ", ..." : "") + "." : "") +
                       (names.Count > 8 ? "\nEvery startup app slows down sign-in and uses memory in the background. Turn off the ones you don't need right away." : "");
            c.Actions.Add(new HealthAction("Startup apps settings", () => Open("ms-settings:startupapps")));
            return c;
        }

        // enabled entries from the Run keys and Startup folders (honours "disabled" in Task Manager / Settings)
        static List<string> StartupApps()
        {
            var list = new List<string>();
            const string approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
            Action<RegistryKey, string, RegistryKey, string> fromKey = (root, path, aRoot, aPath) =>
            {
                try
                {
                    using (var k = root.OpenSubKey(path))
                    using (var a = aRoot.OpenSubKey(aPath))
                        if (k != null)
                            foreach (var n in k.GetValueNames())
                                if (!string.IsNullOrEmpty(n) && !Disabled(a, n)) list.Add(Regex.Replace(n, @"_[0-9A-Fa-f]{16,}$", ""));   // drop random suffixes
                }
                catch { }
            };
            fromKey(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", Registry.CurrentUser, approved + "Run");
            fromKey(Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run", Registry.LocalMachine, approved + "Run");
            fromKey(Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", Registry.LocalMachine, approved + "Run32");
            foreach (var f in new[] { Tuple.Create(Environment.SpecialFolder.Startup, Registry.CurrentUser), Tuple.Create(Environment.SpecialFolder.CommonStartup, Registry.LocalMachine) })
            {
                try
                {
                    using (var a = f.Item2.OpenSubKey(approved + "StartupFolder"))
                        foreach (var file in Directory.GetFiles(Environment.GetFolderPath(f.Item1)))
                        {
                            string n = Path.GetFileName(file);
                            if (n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || Disabled(a, n)) continue;
                            list.Add(Path.GetFileNameWithoutExtension(file));
                        }
                }
                catch { }
            }
            return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        static bool Disabled(RegistryKey approved, string name)
        {
            if (approved == null) return false;
            var b = approved.GetValue(name) as byte[];
            return b != null && b.Length > 0 && (b[0] & 1) == 1;   // 02 = enabled, 03 = disabled
        }

        static HealthCheck Background()
        {
            var c = new HealthCheck { Title = "Background load" };
            var cpu = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var minutes = new HashSet<string>();
            for (var d = DateTime.Today.AddDays(-6); d <= DateTime.Today; d = d.AddDays(1))
            {
                string f = Path.Combine(LogStore.Dir, "processes-" + d.ToString("yyyy-MM-dd") + ".csv");
                if (!File.Exists(f)) continue;
                using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var rd = new StreamReader(fs))
                {
                    string l;
                    while ((l = rd.ReadLine()) != null)
                    {
                        var p = l.Split(',');
                        double v;
                        if (p.Length < 4 || !double.TryParse(p[2], NumberStyles.Float, IC, out v)) continue;
                        minutes.Add(p[0]);
                        double cur; cpu.TryGetValue(p[1], out cur); cpu[p[1]] = cur + v;
                    }
                }
            }
            if (minutes.Count == 0) { c.Value = "not enough history yet"; c.Detail = "Needs SysMon's process log (on by default); check back after it has run for a while."; return c; }
            var top = cpu.Select(kv => new { kv.Key, Avg = kv.Value / minutes.Count }).OrderByDescending(x => x.Avg).Take(6).ToList();
            var heavy = top.Where(x => x.Avg >= 5 && !Managed.Contains(x.Key) && x.Key != "System").ToList();
            c.Value = "busiest: " + string.Join(", ", top.Take(3).Select(x => x.Key + " " + x.Avg.ToString("0.0") + "%")) + " average";
            c.Status = heavy.Count > 0 ? "warn" : "good";
            c.Detail = "Average share of total CPU over the last " + Math.Round(minutes.Count / 60.0, 1) + " logged hours: " +
                       string.Join(", ", top.Select(x => x.Key + " " + x.Avg.ToString("0.0") + "%" + (Managed.Contains(x.Key) ? " (managed by your organisation)" : ""))) + "." +
                       (heavy.Count > 0 ? "\n" + string.Join(", ", heavy.Select(x => x.Key)) + " use a lot of CPU in the background. Check whether you need them running all the time." : "");
            c.Actions.Add(new HealthAction("Open dashboard", Program.ShowDashboard));
            return c;
        }

        // ---------------------------------------------------------------- battery (powercfg battery report, no admin)
        public static BatteryInfo BatteryHealth;
        static DateTime batteryChecked = DateTime.MinValue;

        public static void RefreshBatteryAsync(bool force = false)
        {
            if (!force && (DateTime.Now - batteryChecked).TotalHours < 12) return;
            batteryChecked = DateTime.Now;
            Task.Factory.StartNew(() => { try { BatteryHealth = ReadBattery(); } catch (Exception ex) { Store.Log("battery report: " + ex.Message); } });
        }

        static BatteryInfo ReadBattery()
        {
            Native.SYSTEM_POWER_STATUS ps;
            if (!Native.GetSystemPowerStatus(out ps) || (ps.BatteryFlag & 128) != 0) return null;   // no battery
            string path = Path.Combine(Store.Dir, "battery-report.html");
            var psi = new ProcessStartInfo("powercfg.exe", "/batteryreport /output \"" + path + "\" /duration 1")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
            using (var p = Process.Start(psi)) { p.StandardOutput.ReadToEnd(); p.WaitForExit(20000); }
            if (!File.Exists(path)) return null;
            string html = File.ReadAllText(path);
            Func<string, double> num = label =>
            {
                var m = Regex.Match(html, label + @"\s*</span>\s*</td>\s*<td>([^<]*)", RegexOptions.IgnoreCase);
                if (!m.Success) return double.NaN;
                string digits = Regex.Replace(m.Groups[1].Value, @"[^\d]", "");
                double v; return double.TryParse(digits, NumberStyles.Integer, IC, out v) ? v : double.NaN;
            };
            var b = new BatteryInfo { DesignMWh = num("DESIGN CAPACITY"), FullMWh = num("FULL CHARGE CAPACITY"), ReportPath = path };
            double cyc = num("CYCLE COUNT");
            b.Cycles = double.IsNaN(cyc) ? -1 : (int)cyc;
            b.HealthPct = b.DesignMWh > 0 && b.FullMWh > 0 ? Math.Min(100, b.FullMWh / b.DesignMWh * 100) : double.NaN;
            return b;
        }

        static HealthCheck Battery()
        {
            if (BatteryHealth == null && (DateTime.Now - batteryChecked).TotalMinutes > 1) { batteryChecked = DateTime.Now; BatteryHealth = ReadBattery(); }
            var b = BatteryHealth;
            if (b == null) return null;   // desktop PC
            var c = new HealthCheck { Title = "Battery" };
            // drain rate on battery from the logs: consecutive on-battery samples within 15 minutes
            var rows = LogStore.Load(DateTime.Now.AddDays(-7), DateTime.Now, true).Where(r => r.OnAc == 0 && !double.IsNaN(r.Bat)).ToList();
            double drop = 0, hours = 0;
            for (int i = 1; i < rows.Count; i++)
            {
                double dt = (rows[i].T - rows[i - 1].T).TotalHours;
                if (dt <= 0 || dt > 0.25) continue;
                double d = rows[i - 1].Bat - rows[i].Bat;
                if (d >= 0) { drop += d; hours += dt; }
            }
            double rate = hours >= 0.5 ? drop / hours : double.NaN;
            c.Value = double.IsNaN(b.HealthPct) ? "health unknown" : "health " + b.HealthPct.ToString("0") + "% of original capacity" +
                      (b.Cycles >= 0 ? "  ·  " + b.Cycles + " charge cycles" : "") + (double.IsNaN(rate) ? "" : "  ·  drains ~" + rate.ToString("0") + "% per hour");
            c.Status = double.IsNaN(b.HealthPct) ? "info" : b.HealthPct < 60 ? "bad" : b.HealthPct < 80 ? "warn" : "good";
            c.Detail = (double.IsNaN(b.HealthPct) ? "" : "Holds " + (b.FullMWh / 1000).ToString("0.0") + " Wh when full, designed for " + (b.DesignMWh / 1000).ToString("0.0") + " Wh. ") +
                       (c.Status == "bad" ? "The battery has worn a lot; a replacement would bring back the original runtime." :
                        c.Status == "warn" ? "Some wear, which is normal over time. Avoiding long stretches at 100% while plugged in slows it down." : "Battery is in good shape.");
            if (b.ReportPath != null) c.Actions.Add(new HealthAction("Battery report", () => Open(b.ReportPath)));
            return c;
        }

        static HealthCheck PowerMode()
        {
            var c = new HealthCheck { Title = "Power mode" };
            var psi = new ProcessStartInfo("powercfg.exe", "/getactivescheme") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
            string o;
            using (var p = Process.Start(psi)) { o = p.StandardOutput.ReadToEnd(); p.WaitForExit(5000); }
            var m = Regex.Match(o, @"\(([^)]*)\)");
            Native.SYSTEM_POWER_STATUS ps; Native.GetSystemPowerStatus(out ps);
            bool saver = (ps.SystemStatusFlag & 1) != 0;
            c.Value = (m.Success ? m.Groups[1].Value : "unknown") + (saver ? "  ·  battery saver on" : "");
            c.Status = "info";
            c.Detail = saver ? "Battery saver limits background activity and performance." :
                       "For maximum speed while plugged in, set the power mode to \"Best performance\"; on battery, \"Balanced\" or \"Best power efficiency\" lasts longer.";
            c.Actions.Add(new HealthAction("Power settings", () => Open("ms-settings:powersleep")));
            return c;
        }

        static HealthCheck Anomalies()
        {
            var c = new HealthCheck { Title = "Anomalies this week" };
            var a = LogStore.LoadAnomalies(DateTime.Now.AddDays(-7), DateTime.Now);
            int crit = a.Count(x => x.Severity == "critical"), warn = a.Count(x => x.Severity == "warning");
            c.Value = a.Count == 0 ? "none" : a.Count + " (" + crit + " critical, " + warn + " warnings)";
            c.Status = crit > 0 ? "warn" : "good";
            var kinds = a.GroupBy(x => x.Metric).OrderByDescending(g => g.Count()).Take(4).Select(g => g.Key + " " + g.Count());
            c.Detail = a.Count == 0 ? "Nothing unusual was detected." : "Most common: " + string.Join(", ", kinds) + ". The dashboard shows each one with the processes running at that moment.";
            if (a.Count > 0) c.Actions.Add(new HealthAction("Open dashboard", Program.ShowDashboard));
            return c;
        }

        // ---------------------------------------------------------------- cleanup helpers
        static IEnumerable<FileInfo> Files(string dir)
        {
            var stack = new Stack<string>();
            stack.Push(dir);
            while (stack.Count > 0)
            {
                string d = stack.Pop();
                string[] files = new string[0], dirs = new string[0];
                try { files = Directory.GetFiles(d); dirs = Directory.GetDirectories(d); } catch { }
                foreach (var f in files) { FileInfo fi = null; try { fi = new FileInfo(f); } catch { } if (fi != null) yield return fi; }
                foreach (var s in dirs)
                {
                    try { if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }   // don't follow links
                    stack.Push(s);
                }
            }
        }

        public static long FolderSize(string dir, out int count)
        {
            count = 0; long sum = 0;
            if (!Directory.Exists(dir)) return 0;
            foreach (var f in Files(dir)) { try { sum += f.Length; count++; } catch { } }
            return sum;
        }

        static string TempDir { get { return Path.GetTempPath(); } }

        // delete = false: only measure. Only files not changed for 24 h; files in use are skipped.
        public static long ScanTemp(bool delete, out int count)
        {
            count = 0; long sum = 0;
            var cutoff = DateTime.UtcNow.AddDays(-1);
            foreach (var f in Files(TempDir))
            {
                try
                {
                    if (f.LastWriteTimeUtc > cutoff) continue;
                    long len = f.Length;
                    if (delete)
                    {
                        if ((f.Attributes & FileAttributes.ReadOnly) != 0) f.Attributes &= ~FileAttributes.ReadOnly;
                        f.Delete();
                    }
                    sum += len; count++;
                }
                catch { }
            }
            if (delete)   // remove folders that are now empty (deepest first)
                try
                {
                    foreach (var d in Directory.GetDirectories(TempDir, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length))
                        try { if (!Directory.EnumerateFileSystemEntries(d).Any() && Directory.GetLastWriteTimeUtc(d) < cutoff) Directory.Delete(d); } catch { }
                }
                catch { }
            return sum;
        }

        [StructLayout(LayoutKind.Sequential)] struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);

        public static void RecycleBin(out long bytes, out long items)
        {
            var i = new SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(SHQUERYRBINFO)) };
            if (SHQueryRecycleBin(null, ref i) == 0) { bytes = i.i64Size; items = i.i64NumItems; } else { bytes = 0; items = 0; }
        }

        public static bool EmptyRecycleBin() { return SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4) == 0; }   // no confirm/progress/sound (we asked already)
    }
}
