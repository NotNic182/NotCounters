using System;
using System.Net.Http;
using NotCounters.Core.Leaderboards;
using NotCounters.Core.Pp;
using NotCounters.Core.Scoring;
using NotCounters.Core.Stats;

internal static class ScoreSaberChecks
{
    // PPv3 leaderboard 687641, scores 91232184 and 91983393, 2026-12-19.
    // Keep the endpoints and the exact pairs bracketing those two scores.
    private const string Hash = "DC9F1A620DB484679EA7EB0004BFEAFD1C02E5FB";
    private const string LeaderboardJson = """
        {"id":687641,"maxScore":1576995,"realm":{"realmId":2,"realmName":"PPv3",
         "stars":11.26,"leaderboardStatus":"RANKED","positiveModifiers":false}}
        """;
    private const string CurveJson = """
        {"curve":[[1,5.0401138524],[0.9790503796,1.524110704],[0.9790151437,1.5232732038],
          [0.975274234,1.4322557788],[0.9752193872,1.4309647877],[0,0]],
         "positiveModifierCurve":[],"maxPP":474.3636355052505,"maxScore":1576995}
        """;

    public static void Run(bool live)
    {
        var api = new ScoreSaberApi();
        var level = new LevelIdentity(Hash, "Standard", "ExpertPlus");
        const string boardUrl = "https://scoresaber.com/api/v2/leaderboards/hash/" + Hash + "/SoloStandard/9?realmId=";
        Check(api.LeaderboardUrl(level) == boardUrl + "2", "Missing PPv3 realm");
        Check(new ScoreSaberApi(usePpv3: false).LeaderboardUrl(level) == boardUrl + "1", "Missing Main realm");
        Check(api.PlayerScoreUrl("123", level, 99)!.EndsWith("?realmId=2&_=99", StringComparison.Ordinal), "PB realm");
        Check(api.PpCurveUrl(2, 687641) == "https://scoresaber.com/api/v2/realms/2/pp-curve?leaderboardId=687641",
            "Curve request must specify the leaderboard");

        var board = ParseBoard(LeaderboardJson);
        var curve = ParseCurve(CurveJson, board);
        Near(474.3636355052505, curve.MaxPp, "maxPP");
        Check(!ScoreSaberApiParser.TryParseCurves(CurveJson.Replace("[0,0]", "[0.2,0]"), out _, out _),
            "Accepted a truncated curve");
        Check(ScoreSaberPpCalculator.LivePp(0.95, null, board) == null, "Used a global curve for PPv3");
        Check(ScoreSaberPpCalculator.LivePp(0.95, null, board with { MaxScore = 1 }, curve) == null, "Mismatched maxScore");
        Check(ScoreSaberPpCalculator.Pp(1537979, null, ScoreSaberPlayOutcome.Fail, board, curve) == 0, "Failed play");
        var main = board with { RealmId = 1, Stars = 12.15, MaxPp = 511.66 };
        Near(782.7156694257731, ScoreSaberPpCalculator.Pp(1543917, null, ScoreSaberPlayOutcome.Clear, main, ScoreSaberCurves.Snapshot),
            "Main realm score 91983393");
        CheckTracker(board, curve);
        Console.WriteLine("ScoreSaber PPv3 offline checks passed.");

        if (!live) return;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        int count = CompareLive(http, api, level, 1);
        count += CompareLive(http, api, new LevelIdentity("2FDDB136BDA7F9E29B4CB6621D6D8E0F8A43B126", "Standard", "ExpertPlus"), 1);
        // Believer has both high accuracy plays and scores with PP-disabling modifiers.
        count += CompareLive(http, api, new LevelIdentity("19F2879D11A91B51A5C090D63471C3E8D9B7AEE3", "Standard", "Expert"), 1, 1200, 1600);
        Console.WriteLine($"ScoreSaber PPv3 matched {count} live scores across 3 leaderboards.");
    }

