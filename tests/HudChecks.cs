using System;
using System.Linq;
using NotCounters.Core.Editing;
using NotCounters.Core.Config;
using NotCounters.Core.Counters;
using NotCounters.Core.Preview;
using NotCounters.Core.Stats;

internal static class HudChecks
{
    private static readonly (string Choice, string[] Icons)[] Selections =
    {
        (CounterChoices.PpAll, new[] { CounterIcons.BeatLeader, CounterIcons.ScoreSaber, CounterIcons.AccSaber }),
        (CounterChoices.PpBoth, new[] { CounterIcons.BeatLeader, CounterIcons.ScoreSaber }),
        (CounterChoices.PpBeatLeader, new[] { CounterIcons.BeatLeader }),
        (CounterChoices.PpScoreSaber, new[] { CounterIcons.ScoreSaber }),
        (CounterChoices.PpAccSaber, new[] { CounterIcons.AccSaber }),
        (CounterChoices.PpBeatLeaderAccSaber, new[] { CounterIcons.BeatLeader, CounterIcons.AccSaber }),
        (CounterChoices.PpScoreSaberAccSaber, new[] { CounterIcons.ScoreSaber, CounterIcons.AccSaber }),
    };

    public static void Run()
    {
        var existing = ConfigSerializer.Deserialize("""
            {"schemaVersion":4,"global":{"beatLeaderApiBaseUrl":"https://api.beatleader.xyz"}}
            """);
        ConfigValidator.Normalize(existing);
        Check(existing.Global.ScoreSaberPpv3 && existing.Global.BeatLeaderApiBaseUrl == "https://api.beatleader.com",
            "Loading settings from 1.2.0");
        var config = DefaultConfigFactory.CreateDefault();
        var profile = config.Profiles[0];
        var layout = profile.Layout;
        Check(config.Global.ScoreSaberPpv3 && !LeaderboardDemand.Needs(profile, accSaber: true), "Existing layout defaults");
        CheckAddMenu(layout);
        var settings = DefaultConfigFactory.CreateCounter(AddChoice.ForLayout(layout).First().Id, Vec3.Zero, Vec3.Zero);
        CounterOptions.ApplyDefaults(settings);
        layout.Counters.Add(settings);
        var presenter = CounterCatalog.Get(settings.Type) ?? throw new Exception("Missing PP presenter");
        Check(presenter.Descriptor.UsesRowLogos && CounterIcons.BadgeText(CounterIcons.AccSaber) == "AS", "AccSaber logo fallback");
        var choices = presenter.Descriptor.Options.Single(o => o.Key == CounterOptionKeys.Leaderboards).Choices;
        Check(choices.Select(c => c.Key).OrderBy(k => k).SequenceEqual(Selections.Select(s => s.Choice).OrderBy(k => k)),
            "PP must offer all seven leaderboard combinations");
        Check(CounterOptions.GetChoice(settings, CounterOptionKeys.Leaderboards) == CounterChoices.PpAll &&
            CounterOptions.GetBool(settings, CounterOptionKeys.HideUnranked) &&
            !CounterOptions.GetBool(settings, CounterOptionKeys.ShowCategory) &&
            !CounterOptions.GetBool(settings, CounterOptionKeys.ShowComplexity), "New PP defaults");

        CheckSelections(config, settings, presenter);
        CheckPreview(settings, presenter);
        CheckLegacyAccSaber();
        Console.WriteLine("HUD menu, leaderboard combinations, demands, preview and migration checks passed.");
    }

