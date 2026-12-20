using System;
using System.Linq;
using System.Net.Http;
using Newtonsoft.Json.Linq;
using NotCounters.Core.Leaderboards;
using NotCounters.Core.Pp;
using NotCounters.Core.Scoring;
using NotCounters.Core.Stats;

internal static class AccSaberChecks
{
    // 10 Percent Jazz, Hard. Trimmed /v1/maps/hash and /v1/curves responses, 2026-12-19.
    private const string Jazz = "15D864922F7D2B817EAAAB9456963CD5E224FEF9";
    private const string LoFi = "007DE848A6F4BE8F7925ADED06C1D9F57594162F";
    private const string MapJson = """
        {"songHash":"15d864922f7d2b817eaaab9456963cd5e224fef9","difficulties":[
          {"difficulty":"HARD","characteristic":"Standard","status":"RANKED",
           "categoryId":"b0000000-0000-0000-0000-000000000002","complexity":6.4,"maxScore":357075}]}
        """;
    private const string CurveJson = """
        {"id":"acc00000-0000-0000-0000-000000000001","type":"POINT_LOOKUP","scale":61,"shift":-18,
         "points":[{"x":0,"y":0},{"x":0.9349050106584025,"y":0.1995400780527346},
           {"x":0.9939826353978779,"y":0.6757582832177143},{"x":0.9951928260723995,"y":0.7116318568448161},
           {"x":0.9997988680153226,"y":1},{"x":1,"y":1}]}
        """;

    public static void Run(bool live)
    {
        var level = new LevelIdentity(Jazz, "Standard", "Hard");
        var expertPlus = new LevelIdentity(LoFi, "Standard", "ExpertPlus");
        Check(AccSaberApi.MapUrl(expertPlus) == $"https://api.accsaber.com/v1/maps/hash/{LoFi}?difficulty=EXPERT_PLUS",
            "Expert+ URL");
        Check(AccSaberApi.TryParseMap(MapJson, new LevelIdentity(Jazz, "OneSaber", "Hard"), out var wrongMode, out _)
            && wrongMode == null, "Wrong characteristic");
        Check(AccSaberApi.TryParseMap(MapJson.Replace("RANKED", "QUALIFIED"), level, out var unranked, out _)
            && unranked == null, "Qualified difficulty");
        Check(!AccSaberApi.TryParseMap(MapJson, expertPlus, out _, out _), "Mismatched hash");
        Check(!AccSaberApi.TryParseCurve(CurveJson.Replace("\"x\":1", "\"x\":0.9"), out _, out _), "Invalid curve");

        var map = ParseMap(MapJson, level);
        var curve = ParseCurve(CurveJson);
        var stats = new StatsSnapshot { Accuracy = 327499d / map.MaxScore, FcAccuracy = 355300d / map.MaxScore };
        var tracker = new PpTracker(stats);
        tracker.SetAccSaber(map, curve, PpStatus.Ranked);
        var info = stats.AccSaber;
        Check(info.Status == PpStatus.Ranked && info.Category == "Standard Acc" && info.Complexity == 6.4, "Map details");
        Near(291.361957, info.Ap, "live AP");
        Near(1051.967215, info.FcAp, "FC AP");
        Near(1488.4, info.MaxAp, "maximum AP");
        tracker.SetModifiers(new ModifierSet { NoFail = true, SongSpeed = SongSpeed.Faster, ProMode = true });
        Near(291.361957, info.Ap, "FS/PM and unused No Fail");
        stats.Accuracy = 295781d / map.MaxScore;
        stats.EnergyReachedZero = true;
        tracker.Update();
        Near(131.572344, info.Ap, "No Fail rounds 295781 to 147891");
        foreach (var mod in new[] { new ModifierSet { NoBombs = true }, new ModifierSet { NoWalls = true },
                     new ModifierSet { SongSpeed = SongSpeed.Slower }, new ModifierSet { SmallNotes = true } })
        {
            tracker.SetModifiers(mod);
            Check(info.Status == PpStatus.Incompatible && info.Ap == null && info.FcAp == null && info.MaxAp == null,
                $"Expected no ranked AP with {mod}");
        }
        tracker.SetModifiers(ModifierSet.None);
        tracker.SetAccSaber(null, null, PpStatus.Unranked);
        Check(info.Ap == null && info.Complexity == null && info.Category == "", "Stale unranked AP");
        Console.WriteLine("AccSaber offline checks passed.");

        if (!live) return;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        curve = ParseCurve(Fetch(http, AccSaberApi.CurveUrl));
        int count = CompareLive(http, curve, level, "Standard Acc", 0, 3);
        count += CompareLive(http, curve, new LevelIdentity(LoFi, "Standard", "Easy"), "True Acc", 0);
        count += CompareLive(http, curve, expertPlus, "Tech Acc", 0);
        Console.WriteLine($"AccSaber matched {count} live scores across 3 categories.");
    }

    private static int CompareLive(HttpClient http, AccSaberCurve curve, LevelIdentity level, string category, params int[] pages)
    {
        string json = Fetch(http, AccSaberApi.MapUrl(level)!);
        var map = ParseMap(json, level);
        Check(map.Category == category, $"Expected {category} for {level}");
        string id = (string)JObject.Parse(json)["difficulties"]!.Single(entry =>
            (string?)entry["characteristic"] == level.Characteristic)["id"]!;
        int count = 0;
        foreach (int page in pages)
        {
            string endpoint = $"https://api.accsaber.com/v1/maps/difficulties/{id}/scores?size=100&page={page}";
            var scores = (JArray)JObject.Parse(Fetch(http, endpoint))["content"]!;
            Check(scores.Count > 0, $"No scores for {level} page {page}");
            foreach (var score in scores)
            {
                int raw = (int)score["scoreNoMods"]!;
                // /v1/modifiers identifies NF independently of both score and AP.
                bool noFail = score["modifierIds"]!.Values<string>().Contains("846fabf6-b331-4c26-9964-e0aa648777bc");
                var mods = noFail ? new ModifierSet { NoFail = true } : ModifierSet.None;
                Near((double)score["ap"]!, curve.Calculate((double)raw / map.MaxScore, map, mods, noFail), $"score {score["id"]}");
                count++;
            }
        }
        return count;
    }

    private static string Fetch(HttpClient http, string url) => http.GetStringAsync(url).GetAwaiter().GetResult();

    private static AccSaberCurve ParseCurve(string json)
    {
        if (!AccSaberApi.TryParseCurve(json, out var curve, out var error)) throw new Exception(error);
        return curve;
    }

    private static AccSaberDifficulty ParseMap(string json, LevelIdentity level)
    {
        if (!AccSaberApi.TryParseMap(json, level, out var map, out var error) || map == null)
            throw new Exception(error ?? $"Missing AccSaber difficulty for {level}");
        return map;
    }

    private static void Near(double expected, double? actual, string name) =>
        Check(actual.HasValue && Math.Abs(expected - actual.Value) < 1e-7, $"{name} expected {expected:R}, got {actual:R}");

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("AccSaber " + message);
    }
}
