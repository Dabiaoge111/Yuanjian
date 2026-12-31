#if REVISIT_TEST
using System;

namespace Yuanjian
{
    internal static partial class RevisitChecks
    {
        static int checks;
        static void Check(string name, bool value)
        {
            if (!value) throw new Exception(name);
            ++checks;
            Console.WriteLine("PASS " + name);
        }
        [STAThread] static void Main()
        {
            var plan = new Plan { Date = "2026-12-19", Zone = "China Standard Time", State = "pending" };
            var entry = new Entry { Plan = plan, Written = "2022-01-01", Precision = "year" };
            var boundary = new DateTimeOffset(2026,12,18,16,0,0,TimeSpan.Zero);
            Check("not before midnight", !Revisit.DueAt(entry, boundary.AddTicks(-1)));
            Check("midnight", Revisit.DueAt(entry, boundary));
            Check("traveler", Revisit.DueAt(entry, boundary.ToOffset(TimeSpan.FromHours(-8))));
            Check("missed start", Revisit.DueAt(entry, boundary.AddDays(3)));
            Check("partial date", Revisit.Written(entry) == "2022");
            plan.State = "read";
            Check("read", !Revisit.DueAt(entry, boundary));
            plan.State = "cancelled";
            Check("cancelled", !Revisit.DueAt(entry, boundary));
            plan.State = "later";
            plan.Date = "2026-12-20";
            Check("later", !Revisit.DueAt(entry, boundary) && Revisit.DueAt(entry, boundary.AddDays(1)));
            entry.Private = true;
            Check("privacy", !Revisit.DueAt(entry, boundary.AddDays(2)));
            entry.Private = false;
            plan.Zone = "Pacific Standard Time";
            plan.Date = "2026-03-09";
            var spring = new DateTimeOffset(2026,3,9,7,0,0,TimeSpan.Zero);
            Check("DST start", !Revisit.DueAt(entry, spring.AddTicks(-1)) && Revisit.DueAt(entry, spring));
            plan.Date = "2026-11-02";
            var fall = new DateTimeOffset(2026,11,2,8,0,0,TimeSpan.Zero);
            Check("DST end", !Revisit.DueAt(entry, fall.AddTicks(-1)) && Revisit.DueAt(entry, fall));
            plan.Zone = "unknown synthetic timezone";
            Check("unknown time zone", !Revisit.DueAt(entry, boundary));
            MediaAndRandomChecks();
            Console.WriteLine("Passed {0} checks", checks);
        }
    }
}
#endif
