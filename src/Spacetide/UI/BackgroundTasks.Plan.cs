using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Spacetide.Core;

namespace Spacetide.UI
{
    // When each location is scanned next, for the pages that tell of it.
    public static partial class BackgroundTasks
    {
        internal sealed class Planned
        {
            internal string Target;
            internal DateTime? Due;
            internal bool Works;
            internal string WaitsFor;   // its time has come, but this works on its disk; "" when that has no name

            /// <summary>"Next scan: 18:00", or what it does now.</summary>
            internal string Said => Works ? Words.Get("Scanning now") : WaitsFor != null ? Words.Get("Next scan is waiting")
                : Due is { } due ? string.Format(Words.Get("Next scan: {0}"), When(due, DateTime.Now)) : "";

            internal string Why => string.IsNullOrEmpty(WaitsFor) || Works ? null : string.Format(Words.Get("Waits for: {0}"), WaitsFor);
        }

        /// <summary>A scheduled scan began, ended or waits, or the schedule changed.</summary>
        internal static event Action PlanChanged;

        static string _told;

        static void TellPlan(bool always = false)
        {
            string now = string.Join("|", _runs.Select(run => run.Info.Target)) + ">" + string.Join("|", _held.Select(one => one.Target + ":" + one.For));
            if (!always && now == _told) return;
            _told = now;
            PlanChanged?.Invoke();
        }

        internal static bool HasPlan =>
#if TESTS
            PlanForPictures != null ||
#endif
            !Settings.Disabled;

        /// <summary>The locations on the schedule, each with its next time.</summary>
        internal static async Task<List<Planned>> Plan()
        {
            if (Settings.Current.Schedule.IsOff) return new List<Planned>();
#if TESTS
            if (PlanForPictures != null) return PlanForPictures();
#endif
            var watched = await Task.Run(Watched);
            var now = DateTime.Now;
            bool Part(string target, string of) => ScanSet.Parts(of).Any(place => ScanSet.Contains(place, target));
            return watched.ConvertAll(info => new Planned
            {
                Target = info.Target, Due = NextCheck(info, now), Works = _runs.Any(run => ScanSet.Parts(run.Info.Target).Any(part => Part(part, info.Target))),
                WaitsFor = _held.Where(one => ScanSet.Parts(one.Target).Any(part => Part(part, info.Target))).Select(one => one.For).FirstOrDefault()
            });
        }

        /// <summary>The one that scans all of a location; of several the soonest.  Null when none does.</summary>
        internal static Planned Covering(IEnumerable<Planned> plan, string target) =>
            plan.Where(one => ScanSet.Parts(target).All(part => ScanSet.Parts(one.Target).Any(place => ScanSet.Contains(place, part))))
                .OrderBy(one => one.Works || one.WaitsFor != null ? DateTime.MinValue : one.Due ?? DateTime.MaxValue).FirstOrDefault();

        /// <summary>The schedule was changed: what is due counts from now, and those that tell of it are told.</summary>
        internal static void ScheduleChanged()
        {
            Settings.Current.ScheduleSince = DateTime.Now;
            Settings.Current.Save();
            Apply();
            TellPlan(always: true);
        }

#if TESTS
        internal static Func<List<Planned>> PlanForPictures;   // neither its drives nor its saved scans are real

        /// <param name="state">"works", "waits" or null, of the first one.</param>
        internal static List<Planned> SamplePlan(string state)
        {
            var s = Settings.Current;
            var targets = s.ScheduleSelected ? s.ScheduleVolumes.Keys.Select(letter => letter + @":\").Concat(s.SchedulePlaces.Select(place => place.Target)).ToList()
                : new List<string> { AppState.I.Tree?.FullIndex.Target ?? @"C:\" };
            bool every = s.Schedule.Kind == ScheduleKind.Every;
            var at = every ? DateTime.Today.AddHours(DateTime.Now.Hour + 1) : s.Schedule.NextDue(DateTime.Now, DateTime.Now) ?? DateTime.Now;
            return targets.Select((target, i) => new Planned
            {
                Target = target, Due = every ? at.AddMinutes(i * 17 % 60) : at, Works = i == 0 && state == "works", WaitsFor = i == 0 && state == "waits" ? string.Format(Words.Get("Scan {0}"), "D:") : null
            }).ToList();
        }
#endif
    }
}
