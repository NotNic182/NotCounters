using System;
using System.Net.Http;
using Newtonsoft.Json.Linq;
using NotCounters.Core.Leaderboards;
using NotCounters.Core.Pp;
using NotCounters.Core.Scoring;
using NotCounters.Core.Stats;

internal static class BeatLeaderChecks
{
    // Resonation, Expert+, BeatLeader ffef91. Trimmed API response, 2026-12-19.
    private const string Hash = "9102A2152ED870745006858EA037818F6A1EAE81";
    private const string BoardJson = """
        {"id":"ffef91","difficulty":{
          "status":3,"difficultyName":"ExpertPlus","modeName":"Standard",
          "maxScore":2276195,"notes":2482,"noteSpan":248.4706,"sliderPercentage":0.10966814,
          "stars":11.506705,"predictedAcc":0.96729785,"passRating":10.392517,"accRating":13.253788,"techRating":4.571715,
          "modifierValues":{"fs":0.4,"sf":0.72,"ss":-0.3,"na":-0.3,"nf":-1},
          "modifiersRating":{
            "fsStars":13.693076,"fsPredictedAcc":0.96161693,"fsSliderPercentage":0.10966809,
            "fsPassRating":12.825233,"fsAccRating":15.295416,"fsTechRating":4.991789,
            "ssStars":10.330034,"ssPredictedAcc":0.9715841,"ssSliderPercentage":0.109668195,
            "ssPassRating":8.632603,"ssAccRating":12.2439165,"ssTechRating":4.335897,
            "bfsStars":13.318412,"bfsPredictedAcc":0.9626989,"bfsPassRating":12.540505,"bfsAccRating":14.942389,"bfsTechRating":4.834829,
            "bsfStars":16.055668,"bsfPredictedAcc":0.95627517,"bsfPassRating":16.118397,"bsfAccRating":17.536224,"bsfTechRating":5.2161517
          }}}
        """;

    public static void Run(bool live = false)
    {
        var board = Parse(BoardJson);
        var stats = new StatsSnapshot { Accuracy = 2215218d / board.MaxScore };
        var tracker = new PpTracker(stats);
        tracker.SetBeatLeader(board, PpStatus.Loading);
        var bl = stats.BeatLeader;
        if (bl.Status != PpStatus.Ranked || bl.IsApproximate) throw new Exception("BeatLeader ranked status");
        Near(698.00934, bl.Pp, "score 20909338");
        Near(581.15393, bl.AccPp, "accuracy PP");
        Near(90.05233, bl.PassPp, "pass PP");
        Near(26.80303, bl.TechPp, "tech PP");
        Near(13.318412, BeatLeaderPpCalculator.ComputeStars(board, "BFS"), "BFS stars");
        Near(16.055668, BeatLeaderPpCalculator.ComputeStars(board, "BSF"), "BSF stars");

        stats.Accuracy = 2132758d / board.MaxScore;
        stats.FcAccuracy = 0.94377637;
        tracker.SetModifiers(new ModifierSet { SongSpeed = SongSpeed.Faster, NoFail = true });
        Near(13.693076, bl.Stars, "FS stars");
        Near(606.70044, bl.Pp, "score 32554564");
        Near(633.35767, bl.FcPp, "FS full combo PP");
        stats.EnergyReachedZero = true;
        tracker.Update();
        Near(0, bl.Pp, "No Fail after zero energy");
        stats.Accuracy = 1988456d / board.MaxScore;
        tracker.SetModifiers(new ModifierSet { SongSpeed = SongSpeed.Slower, NoArrows = true });
        Near(252.91808, bl.Pp, "score 26484296 with SS and NA");
        tracker.SetBeatLeader(board with { Status = (int)BeatLeaderStatus.Unranked }, PpStatus.Loading);
        if (bl.Status != PpStatus.Unranked || bl.Pp != null || bl.FcPp != null || bl.MaxPp != null)
            throw new Exception("Stale BeatLeader PP on unranked map");
        Console.WriteLine("BeatLeader offline checks passed.");

        if (!live) return;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        var api = new BeatLeaderApi();
        int count = CompareLive(http, api, new LevelIdentity(Hash, "Standard", "ExpertPlus"));
        count += CompareLive(http, api, new LevelIdentity("33F7950E5D92996727D514C78D5D30242D371761", "Standard", "Hard"));
        count += CompareLive(http, api, new LevelIdentity("ECFF1D6F09F180581BDB187FC3E6C7B639F04E5D", "Standard", "ExpertPlus"));
        Console.WriteLine($"BeatLeader matched {count} live scores across 3 leaderboards.");
    }

    private static int CompareLive(HttpClient http, BeatLeaderApi api, LevelIdentity level)
    {
        string Fetch(string url) => http.GetStringAsync(url).GetAwaiter().GetResult();
        var board = Parse(Fetch(api.LeaderboardUrl(level)!));
        var report = BeatLeaderPpCalculator.DetectDrift(board);
        if (!report.IsApplicable || report.HasDrift) throw new Exception($"BeatLeader star drift on {level}: {report.MaxAbsDelta}");
        var page = JObject.Parse(Fetch($"{api.BaseUrl}/leaderboard/{board.LeaderboardId}?count=100"));
        if (page["scores"] is not JArray scores || scores.Count == 0) throw new Exception($"No BeatLeader scores on {level}");
        foreach (var score in scores)
        {
            var accuracy = (double)score["baseScore"]! / board.MaxScore;
            var result = BeatLeaderPpCalculator.Calculate(accuracy, (string?)score["modifiers"], board);
            Near((double)score["pp"]!, result.Pp, $"score {score["id"]}");
        }
        return scores.Count;
    }

    private static BeatLeaderDifficulty Parse(string json)
    {
        if (!BeatLeaderApiParser.TryParseLeaderboard(json, out var board, out var error)) throw new Exception(error);
        return board;
    }

    private static void Near(double expected, double? actual, string field)
    {
        // The API computes PP in single precision. Allow half a hundredth of a PP.
        if (!actual.HasValue || !(Math.Abs(expected - actual.Value) <= 0.005))
            throw new Exception($"BeatLeader {field} expected {expected}, got {actual}");
    }
}
