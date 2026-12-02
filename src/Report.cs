using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SysMonApp
{
    // Summary of one day, built from the logs (summary file when available, raw log otherwise)
    class DayReport
    {
        public DateTime Day;
        public bool HasData;
        public double HoursLogged;
        public double CpuAvg, CpuPeak, RamAvg, RamPeak, GpuAvg, GpuPeak, DiskRead, DiskWrite, Rx, Tx;
        public double PingAvg = double.NaN, PingLoss = double.NaN, BatMin = double.NaN;
        public readonly double[] HourCpu = Enumerable.Repeat(double.NaN, 24).ToArray();
        public int BusiestHour = -1;
        public List<Anomaly> Anomalies = new List<Anomaly>();
        public List<ProcInfo> TopCpu = new List<ProcInfo>(), TopMem = new List<ProcInfo>();
        public List<PowerLog.Period> Standby = new List<PowerLog.Period>();
        // 5-minute averages across the day (288 slots, NaN = nothing logged) for the day ribbon
        public readonly double[] Cpu5 = Enumerable.Repeat(double.NaN, 288).ToArray(), Ram5 = Enumerable.Repeat(double.NaN, 288).ToArray();
        public int AnomCount;

        static double Avg(IEnumerable<double> v) { var l = v.Where(x => !double.IsNaN(x)).ToList(); return l.Count > 0 ? l.Average() : double.NaN; }
        static double Max(IEnumerable<double> v) { var l = v.Where(x => !double.IsNaN(x)).ToList(); return l.Count > 0 ? l.Max() : double.NaN; }

        // light reports (no processes / standby) of finished days, for the day strip and the "usual day" baseline
        static readonly Dictionary<DateTime, DayReport> lightCache = new Dictionary<DateTime, DayReport>();

        public static DayReport Light(DateTime day)
        {
            day = day.Date;
            DayReport r;
            lock (lightCache) if (lightCache.TryGetValue(day, out r)) return r;
            try { r = Build(day, false); } catch (Exception ex) { Store.Log("light report: " + ex.Message); r = new DayReport { Day = day }; }
            if (day < DateTime.Today) lock (lightCache) lightCache[day] = r;
            return r;
        }

        // median of up to 7 earlier days with data: what a normal day looks like on this PC
        public static DayReport Usual(DateTime day, out int days)
        {
            var l = new List<DayReport>();
            for (int i = 1; i <= 21 && l.Count < 7; i++) { var r = Light(day.Date.AddDays(-i)); if (r.HasData && r.HoursLogged >= 0.5) l.Add(r); }
            days = l.Count;
            if (l.Count == 0) return null;
            Func<Func<DayReport, double>, double> med = f =>
            {
                var v = l.Select(f).Where(x => !double.IsNaN(x)).OrderBy(x => x).ToList();
                return v.Count == 0 ? double.NaN : v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2;
            };
            return new DayReport
            {
                Day = day, HasData = true, HoursLogged = med(r => r.HoursLogged), CpuAvg = med(r => r.CpuAvg), CpuPeak = med(r => r.CpuPeak),
                RamAvg = med(r => r.RamAvg), RamPeak = med(r => r.RamPeak), GpuAvg = med(r => r.GpuAvg), GpuPeak = med(r => r.GpuPeak),
                DiskRead = med(r => r.DiskRead), DiskWrite = med(r => r.DiskWrite), Rx = med(r => r.Rx), Tx = med(r => r.Tx),
                PingAvg = med(r => r.PingAvg), PingLoss = med(r => r.PingLoss), AnomCount = (int)Math.Round(med(r => r.AnomCount))
            };
        }

        public static DayReport Build(DateTime day) { return Build(day, true); }

        public static DayReport Build(DateTime day, bool full)
        {
            day = day.Date;
            var rep = new DayReport { Day = day };
            DateTime from = day, to = day.AddDays(1).AddTicks(-1);
            bool summary = day < DateTime.Today && LogStore.HasSummary(day);
            var recs = LogStore.Load(from, to, summary);
            // standby / sleep within this day (clipped to the day); also on days without readings
            if (full)
                rep.Standby = PowerLog.Load(from, to).Select(p => new PowerLog.Period
                {
                    Start = p.Start < from ? from : p.Start, End = p.End > to ? to : p.End, Kind = p.Kind
                }).ToList();
            if (recs.Count == 0) return rep;
            rep.HasData = true;

            double step = summary ? LogStore.SummaryMinutes * 60 : Math.Max(1, Program.S.LogIntervalSec);
            rep.HoursLogged = recs.Count * step / 3600.0;
            rep.CpuAvg = Avg(recs.Select(r => r.Cpu)); rep.CpuPeak = Max(recs.Select(r => r.CpuMax));
            rep.RamAvg = Avg(recs.Select(r => r.Ram)); rep.RamPeak = Max(recs.Select(r => r.Ram));
            rep.GpuAvg = Avg(recs.Select(r => r.Gpu)); rep.GpuPeak = Max(recs.Select(r => r.GpuMax));
            rep.DiskRead = recs.Sum(r => double.IsNaN(r.DiskR) ? 0 : r.DiskR * step);
            rep.DiskWrite = recs.Sum(r => double.IsNaN(r.DiskW) ? 0 : r.DiskW * step);
            rep.Rx = recs.Sum(r => r.RxBytes); rep.Tx = recs.Sum(r => r.TxBytes);
            rep.PingAvg = Avg(recs.Select(r => r.Ping)); rep.PingLoss = Avg(recs.Select(r => r.PingLoss));
            rep.BatMin = recs.Any(r => r.OnAc == 0) ? Max(recs.Where(r => r.OnAc == 0).Select(r => -r.Bat)) * -1 : double.NaN;
            foreach (var g in recs.GroupBy(r => r.T.Hour)) rep.HourCpu[g.Key] = Avg(g.Select(r => r.Cpu));
            double best = -1;
            // busiest hour: only hours with at least 10 minutes of readings count (one stray sample isn't an hour)
            var hourSec = new double[24];
            foreach (var r in recs) hourSec[r.T.Hour] += step;
            for (int h = 0; h < 24; h++)
                if (!double.IsNaN(rep.HourCpu[h]) && hourSec[h] >= 600 && rep.HourCpu[h] > best) { best = rep.HourCpu[h]; rep.BusiestHour = h; }

            foreach (var g in recs.GroupBy(r => Math.Max(0, Math.Min(287, (int)((r.T - day).TotalMinutes / 5)))))
            {
                rep.Cpu5[g.Key] = Avg(g.Select(r => r.Cpu));
                rep.Ram5[g.Key] = Avg(g.Select(r => r.Ram));
            }

            rep.Anomalies = LogStore.LoadAnomalies(from, to).OrderBy(a => a.T).ToList();
            rep.AnomCount = rep.Anomalies.Count;
            if (!full) { rep.Anomalies = new List<Anomaly>(); return rep; }

            // processes: average CPU over the logged minutes (absent = 0), peak memory
            var minutes = new HashSet<string>();
            var cpu = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var mem = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            var path = System.IO.Path.Combine(LogStore.Dir, "processes-" + day.ToString("yyyy-MM-dd") + ".csv");
            if (File.Exists(path))
            {
                try
                {
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var rd = new StreamReader(fs))
                    {
                        string l;
                        while ((l = rd.ReadLine()) != null)
                        {
                            var p = l.Split(',');
                            if (p.Length < 4 || p[0] == "time") continue;
                            double c, m;
                            if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out c)) continue;
                            double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out m);
                            minutes.Add(p[0]);
                            double v; cpu.TryGetValue(p[1], out v); cpu[p[1]] = v + c;
                            mem.TryGetValue(p[1], out v); mem[p[1]] = Math.Max(v, m);
                        }
                    }
                }
                catch { }
            }
            int n = Math.Max(1, minutes.Count);
            rep.TopCpu = cpu.OrderByDescending(kv => kv.Value).Take(5).Select(kv => new ProcInfo { Name = kv.Key, Cpu = kv.Value / n }).ToList();
            rep.TopMem = mem.OrderByDescending(kv => kv.Value).Take(5).Select(kv => new ProcInfo { Name = kv.Key, Mem = kv.Value }).ToList();
            return rep;
        }

        public string OneLine()
        {
            if (!HasData) return "No data was logged on " + Day.ToString("d") + ".";
            var parts = new List<string>
            {
                "CPU avg " + Fmt.Pct(CpuAvg) + ", peak " + Fmt.Pct(CpuPeak),
                "memory peak " + Fmt.Pct(RamPeak),
                Fmt.Dn + " " + Fmt.Size(Rx) + "  " + Fmt.UpA + " " + Fmt.Size(Tx),
                Anomalies.Count == 0 ? "no anomalies" : Anomalies.Count + " anomal" + (Anomalies.Count == 1 ? "y" : "ies")
            };
            if (TopCpu.Count > 0) parts.Add("busiest app " + TopCpu[0].Name);
            return string.Join(" · ", parts) + ". Click for the full report.";
        }
    }
}