    private static void CheckTracker(ScoreSaberLeaderboard board, ScoreSaberCurves curve)
    {
        var stats = new StatsSnapshot { Accuracy = 1537979d / board.MaxScore, FcAccuracy = 1543917d / board.MaxScore };
        var tracker = new PpTracker(stats);
        tracker.SetScoreSaber(board, curve, curve.MaxPp, false, PpStatus.Loading);
        var ss = stats.ScoreSaber;
        Check(ss.Status == PpStatus.Ranked && !ss.IsApproximate, "Ranked PPv3 status");
        Near(11.26, ss.Stars, "stars");
        Near(679.2430288224348, ss.Pp, "live PP");
        Near(722.6927547844957, ss.FcPp, "FC PP");
        Near(2390.8467303848374, ss.MaxPp, "100% PP");

        foreach (var mod in new[] { new ModifierSet { NoWalls = true }, new ModifierSet { NoBombs = true },
                     new ModifierSet { NoArrows = true }, new ModifierSet { SongSpeed = SongSpeed.Slower } })
        {
            tracker.SetModifiers(mod);
            Check(ss.Pp == 0 && ss.FcPp == 0 && ss.MaxPp == 0, $"Expected zero PP with {mod}");
        }

        tracker.SetModifiers(new ModifierSet { NoFail = true, SongSpeed = SongSpeed.Faster, DisappearingArrows = true });
        Near(679.2430288224348, ss.Pp, "FS/DA and unused No Fail");
        stats.EnergyReachedZero = true;
        tracker.Update();
        Near(0, ss.Pp, "No Fail after energy reached zero");
        tracker.SetScoreSaber(board with { Status = ScoreSaberLeaderboardStatus.Unranked }, null, null, false, PpStatus.Loading);
        Check(ss.Status == PpStatus.Unranked && ss.Pp == null && ss.FcPp == null && ss.MaxPp == null, "Stale unranked PP");
    }

    private static int CompareLive(HttpClient http, ScoreSaberApi api, LevelIdentity level, params int[] pages)
    {
        string Fetch(string? url) => http.GetStringAsync(url!).GetAwaiter().GetResult();
        var board = ParseBoard(Fetch(api.LeaderboardUrl(level)));
        var curve = ParseCurve(Fetch(api.PpCurveUrl(board.RealmId, board.Id)), board);
        int count = 0;
        foreach (int page in pages)
        {
            string json = Fetch(api.LeaderboardScoresUrl(board.Id, 100, page));
            if (!ScoreSaberApiParser.TryParseScores(json, out var scores, out var error)) throw new Exception(error);
            Check(scores.Count > 0, $"No scores for {board.Id} on page {page}");
            foreach (var score in scores)
            {
                long raw = score.UnmodifiedScore ?? throw new Exception($"Missing unmodified score {score.Id}");
                Near(score.Pp, ScoreSaberPpCalculator.Pp(raw, score.Mods, score.Outcome, board, curve), $"score {score.Id}");
                Near(score.Pp, ScoreSaberPpCalculator.LivePp((double)raw / board.MaxScore, score.Mods, board, curve), $"live {score.Id}");
                count++;
            }
        }
        return count;
    }

    private static ScoreSaberLeaderboard ParseBoard(string json)
    {
        if (!ScoreSaberApiParser.TryParseLeaderboardV2(json, out var board, out var error)) throw new Exception(error);
        Check(board.IsRanked && board.RealmId == 2, $"Expected ranked PPv3 board {board.Id}");
        return board;
    }

    private static ScoreSaberCurves ParseCurve(string json, ScoreSaberLeaderboard board)
    {
        if (!ScoreSaberApiParser.TryParseCurves(json, out var curve, out var error)) throw new Exception(error);
        Check(curve.MaxScore == board.MaxScore && curve.MaxPp > 0, $"Missing or mismatched curve for {board.Id}");
        return curve;
    }

    private static void Near(double expected, double? actual, string name) =>
        Check(actual.HasValue && Math.Abs(expected - actual.Value) < 1e-7, $"{name} expected {expected:R}, got {actual:R}");

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception("ScoreSaber " + message);
    }
}