    private static void CheckSelections(HudConfig config, CounterSettings settings, ICounterPresenter presenter)
    {
        config.Global.ScoreSaberPpv3 = false;
        var stats = new StatsSnapshot
        {
            BeatLeader = { Status = PpStatus.Ranked, Pp = 101, MaxPp = 103, FcPp = 102 },
            ScoreSaber = { Status = PpStatus.Ranked, Pp = 201, MaxPp = 203, FcPp = 202 },
            AccSaber = { Ap = 301, MaxAp = 303, FcAp = 302, Category = "Tech Acc", Complexity = 8 },
        };
        foreach (var (choice, icons) in Selections)
        {
            CounterOptions.Set(settings, CounterOptionKeys.Leaderboards, choice);
            var copy = ConfigSerializer.Deserialize(ConfigSerializer.Serialize(config));
            ConfigValidator.Normalize(copy);
            var profile = copy.Profiles[0];
            var pp = profile.Layout.Counters.Single();
            Check(!copy.Global.ScoreSaberPpv3 && CounterOptions.GetChoice(pp, CounterOptionKeys.Leaderboards) == choice,
                "Realm or leaderboard preference lost for " + choice);
            Check(LeaderboardDemand.Needs(profile, accSaber: true) == icons.Contains(CounterIcons.AccSaber) &&
                LeaderboardDemand.Needs(profile.Layout, accSaber: false) == icons.Any(i => i != CounterIcons.AccSaber),
                "Wrong leaderboard requests for " + choice);
            pp.Enabled = false;
            Check(!LeaderboardDemand.Needs(profile) && !LeaderboardDemand.Needs(profile, accSaber: true), "Disabled " + choice);
            pp.Enabled = true;

            stats.AccSaber.Status = PpStatus.Ranked;
            void CheckRows(string beatLeader, string scoreSaber, string accSaber)
            {
                var render = presenter.Render(stats, pp);
                var rows = render.Rows ?? throw new Exception("Missing PP rows for " + choice);
                Check(!render.Hidden && rows.Select(r => r.IconKey).SequenceEqual(icons), "Wrong logos for " + choice);
                foreach (var row in rows)
                {
                    string expected = row.IconKey == CounterIcons.BeatLeader ? beatLeader :
                        row.IconKey == CounterIcons.ScoreSaber ? scoreSaber : accSaber;
                    Check(row.Value == expected, $"Unexpected {choice} {row.IconKey} value '{row.Value}', expected '{expected}'");
                }
            }
            CheckRows("101.00pp", "201.00pp", "301.00AP");
            CounterOptions.Set(pp, CounterOptionKeys.ShowMaxPp, true);
            CheckRows("101.00 / 103.00pp", "201.00 / 203.00pp", "301.00 / 303.00AP");
            CounterOptions.Set(pp, CounterOptionKeys.ShowFcPp, true);
            CheckRows("101.00 / 103.00pp\nFC 102.00pp", "201.00 / 203.00pp\nFC 202.00pp", "301.00 / 303.00AP\nFC 302.00AP");
            CounterOptions.Set(pp, CounterOptionKeys.ShowUnit, false);
            CounterOptions.Set(pp, CounterOptionKeys.ShowMaxPp, false);
            CheckRows("101.00\nFC 102.00", "201.00\nFC 202.00", "301.00\nFC 302.00");
            CounterOptions.Set(pp, CounterOptionKeys.ShowFcPp, false);
            foreach (var status in new[] { PpStatus.Unranked, PpStatus.NotFound })
            {
                stats.AccSaber.Status = status;
                var render = presenter.Render(stats, pp);
                var remaining = icons.Where(i => i != CounterIcons.AccSaber).ToArray();
                Check(remaining.Length == 0 ? render.Hidden :
                    !render.Hidden && render.Rows != null && render.Rows.Select(r => r.IconKey).SequenceEqual(remaining),
                    $"Only AccSaber should hide for {status} in {choice}");
                CounterOptions.Set(pp, CounterOptionKeys.HideUnranked, false);
                CheckRows("101.00", "201.00", "Unranked");
                CounterOptions.Set(pp, CounterOptionKeys.HideUnranked, true);
            }
            stats.AccSaber.Status = PpStatus.Error;
            CheckRows("101.00", "201.00", "Error");
        }
    }

