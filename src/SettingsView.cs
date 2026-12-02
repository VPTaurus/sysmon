using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SysMonApp
{
    // Settings, shown as a tab of the dashboard: section list on the left, the chosen section on the right.
    // Every change is applied and saved immediately (no Save button).
    class SettingsView : Grid
    {
        static Settings S { get { return Program.S; } }
        static readonly string[] Names = { "General", "Widget sections", "Network", "Alerts", "History & anomalies", "Utilities", "Hotkeys" };
        static readonly string[] Blurbs =
        {
            "How SysMon starts, looks and updates itself.",
            "What the floating widget shows.",
            "Ping target, public IP and data usage totals.",
            "Windows notifications when a reading crosses a limit.",
            "Statistics logging, the daily summary and anomaly detection.",
            "Keep the PC awake and the optional presence nudge.",
            "Global shortcuts that work from any app."
        };
        public static int LastSection;

        readonly Theme T;
        bool applying;
        int section;
        StackPanel nav;
        ContentControl host;
        ScrollViewer scroll;
        Action unhook;          // detaches event handlers of the current section

        public SettingsView(Theme t, int section)
        {
            T = t;
            Background = T.Bg;
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });
            ColumnDefinitions.Add(new ColumnDefinition());

            var left = new DockPanel { Margin = new Thickness(0, 8, 24, 8) };
            var foot = new TextBlock
            {
                Text = "Changes are saved as you make them.\nSysMon " + Program.Version, Foreground = T.Faint, FontSize = 11.5, LineHeight = 17,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 12, 0, 0)
            };
            DockPanel.SetDock(foot, Dock.Bottom);
            left.Children.Add(foot);
            nav = new StackPanel();
            left.Children.Add(nav);
            Children.Add(left);

            host = new ContentControl { Focusable = false };
            scroll = new ScrollViewer { Content = host, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Padding = new Thickness(0, 0, 16, 0) };
            Grid.SetColumn(scroll, 1);
            Children.Add(scroll);
            Unloaded += (s, e) => { if (unhook != null) unhook(); unhook = null; };
            Show(section);
        }

        public void Show(int i)
        {
            section = LastSection = Math.Max(0, Math.Min(Names.Length - 1, i));
            BuildNav();
            Render();
            scroll.ScrollToTop();
        }

        // settings changed elsewhere (tray, hotkeys, widget menu): redraw the open section
        public void Sync() { if (!applying) Render(); }

        void Changed() { applying = true; try { Program.Apply(); } finally { applying = false; } }

        void BuildNav()
        {
            nav.Children.Clear();
            for (int i = 0; i < Names.Length; i++)
            {
                bool sel = i == section;
                int idx = i;
                var bar = new Border { Width = 3, CornerRadius = new CornerRadius(2), Background = sel ? T.Cpu : Brushes.Transparent, Margin = new Thickness(0, 3, 10, 3) };
                var sp = new DockPanel();
                sp.Children.Add(bar);
                sp.Children.Add(new TextBlock { Text = Names[i], FontSize = 14, Foreground = sel ? T.Fg : T.Muted, FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center });
                var b = new Border { Child = sp, Padding = new Thickness(0, 7, 10, 7), Margin = new Thickness(0, 0, 0, 2), CornerRadius = new CornerRadius(6),
                                     Background = sel ? T.Track : Brushes.Transparent, Cursor = Cursors.Hand };
                if (!sel)
                {
                    b.MouseEnter += (s, e) => b.Background = Theme.Fill(T.Fg, 0x0C);
                    b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
                }
                b.MouseLeftButtonUp += (s, e) => Show(idx);
                nav.Children.Add(b);
            }
        }

        void Render()
        {
            if (unhook != null) unhook();
            unhook = null;
            var page = new StackPanel { Width = 760, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 24) };
            page.Children.Add(new TextBlock { Text = Names[section], FontFamily = DayDraw.Display, FontSize = 28, FontWeight = FontWeights.SemiBold, Foreground = T.Fg });
            page.Children.Add(new TextBlock { Text = Blurbs[section], FontSize = 14, Foreground = T.Muted, Margin = new Thickness(0, 2, 0, 10) });
            switch (section)
            {
                case 0: General(page); break;
                case 1: Sections(page); break;
                case 2: Network(page); break;
                case 3: AlertsPage(page); break;
                case 4: HistoryPage(page); break;
                case 5: UtilitiesPage(page); break;
                default: HotkeysPage(page); break;
            }
            host.Content = page;
        }

        // ---------------------------------------------------------------- pages
        void General(Panel p)
        {
            Group(p, "Start and look");
            var starts = new[] { "Remember", "Widget", "Taskbar", "Dashboard", "Tray" };
            Combo(p, "When SysMon starts, show", new[] { "Same as last time", "Floating widget", "Taskbar readout", "Dashboard", "Nothing (tray icon only)" },
                  Array.IndexOf(starts, S.StartupView), i => S.StartupView = starts[i]);
            Hint(p, "Applies each time the app starts, including with Windows. You can still show or hide everything afterwards from the tray icon.");
            Check(p, "Start with Windows", Program.IsStartup(), Program.SetStartup);
            Combo(p, "Theme", Theme.Names, Array.IndexOf(Theme.Names, S.Theme), i => S.Theme = Theme.Names[i]);
            Check(p, "Network speed in bits (Mbps) instead of bytes (MB/s)", S.Bits, b => S.Bits = b);

            Group(p, "Floating widget");
            Check(p, "Show floating widget", S.WidgetVisible, b => S.WidgetVisible = b);
            var modes = new[] { "Full", "Compact", "Mini" };
            Combo(p, "Layout", new[] { "Full", "Compact", "Mini" }, Array.IndexOf(modes, S.Mode), i => S.Mode = modes[i]);
            Hint(p, "Full shows graphs, Compact leaves them out, Mini is a single line.");
            var ints = new[] { 500, 1000, 2000 };
            Combo(p, "Update every", new[] { "0.5 s", "1 s", "2 s" }, Array.IndexOf(ints, S.IntervalMs), i => S.IntervalMs = ints[i]);
            var lens = new[] { 60, 300, 900 };
            Combo(p, "Graph length", new[] { "1 min", "5 min", "15 min" }, Array.IndexOf(lens, S.GraphSeconds), i => S.GraphSeconds = lens[i]);

            var g = LabeledRow(p, "Opacity");
            var sl = new Slider { Minimum = 40, Maximum = 100, Value = S.Opacity * 100, Width = 190, IsSnapToTickEnabled = true, TickFrequency = 5, VerticalAlignment = VerticalAlignment.Center };
            var val = new TextBlock { Text = Fmt.Pct(sl.Value), Width = 40, Foreground = T.Fg, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
            sl.ValueChanged += (s, e) => { val.Text = Fmt.Pct(sl.Value); Program.W.Opacity = sl.Value / 100; };
            sl.PreviewMouseUp += (s, e) => { S.Opacity = sl.Value / 100; Changed(); };
            sl.LostKeyboardFocus += (s, e) => { S.Opacity = sl.Value / 100; Changed(); };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(sl); sp.Children.Add(val);
            Grid.SetColumn(sp, 1); g.Children.Add(sp);
            Check(p, "Hide the widget while the dashboard is open", S.HideWidgetWithDashboard, b => S.HideWidgetWithDashboard = b);
            Hint(p, "Double-click the widget to open the dashboard; close, minimise or press Esc in the dashboard to get the widget back. The widget stays visible on this Settings tab so you can see your changes.");
            Check(p, "Snap to screen edges when dragging", S.Snap, b => S.Snap = b);
            Check(p, "Lock position", S.Locked, b => S.Locked = b);
            Check(p, "Click-through (mouse passes through the widget)", S.ClickThrough, b => S.ClickThrough = b);
            Hint(p, "When click-through is on, use the tray icon to turn it off again.");

            Group(p, "Taskbar and clock");
            Check(p, "Show compact readout on the taskbar", S.TaskbarReadout, b => S.TaskbarReadout = b);
            Hint(p, "The readout sits left of the tray icons. Drag it sideways to move it; click it to open the dashboard.");
            Check(p, "Show clock in the widget and dashboard", S.ShowClock, b => S.ShowClock = b);
            Check(p, "    with seconds", S.ClockSeconds, b => S.ClockSeconds = b);
            Check(p, "    with date", S.ClockDate, b => S.ClockDate = b);

            Group(p, "Updates");
            Check(p, "Check GitHub for new versions once a day", S.UpdateCheck, b => S.UpdateCheck = b);
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var install = Btn("Update now", () => Program.OfferUpdate());
            row.Children.Add(Btn("Check now", () => Updater.CheckAsync(true)));
            row.Children.Add(install);
            row.Children.Add(Btn("Releases page", () => { try { System.Diagnostics.Process.Start(Updater.ReleasesPage); } catch { } }));
            var status = HintBlock("");
            Action refresh = () =>
            {
                status.Text = "You have " + Program.Version + ". " + Updater.Status + (Updater.IsDevBuild ? "  (development build: automatic checks are off)" : "");
                install.Visibility = Updater.Available != null ? Visibility.Visible : Visibility.Collapsed;
                if (Updater.Available != null) ((TextBlock)install.Child).Text = "Update to " + Updater.Available.Version;
            };
            Updater.Changed += refresh;
            unhook += () => Updater.Changed -= refresh;
            refresh();
            p.Children.Add(row);
            p.Children.Add(status);

            Group(p, "This copy");
            Hint(p, Installer.IsInstalledCopy ? "Installed in " + Installer.Dir + " (also listed in Windows Settings > Apps)."
                                              : "This copy runs from " + System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetEntryAssembly().Location) + " and is not the installed one.");
            var un = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            un.Children.Add(Btn("Uninstall SysMon...", () => { if (Installer.Uninstall(false)) Program.Exit(); }, T.Bad));
            p.Children.Add(un);
        }

        void Sections(Panel p)
        {
            Hint(p, "The battery section only appears on devices with a battery.");
            Group(p, "Shown in the widget");
            Check(p, "CPU usage", S.ShowCpu, b => S.ShowCpu = b);
            Check(p, "    Per-core bars", S.ShowCores, b => S.ShowCores = b);
            Check(p, "Memory", S.ShowRam, b => S.ShowRam = b);
            Check(p, "GPU usage and memory", S.ShowGpu, b => S.ShowGpu = b);
            Check(p, "Disk activity (read / write speed)", S.ShowDiskIo, b => S.ShowDiskIo = b);
            Check(p, "Storage (free space per drive)", S.ShowStorage, b => S.ShowStorage = b);
            Check(p, "Network speed", S.ShowNet, b => S.ShowNet = b);
            Check(p, "Ping / latency", S.ShowPing, b => S.ShowPing = b);
            Check(p, "Connection info (Wi-Fi, IP addresses)", S.ShowConn, b => S.ShowConn = b);
            Check(p, "Data usage (today / this month)", S.ShowUsage, b => S.ShowUsage = b);
            Check(p, "Top processes", S.ShowProcs, b => S.ShowProcs = b);
            Check(p, "Battery", S.ShowBattery, b => S.ShowBattery = b);
        }

        void Network(Panel p)
        {
            Group(p, "Ping");
            Text(p, "Ping target", S.PingTarget, v => S.PingTarget = v.Trim() == "" ? "1.1.1.1" : v.Trim());
            Hint(p, "An IP address or host name, e.g. 1.1.1.1 or google.com. Type \"gateway\" to ping your router.");
            Group(p, "Public IP address");
            Check(p, "Show public IP address", S.PublicIp, b => { S.PublicIp = b; Program.RefreshPublicIp(); });
            Hint(p, "Looked up from api.ipify.org every 10 minutes and when your network changes.");
            Group(p, "Data usage");
            Hint(p, "Data usage is counted only while SysMon is running. It is stored in %APPDATA%\\SysMonWidget\\usage.json.");
            var row = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            row.Children.Add(Btn("Reset today's and this month's totals", () =>
            {
                if (MessageBox.Show(Window.GetWindow(this), "Reset the saved data usage totals?", "SysMon Widget", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
                Program.Usage.DayRx = Program.Usage.DayTx = Program.Usage.MonthRx = Program.Usage.MonthTx = 0;
                Store.Save("usage.json", Program.Usage);
            }));
            p.Children.Add(row);
        }

        void AlertsPage(Panel p)
        {
            Check(p, "Show Windows notifications for alerts", S.AlertsOn, b => S.AlertsOn = b);
            Group(p, "Limits");
            Hint(p, "Set a value to 0 to turn that alert off.");
            Number(p, "CPU above (%)", S.AlertCpu, 0, 100, v => S.AlertCpu = v);
            Number(p, "    ...for at least (seconds)", S.AlertCpuSecs, 1, 3600, v => S.AlertCpuSecs = v);
            Number(p, "Memory above (%)", S.AlertRam, 0, 100, v => S.AlertRam = v);
            Number(p, "Disk free space below (%)", S.AlertDiskFree, 0, 100, v => S.AlertDiskFree = v);
            Number(p, "Battery below (%)", S.AlertBattery, 0, 100, v => S.AlertBattery = v);
            Number(p, "Ping packet loss above (%)", S.AlertPingLoss, 0, 100, v => S.AlertPingLoss = v);
            Number(p, "Repeat the same alert after (minutes)", S.AlertCooldownMin, 1, 1440, v => S.AlertCooldownMin = v);
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            row.Children.Add(Btn("Send a test notification", () => Program.Notify(4000, "SysMon Widget", "Alerts will look like this.", System.Windows.Forms.ToolTipIcon.Info, null)));
            p.Children.Add(row);
        }

        void HistoryPage(Panel p)
        {
            Group(p, "Statistics log");
            Check(p, "Log statistics to disk", S.Logging, b => S.Logging = b);
            var ivs = new[] { 5, 10, 30, 60 };
            Combo(p, "Log interval", new[] { "5 s", "10 s", "30 s", "1 min" }, Array.IndexOf(ivs, S.LogIntervalSec), i => S.LogIntervalSec = ivs[i]);
            var keeps = new[] { 7, 30, 90, 365 };
            Combo(p, "Keep logs for", new[] { "7 days", "30 days", "90 days", "1 year" }, Array.IndexOf(keeps, S.LogKeepDays), i => S.LogKeepDays = keeps[i]);
            Check(p, "Also log top processes every minute", S.LogProcesses, b => S.LogProcesses = b);
            Hint(p, "Each interval stores the average and peak of CPU, memory, GPU, disk, network, ping and battery as CSV, one file per day (about 1.5 MB/day at 10 s). Currently using " + Fmt.Size(LogStore.SizeBytes()) + ".");
            var r1 = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            r1.Children.Add(Btn("Open logs folder", () => { System.IO.Directory.CreateDirectory(LogStore.Dir); System.Diagnostics.Process.Start("explorer.exe", "\"" + LogStore.Dir + "\""); }));
            p.Children.Add(r1);

            Group(p, "Day summary");
            Check(p, "Show a notification about yesterday every morning", S.DailyReport, b => S.DailyReport = b);
            TimeText(p, "    at", S.DailyReportTime, v => S.DailyReportTime = v);
            var r2 = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            r2.Children.Add(Btn("Open yesterday's summary", () => Program.ShowDaySummary(DateTime.Today.AddDays(-1))));
            p.Children.Add(r2);

            Group(p, "Anomaly detection");
            Check(p, "Detect anomalies", S.Anomalies, b => S.Anomalies = b);
            var sens = new[] { "Low", "Medium", "High" };
            Combo(p, "Sensitivity", new[] { "Low", "Medium", "High" }, Array.IndexOf(sens, S.AnomalySensitivity), i => S.AnomalySensitivity = sens[i]);
            Hint(p, "Low flags only big deviations; High also flags smaller ones, so you'll see more of them.");
            Check(p, "Show a notification for warnings and critical anomalies", S.AnomalyNotify, b => S.AnomalyNotify = b);
            Hint(p, "SysMon learns what is normal for this PC (from the last 24 hours of logs) and flags values far above it, plus memory leaks, new CPU-heavy processes, sustained overloads, fast disk-space or battery drain and connection loss.");
            var r3 = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            r3.Children.Add(Btn("Run anomaly self-test", () => Program.ShowSelfTest()));
            p.Children.Add(r3);
            Hint(p, "Replays 17 simulated problems (spikes, leaks, packet loss, disk and battery drain...) through the detector and shows which ones it catches.");
        }

        void UtilitiesPage(Panel p)
        {
            Group(p, "Keep PC awake");
            var choices = new[] { "Off", "30 minutes", "1 hour", "2 hours", "4 hours", "Until I turn it off", "Until a set time" };
            var spans = new TimeSpan?[] { null, TimeSpan.FromMinutes(30), TimeSpan.FromHours(1), TimeSpan.FromHours(2), TimeSpan.FromHours(4), null, null };
            var statusText = HintBlock("");
            Action showStatus = () => statusText.Text = Utilities.Describe();
            var g = LabeledRow(p, "Keep awake for");
            var c = DarkCombo(choices, !Utilities.AwakeActive ? 0 : Utilities.AwakeForever ? 5 : Utilities.AwakeUntilClock ? 6 : -1);
            c.SelectionChanged += (s, e) =>
            {
                int i = c.SelectedIndex;
                if (i == 0) Utilities.StopAwake();
                else if (i == 5) Utilities.KeepAwake(null);
                else if (i == 6) Utilities.KeepAwakeUntil(S.AwakeUntilTime);
                else if (i > 0) Utilities.KeepAwake(spans[i]);
                showStatus();
            };
            Grid.SetColumn(c, 1); g.Children.Add(c);
            p.Children.Add(statusText);
            showStatus();
            TimeText(p, "    \"Until a set time\" means", S.AwakeUntilTime, v =>
            {
                S.AwakeUntilTime = v;
                if (Utilities.AwakeActive && Utilities.AwakeUntilClock) Utilities.KeepAwakeUntil(v);   // move the running end time
                showStatus();
            });
            Check(p, "Also keep the screen on (not only the PC)", S.KeepAwakeScreen, b => S.KeepAwakeScreen = b);
            Hint(p, "Uses the standard Windows power request (like a video player does), no simulated input. Also on the tray menu and " + S.HotkeyAwake + ".");

            Group(p, "Presence nudge (keeps Teams and similar apps \"Available\")");
            Check(p, "Nudge the mouse by 1 pixel when I'm idle", S.NudgeOn, b => S.NudgeOn = b);
            TimeText(p, "Only between", S.NudgeFrom, v => S.NudgeFrom = v);
            TimeText(p, "...and", S.NudgeTo, v => S.NudgeTo = v);
            Check(p, "Weekdays only", S.NudgeWeekdays, b => S.NudgeWeekdays = b);
            Number(p, "After this many idle minutes", S.NudgeIdleMin, 1, 30, v => S.NudgeIdleMin = v);
            Hint(p, "Teams switches to Away after about 5 minutes without input, so 4 minutes works well. The nudge only happens when you haven't touched the mouse or keyboard, and moves the pointer 1 px there and back.");
            var warn = HintBlock("Simulated input may be against your organisation's policies and can be visible to device-monitoring software. Keep awake (above) does not use simulated input.");
            warn.Foreground = T.Warn;
            p.Children.Add(warn);
        }

        void HotkeysPage(Panel p)
        {
            Check(p, "Enable global hotkeys (work from any app)", S.HotkeysOn, b => S.HotkeysOn = b);
            Hint(p, "Click a box, then press the new shortcut. It must include Ctrl, Alt, Shift or Win. Backspace turns a shortcut off.");
            Group(p, "Shortcuts");
            HotkeyBox(p, "Open / close dashboard", "dashboard", S.HotkeyDashboard, v => S.HotkeyDashboard = v);
            HotkeyBox(p, "Show / hide floating widget", "widget", S.HotkeyWidget, v => S.HotkeyWidget = v);
            HotkeyBox(p, "Turn click-through on / off", "clickthrough", S.HotkeyClickThrough, v => S.HotkeyClickThrough = v);
            HotkeyBox(p, "Keep PC awake on / off", "awake", S.HotkeyAwake, v => S.HotkeyAwake = v);
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            row.Children.Add(Btn("Restore defaults", () =>
            {
                S.HotkeyDashboard = "Ctrl+Alt+M"; S.HotkeyWidget = "Ctrl+Alt+W"; S.HotkeyClickThrough = "Ctrl+Alt+C"; S.HotkeyAwake = "Ctrl+Alt+K";
                Changed(); Render();
            }));
            p.Children.Add(row);
        }

        void HotkeyBox(Panel p, string label, string name, string v, Action<string> set)
        {
            var g = LabeledRow(p, label);
            var t = Field(190, string.IsNullOrEmpty(v) ? "(off)" : v);
            t.IsReadOnly = true; t.HorizontalContentAlignment = HorizontalAlignment.Center; t.Cursor = Cursors.Hand;
            Grid.SetColumn(t, 1); g.Children.Add(t);
            var status = new TextBlock { FontSize = 11.5, Foreground = T.Bad, Margin = new Thickness(0, -2, 0, 4), HorizontalAlignment = HorizontalAlignment.Right };
            p.Children.Add(status);
            Action showStatus = () =>
            {
                string st;
                status.Text = S.HotkeysOn && Hotkeys.Status.TryGetValue(name, out st) && st != "" && st != "off" ? "Not active: " + st : "";
            };
            showStatus();
            t.GotKeyboardFocus += (s, e) => { Hotkeys.Suspend(); t.Background = Theme.Fill(T.Cpu, 0x30); t.Text = "Press a shortcut..."; };
            t.LostKeyboardFocus += (s, e) => { t.Background = T.Track; t.Text = string.IsNullOrEmpty(v) ? "(off)" : v; Changed(); showStatus(); };
            t.PreviewKeyDown += (s, e) =>
            {
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key == Key.Tab) return;
                e.Handled = true;
                if (key == Key.Back || key == Key.Delete) { v = ""; t.Text = "(off)"; set(""); return; }
                var hk = Hotkeys.FromKeyEvent(e);
                if (hk == null) return;
                v = hk; t.Text = hk; set(hk);
                Changed(); Hotkeys.Suspend(); showStatus();
            };
        }

        void TimeText(Panel p, string label, string v, Action<string> set)
        {
            var g = LabeledRow(p, label);
            var t = Field(80, v);
            t.HorizontalContentAlignment = HorizontalAlignment.Center;
            Action commit = () =>
            {
                TimeSpan ts;
                if (!Utilities.TryTime(t.Text, out ts)) { t.Text = v; return; }
                t.Text = ts.ToString(@"hh\:mm");
                if (t.Text != v) { v = t.Text; set(v); Changed(); }
            };
            t.LostFocus += (s, e) => commit();
            t.KeyDown += (s, e) => { if (e.Key == Key.Enter) commit(); };
            Grid.SetColumn(t, 1); g.Children.Add(t);
        }

        // ---------------------------------------------------------------- building blocks
        void Group(Panel p, string title)
        {
            p.Children.Add(new Border { Height = 1, Background = T.Track, Margin = new Thickness(0, 18, 0, 12) });
            p.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeights.SemiBold, FontFamily = DayDraw.Display, Foreground = T.Fg, Margin = new Thickness(0, 0, 0, 4) });
        }

        TextBlock HintBlock(string text)
        {
            return new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = T.Faint, FontSize = 12, LineHeight = 18, Margin = new Thickness(0, 0, 60, 6) };
        }

        void Hint(Panel p, string text) { p.Children.Add(HintBlock(text)); }

        // leading spaces in a label mean "belongs to the row above": indent instead
        static string Indent(string label, out double left)
        {
            string t = label.TrimStart();
            left = label.Length > t.Length ? 26 : 0;
            return t;
        }

        Grid LabeledRow(Panel p, string label)
        {
            double ind;
            label = Indent(label, out ind);
            var g = new Grid { Margin = new Thickness(ind, 5, 0, 5), MinHeight = 28 };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(new TextBlock { Text = label, FontSize = 13.5, Foreground = ind > 0 ? T.Muted : T.Fg, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 16, 0) });
            p.Children.Add(g);
            return g;
        }

        // on / off switch
        void Check(Panel p, string text, bool v, Action<bool> set)
        {
            var g = LabeledRow(p, text);
            var knob = new Ellipse { Width = 14, Height = 14, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(3, 0, 0, 0) };
            var track = new Border { Width = 40, Height = 22, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(1), Child = knob, Cursor = Cursors.Hand,
                                     VerticalAlignment = VerticalAlignment.Center, Focusable = true, FocusVisualStyle = null };
            bool on = v;
            Action paint = () =>
            {
                track.Background = on ? T.Cpu : Brushes.Transparent;
                track.BorderBrush = on ? T.Cpu : T.Muted;
                knob.Fill = on ? T.Bg : T.Muted;
                knob.Margin = new Thickness(on ? 21 : 3, 0, 0, 0);
                track.ToolTip = on ? "On" : "Off";
            };
            paint();
            Action toggle = () => { on = !on; paint(); set(on); Changed(); };
            g.Background = Brushes.Transparent; g.Cursor = Cursors.Hand;   // the whole row toggles, like a checkbox label
            g.MouseLeftButtonUp += (s, e) => toggle();
            track.KeyDown += (s, e) => { if (e.Key == Key.Space || e.Key == Key.Enter) { toggle(); e.Handled = true; } };
            Grid.SetColumn(track, 1); g.Children.Add(track);
        }

        // short option lists become a row of pills, longer ones a drop-down
        void Combo(Panel p, string label, string[] items, int sel, Action<int> set)
        {
            var g = LabeledRow(p, label);
            FrameworkElement ctl;
            if (items.Length <= 5 && items.Sum(s => s.Length) <= 34)
            {
                var row = new Border { Background = T.Track, CornerRadius = new CornerRadius(15), Padding = new Thickness(3) };
                var sp = new StackPanel { Orientation = Orientation.Horizontal };
                row.Child = sp;
                int cur = Math.Max(0, sel);
                Action paint = null;
                for (int i = 0; i < items.Length; i++)
                {
                    int idx = i;
                    var b = new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 3, 12, 4), Cursor = Cursors.Hand,
                                         Child = new TextBlock { Text = items[i], FontSize = 12.5 } };
                    b.MouseLeftButtonUp += (s, e) => { if (cur == idx) return; cur = idx; paint(); set(idx); Changed(); };
                    sp.Children.Add(b);
                }
                paint = () =>
                {
                    for (int i = 0; i < sp.Children.Count; i++)
                    {
                        var b = (Border)sp.Children[i];
                        b.Background = i == cur ? Theme.Fill(T.Cpu, 0x48) : Brushes.Transparent;
                        var tb = (TextBlock)b.Child;
                        tb.Foreground = i == cur ? T.Fg : T.Muted;
                        tb.FontWeight = i == cur ? FontWeights.SemiBold : FontWeights.Normal;
                    }
                };
                paint();
                ctl = row;
            }
            else
            {
                var c = DarkCombo(items, Math.Max(0, sel));
                c.SelectionChanged += (s, e) => { if (c.SelectedIndex >= 0) { set(c.SelectedIndex); Changed(); } };
                ctl = c;
            }
            ctl.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(ctl, 1); g.Children.Add(ctl);
        }

        void Text(Panel p, string label, string v, Action<string> set)
        {
            var g = LabeledRow(p, label);
            var t = Field(220, v);
            Action commit = () => { if (t.Text != v) { v = t.Text; set(t.Text); Changed(); } };
            t.LostFocus += (s, e) => commit();
            t.KeyDown += (s, e) => { if (e.Key == Key.Enter) commit(); };
            Grid.SetColumn(t, 1); g.Children.Add(t);
        }

        void Number(Panel p, string label, int v, int min, int max, Action<int> set)
        {
            var g = LabeledRow(p, label);
            var t = Field(80, v.ToString());
            t.HorizontalContentAlignment = HorizontalAlignment.Right;
            Action commit = () =>
            {
                int n;
                if (!int.TryParse(t.Text, out n)) { t.Text = v.ToString(); return; }
                n = Math.Max(min, Math.Min(max, n));
                t.Text = n.ToString();
                if (n != v) { v = n; set(n); Changed(); }
            };
            t.LostFocus += (s, e) => commit();
            t.KeyDown += (s, e) => { if (e.Key == Key.Enter) commit(); };
            Grid.SetColumn(t, 1); g.Children.Add(t);
        }

        TextBox Field(double width, string text)
        {
            return new TextBox
            {
                Width = width, Text = text, Padding = new Thickness(6, 4, 6, 4), FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
                Background = T.Track, Foreground = T.Fg, BorderBrush = T.Border, CaretBrush = T.Fg, SelectionBrush = T.Cpu
            };
        }

        Border Btn(string text, Action a, Brush accent = null)
        {
            var b = new Border
            {
                CornerRadius = new CornerRadius(15), Padding = new Thickness(14, 5, 14, 6), Margin = new Thickness(0, 0, 8, 6), Cursor = Cursors.Hand,
                Background = T.Track, BorderBrush = accent != null ? Theme.Fill(accent, 0x90) : T.Border, BorderThickness = new Thickness(1),
                Child = new TextBlock { Text = text, Foreground = accent ?? T.Fg, FontSize = 13 }
            };
            b.MouseEnter += (s, e) => b.Background = Theme.Fill(accent ?? T.Fg, 0x20);
            b.MouseLeave += (s, e) => b.Background = T.Track;
            b.MouseLeftButtonUp += (s, e) => a();
            return b;
        }

        // ComboBox with a themed template (the stock one is light grey whatever the theme)
        ComboBox DarkCombo(string[] items, int sel)
        {
            Func<Brush, string> hex = b => { var sc = b as SolidColorBrush; return sc == null ? "#888888" : sc.Color.ToString(); };
            string ns = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";
            string tpl =
                "<ControlTemplate " + ns + " TargetType='ComboBox'><Grid>" +
                "<ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>" +
                "<ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>" +
                "<Border x:Name='b' Background='" + hex(T.Track) + "' BorderBrush='" + hex(T.Border) + "' BorderThickness='1' CornerRadius='6'>" +
                "<Path HorizontalAlignment='Right' VerticalAlignment='Center' Margin='0,0,11,0' Data='M0,0 L4,4 L8,0' Stroke='" + hex(T.Muted) + "' StrokeThickness='1.5'/></Border>" +
                "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='" + hex(T.Cpu) + "'/></Trigger></ControlTemplate.Triggers>" +
                "</ControlTemplate></ToggleButton.Template></ToggleButton>" +
                "<ContentPresenter IsHitTestVisible='False' Margin='10,5,30,5' VerticalAlignment='Center' Content='{TemplateBinding SelectionBoxItem}'/>" +
                "<Popup IsOpen='{TemplateBinding IsDropDownOpen}' Placement='Bottom' AllowsTransparency='True' Focusable='False' MinWidth='{TemplateBinding ActualWidth}'>" +
                "<Border Background='" + hex(T.Bg) + "' BorderBrush='" + hex(T.Border) + "' BorderThickness='1' CornerRadius='6' Padding='4' Margin='0,4,0,0'>" +
                "<ScrollViewer MaxHeight='320'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer></Border></Popup>" +
                "</Grid></ControlTemplate>";
            string item =
                "<Style " + ns + " TargetType='ComboBoxItem'><Setter Property='Foreground' Value='" + hex(T.Fg) + "'/><Setter Property='Template'><Setter.Value>" +
                "<ControlTemplate TargetType='ComboBoxItem'><Border x:Name='b' Padding='10,5' CornerRadius='4' Background='Transparent'><ContentPresenter/></Border>" +
                "<ControlTemplate.Triggers><Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='" + hex(Theme.Fill(T.Cpu, 0x40)) + "'/></Trigger>" +
                "<Trigger Property='IsHighlighted' Value='True'><Setter TargetName='b' Property='Background' Value='" + hex(Theme.Fill(T.Fg, 0x1A)) + "'/></Trigger></ControlTemplate.Triggers>" +
                "</ControlTemplate></Setter.Value></Setter></Style>";
            var c = new ComboBox { Width = 220, Height = 30, ItemsSource = items, SelectedIndex = sel, Foreground = T.Fg, FontSize = 13 };
            try
            {
                c.Template = (ControlTemplate)XamlReader.Parse(tpl);
                c.ItemContainerStyle = (Style)XamlReader.Parse(item);
            }
            catch (Exception ex) { Store.Log("settings combo template: " + ex.Message); }
            return c;
        }
    }
}
