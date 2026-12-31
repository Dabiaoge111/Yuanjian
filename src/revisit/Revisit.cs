using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Yuanjian
{
    public static class Revisit
    {
        // Keep only identifiers in memory, scoped to this open journal. Never cache eligibility.
        static readonly ConditionalWeakTable<IJournal, Round> rounds = new ConditionalWeakTable<IJournal, Round>();
        sealed class Round
        {
            readonly HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            readonly Random random = new Random();
            string last;

            public Entry Take(List<Entry> current)
            {
                seen.IntersectWith(current.Select(e=>e.Id));
                if(current.Count==0) { last=null; return null; }
                var remaining = current.Where(e=>!seen.Contains(e.Id)).ToList();
                if(remaining.Count==0) {
                    seen.Clear();
                    remaining=current;
                    if(current.Count>1)remaining=current.Where(e=>e.Id!=last).ToList();
                }
                var next=remaining[random.Next(remaining.Count)];
                seen.Add(next.Id);
                last=next.Id;
                return next;
            }
        }

        public static bool Eligible(Entry entry, IClock clock)
        {
            if(entry==null || entry.Private || entry.NoRandom || LetterRules.Sealed(entry))return false;
            return Past(entry,Day(Today(clock.Now,clock.Zone)));
        }

        static bool Past(Entry entry,string today)
        {
            // A year or month must end before today. The stored placeholder day is not evidence.
            string date=Written(entry);
            return String.CompareOrdinal(date,today.Substring(0,date.Length))<0;
        }

        public static Entry Draw(IJournal store, IClock clock, out int count)
        {
            string today=Day(Today(clock.Now,clock.Zone));
            var choices=store.Find("","").Where(e=>!e.Private && !e.NoRandom && !LetterRules.Sealed(e) && Past(e,today)).ToList();
            count=choices.Count;
            return rounds.GetValue(store,key=>new Round()).Take(choices);
        }

        public static string Day(DateTime date)
        {
            return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        // Calendar dates stay in the zone in which the reminder was scheduled.
        // Even a skipped local midnight during a DST change needs no conversion to an instant.
        public static DateTime Today(DateTimeOffset now, string zone)
        {
            return TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(zone)).Date;
        }

        public static bool Active(Entry e)
        {
            return e != null && !e.Private && e.Plan != null &&
                   (e.Plan.State == "pending" || e.Plan.State == "later");
        }

        public static bool DueAt(Entry e, DateTimeOffset now)
        {
            if (!Active(e)) return false;
            DateTime due;
            if (!DateTime.TryParseExact(e.Plan.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out due)) return false;
            try { return due <= Today(now, e.Plan.Zone); }
            catch (TimeZoneNotFoundException) { return false; }
            catch (InvalidTimeZoneException) { return false; }
            catch (ArgumentException) { return false; }
        }

        public static List<Entry> Due(IJournal store, IClock clock)
        {
            var now = clock.Now;
            return store.Find("", "").Where(e => DueAt(e, now))
                .OrderBy(e => e.Plan.Date, StringComparer.Ordinal)
                .ThenBy(e => e.Created, StringComparer.Ordinal)
                .ThenBy(e => e.Id, StringComparer.Ordinal).ToList();
        }

        public static string Written(Entry e)
        {
            int length = e.Precision == "year" ? 4 : e.Precision == "month" ? 7 : 10;
            return e.Written.Substring(0, Math.Min(length, e.Written.Length));
        }

        public static string Interval(Entry e, IClock clock)
        {
            var written = Written(e);
            DateTime day;
            if (!DateTime.TryParseExact(written, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out day)) return written + " 写下";
            int days = (Today(clock.Now, clock.Zone) - day).Days;
            if (days < 0) return written + " 写下";
            return written + (days == 0 ? "  ·  今天写下" : "  ·  已过 " + days + " 天");
        }
    }
}
