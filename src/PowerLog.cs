using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Linq;

namespace SysMonApp
{
    /*
      Standby / sleep periods, read from Windows' own System event log (no admin needed):
        Kernel-Power 506 / 507 = entering / exiting Modern Standby (screen off, desktop apps paused after a few minutes)
        Kernel-Power 42 / 107  = entering sleep / resumed from sleep (classic S3 sleep, hibernate)
      Used to explain gaps in the charts. Only as far back as the System log keeps events (usually weeks).
    */
    static class PowerLog
    {
        public class Period { public DateTime Start, End; public string Kind; public double Minutes { get { return (End - Start).TotalMinutes; } } }

        public static List<Period> Load(DateTime from, DateTime to)
        {
            var list = new List<Period>();
            try
            {
                string f = from.AddHours(-12).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.000Z");
                string t = to.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.000Z");
                var q = new EventLogQuery("System", PathType.LogName,
                    "*[System[Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=506 or EventID=507 or EventID=42 or EventID=107)" +
                    " and TimeCreated[@SystemTime>='" + f + "' and @SystemTime<='" + t + "']]]");
                var events = new List<Tuple<DateTime, int>>();
                using (var rd = new EventLogReader(q))
                {
                    EventRecord e;
                    while ((e = rd.ReadEvent()) != null)
                        using (e) if (e.TimeCreated.HasValue) events.Add(Tuple.Create(e.TimeCreated.Value, e.Id));
                }
                DateTime? open = null; string kind = null;
                foreach (var ev in events.OrderBy(x => x.Item1))
                {
                    if (ev.Item2 == 506 || ev.Item2 == 42) { if (open == null) { open = ev.Item1; kind = ev.Item2 == 506 ? "standby" : "sleep"; } }
                    else if (open != null)
                    {
                        list.Add(new Period { Start = open.Value, End = ev.Item1, Kind = kind });
                        open = null;
                    }
                }
            }
            catch (Exception ex) { Store.Log("power log: " + ex.Message); }
            return list.Where(p => p.End > from && p.Start < to && p.Minutes >= 0.5).ToList();
        }

        public static string Describe(List<Period> l)
        {
            if (l == null || l.Count == 0) return "";
            double min = l.Sum(p => p.Minutes);
            return "standby / sleep " + l.Count + "x, " + Fmt.Duration(min * 60 + 59);
        }
    }
}
