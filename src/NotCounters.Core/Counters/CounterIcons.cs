namespace NotCounters.Core.Counters
{
    public static class CounterIcons
    {
        public const string BeatLeader = "beatleader";

        public const string ScoreSaber = "scoresaber";

        public const string AccSaber = "accsaber";

        public static string? BadgeText(string? iconKey)
        {
            switch (iconKey)
            {
                case BeatLeader: return "BL";
                case ScoreSaber: return "SS";
                case AccSaber: return "AS";
                default: return null;
            }
        }
    }
}
