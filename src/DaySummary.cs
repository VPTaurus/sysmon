using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SysMonApp
{
    // Shared drawing helpers for the day summary
    static class DayDraw
    {
        public static readonly FontFamily Display = new FontFamily("Segoe UI Variable Display, Segoe UI");

        public static FormattedText Ft(Visual v, string s, double size, Brush b, bool bold = false)
        {
            return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
                size, b, VisualTreeHelper.GetDpi(v).PixelsPerDip);
        }

        // diagonal hatching: "the PC was asleep" (different from the plain grey of "not monitored")
        public static Brush Hatch(Brush line)
        {
            var g = new GeometryGroup();
            g.Children.Add(new LineGeometry(new Point(0, 7), new Point(7, 0)));
            g.Children.Add(new LineGeometry(new Point(-1, 1), new Point(1, -1)));
            g.Children.Add(new LineGeometry(new Point(6, 8), new Point(8, 6)));
            var db = new DrawingBrush(new GeometryDrawing(null, new Pen(line, 1.1), g))
            {
                TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 7, 7), ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, 7, 7), ViewboxUnits = BrushMappingMode.Absolute
            };
            db.Freeze();
            return db;
        }

        public static Brush Sev(Theme t, string s) { return s == "critical" ? t.Bad : s == "warning" ? t.Warn : t.Cpu; }
    }

    // The whole day on one 24-hour axis: CPU area, memory line, standby hatching, anomaly pins, busiest hour
    class DayRibbon : FrameworkElement
    {
        public DayReport Rep;
        public Theme Th;
        public Action<Anomaly> AnomalyClicked;
        Point hover = new Point(-1, -1);
        const double L = 44, R = 14, TP = 26, B = 24;

        public DayRibbon()
        {
            ClipToBounds = true;
            MouseMove += (s, e) => { hover = e.GetPosition(this); Cursor = PinAt(hover) != null ? Cursors.Hand : null; InvalidateVisual(); };
            MouseLeave += (s, e) => { hover = new Point(-1, -1); InvalidateVisual(); };
            MouseLeftButtonUp += (s, e) => { var a = PinAt(e.GetPosition(this)); if (a != null && AnomalyClicked != null) AnomalyClicked(a); };
        }

        double PW { get { return ActualWidth - L - R; } }
        double X(DateTime t) { return L + (t - Rep.Day).TotalMinutes / 1440.0 * PW; }

        Anomaly PinAt(Point p)
        {
            if (Rep == null || p.Y > TP + 4) return null;
            Anomaly best = null; double bd = 7;
            foreach (var a in Rep.Anomalies) { double d = Math.Abs(X(a.T) - p.X); if (d < bd) { bd = d; best = a; } }
            return best;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, pw = PW, ph = h - TP - B;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            if (Rep == null || Th == null || pw < 50 || ph < 30) return;
            Func<double, double> Y = v => TP + ph - Math.Max(0, Math.Min(100, v)) / 100.0 * ph;
            Func<int, double> XS = i => L + (i + 0.5) / 288.0 * pw;

            dc.DrawRoundedRectangle(Theme.Fill(Th.Fg, Th.IsLight ? (byte)0x08 : (byte)0x0A), null, new Rect(L, TP, pw, ph), 6, 6);
            var grid = new Pen(Th.Track, 1); grid.Freeze();
            foreach (var v in new[] { 25, 50, 75 })
                dc.DrawLine(grid, new Point(L, Math.Round(Y(v)) + 0.5), new Point(L + pw, Math.Round(Y(v)) + 0.5));
            foreach (var v in new[] { 0, 50, 100 })
            {
                var ft = DayDraw.Ft(this, v + "%", 10, Th.Faint);
                dc.DrawText(ft, new Point(L - 8 - ft.Width, Y(v) - ft.Height / 2));
            }
            for (int hr = 0; hr <= 24; hr += 3)
            {
                double x = Math.Round(L + hr / 24.0 * pw) + 0.5;
                if (hr > 0 && hr < 24) dc.DrawLine(grid, new Point(x, TP), new Point(x, TP + ph));
                var ft = DayDraw.Ft(this, hr.ToString("00") + ":00", 10, Th.Faint);
                dc.DrawText(ft, new Point(Math.Max(L, Math.Min(L + pw - ft.Width, x - ft.Width / 2)), TP + ph + 5));
            }

            // busiest hour: a soft column behind the data
            if (Rep.BusiestHour >= 0 && Rep.HasData)
            {
                double x1 = L + Rep.BusiestHour / 24.0 * pw, x2 = L + (Rep.BusiestHour + 1) / 24.0 * pw;
                dc.DrawRectangle(Theme.Fill(Th.Cpu, 0x18), null, new Rect(x1, TP, x2 - x1, ph));
            }

            // standby / sleep
            var hatch = DayDraw.Hatch(Theme.Fill(Th.Faint, 0x70));
            foreach (var b in Rep.Standby)
            {
                double x1 = Math.Max(L, X(b.Start)), x2 = Math.Min(L + pw, X(b.End));
                if (x2 - x1 < 1) continue;
                dc.DrawRectangle(Theme.Fill(Th.Bg, 0xB0), null, new Rect(x1, TP, x2 - x1, ph));
                dc.DrawRectangle(hatch, null, new Rect(x1, TP, x2 - x1, ph));
                var ft = DayDraw.Ft(this, b.Kind, 10, Th.Muted);
                if (x2 - x1 > ft.Width + 10)
                {
                    var r = new Rect(x1 + (x2 - x1 - ft.Width) / 2 - 4, TP + ph - ft.Height - 8, ft.Width + 8, ft.Height + 2);
                    dc.DrawRoundedRectangle(Th.Bg, null, r, 3, 3);
                    dc.DrawText(ft, new Point(r.X + 4, r.Y + 1));
                }
            }

            // CPU area + memory line, broken where nothing was logged
            DrawSeries(dc, Rep.Cpu5, Th.Cpu, true, XS, Y);
            DrawSeries(dc, Rep.Ram5, Th.Ram, false, XS, Y);
            if (Rep.BusiestHour >= 0 && Rep.HasData)
            {
                double x1 = L + Rep.BusiestHour / 24.0 * pw, x2 = L + (Rep.BusiestHour + 1) / 24.0 * pw;
                var ft = DayDraw.Ft(this, "busiest hour", 9.5, Th.Cpu);
                if (x2 - x1 > ft.Width + 4)
                {
                    var r = new Rect(x1 + (x2 - x1 - ft.Width) / 2 - 3, TP + 3, ft.Width + 6, ft.Height + 1);
                    dc.DrawRoundedRectangle(Th.Bg, null, r, 3, 3);
                    dc.DrawText(ft, new Point(r.X + 3, r.Y));
                }
            }

            if (!Rep.HasData)
            {
                var ft = DayDraw.Ft(this, "Nothing was logged on this day", 12, Th.Faint);
                dc.DrawText(ft, new Point(L + (pw - ft.Width) / 2, TP + (ph - ft.Height) / 2));
            }

            // now
            if (Rep.Day == DateTime.Today)
            {
                double x = Math.Round(X(DateTime.Now)) + 0.5;
                var np = new Pen(Theme.Fill(Th.Fg, 0x90), 1) { DashStyle = new DashStyle(new double[] { 3, 3 }, 0) }; np.Freeze();
                dc.DrawLine(np, new Point(x, TP), new Point(x, TP + ph));
                var ft = DayDraw.Ft(this, "now", 9.5, Th.Muted);
                dc.DrawText(ft, new Point(Math.Min(L + pw - ft.Width, x + 4), TP + ph - ft.Height - 4));
            }

            // anomaly pins above the plot
            var stem = Theme.Fill(Th.Faint, 0x60);
            foreach (var a in Rep.Anomalies)
            {
                double x = X(a.T);
                var br = DayDraw.Sev(Th, a.Severity);
                var sp = new Pen(Theme.Fill(br, 0x48), 1); sp.Freeze();
                dc.DrawLine(sp, new Point(x, TP - 8), new Point(x, TP + ph));
                dc.DrawEllipse(br, new Pen(Th.Bg, 1.5), new Point(x, TP - 12), 4.5, 4.5);
            }

            // hover read-out
            if (hover.X >= L && hover.X <= L + pw && hover.Y >= 0)
            {
                int slot = Math.Max(0, Math.Min(287, (int)((hover.X - L) / pw * 288)));
                var t0 = Rep.Day.AddMinutes(slot * 5);
                var lines = new List<string>();
                var pin = PinAt(hover);
                if (pin != null) lines.Add(pin.T.ToString("HH:mm") + "  " + pin.Message + "\nClick to open it in the live view");
                else
                {
                    lines.Add(t0.ToString("HH:mm") + " - " + t0.AddMinutes(5).ToString("HH:mm"));
                    var tm = t0.AddMinutes(2.5);
                    var sb = Rep.Standby.FirstOrDefault(p => tm >= p.Start && tm <= p.End);
                    if (sb != null) lines.Add("In " + sb.Kind + " " + sb.Start.ToString("HH:mm") + " - " + sb.End.ToString("HH:mm") + " (" + Fmt.Duration(sb.Minutes * 60 + 59) + ")");
                    else if (double.IsNaN(Rep.Cpu5[slot])) lines.Add(t0 > DateTime.Now ? "Still to come" : "Not monitored (SysMon wasn't running)");
                    else lines.Add("CPU " + Fmt.Pct(Rep.Cpu5[slot]) + "   Memory " + Fmt.Pct(Rep.Ram5[slot]));
                }
                double hx = pin != null ? X(pin.T) : XS(slot);
                if (pin == null) { var cp = new Pen(Th.Faint, 1) { DashStyle = DashStyles.Dot }; cp.Freeze(); dc.DrawLine(cp, new Point(hx, TP), new Point(hx, TP + ph)); }
                var ft = DayDraw.Ft(this, string.Join("\n", lines), 11.5, Th.Fg);
                ft.MaxTextWidth = Math.Min(420, pw - 20);
                double bx = hx + 12, by = TP + 8;
                if (bx + ft.Width + 14 > w) bx = hx - ft.Width - 26;
                if (bx < 2) bx = 2;
                dc.DrawRoundedRectangle(Th.HoverBg, new Pen(Th.Border, 1), new Rect(bx, by, ft.Width + 14, ft.Height + 10), 5, 5);
                dc.DrawText(ft, new Point(bx + 7, by + 5));
            }
        }

        void DrawSeries(DrawingContext dc, double[] v, Brush stroke, bool fill, Func<int, double> XS, Func<double, double> Y)
        {
            double baseY = Y(0);
            var pen = new Pen(stroke, fill ? 1.5 : 1.3); pen.Freeze();
            var area = Theme.Fill(stroke, 0x40);
            int i = 0;
            while (i < 288)
            {
                while (i < 288 && double.IsNaN(v[i])) i++;
                int a = i;
                while (i < 288 && !double.IsNaN(v[i])) i++;
                int b = i - 1;
                if (b < a) continue;
                double xa = XS(a) - (b == a ? 1.5 : 0), xb = XS(b) + (b == a ? 1.5 : 0);
                var line = new StreamGeometry();
                using (var c = line.Open())
                {
                    c.BeginFigure(new Point(xa, Y(v[a])), false, false);
                    for (int k = a + 1; k <= b; k++) c.LineTo(new Point(XS(k), Y(v[k])), true, true);
                    if (a == b) c.LineTo(new Point(xb, Y(v[a])), true, true);
                }
                line.Freeze();
                if (fill)
                {
                    var g = new StreamGeometry();
                    using (var c = g.Open())
                    {
                        c.BeginFigure(new Point(xa, baseY), true, true);
                        c.LineTo(new Point(xa, Y(v[a])), false, false);
                        for (int k = a + 1; k <= b; k++) c.LineTo(new Point(XS(k), Y(v[k])), false, false);
                        c.LineTo(new Point(xb, Y(v[b])), false, false);
                        c.LineTo(new Point(xb, baseY), false, false);
                    }
                    g.Freeze();
                    dc.DrawGeometry(area, null, g);
                }
                dc.DrawGeometry(null, pen, line);
            }
        }
    }

    // Two weeks of days as small columns (height = average CPU); click one to open it
    class DayStrip : FrameworkElement
    {
        public List<DayReport> Days = new List<DayReport>();
        public DateTime Selected;
        public Theme Th;
        public Action<DateTime> Picked;
        int hover = -1;

        public DayStrip()
        {
            Cursor = Cursors.Hand;
            MouseMove += (s, e) => { int i = Index(e.GetPosition(this).X); if (i != hover) { hover = i; InvalidateVisual(); } };
            MouseLeave += (s, e) => { hover = -1; InvalidateVisual(); };
            MouseLeftButtonUp += (s, e) => { int i = Index(e.GetPosition(this).X); if (i >= 0 && Picked != null) Picked(Days[i].Day); };
        }

        int Index(double x)
        {
            if (Days.Count == 0 || ActualWidth <= 0) return -1;
            return Math.Max(0, Math.Min(Days.Count - 1, (int)(x / (ActualWidth / Days.Count))));
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            if (Th == null || Days.Count == 0) return;
            double cw = w / Days.Count, top = 10, labelH = 30, bh = h - top - labelH;
            double max = Math.Max(20, Days.Where(d => d.HasData).Select(d => d.CpuAvg).DefaultIfEmpty(0).Max());
            for (int i = 0; i < Days.Count; i++)
            {
                var d = Days[i];
                double x = i * cw;
                bool sel = d.Day == Selected, today = d.Day == DateTime.Today;
                if (sel) dc.DrawRoundedRectangle(Theme.Fill(Th.Cpu, 0x22), new Pen(Theme.Fill(Th.Cpu, 0xA0), 1), new Rect(x + 1.5, 0.5, cw - 3, h - 1), 6, 6);
                else if (i == hover) dc.DrawRoundedRectangle(Theme.Fill(Th.Fg, 0x12), null, new Rect(x + 1.5, 0.5, cw - 3, h - 1), 6, 6);
                double bx = x + cw / 2 - 5;
                if (d.HasData && !double.IsNaN(d.CpuAvg))
                {
                    double v = Math.Max(3, d.CpuAvg / max * bh);
                    dc.DrawRoundedRectangle(sel ? Th.Cpu : Theme.Fill(Th.Cpu, 0x90), null, new Rect(bx, top + bh - v, 10, v), 2, 2);
                }
                else dc.DrawRectangle(Th.Track, null, new Rect(bx, top + bh - 2, 10, 2));
                if (d.AnomCount > 0) dc.DrawEllipse(Th.Warn, null, new Point(x + cw / 2 + 9, top + 2), 2.5, 2.5);
                var wd = DayDraw.Ft(this, d.Day.ToString("ddd").Substring(0, Math.Min(2, d.Day.ToString("ddd").Length)), 10, sel ? Th.Fg : Th.Faint);
                var dn = DayDraw.Ft(this, d.Day.Day.ToString(), 11.5, sel || today ? Th.Fg : Th.Muted, sel || today);
                dc.DrawText(wd, new Point(x + (cw - wd.Width) / 2, top + bh + 3));
                dc.DrawText(dn, new Point(x + (cw - dn.Width) / 2, top + bh + 14));
            }
            if (hover >= 0)
            {
                var d = Days[hover];
                string s = d.Day.ToString("ddd d MMM") + (d.HasData ? "   CPU " + Fmt.Pct(d.CpuAvg) + " avg   " + d.HoursLogged.ToString("0.0") + " h monitored" +
                           (d.AnomCount > 0 ? "   " + d.AnomCount + " anomal" + (d.AnomCount == 1 ? "y" : "ies") : "") : "   nothing logged");
                ToolTip = s;
            }
        }
    }

    // "Day summary" tab of the dashboard
    class DaySummaryView : Grid
    {
        readonly Theme T;
        readonly Action<Anomaly> openAnomaly;
        readonly Action<string, DateTime> openProcess;
        public DateTime Day { get; private set; }
        int loadId;

        TextBlock rel, head, verdict, usualNote;
        DayStrip strip;
        DayRibbon ribbon;
        StackPanel ledger, apps, events;
        FrameworkElement lower;
        Grid content;

        public DaySummaryView(Theme t, Action<Anomaly> openAnomaly, Action<string, DateTime> openProcess)
        {
            T = t; this.openAnomaly = openAnomaly; this.openProcess = openProcess;
            Background = T.Bg;
            content = new Grid { Margin = new Thickness(4, 6, 4, 8) };
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Children.Add(new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });

            // headline + verdict | navigation + day strip
            var top = new Grid { Margin = new Thickness(0, 4, 0, 18) };
            top.ColumnDefinitions.Add(new ColumnDefinition());
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var hl = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 32, 0) };
            rel = new TextBlock { Foreground = T.Muted, FontSize = 14 };
            head = new TextBlock { FontFamily = DayDraw.Display, FontSize = 38, FontWeight = FontWeights.SemiBold, Foreground = T.Fg, Margin = new Thickness(0, -2, 0, 6) };
            verdict = new TextBlock { Foreground = T.Muted, FontSize = 15, LineHeight = 23, TextWrapping = TextWrapping.Wrap, MaxWidth = 780, HorizontalAlignment = HorizontalAlignment.Left };
            hl.Children.Add(rel); hl.Children.Add(head); hl.Children.Add(verdict);
            top.Children.Add(hl);

            var nav = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 0, 8) };
            btns.Children.Add(Btn("◀", "Previous day (←)", () => Step(-1)));
            btns.Children.Add(Btn("Yesterday", null, () => Show(DateTime.Today.AddDays(-1))));
            btns.Children.Add(Btn("Today", null, () => Show(DateTime.Today)));
            btns.Children.Add(Btn("▶", "Next day (→)", () => Step(1)));
            nav.Children.Add(btns);
            strip = new DayStrip { Th = T, Width = 14 * 34, Height = 78, Picked = d => Show(d) };
            nav.Children.Add(strip);
            Grid.SetColumn(nav, 1);
            top.Children.Add(nav);
            content.Children.Add(top);

            // the day ribbon
            var rb = new DockPanel();
            var rh = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var legend = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            legend.Children.Add(Swatch(new Rectangle { Width = 14, Height = 9, Fill = Theme.Fill(T.Cpu, 0x60), Stroke = T.Cpu, StrokeThickness = 1 }, "CPU"));
            legend.Children.Add(Swatch(new Rectangle { Width = 14, Height = 2, Fill = T.Ram }, "Memory"));
            legend.Children.Add(Swatch(new Rectangle { Width = 14, Height = 9, Fill = DayDraw.Hatch(T.Muted) }, "Standby / sleep"));
            legend.Children.Add(Swatch(new Ellipse { Width = 8, Height = 8, Fill = T.Warn }, "Anomaly (click it)"));
            DockPanel.SetDock(legend, Dock.Right);
            rh.Children.Add(legend);
            rh.Children.Add(Section("Hour by hour", 0));
            DockPanel.SetDock(rh, Dock.Top);
            rb.Children.Add(rh);
            ribbon = new DayRibbon { Th = T, Height = 250, AnomalyClicked = a => openAnomaly(a) };
            rb.Children.Add(ribbon);
            Grid.SetRow(rb, 1);
            content.Children.Add(rb);

            // compared | apps | what happened
            var cols = new Grid { Margin = new Thickness(0, 22, 0, 0) };
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
            var c1 = new StackPanel(); c1.Children.Add(Section("Compared with a usual day", 2));
            usualNote = new TextBlock { Foreground = T.Faint, FontSize = 11.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
            c1.Children.Add(usualNote);
            ledger = new StackPanel(); c1.Children.Add(ledger);
            cols.Children.Add(c1);
            var c2 = new StackPanel(); c2.Children.Add(Section("Apps that did the most work", 12));
            apps = new StackPanel(); c2.Children.Add(apps);
            Grid.SetColumn(c2, 2); cols.Children.Add(c2);
            var c3 = new StackPanel(); c3.Children.Add(Section("What happened", 12));
            events = new StackPanel(); c3.Children.Add(events);
            Grid.SetColumn(c3, 4); cols.Children.Add(c3);
            Grid.SetRow(cols, 2);
            content.Children.Add(cols);
            lower = cols;
        }

        // ------------------------------------------------------------ small parts
        TextBlock Section(string s, double gapBelow)
        {
            return new TextBlock { Text = s, Foreground = T.Fg, FontSize = 15, FontWeight = FontWeights.SemiBold, FontFamily = DayDraw.Display, Margin = new Thickness(0, 0, 0, gapBelow), VerticalAlignment = VerticalAlignment.Center };
        }

        StackPanel Swatch(Shape s, string text)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 0, 0, 0) };
            s.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(s);
            sp.Children.Add(new TextBlock { Text = text, Foreground = T.Muted, FontSize = 11.5, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            return sp;
        }

        Border Btn(string text, string tip, Action a)
        {
            var b = new Border { Child = new TextBlock { Text = text, Foreground = T.Fg }, Padding = new Thickness(11, 4, 11, 5), Margin = new Thickness(5, 0, 0, 0),
                                 CornerRadius = new CornerRadius(14), Background = T.Track, Cursor = Cursors.Hand, ToolTip = tip };
            b.MouseEnter += (s, e) => b.Background = Theme.Fill(T.Fg, 0x20);
            b.MouseLeave += (s, e) => b.Background = T.Track;
            b.MouseLeftButtonUp += (s, e) => a();
            return b;
        }

        Border Hoverable(UIElement child, string tip, Action click)
        {
            var b = new Border { Child = child, Padding = new Thickness(6, 4, 6, 4), Margin = new Thickness(-6, 0, -6, 2), CornerRadius = new CornerRadius(5),
                                 Background = Brushes.Transparent, ToolTip = tip };
            if (click != null)
            {
                b.Cursor = Cursors.Hand;
                b.MouseEnter += (s, e) => b.Background = Theme.Fill(T.Fg, 0x12);
                b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
                b.MouseLeftButtonUp += (s, e) => click();
            }
            return b;
        }

        // ------------------------------------------------------------ loading
        public void Step(int d)
        {
            var n = Day.AddDays(d);
            if (n <= DateTime.Today) Show(n);
        }

        public void Show(DateTime day)
        {
            day = day.Date > DateTime.Today ? DateTime.Today : day.Date;
            Day = day;
            int id = ++loadId;
            rel.Text = day == DateTime.Today ? "Today so far" : day == DateTime.Today.AddDays(-1) ? "Yesterday" : (DateTime.Today - day).Days + " days ago";
            string ds = day.ToString("dddd, d MMMM");
            head.Text = char.ToUpper(ds[0]) + ds.Substring(1);
            content.Opacity = 0.55;
            if (ribbon.Rep == null) verdict.Text = "Reading the logs...";
            DateTime end = day.AddDays(6) > DateTime.Today ? DateTime.Today : day.AddDays(6);
            Task.Factory.StartNew(() =>
            {
                DayReport r, u = null; int n = 0; var days = new List<DayReport>();
                try
                {
                    r = DayReport.Build(day);
                    u = DayReport.Usual(day, out n);
                    for (int i = 13; i >= 0; i--) { var d = end.AddDays(-i); days.Add(d == day ? r : DayReport.Light(d)); }
                }
                catch (Exception ex) { Store.Log("day summary: " + ex); r = new DayReport { Day = day }; }
                Dispatcher.BeginInvoke(new Action(() => { if (id == loadId) Render(r, u, n, days); }));
            });
        }

        void Render(DayReport r, DayReport u, int usualDays, List<DayReport> days)
        {
            content.Opacity = 1;
            strip.Days = days; strip.Selected = r.Day; strip.InvalidateVisual();
            ribbon.Rep = r; ribbon.InvalidateVisual();
            verdict.Text = Verdict(r, u);
            lower.Visibility = r.HasData ? Visibility.Visible : Visibility.Collapsed;
            if (!r.HasData) return;

            // ledger
            ledger.Children.Clear();
            usualNote.Text = u == null ? "There are no earlier days to compare with yet. Comparisons appear once SysMon has logged a few days."
                                       : (usualDays == 1 ? "\"Usual\" is the one earlier day SysMon logged; it gets more reliable with every logged day." : "\"Usual\" is the middle value of the last " + usualDays + " days SysMon logged.");
            AddRow("CPU, average", r.CpuAvg, u, x => x.CpuAvg, Fmt.Pct, true, "peak " + Fmt.Pct(r.CpuPeak));
            AddRow("Memory, average", r.RamAvg, u, x => x.RamAvg, Fmt.Pct, true, "peak " + Fmt.Pct(r.RamPeak));
            AddRow("GPU, average", r.GpuAvg, u, x => x.GpuAvg, Fmt.Pct, true, "peak " + Fmt.Pct(r.GpuPeak));
            AddRow("Disk, read + written", r.DiskRead + r.DiskWrite, u, x => x.DiskRead + x.DiskWrite, Fmt.Size, true,
                   Fmt.Size(r.DiskRead) + " read, " + Fmt.Size(r.DiskWrite) + " written");
            AddRow("Downloaded", r.Rx, u, x => x.Rx, Fmt.Size, false, null);
            AddRow("Uploaded", r.Tx, u, x => x.Tx, Fmt.Size, false, null);
            AddRow("Ping, average", r.PingAvg, u, x => x.PingAvg, v => v.ToString("0") + " ms", true,
                   double.IsNaN(r.PingLoss) ? null : Fmt.Pct(r.PingLoss) + " packets lost");
            AddRow("Time monitored", r.HoursLogged, u, x => x.HoursLogged, v => v.ToString("0.0") + " h", false,
                   double.IsNaN(r.BatMin) ? null : "battery went down to " + Fmt.Pct(r.BatMin));

            // apps
            apps.Children.Clear();
            AppList("By average CPU share", r.TopCpu.Select(p => Tuple.Create(p.Name, p.Cpu, p.Cpu.ToString("0.0") + "%")).ToList(), T.Cpu, r.Day);
            AppList("By peak memory", r.TopMem.Select(p => Tuple.Create(p.Name, p.Mem, Fmt.Size(p.Mem))).ToList(), T.Ram, r.Day);

            // what happened: anomalies and standby in time order
            events.Children.Clear();
            var items = r.Anomalies.Select(a => Tuple.Create(a.T, (object)a))
                        .Concat(r.Standby.Select(p => Tuple.Create(p.Start, (object)p))).OrderBy(x => x.Item1).ToList();
            if (r.Anomalies.Count == 0)
                events.Children.Add(new TextBlock { Text = "Nothing unusual was detected. Readings that break from this PC's normal pattern show up here.", Foreground = T.Faint, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
            int shown = 0;
            foreach (var it in items)
            {
                if (shown++ >= 40) { events.Children.Add(new TextBlock { Text = (items.Count - 40) + " more in the live view and anomalies.csv", Foreground = T.Faint }); break; }
                var a = it.Item2 as Anomaly;
                var p = it.Item2 as PowerLog.Period;
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                g.Children.Add(new TextBlock { Text = it.Item1.ToString("HH:mm"), Foreground = T.Muted, FontWeight = FontWeights.SemiBold });
                UIElement dot;
                if (a != null) dot = new Ellipse { Width = 8, Height = 8, Fill = DayDraw.Sev(T, a.Severity) };
                else dot = new Rectangle { Width = 8, Height = 8, Fill = DayDraw.Hatch(T.Muted), Stroke = T.Faint, StrokeThickness = 0.5 };
                ((FrameworkElement)dot).VerticalAlignment = VerticalAlignment.Top; ((FrameworkElement)dot).Margin = new Thickness(0, 5, 0, 0);
                Grid.SetColumn(dot, 1); g.Children.Add(dot);
                var msg = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = a != null ? T.Fg : T.Muted,
                                          Text = a != null ? a.Message : "In " + p.Kind + " until " + p.End.ToString("HH:mm") + " (" + Fmt.Duration(p.Minutes * 60 + 59) + "), not monitored" };
                Grid.SetColumn(msg, 2); g.Children.Add(msg);
                var aa = a;
                bool canOpen = a != null && DateTime.Now - a.T < TimeSpan.FromDays(29.5);
                events.Children.Add(Hoverable(g, canOpen ? "Open it in the live view" : null, canOpen ? (Action)(() => openAnomaly(aa)) : null));
            }
        }

        void AddRow(string name, double v, DayReport u, Func<DayReport, double> f, Func<double, string> fmt, bool load, string detail)
        {
            if (double.IsNaN(v)) return;
            var g = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(118) });
            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = name, Foreground = T.Muted, FontSize = 12.5 });
            if (detail != null) left.Children.Add(new TextBlock { Text = detail, Foreground = T.Faint, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
            g.Children.Add(left);
            var val = new TextBlock { Text = fmt(v), Foreground = T.Fg, FontSize = 17, FontWeight = FontWeights.SemiBold, FontFamily = DayDraw.Display, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, -2, 0, 0) };
            Grid.SetColumn(val, 1); g.Children.Add(val);

            var cmp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
            double uv = u == null ? double.NaN : f(u);
            if (!double.IsNaN(uv) && Math.Abs(uv) > 1e-9)
            {
                double d = (v - uv) / Math.Abs(uv);
                string txt = Math.Abs(d) < 0.1 ? "about usual" : v / uv >= 3 ? (v / uv).ToString("0.#") + "× usual" : (d > 0 ? "+" : "−") + (Math.Abs(d) * 100).ToString("0") + "%";
                Brush br = Math.Abs(d) < 0.1 ? T.Faint : !load ? T.Muted : d > 0.25 ? T.Warn : d < -0.25 ? T.Good : T.Muted;
                cmp.Children.Add(new TextBlock { Text = txt, Foreground = br, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right });
                cmp.Children.Add(new TextBlock { Text = "usual " + fmt(uv), Foreground = T.Faint, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right });
            }
            Grid.SetColumn(cmp, 2); g.Children.Add(cmp);
            ledger.Children.Add(g);
        }

        void AppList(string title, List<Tuple<string, double, string>> rows, Brush accent, DateTime day)
        {
            apps.Children.Add(new TextBlock { Text = title, Foreground = T.Muted, FontSize = 12, Margin = new Thickness(0, apps.Children.Count > 0 ? 14 : 0, 0, 4) });
            if (rows.Count == 0) { apps.Children.Add(new TextBlock { Text = "No process log for this day.", Foreground = T.Faint }); return; }
            double max = Math.Max(1e-9, rows.Max(r => r.Item2));
            foreach (var r in rows)
            {
                var sp = new StackPanel();
                var line = new DockPanel();
                var v = new TextBlock { Text = r.Item3, Foreground = T.Fg, FontWeight = FontWeights.SemiBold, Margin = new Thickness(8, 0, 0, 0) };
                DockPanel.SetDock(v, Dock.Right); line.Children.Add(v);
                line.Children.Add(new TextBlock { Text = r.Item1, Foreground = T.Fg, TextTrimming = TextTrimming.CharacterEllipsis });
                sp.Children.Add(line);
                var bar = new Grid { Height = 4, Margin = new Thickness(0, 3, 0, 0) };
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(r.Item2 / max, GridUnitType.Star) });
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - r.Item2 / max, GridUnitType.Star) });
                bar.Children.Add(new Border { Background = accent, CornerRadius = new CornerRadius(2) });
                var track = new Border { Background = T.Track, CornerRadius = new CornerRadius(2) }; Grid.SetColumn(track, 1); bar.Children.Add(track);
                sp.Children.Add(bar);
                string name = r.Item1;
                apps.Children.Add(Hoverable(sp, "Show " + name + "'s history in the live view", () => openProcess(name, day)));
            }
        }

        static string Verdict(DayReport r, DayReport u)
        {
            bool today = r.Day == DateTime.Today;
            if (!r.HasData)
                return today ? "Nothing has been logged yet today. Statistics logging may be switched off in Settings > History."
                             : "SysMon wasn't running on this day, so there's nothing to summarise. Pick another day on the right.";
            var s = new List<string>();
            if (u != null && !double.IsNaN(u.CpuAvg) && u.CpuAvg > 0.5)
            {
                double k = r.CpuAvg / u.CpuAvg;
                string c = k > 1.3 ? "a busier day than usual" : k < 0.7 ? "a quieter day than usual" : "a fairly typical day";
                s.Add(today ? "So far, " + c + "." : char.ToUpper(c[0]) + c.Substring(1) + ".");
            }
            s.Add("SysMon watched for " + r.HoursLogged.ToString("0.0") + " h" +
                  (r.BusiestHour >= 0 ? ", and the busiest hour was " + r.BusiestHour.ToString("00") + ":00, when the CPU averaged " + Fmt.Pct(r.HourCpu[r.BusiestHour]) : "") + ".");
            if (r.TopCpu.Count > 0) s.Add(r.TopCpu[0].Name + " used the most CPU" + (r.TopMem.Count > 0 && r.TopMem[0].Name != r.TopCpu[0].Name ? ", " + r.TopMem[0].Name + " the most memory." : "."));
            if (r.Standby.Count > 0) s.Add("The PC was in standby or asleep " + (r.Standby.Count == 1 ? "once" : r.Standby.Count + " times") + ", " + Fmt.Duration(r.Standby.Sum(p => p.Minutes) * 60 + 59) + " in total.");
            int crit = r.Anomalies.Count(a => a.Severity == "critical");
            s.Add(r.Anomalies.Count == 0 ? "No anomalies." :
                  r.Anomalies.Count == 1 ? "One anomaly" + (crit > 0 ? ", a critical one." : ".") :
                  r.Anomalies.Count + " anomalies" + (crit > 0 ? ", " + crit + " of them critical." : "."));
            return string.Join(" ", s);
        }
    }
}
