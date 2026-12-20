using System;
using System.Collections.Generic;
using NotCounters.Core.Config;
using NotCounters.Core.Stats;

namespace NotCounters.Core.Counters
{
    public static class LeaderboardDemand
    {
        private static readonly IReadOnlyList<PbSource> NoSources = new PbSource[0];

        public static bool UsesLeaderboardData(CounterSettings? counter) => NeedsData(counter, null);

        private static bool NeedsData(CounterSettings? counter, bool? accSaber)
        {
            if (counter == null || !counter.Enabled) return false;
            switch (counter.Type)
            {
                case CounterTypeIds.Pp:
                    if (!accSaber.HasValue) return true;
                    var boards = LeaderboardSelection.For(counter);
                    return accSaber.Value ? boards.AccSaber : boards.BeatLeader || boards.ScoreSaber;
                case CounterTypeIds.MapInfo:
                    if (accSaber == true) return false;
                    return CounterOptions.GetBool(counter, CounterOptionKeys.ShowBeatLeaderStars)
                           || CounterOptions.GetBool(counter, CounterOptionKeys.ShowScoreSaberStars);
                case CounterTypeIds.PersonalBest:
                    if (accSaber == true) return false;
                    foreach (PbSource source in PersonalBestSources(counter))
                    {
                        if (source != PbSource.Local) return true;
                    }

                    return false;
                default:
                    var descriptor = CounterCatalog.GetDescriptor(counter.Type);
                    return (accSaber != true && descriptor?.UsesLeaderboardData == true)
                        || (accSaber != false && descriptor?.UsesAccSaberData == true);
            }
        }

        public static bool Needs(HudLayout? layout) => Needs(layout, null);

        public static bool Needs(HudLayout? layout, bool? accSaber)
        {
            if (layout?.Counters == null) return false;
            foreach (CounterSettings counter in layout.Counters)
            {
                if (NeedsData(counter, accSaber)) return true;
            }

            return false;
        }

        public static bool Needs(HudProfile? profile) => Needs(profile, null);

        public static bool Needs(HudProfile? profile, bool? accSaber)
        {
            if (profile == null) return false;
            if (Needs(profile.Layout, accSaber)) return true;
            if (profile.EnvironmentOverrides == null) return false;
            foreach (KeyValuePair<string, HudLayout> environment in profile.EnvironmentOverrides)
            {
                if (Needs(environment.Value, accSaber)) return true;
            }

            return false;
        }

        public static IReadOnlyList<PbSource> RemotePersonalBestSources(HudLayout? layout)
        {
            var sources = new List<PbSource>(2);
            if (layout?.Counters == null) return sources;
            foreach (CounterSettings counter in layout.Counters)
            {
                if (counter == null || !counter.Enabled) continue;
                foreach (PbSource source in PersonalBestSources(counter))
                {
                    if (source != PbSource.Local && !sources.Contains(source)) sources.Add(source);
                }
            }

            return sources;
        }

        public static bool WantsAccuracyLines(HudLayout? layout)
        {
            if (layout?.Counters == null) return false;
            foreach (CounterSettings counter in layout.Counters)
            {
                if (counter != null && counter.Enabled
                    && string.Equals(counter.Type, CounterTypeIds.PersonalBest, StringComparison.Ordinal)
                    && CounterOptions.GetBool(counter, CounterOptionKeys.AtThisPoint))
                {
                    return true;
                }
            }

            return false;
        }

        private static IReadOnlyList<PbSource> PersonalBestSources(CounterSettings counter) =>
            string.Equals(counter.Type, CounterTypeIds.PersonalBest, StringComparison.Ordinal)
                ? CounterChoices.PbSourceCandidates(CounterOptions.GetChoice(counter, CounterOptionKeys.Source))
                : NoSources;
    }
}
