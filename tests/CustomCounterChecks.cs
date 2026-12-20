using System;
using System.Linq;
using NotCounters.Api;
using NotCounters.Core.Config;
using NotCounters.Core.Counters;
using NotCounters.Core.Editing;
using NotCounters.Core.Stats;
using Option = NotCounters.Core.Counters.CounterOptionDescriptor;

internal static class CustomCounterChecks
{
    private const string Id = "Example.combo";

    private sealed class ExampleCounter : CustomCounter
    {
        public void Refresh() => RequestRender();

        public override CounterRender Render(StatsSnapshot stats) =>
            new CounterRender((IsPreview ? 123 : stats.Combo) + (GetBool("showUnit") ? GetString("unit") : ""),
                valueColor: GetColor("color"));
    }

    private sealed class OtherCounter : CustomCounter
    {
        public override CounterRender Render(StatsSnapshot stats) => CounterRender.Empty;
    }

    public static void Run()
    {
        var descriptor = new CounterTypeDescriptor(Id, "Example combo", CounterCategory.Score, "Combo")
        {
            UsesDecimals = true,
            DefaultDecimals = 1,
            Options = new[]
            {
                Option.Bool("showUnit", "Show unit", true),
                Option.Text("unit", "Unit", "x"),
                Option.Int("window", "Window", 10, 1, 60),
                Option.Float("scale", "Scale", 1, 0, 2, 0.25),
                Option.Color("color", "Color", ColorValue.Black),
                Option.Choice("hand", "Hand", "left", null, Option.Item("left", "Left"), Option.Item("right", "Right")),
            }
        };
        try
        {
            CheckRegistration(descriptor);
            CheckSettings(descriptor);
            CheckInstances(descriptor);
            CheckLeaderboardRequests();
        }
        finally
        {
            CounterCatalog.Unregister(Id);
        }
        Console.WriteLine("Custom counter registration, Add menu, settings, missing mod and instance checks passed.");
    }

    private static void CheckLeaderboardRequests()
    {
        var counter = DefaultConfigFactory.CreateCounter(Id, Vec3.Zero, Vec3.Zero);
        var layout = new HudLayout { Counters = { counter } };
        var profile = new HudProfile { EnvironmentOverrides = { ["TestEnvironment"] = layout } };
        foreach (bool pp in new[] { false, true })
        foreach (bool ap in new[] { false, true })
        {
            CustomCounters.Register<ExampleCounter>(new CounterTypeDescriptor(Id, "Custom", CounterCategory.Leaderboard, "")
            {
                UsesLeaderboardData = pp,
                UsesAccSaberData = ap,
            });
            Check(LeaderboardDemand.UsesLeaderboardData(counter) == (pp || ap)
                && LeaderboardDemand.Needs(profile) == (pp || ap)
                && LeaderboardDemand.Needs(layout, accSaber: false) == pp
                && LeaderboardDemand.Needs(layout, accSaber: true) == ap
                && LeaderboardDemand.Needs(profile, accSaber: false) == pp
                && LeaderboardDemand.Needs(profile, accSaber: true) == ap,
                $"Wrong custom leaderboard requests for PP={pp}, AP={ap}");
        }
        counter.Enabled = false;
        Check(!LeaderboardDemand.Needs(profile), "Disabled custom counter requested data");
        counter.Enabled = true;
        CounterCatalog.Unregister(Id);
        Check(!LeaderboardDemand.Needs(profile), "Missing custom counter requested data");
    }

    private static void CheckRegistration(CounterTypeDescriptor descriptor)
    {
        foreach (var id in new[] { CounterTypeIds.Pp, ".combo", "Example.", "Example..combo", "Bad id.combo" })
            Reject<ArgumentException>(() => CustomCounters.Register<ExampleCounter>(
                new CounterTypeDescriptor(id, "Bad", CounterCategory.Info, "")));

        var bad = new CounterTypeDescriptor(Id, "Invalid options", CounterCategory.Info, "");
        bad.Options = new[] { Option.Bool("key", "First", true), Option.Int("key", "Second", 1, 0, 2) };
        Reject<ArgumentException>(() => CustomCounters.Register<ExampleCounter>(bad));
        bad.Options = new[] { Option.Choice("key", "Empty", "one", null) };
        Reject<ArgumentException>(() => CustomCounters.Register<ExampleCounter>(bad));
        Reject<ArgumentException>(() => CustomCounters.Register(descriptor, typeof(CustomCounter)));
        Check(!CustomCounters.IsRegistered(Id) && CounterCatalog.Get(CounterTypeIds.Pp) != null, "Invalid registration changed catalog");

        CustomCounters.Register<ExampleCounter>(new CounterTypeDescriptor(Id, "Old name", CounterCategory.Info, ""));
        CustomCounters.Register(descriptor, typeof(ExampleCounter));
        Reject<InvalidOperationException>(() => CustomCounters.Register<OtherCounter>(descriptor));
        Check(CustomCounters.IsRegistered(Id) && CounterCatalog.Get(Id) == null &&
            CounterCatalog.GetCustom(Id)?.CounterType == typeof(ExampleCounter), "Custom registration changed owner");
        var choices = AddChoice.ForLayout(DefaultConfigFactory.CreateDefault().Profiles[0].Layout).ToArray();
        var custom = choices.Single(c => c.Id == Id);
        Check(!custom.IsVanilla && custom.DisplayName == descriptor.DisplayName && custom.Category == descriptor.Category &&
            custom.Source == typeof(ExampleCounter).Assembly.GetName().Name && choices[0].Source == null &&
            choices[0].Id == CounterTypeIds.Pp && choices[1].Id == CounterTypeIds.PersonalBest,
            "Custom counter missing, stale or displacing leaderboard rows");
    }