    private static void CheckPreview(CounterSettings settings, ICounterPresenter presenter)
    {
        var stats = new StatsSnapshot();
        _ = new PreviewPlay(stats);
        CounterOptions.Set(settings, CounterOptionKeys.Leaderboards, CounterChoices.PpAccSaber);
        CounterOptions.Set(settings, CounterOptionKeys.ShowMaxPp, true);
        CounterOptions.Set(settings, CounterOptionKeys.ShowFcPp, true);
        CounterOptions.Set(settings, CounterOptionKeys.ShowCategory, true);
        var text = presenter.Render(stats, settings).Value;
        Check(text.Contains(" / ") && text.Contains("AP\nFC ") && text.Contains("Standard Acc"), "Missing AP preview or category");
        CounterOptions.Set(settings, CounterOptionKeys.ShowCategory, false);
        CounterOptions.Set(settings, CounterOptionKeys.ShowComplexity, true);
        text = presenter.Render(stats, settings).Value;
        Check(!text.Contains("Standard Acc") && text.Contains("7.00"), "AP complexity without category");
    }

    private static void CheckLegacyAccSaber()
    {
        var config = ConfigSerializer.Deserialize("""
            {"schemaVersion":4,"profiles":[{"id":"default","layout":{"counters":[
                {"id":"old-ap","type":"accSaber","enabled":true,"options":{
                    "showFcAp":true,"showMaxAp":true,"showUnit":false,"hideUnranked":false,
                    "showCategory":false}}
            ]}}]}
            """);
        ConfigValidator.Normalize(config);
        var copy = ConfigSerializer.Deserialize(ConfigSerializer.Serialize(config));
        ConfigValidator.Normalize(copy);
        var pp = copy.Profiles[0].Layout.Counters.Single();
        Check(pp.Id == "old-ap" && pp.Enabled && pp.Type == CounterTypeIds.Pp &&
            CounterOptions.GetChoice(pp, CounterOptionKeys.Leaderboards) == CounterChoices.PpAccSaber,
            "Standalone AccSaber should become a single AP-only PP counter");
        Check(CounterOptions.GetBool(pp, CounterOptionKeys.ShowFcPp) && CounterOptions.GetBool(pp, CounterOptionKeys.ShowMaxPp) &&
            !CounterOptions.GetBool(pp, CounterOptionKeys.ShowUnit) && !CounterOptions.GetBool(pp, CounterOptionKeys.HideUnranked) &&
            !CounterOptions.GetBool(pp, CounterOptionKeys.ShowCategory) && CounterOptions.GetBool(pp, CounterOptionKeys.ShowComplexity) &&
            !pp.Options.ContainsKey("showFcAp") && !pp.Options.ContainsKey("showMaxAp"),
            "Legacy AP options lost on migration");
    }

    private static void CheckAddMenu(HudLayout layout)
    {
        var copy = ConfigSerializer.DeepClone(layout);
        foreach (var id in VanillaElementPresence.ListedIds(copy)) VanillaElementPresence.Remove(copy, id);
        foreach (var target in new[] { layout, copy })
        {
            var choices = AddChoice.ForLayout(target).ToArray();
            Check(choices[0].DisplayName == "PP" && choices[1].DisplayName == "Personal best" && choices.Take(2).All(c => !c.IsVanilla) &&
                choices.Take(2).Select(c => c.Id).SequenceEqual(new[] { CounterTypeIds.Pp, CounterTypeIds.PersonalBest }) &&
                choices.All(c => c.Id != "accSaber"), "Add must start with PP and Personal best without a standalone AP row");
            Check(choices.Where(c => c.IsVanilla).Select(c => c.Id).SequenceEqual(VanillaElementPresence.RemovedIds(target)),
                "Missing vanilla restore rows");
            Check(choices.Where(c => !c.IsVanilla).Select(c => c.Id).OrderBy(id => id)
                .SequenceEqual(CounterCatalog.All.Select(p => p.Descriptor.TypeId).OrderBy(id => id)),
                "Add must offer each counter exactly once");
        }
    }

    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new Exception(reason);
    }
}
