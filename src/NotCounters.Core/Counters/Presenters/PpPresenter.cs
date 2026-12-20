using NotCounters.Core.Config;
using NotCounters.Core.Formatting;
using NotCounters.Core.Pp;
using NotCounters.Core.Stats;

namespace NotCounters.Core.Counters.Presenters
{
    internal sealed class PpPresenter : CounterPresenter
    {
        public PpPresenter()
            : base(new CounterTypeDescriptor(CounterTypeIds.Pp, "PP", CounterCategory.Leaderboard, "PP")
            {
                Description = "Show BeatLeader and ScoreSaber PP and AccSaber AP together. Pick any combination in Leaderboards.",
                UsesDecimals = true,
                DefaultDecimals = 2,
                UsesRowLogos = true,
                Options = new[]
                {
                    OptionBuilder.Choice(
                        CounterOptionKeys.Leaderboards,
                        "Leaderboards",
                        CounterChoices.PpAll,
                        "Choose which rows to show. Each uses its own logo and unit.",
                        OptionBuilder.Item(CounterChoices.PpAll, "All three"),
                        OptionBuilder.Item(CounterChoices.PpBoth, "BeatLeader + ScoreSaber"),
                        OptionBuilder.Item(CounterChoices.PpBeatLeaderAccSaber, "BeatLeader + AccSaber"),
                        OptionBuilder.Item(CounterChoices.PpScoreSaberAccSaber, "ScoreSaber + AccSaber"),
                        OptionBuilder.Item(CounterChoices.PpBeatLeader, "BeatLeader only"),
                        OptionBuilder.Item(CounterChoices.PpScoreSaber, "ScoreSaber only"),
                        OptionBuilder.Item(CounterChoices.PpAccSaber, "AccSaber only")),
                    OptionBuilder.Bool(CounterOptionKeys.ShowUnit, "Show unit", true, "Append pp to BeatLeader and ScoreSaber values and AP to AccSaber values."),
                    OptionBuilder.Bool(CounterOptionKeys.ShowMaxPp, "Show max points", false, "Append each leaderboard's points at 100% accuracy."),
                    OptionBuilder.Bool(CounterOptionKeys.ShowFcPp, "Show FC points", false, "Show points at your full-combo accuracy below each value."),
                    OptionBuilder.Bool(CounterOptionKeys.ShowStars, "Show stars", false, "Show BeatLeader and ScoreSaber star ratings."),
                    OptionBuilder.Bool(CounterOptionKeys.ShowComponents, "Show BeatLeader components", false, "Show BeatLeader accuracy, pass and tech points."),
                    OptionBuilder.Bool(CounterOptionKeys.HideUnranked, "Hide unranked AP", true, "Hide only the AccSaber row when this difficulty has no ranked AccSaber leaderboard."),
                    OptionBuilder.Bool(CounterOptionKeys.ShowCategory, "AccSaber category", false, "Show True Acc, Standard Acc or Tech Acc below AP."),
                    OptionBuilder.Bool(CounterOptionKeys.ShowComplexity, "AccSaber complexity", false, "Show the AccSaber difficulty rating below AP."),
                },
            })
        {
        }

        protected override CounterRender RenderCore(StatsSnapshot stats, CounterSettings settings)
        {
            var boards = LeaderboardSelection.For(settings);
            var ap = stats.AccSaber;
            bool showAp = boards.AccSaber && !(IsUnranked(ap.Status) && CounterOptions.GetBool(settings, CounterOptionKeys.HideUnranked));
            bool showBl = boards.BeatLeader && !IsDisabled(stats.BeatLeader);
            bool showSs = boards.ScoreSaber && !IsDisabled(stats.ScoreSaber);
            // Keep the existing disabled status when every selected PP service is switched off.
            if (!showBl && !showSs && !showAp)
            {
                showBl = boards.BeatLeader;
                showSs = boards.ScoreSaber;
                if (!showBl && !showSs) return CounterRender.Empty;
            }

            var format = new LineFormat(settings, Decimals(settings));
            var rows = new CounterRow[(showBl ? 1 : 0) + (showSs ? 1 : 0) + (showAp ? 1 : 0)];
            int index = 0;
            if (showBl)
                rows[index++] = new CounterRow(CounterIcons.BeatLeader, Line(stats.BeatLeader, format, CounterOptions.GetBool(settings, CounterOptionKeys.ShowComponents)));
            if (showSs)
                rows[index++] = new CounterRow(CounterIcons.ScoreSaber, Line(stats.ScoreSaber, format, false));
            if (showAp)
                rows[index] = new CounterRow(CounterIcons.AccSaber, AccSaberLine(ap, format, settings));

            string? title = !stats.IsPractice ? null : showAp ? (showBl || showSs ? "PP / AP (practice)" : "AP (practice)") : "PP (practice)";
            return CounterRender.FromRows(rows, title);
        }