    private static void CheckSettings(CounterTypeDescriptor descriptor)
    {
        var config = DefaultConfigFactory.CreateDefault();
        var settings = DefaultConfigFactory.CreateCounter(Id, new Vec3(1, 2, 3), Vec3.Zero);
        config.Profiles[0].Layout.Counters.Add(settings);
        CounterOptions.ApplyDefaults(settings);
        Check(settings.Options.Count == descriptor.Options.Count && settings.Style.Decimals == 1 &&
            CounterOptions.GetInt(settings, "window") == 10 && CounterOptions.GetChoice(settings, "hand") == "left",
            "Custom option defaults missing");
        CounterOptions.Set(settings, "window", 999);
        CounterOptions.Set(settings, "scale", 1.25);
        CounterOptions.Set(settings, "hand", "RIGHT");
        CounterOptions.Set(settings, "unit", " notes");
        settings.Style.Decimals = 99;

        void Reload()
        {
            config = ConfigSerializer.Deserialize(ConfigSerializer.Serialize(config));
            ConfigValidator.Normalize(config);
        }
        Reload();
        Check(config.Profiles[0].Layout.Counters.Single().Style.Decimals == ConfigValidator.MaxDecimals,
            "Registered custom counter skipped normal style validation");

        CounterCatalog.Unregister(Id);
        Reload();
        Check(!CustomCounters.IsRegistered(Id) && !AddChoice.ForLayout(config.Profiles[0].Layout).Any(c => c.Id == Id) &&
            UnknownCounterText.RowState(Id).Contains("mod missing") && UnknownCounterText.Note(Id).Contains("Example") &&
            UnknownCounterText.RowState("futureBuiltin").Contains("unsupported"), "Missing mod not distinguished from unsupported counter");
        CustomCounters.Register<ExampleCounter>(descriptor);
        Reload();
        var restored = config.Profiles[0].Layout.Counters.Single();
        Check(restored.Id == settings.Id && restored.Type == Id && restored.Enabled && restored.Position == settings.Position &&
            CounterOptions.GetInt(restored, "window") == 60 && CounterOptions.GetFloat(restored, "scale") == 1.25f &&
            CounterOptions.GetChoice(restored, "hand") == "right" && CounterOptions.GetString(restored, "unit") == " notes",
            "Custom placement or options lost while mod was missing");
    }

    private static void CheckInstances(CounterTypeDescriptor descriptor)
    {
        var stats = new StatsSnapshot { Combo = 42 };
        var settings = DefaultConfigFactory.CreateCounter(Id, Vec3.Zero, Vec3.Zero);
        using var preview = new ExampleCounter();
        using var live = new ExampleCounter();
        int requests = 0;
        preview.Attach(descriptor, settings, true, () => requests++);
        live.Attach(descriptor, settings, false, () => { });
        var edited = ConfigSerializer.DeepClone(settings);
        CounterOptions.Set(edited, "showUnit", false);
        CounterOptions.Set(edited, "color", "#FF0000");
        var render = ((ICounterPresenter)live).Render(stats, edited);
        Check(render.Value == "42" && render.ValueColor == new ColorValue(1, 0, 0) && preview.Render(stats).Value == "123x",
            "Settings edits or preview state leaked between custom counter instances");
        preview.Refresh();
        preview.Detach();
        preview.Refresh();
        Check(requests == 1, "Detached counter can still request renders");
    }

    private static void Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception("Expected registration to throw " + typeof(T).Name);
    }

    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new Exception(reason);
    }
}
