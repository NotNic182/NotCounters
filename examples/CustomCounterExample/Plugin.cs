using System;
using IPA;
using NotCounters.Api;
using NotCounters.Core.Counters;
using NotCounters.Core.Formatting;
using NotCounters.Core.Stats;

namespace CustomCounterExample
{
    [Plugin(RuntimeOptions.SingleStartInit), NoEnableDisable]
    public sealed class Plugin
    {
        [Init]
        public Plugin()
        {
            CustomCounters.Register<ApGapCounter>(new CounterTypeDescriptor(
                "CustomCounterExample.apGap", "AccSaber AP gap", CounterCategory.Leaderboard, "AP gap")
            {
                Description = "Difference between your current AP and the AP for 100% accuracy.",
                UsesAccSaberData = true,
                UsesDecimals = true,
                Options = new[] { CounterOptionDescriptor.Bool("showUnit", "Show unit", true) }
            });
        }
    }

    public sealed class ApGapCounter : CustomCounter
    {
        public override CounterRender Render(StatsSnapshot stats)
        {
            if (IsPreview) return FormatGap(12.34);

            var acc = stats.AccSaber;
            if (acc.Status == PpStatus.Loading) return CounterRender.Text("Loading");
            if (acc.Status == PpStatus.Unranked || acc.Status == PpStatus.NotFound) return CounterRender.Empty;
            if (acc.Status != PpStatus.Ranked || !acc.Ap.HasValue || !acc.MaxAp.HasValue)
                return CounterRender.Text(NumberFormatting.NoValue);

            return FormatGap(Math.Max(0, acc.MaxAp.Value - acc.Ap.Value));
        }

        private CounterRender FormatGap(double gap) =>
            CounterRender.Text(NumberFormatting.Fixed(gap, Decimals) + (GetBool("showUnit") ? " AP" : ""));
    }
}
