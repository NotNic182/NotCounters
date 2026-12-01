# Custom counters

Other mods can add their own counters to NotCounters (1.3.0 and up). A custom counter shows up in the **Add** list
next to the built-in ones, tagged with the name of your dll, and from there it works the same: the player drags it
around, styles the text, and it's saved in their profile. You only say what text to show.

## Setup

Reference `NotCounters.dll` from the `Plugins` folder (don't copy it to your output), and add NotCounters to your
`manifest.json`:

```json
"dependsOn": { "NotCounters": "^1.3.0" }
```

## A counter

```csharp
using NotCounters.Api;
using NotCounters.Core.Counters;
using NotCounters.Core.Formatting;
using NotCounters.Core.Stats;

public sealed class NotesPerSecondCounter : CustomCounter
{
    public static readonly CounterTypeDescriptor Type =
        new CounterTypeDescriptor("MyMod.notesPerSecond", "Notes per second", CounterCategory.Notes, "NPS")
        {
            Description = "How many notes you cut per second so far.",
            UsesDecimals = true,
            DefaultDecimals = 1,
            Options = new[]
            {
                CounterOptionDescriptor.Bool("countMisses", "Count misses", false, "Also count the notes you missed."),
            },
        };

    public override CounterRender Render(StatsSnapshot stats)
    {
        var notes = stats.GoodCuts + (GetBool("countMisses") ? stats.Misses + stats.BadCuts : 0);
        var seconds = stats.SongTime - stats.StartSongTime;
        return CounterRender.Text(seconds > 0f ? NumberFormatting.Fixed(notes / seconds, Decimals) : NumberFormatting.NoValue);
    }
}
```

Register it once when your plugin starts (`[Init]`, `[OnStart]` or `[OnEnable]`):

```csharp
CustomCounters.Register<NotesPerSecondCounter>(NotesPerSecondCounter.Type);
```

That's all. The four arguments of the descriptor are the type id, the name in the Add list, the category it's
sorted under, and the default label. The categories are `Accuracy`, `Score`, `Notes`, `Swing`, `Leaderboard`,
`Health` (the player sees it as Energy), `Time` and `Info`.

The type id has to look like `YourMod.counterName` (letters, digits, `-` and `_`, with a dot in between). It's what
gets saved in the player's config, so don't change it later. Same for option keys.

## Using your own data

A new instance of your class is made through Zenject for every counter the player placed, each time a level starts.
So constructor and `[Inject]` injection work, for game objects and for anything your own installer binds in gameplay
(`Location.Player`).

```csharp
public sealed class HeartRateCounter : CustomCounter
{
    private readonly HeartRateService _heartRate;

    public HeartRateCounter(HeartRateService heartRate) => _heartRate = heartRate;

    public override void Initialize() => _heartRate.Changed += RequestRender;

    public override void Dispose() => _heartRate.Changed -= RequestRender;

    public override CounterRender Render(StatsSnapshot stats) =>
        CounterRender.Text(IsPreview ? "120" : _heartRate.Bpm.ToString());
}
```

| Member | |
| --- | --- |
| `Initialize()` | Once, after injection. `Settings` and `IsPreview` are set from here on (not yet in the constructor). |
| `Render(stats)` | Returns what to show. Called on the main thread when NotCounters' own stats change, at least once a second, and after `RequestRender()`. Keep it cheap. |
| `RequestRender()` | Call it when your own data changed. Safe from any thread. |
| `Tick()` | Every frame, if you need it. Keeps running while the game is paused. |
| `Dispose()` | When the level ends or the player removes the counter. |
| `IsPreview` | True in the live editor. Nothing is really being played there, so show a sample value if your data would be empty. |
| `Settings` | This counter's settings. Read options with `GetBool`, `GetInt`, `GetFloat`, `GetString`, `GetChoice` and `GetColor`; `Decimals` is the player's decimals setting. |

`stats` is everything NotCounters tracks itself: score, accuracy, combo, cuts and misses per hand, energy, song
time, map info, personal bests and pp. In the editor it's a simulated play. The BeatLeader and ScoreSaber fields
(`stats.BeatLeader.Stars`, `stats.ScoreSaber.Pp` and so on) are only filled while some counter needs them; set
`UsesLeaderboardData = true` on your descriptor if yours does.

## What you can show

`CounterRender.Text("...")` covers most counters. The full constructor has a bit more:

- `valueColor`: used when the player has **Color by value** on
- `labelOverride`: replaces your default label, unless the player typed their own
- `detail` and `detailColor`: a second, smaller text shown with the value (the PB counter uses it for the
  difference). The color needs **Color by value** too
- `hidden: true`: shows nothing for now (in the editor it's only faded, so it can still be grabbed)
- `richText: true`: the value is TextMeshPro rich text

The colors are a `ColorValue` from `NotCounters.Core.Config`: `new ColorValue(1f, 0.5f, 0f)`, with r, g, b and an
optional a from 0 to 1.

Position, size, font, colors, outline, label placement and alignment are the player's and need nothing from you.

## Options

Options go on the descriptor and get their controls in the editor's Settings tab automatically:
`CounterOptionDescriptor.Bool`, `Int`, `Float`, `Text`, `Color` and `Choice`.

```csharp
CounterOptionDescriptor.Bool("countMisses", "Count misses", false, "Also count the notes you missed.")
CounterOptionDescriptor.Int("window", "Window", 10, 1, 60)              // default, min, max
CounterOptionDescriptor.Float("smoothing", "Smoothing", 0.5, 0.0, 1.0, 0.05)   // and the step
CounterOptionDescriptor.Text("suffix", "Suffix", "bpm")
CounterOptionDescriptor.Color("highColor", "High color", new ColorValue(1f, 0.35f, 0.35f))
CounterOptionDescriptor.Choice("unit", "Unit", "bpm", "What the number means.",
    CounterOptionDescriptor.Item("bpm", "Beats per minute"),
    CounterOptionDescriptor.Item("percent", "Percent of max"))
```

`Int` and `Float` are sliders. The text after the default is the hover hint; every kind but `Choice` can leave it
out.

Set `UsesDecimals = true` to get the Decimals slider.

## When something goes wrong

- `Register` throws on a bad descriptor or an id another mod already took, so you see it right away in the log.
- If your counter can't be created (a missing binding, say) or throws in `Initialize`, it's off for that level.
  Same when `Render` or `Tick` throws three times. The exception is logged and the counter shows a red `ERR` (the
  player can turn that off).
- If your mod is removed, its counters stay in the player's config, listed as "mod missing", and come back when the
  mod does.

## Making NotCounters optional

Use `"loadAfter": ["NotCounters"]` instead of `dependsOn`, keep everything that mentions NotCounters types in its
own class, and only touch that class when the plugin is there:

```csharp
if (PluginManager.GetPluginFromId("NotCounters") != null)
{
    try
    {
        NotCountersSupport.Register();
    }
    catch (Exception ex)
    {
        log.Warn("This NotCounters is too old for custom counters: " + ex.Message);
    }
}
```

## Coming from Counters+

| Counters+ | NotCounters |
| --- | --- |
| `CountersPlus.CustomCounter` in the manifest | `CustomCounters.Register<T>(descriptor)` |
| `BasicCustomCounter.CounterInit()` / `CounterDestroy()` | `Initialize()` / `Dispose()` |
| `CanvasUtility.CreateTextFromSettings` and setting `text.text` | return the text from `Render`, call `RequestRender()` when it changes |
| your own settings UI | `Options` on the descriptor |

## Limits

- Text only for now. A counter can't bring its own GameObjects or images.
- Standard and campaign levels (no multiplayer), like NotCounters itself.
