# AccSaber AP gap

This separate BSIPA plugin adds **AccSaber AP gap** to the NotCounters Add list. It shows how far your current AP is from 100% accuracy. `UsesAccSaberData` requests the values even when the built-in PP counter is absent.

## Build

Use the same Beat Saber version for the game folder, NotCounters 1.3.0 DLL and `gameVersion` in `manifest.json`. If you copy the example between 1.44.1 and 1.40.8, update that field and rebuild against the matching install.

With BSIPA and NotCounters installed, run these PowerShell commands from this folder. Set `$game` to your game folder.

```powershell
$game = 'C:\Games\Beat Saber'
dotnet build -c Release "-p:BeatSaberDir=$game/" "-p:NotCountersDll=$game\Plugins\NotCounters.dll"
```

When building inside this repository, you can omit `-p:NotCountersDll` to use the local Release build of NotCounters.

## Try it

Copy only `bin\Release\net472\CustomCounterExample.dll` into the game's `Plugins` folder. Launch the game, open the NotCounters editor and choose **Add → AccSaber AP gap**. The preview shows **12.34 AP**. Toggle **Show unit** to hide the suffix. In a song the value follows your accuracy and the counter hides on unranked difficulties.

To make your own counter, give the plugin a unique ID in `manifest.json`. Change the counter type ID and replace `Render` in [Plugin.cs](Plugin.cs). If you already have a BSIPA plugin, you can register the counter in its existing startup method. See the [custom counters guide](../../docs/CustomCounters.md) for injecting your own data and requesting updates.
