using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SysMonApp
{
    // "Health & cleanup": score, checks with explanations and one-click actions
    class HealthWindow : Window
    {
        static HealthWindow open;
        Theme T;
        StackPanel list;
        TextBlock score, scoreLabel, checkedAt;
        bool running;

        public static void ShowWindow()
        {
            if (open == null) { open = new HealthWindow(); open.Closed += (s, e) => open = null; open.Show(); }
            if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
            open.Activate();
        }

        HealthWindow()
        {
            T = Theme.Get(Program.S.Theme);
            Title = "SysMon - Health & cleanup";
            Width = 900; Height = 820; MinWidth = 700; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = T.Bg; Foreground = T.Fg; FontFamily = new FontFamily("Segoe UI"); FontSize = 12.5;
            try { Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(Program.Tray.Icon.Handle, Int32Rect.Empty, null); } catch { }
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); else if (e.Key == Key.F5) Run(); };

            var root = new DockPanel { Margin = new Thickness(22, 16, 22, 16) };
            var hdr = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
            var re = Pill("Check again (F5)", Run);
            DockPanel.SetDock(re, Dock.Right);
            hdr.Children.Add(re);
            var sc = new StackPanel { Orientation = Orientation.Horizontal };
            score = new TextBlock { FontSize = 40, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Text = "..." };
            var lab = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            scoreLabel = new TextBlock { FontSize = 18, FontWeight = FontWeights.SemiBold, Text = "Checking your PC..." };
            checkedAt = new TextBlock { Foreground = T.Faint, Text = "Health score out of 100" };
            lab.Children.Add(scoreLabel); lab.Children.Add(checkedAt);
            sc.Children.Add(score); sc.Children.Add(lab);
            hdr.Children.Add(sc);
            DockPanel.SetDock(hdr, Dock.Top);
            root.Children.Add(hdr);
            list = new StackPanel();
            root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            Content = root;
            Loaded += (s, e) => Run();
        }

        Border Pill(string text, Action a)
        {
            var b = new Border { Child = new TextBlock { Text = text, Foreground = T.Fg }, Padding = new Thickness(12, 4, 12, 5), Margin = new Thickness(0, 0, 8, 0),
                                 CornerRadius = new CornerRadius(14), Background = Theme.Fill(T.Fg, 0x18), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };
            b.MouseEnter += (s, e) => b.Background = Theme.Fill(T.Fg, 0x30);
            b.MouseLeave += (s, e) => b.Background = Theme.Fill(T.Fg, 0x18);
            b.MouseLeftButtonUp += (s, e) => a();
            return b;
        }

        Brush StatusBrush(string s) { return s == "bad" ? T.Bad : s == "warn" ? T.Warn : s == "good" ? T.Good : T.Cpu; }

        public void Run()
        {
            if (running) return;
            running = true;
            score.Text = "..."; scoreLabel.Text = "Checking your PC..."; checkedAt.Text = "reading logs, event log, disks and battery";
            list.Children.Clear();
            Task.Factory.StartNew(() => Health.RunAll()).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
            {
                running = false;
                if (t.Exception != null) { scoreLabel.Text = "Check failed"; checkedAt.Text = t.Exception.InnerException.Message; return; }
                Render(t.Result);
            })));
        }

        void Render(List<HealthCheck> checks)
        {
            int s = Health.Score(checks);
            score.Text = s.ToString();
            score.Foreground = s >= 85 ? T.Good : s >= 65 ? T.Warn : T.Bad;
            int issues = checks.Count(c => c.Status == "warn" || c.Status == "bad");
            scoreLabel.Text = (s >= 85 ? "Good" : s >= 65 ? "Fair" : "Needs attention") + (issues == 0 ? "  ·  nothing to fix" : "  ·  " + issues + " thing" + (issues == 1 ? "" : "s") + " to look at");
            checkedAt.Text = "Checked at " + DateTime.Now.ToString("t") + ". Nothing is changed without asking you first.";
            list.Children.Clear();
            // problems first, then informational, then the good ones
            foreach (var c in checks.OrderBy(c => c.Status == "bad" ? 0 : c.Status == "warn" ? 1 : c.Status == "info" ? 2 : 3))
                list.Children.Add(Card(c));
        }

        UIElement Card(HealthCheck c)
        {
            var br = StatusBrush(c.Status);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(new Rectangle { Fill = br, RadiusX = 2, RadiusY = 2 });
            var sp = new StackPanel { Margin = new Thickness(14, 10, 12, 10) };
            Grid.SetColumn(sp, 1);
            var head = new DockPanel();
            var badge = new TextBlock { Text = c.Status == "bad" ? "FIX" : c.Status == "warn" ? "CHECK" : c.Status == "good" ? "OK" : "INFO", Foreground = br, FontSize = 11, FontWeight = FontWeights.Bold,
                                        Margin = new Thickness(10, 2, 0, 0) };
            DockPanel.SetDock(badge, Dock.Right);
            head.Children.Add(badge);
            head.Children.Add(new TextBlock { Text = c.Title, FontSize = 15, FontWeight = FontWeights.SemiBold });
            sp.Children.Add(head);
            if (c.Value != "") sp.Children.Add(new TextBlock { Text = c.Value, Foreground = br == T.Good ? T.Fg : br, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            if (c.Detail != "") sp.Children.Add(new TextBlock { Text = c.Detail, Foreground = T.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), FontSize = 12 });
            if (c.Actions.Count > 0)
            {
                var row = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
                foreach (var a in c.Actions) { var a2 = a; row.Children.Add(Pill(a.Label, () => a2.Run())); }
                sp.Children.Add(row);
            }
            g.Children.Add(sp);
            return new Border { Child = g, Background = T.Track, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 0, 10) };
        }

        // ---------------------------------------------------------------- confirmed cleanups
        public static void ConfirmCleanTemp(long bytes, int files)
        {
            if (MessageBox.Show(open, "Delete " + files.ToString("N0") + " temporary files (" + Fmt.Size(bytes) + ")?\n\n" +
                                "Only files in your temp folder that haven't changed for over a day are deleted. Files that are in use are skipped. " +
                                "Programs recreate temp files when they need them.", "SysMon - Clean temp files", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            Task.Factory.StartNew(() => { int n; long freed = Health.ScanTemp(true, out n); return Tuple.Create(freed, n); }).ContinueWith(t =>
                Program.W.Dispatcher.BeginInvoke(new Action(() =>
                {
                    Program.Notify(5000, "Cleanup finished", "Deleted " + t.Result.Item2.ToString("N0") + " temporary files, freed " + Fmt.Size(t.Result.Item1) + ".",
                                   System.Windows.Forms.ToolTipIcon.Info, null);
                    if (open != null) open.Run();
                })));
        }

        public static void ConfirmEmptyBin(long bytes, long items)
        {
            if (MessageBox.Show(open, "Permanently delete the " + items + " item" + (items == 1 ? "" : "s") + " in the Recycle Bin (" + Fmt.Size(bytes) + ")?\n\nThis cannot be undone.",
                                "SysMon - Empty Recycle Bin", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            bool ok = Health.EmptyRecycleBin();
            Program.Notify(4000, "Recycle Bin", ok ? "Emptied, freed " + Fmt.Size(bytes) + "." : "Could not empty the Recycle Bin.", System.Windows.Forms.ToolTipIcon.Info, null);
            if (open != null) open.Run();
        }
    }
}
