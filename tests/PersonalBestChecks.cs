using System;
using NotCounters.Core.Leaderboards;
using NotCounters.Core.Stats;

internal static class PersonalBestChecks
{
    public static void Run()
    {
        CheckOverrides();

        // Use different ranks for the same player to catch a realm mix-up.
        const string playerId = "1234567890123456";
        var search = PlayerLookup.ForOverride(LeaderboardService.ScoreSaber, null, PlayerOverride.Parse("testplayer"));
        search.Advance(PlayerLookupResponse.NotFound, null);
        Check(search.NextUrl == "https://scoresaber.com/api/v2/players?search=testplayer&page=1&realmId=2", "PPv3 name lookup");
        search.Advance(PlayerLookupResponse.Success, """
            {"data":[{"id":"1234567890123456","name":"testplayer","stats":{"realmId":2,"rank":1}}],
             "metadata":{"page":1,"itemsPerPage":1,"totalItems":1,"totalPages":1}}
            """);
        Check(search.Result?.Player?.Id == playerId && search.Result.Player.Rank == 1, "PPv3 search pagination or rank");

        var profile = PlayerLookup.ForPlatformUser(LeaderboardService.ScoreSaber, null, 1234567890123456, usePpv3: false);
        Check(profile.NextUrl == $"https://scoresaber.com/api/v2/players/{playerId}/basic?realmId=1", "Default account lookup");
        profile.Advance(PlayerLookupResponse.Success, """
            {"id":"1234567890123456","name":"testplayer","stats":{"realmId":1,"rank":2}}
            """);
        Check(profile.Result?.Player?.Rank == 2, "Default player rank");

        // Echoes of Memoria, Expert+, same play reported by ScoreSaber and BeatLeader.
        var level = new LevelIdentity("5D3B993D399A12F6A127A9EE07A18FDEA6DB58C2", "Standard", "ExpertPlus");
        string path = $"https://scoresaber.com/api/v2/players/{playerId}/scores/hash/{level.Hash}/SoloStandard/9";
        Check(new ScoreSaberApi().PlayerScoreUrl(playerId, level, 123) == path + "?realmId=2&_=123", "PPv3 PB after a clear");
        Check(new ScoreSaberApi(usePpv3: false).PlayerScoreUrl(playerId, level) == path + "?realmId=1", "Default PB");
        var ss = Parse(PbSource.ScoreSaber, """
            {"id":90167897,"unmodifiedScore":3057188,"modifiedScore":3057188,"accuracy":0.9770386077496737,
             "personalBest":true,"fullCombo":true,"maxCombo":3409,"playOutcome":"CLEAR"}
            """);
        var bl = Parse(PbSource.BeatLeader, """
            {"id":29249711,"baseScore":3057188,"modifiedScore":3057188,"accuracy":0.9770386,"fullCombo":true,"maxCombo":3409}
            """);
        Check(Math.Abs(ss.Accuracy - 3057188d / 3129035) < 1e-12 && Math.Abs(ss.Accuracy - bl.Accuracy) < 1e-7, "PB accuracy");
        Check(bl.ScoreId == 29249711, "BeatLeader statistic id");
        Console.WriteLine("Personal best and account checks passed.");
    }

    private static void CheckOverrides()
    {
        static PlayerLookup Lookup(string text) => PlayerLookup.ForOverride(LeaderboardService.ScoreSaber, null, PlayerOverride.Parse(text));
        var alias = Lookup("My-Name");
        Check(alias.NextUrl == "https://scoresaber.com/api/v2/players/vanity/my-name?realmId=2", "Vanity before name");
        alias.Advance(PlayerLookupResponse.Success, """{"id":"1234","vanity":"my-name","name":"Player","stats":{"rank":5}}""");
        Check(alias.Result?.Player?.Id == "1234", "Vanity with a different display name");

        var link = Lookup("https://scoresaber.com/u/my-name");
        link.Advance(PlayerLookupResponse.NotFound, null);
        Check(link.Result?.Outcome == PlayerLookupOutcome.NotFound, "Missing link must not resolve to a namesake");
        Check(Lookup("My Name").NextUrl?.Contains("search=My%20Name") == true, "Direct non-slug search");

        var ambiguous = Lookup("shared");
        ambiguous.Advance(PlayerLookupResponse.Rejected, null);
        ambiguous.Advance(PlayerLookupResponse.Success, """
            {"data":[{"id":"7","name":"Shared"}],"metadata":{"itemsPerPage":1,"totalItems":2}}
            """);
        Check(ambiguous.NextUrl?.Contains("page=2&realmId=2") == true, "Search skipped second page");
        ambiguous.Advance(PlayerLookupResponse.Success, """
            {"data":[{"id":"9","name":"shared"}],"metadata":{"itemsPerPage":1,"totalItems":2}}
            """);
        Check(ambiguous.Result?.Outcome == PlayerLookupOutcome.Ambiguous && ambiguous.Result.Player == null, "Ambiguous name");
    }

    private static PersonalBestInfo Parse(PbSource source, string body)
    {
        var status = PersonalBestResponseParser.Parse(source, body, null, out var pb, out var error);
        Check(status == PersonalBestParseStatus.Found && pb.Available && pb.Source == source, error ?? source + " PB missing");
        Check(pb.Score == 3057188 && pb.FullCombo && pb.MaxCombo == 3409, source + " score or combo");
        return pb;
    }

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }
}
