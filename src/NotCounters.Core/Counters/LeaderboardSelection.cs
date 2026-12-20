using NotCounters.Core.Config;

namespace NotCounters.Core.Counters
{
    // The renderer, prefetcher and editor must agree on the rows in a PP counter.
    internal readonly struct LeaderboardSelection
    {
        private LeaderboardSelection(bool beatLeader, bool scoreSaber, bool accSaber)
        {
            BeatLeader = beatLeader;
            ScoreSaber = scoreSaber;
            AccSaber = accSaber;
        }

        public bool BeatLeader { get; }
        public bool ScoreSaber { get; }
        public bool AccSaber { get; }
        public int Count => (BeatLeader ? 1 : 0) + (ScoreSaber ? 1 : 0) + (AccSaber ? 1 : 0);

        public static LeaderboardSelection For(CounterSettings settings) =>
            CounterOptions.GetChoice(settings, CounterOptionKeys.Leaderboards) switch
            {
                CounterChoices.PpBeatLeader => new LeaderboardSelection(true, false, false),
                CounterChoices.PpScoreSaber => new LeaderboardSelection(false, true, false),
                CounterChoices.PpAccSaber => new LeaderboardSelection(false, false, true),
                CounterChoices.PpBoth => new LeaderboardSelection(true, true, false),
                CounterChoices.PpBeatLeaderAccSaber => new LeaderboardSelection(true, false, true),
                CounterChoices.PpScoreSaberAccSaber => new LeaderboardSelection(false, true, true),
                _ => new LeaderboardSelection(true, true, true),
            };
    }
}