        private static bool IsUnranked(PpStatus status) => status == PpStatus.Unranked || status == PpStatus.NotFound;

        private static string AccSaberLine(AccSaberInfo info, in LineFormat format, CounterSettings settings)
        {
            if (IsUnranked(info.Status)) return "Unranked";
            if (info.Status != PpStatus.Ranked) return StatusWord(info.Status) ?? NoData;

            string text = Points(info.Ap, info.MaxAp, info.FcAp, format, "AP");
            string category = CounterOptions.GetBool(settings, CounterOptionKeys.ShowCategory) ? info.Category : string.Empty;
            if (category.Length > 0) text += "\n" + category;
            if (CounterOptions.GetBool(settings, CounterOptionKeys.ShowComplexity))
                text += (category.Length > 0 ? "  " : "\nComplexity ") + FixedOrNoData(info.Complexity, 2);
            return text;
        }

        internal static string? StatusWord(PpStatus status)
        {
            switch (status)
            {
                case PpStatus.Ranked:
                case PpStatus.Qualified:
                case PpStatus.InEvent:
                    return null;
                case PpStatus.Loading: return "Loading";
                case PpStatus.Unranked: return "Unranked";
                case PpStatus.Loved: return "Loved";
                case PpStatus.NotFound: return "No leaderboard";
                case PpStatus.Error: return "Error";
                case PpStatus.Disabled: return "Disabled";
                case PpStatus.Incompatible: return "N/A";
                case PpStatus.Failed: return "Failed";
                default: return NoData;
            }
        }

        private static string Line(LeaderboardPpInfo? info, in LineFormat format, bool showComponents)
        {
            if (info == null)
            {
                return StatusWord(PpStatus.Loading)!;
            }

            var word = StatusWord(info.Status);
            if (word != null)
            {
                return word;
            }

            var prefix = info.IsApproximate ? PpAvailability.ApproximatePrefix : string.Empty;
            var suffix = info.Status == PpStatus.Qualified
                ? PpAvailability.QualifiedSuffix
                : info.Status == PpStatus.InEvent ? PpAvailability.InEventSuffix : string.Empty;

            var text = Points(info.Pp, info.MaxPp, info.FcPp, format, "pp", prefix, suffix);

            if (showComponents)
            {
                var decimals = format.Decimals;
                text += "\nAcc " + FixedOrNoData(info.AccPp, decimals)
                    + " | Pass " + FixedOrNoData(info.PassPp, decimals)
                    + " | Tech " + FixedOrNoData(info.TechPp, decimals);
            }

            if (format.ShowStars)
            {
                text += "\nStars " + FixedOrNoData(info.Stars, 2);
            }

            return text;
        }

        private static string Points(double? value, double? max, double? fc, in LineFormat format,
            string unit, string prefix = "", string suffix = "")
        {
            if (!format.ShowUnit) unit = string.Empty;
            var decimals = format.Decimals;
            var hasNumber = HasNumber(value);
            var text = hasNumber ? prefix + NumberFormatting.Fixed(value!.Value, decimals) : NoData;
            if (format.ShowMax)
            {
                text += " / " + FixedOrNoData(max, decimals);
                hasNumber |= HasNumber(max);
            }

            text += (hasNumber ? unit : string.Empty) + suffix;
            if (format.ShowFc)
                text += "\nFC " + (HasNumber(fc) ? prefix + NumberFormatting.Fixed(fc!.Value, decimals) + unit : NoData);
            return text;
        }

        private static bool IsDisabled(LeaderboardPpInfo? info) => info != null && info.Status == PpStatus.Disabled;

        private static bool HasNumber(double? value) => value.HasValue && NumberFormatting.IsFinite(value.Value);

        private readonly struct LineFormat
        {
            public LineFormat(CounterSettings settings, int decimals)
            {
                Decimals = decimals;
                ShowUnit = CounterOptions.GetBool(settings, CounterOptionKeys.ShowUnit);
                ShowMax = CounterOptions.GetBool(settings, CounterOptionKeys.ShowMaxPp);
                ShowFc = CounterOptions.GetBool(settings, CounterOptionKeys.ShowFcPp);
                ShowStars = CounterOptions.GetBool(settings, CounterOptionKeys.ShowStars);
            }

            public int Decimals { get; }
            public bool ShowUnit { get; }
            public bool ShowMax { get; }
            public bool ShowFc { get; }
            public bool ShowStars { get; }
        }
    }
}
