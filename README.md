# NotCounters

HUD mod for Beat Saber 1.40.8 and [1.44.1](https://github.com/NotNic182/NotCounters/releases/tag/BS-1.44.1-v1.3.0). You can move, resize and restyle the vanilla HUD and add your own counters (accuracy,
misses, PB, notes left, BeatLeader PP, ScoreSaber PPv3, AccSaber AP and more). Everything is set up in a live editor that runs in
the actual game environment, so you see exactly what it looks like in play.

<img width="2560" height="2560" alt="Untitled-1" src="https://github.com/user-attachments/assets/18302a84-7897-4c84-a94d-3eb9eba7068e" />

<img width="2560" height="1440" alt="vlcsnap-2026-11-02-13h38m01s704" src="https://github.com/user-attachments/assets/b24ebed2-c086-4029-8234-40e82933835c" />

<img width="2560" height="1440" alt="vlcsnap-2026-11-02-13h38m19s753" src="https://github.com/user-attachments/assets/8028123c-85f1-4644-877f-57ae1d28f0eb" />


## Install

[Download for Beat Saber 1.40.8](https://github.com/NotNic182/NotCounters/releases/tag/BS-1.40.8-v1.3.0) · [Download for 1.44.1](https://github.com/NotNic182/NotCounters/releases/tag/BS-1.44.1-v1.3.0)

Needs BSIPA, BSML and SiraUtil.

Not compatible with Counters+, so remove that first if you have it.

Extract the ZIP into your Beat Saber folder, then hit **NotCounters** in the MODS panel in the main menu.

Settings are saved in `UserData/NotCounters/`.

## Using it

- Grab an element's frame and drag it (trigger, or left mouse in fpfc)
- While dragging, stick up/down pushes it away or closer and left/right scales it. On desktop that's the mouse wheel,
  shift + wheel to scale and alt + wheel to rotate
- **Add** on the Elements tab adds a counter, the Settings tab has its options
- The right panel has environments, profiles and options
- **Save & Exit** when you're done (or Esc on desktop)

## Custom counters

Starting with NotCounters 1.3.0, other mods can add counters to the **Add** list. Each one shows the name of the mod it comes from.

Making a mod? [Download the developer kit for both game versions](https://github.com/NotNic182/NotCounters/releases/download/BS-1.44.1-v1.3.0/NotCounters-1.3.0-devkit.zip). It includes the [custom counters guide](docs/CustomCounters.md) and a working [AccSaber AP gap example](examples/CustomCounterExample/README.md).

## Leaderboard counters

In **MODS → NotCounters**, select **PP** on the left panel. If it is missing, choose **Elements → Add → PP**. Under **Settings → PP options → Leaderboards**, choose **All three**, a pair or one leaderboard. Choose **Save & Exit** on the right.

The rows share one position, font, size, alignment, decimal count and logo setting. **Show unit** adds `pp` to BeatLeader and ScoreSaber and `AP` to AccSaber. **Show max points** and **Show FC points** apply to every selected row. New panels start with all three. Existing selections such as BeatLeader + ScoreSaber stay available.

ScoreSaber uses the [PPv3 realm](https://youtu.be/Aujmof_5dkc?t=571) by default. To compare against the older rankings, switch off **Use ScoreSaber PPv3** in the editor's ScoreSaber settings. This setting controls NotCounters independently of the realm selected in the ScoreSaber mod. It applies to stars, PP, account ranks and personal bests.

PPv3 uses [a different curve for each leaderboard](https://github.com/ScoreSaber/website/blob/main/src/modules/scores/score-pp-context.ts). A missing or invalid curve produces an error instead of an estimate from the old ranking system. The counter shows zero PP for No Walls, No Bombs, No Arrows, Slower Song, or No Fail after you run out of energy. For a player override, enter a numeric player ID, profile URL, vanity name or display name. Vanity names take precedence over display names.

**AccSaber** shows [raw Accuracy Points](https://accsaber.com/wiki/accuracy-and-ap) with the cube logo included in the mod. **Hide unranked AP** hides just that row on unranked maps. Turn on **AccSaber category** or **AccSaber complexity** for more detail. Incompatible modifiers show N/A. A standalone AP element from 1.2.2 or 1.2.3 loads as a PP panel set to **AccSaber only**, preserving its original placement. To combine separately placed panels, select **All three** on the main PP panel and remove the extra AP-only panel.

The editor uses simulated scores. Gameplay uses the live map rating and AP curve. NotCounters reads public data and does not submit scores or require an AccSaber plugin.

## Building

Needs the .NET SDK and a Beat Saber 1.40.8 install with the mods above.

```
dotnet build NotCounters.sln -c Release
```

It looks for the game in `../../../1.40.8` and then two folders up from the repo (`<game>/ModSource/NotCounters`). Otherwise set
`BEAT_SABER_DIR` to your game folder. Add `-p:InstallToGame=true` to copy the dll into Plugins after the build.

### Testing counters and leaderboards

With the same game path configured, run the offline checks for custom counter registration, editor options, profiles and leaderboard calculations in PowerShell.

```powershell
dotnet run --project tests/LeaderboardChecks.csproj -c Release
```

Append `-- --live` to compare the calculations with public scores on ScoreSaber, BeatLeader and AccSaber. The live checks require an internet connection.

Not affiliated with BeatLeader, ScoreSaber, AccSaber or Beat Games.
