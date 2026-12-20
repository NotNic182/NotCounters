using System;
using System.Collections.Generic;
using System.Globalization;

namespace NotCounters.Core.Leaderboards
{
    public enum PlayerLookupResponse
    {
        Success,
        NotFound,
        Rejected,
        Failed,
    }

    public enum PlayerLookupOutcome
    {
        Found,
        NotFound,
        Ambiguous,
        TooManyMatches,
        Error,
    }

    public sealed class PlayerLookupResult
    {
        public PlayerLookupResult(PlayerLookupOutcome outcome, LeaderboardPlayer? player, int matchCount, bool isOverride, string query, string? error)
        {
            Outcome = outcome;
            Player = player;
            MatchCount = matchCount;
            IsOverride = isOverride;
            Query = query ?? string.Empty;
            Error = error;
        }

        public PlayerLookupOutcome Outcome { get; }

        public LeaderboardPlayer? Player { get; }

        public int MatchCount { get; }

        public bool IsOverride { get; }

        public string Query { get; }

        public string? Error { get; }

        public override string ToString() =>
            Outcome + (Player != null ? " " + Player.Name + " (" + Player.Id + ")" : string.Empty) + (Error != null ? ": " + Error : string.Empty);
    }

    public sealed class PlayerLookup
    {
        public const int BeatLeaderSearchCount = 50;

        public const int ScoreSaberSearchPageSize = 50;

        public const int MaxSearchPages = 4;

        private readonly BeatLeaderApi? _beatLeader;
        private readonly ScoreSaberApi? _scoreSaber;
        private readonly bool _searchOnProfileMiss;

        private readonly List<LeaderboardPlayer> _searchResults = new List<LeaderboardPlayer>();

        private Step _step;

        private int _searchPage;

        private int _searchEntriesRead;

        private PlayerLookup(LeaderboardService service, string? baseUrl, bool isOverride, string query, bool usePpv3, bool fromLink = false)
        {
            Service = service;
            IsOverride = isOverride;
            Query = query;
            _searchOnProfileMiss = isOverride && !fromLink;
            if (service == LeaderboardService.BeatLeader)
            {
                _beatLeader = new BeatLeaderApi(baseUrl);
            }
            else
            {
                _scoreSaber = new ScoreSaberApi(baseUrl, usePpv3);
            }
        }

        private enum Step
        {
            Profile,
            Search,
            Done,
        }

        public LeaderboardService Service { get; }

        public bool IsOverride { get; }

        public string Query { get; }

        public string? NextUrl { get; private set; }

        public PlayerLookupResult? Result { get; private set; }

        public bool IsComplete => Result != null;

        public static PlayerLookup ForPlatformUser(LeaderboardService service, string? baseUrl, ulong platformUserId, bool usePpv3 = true)
        {
            var lookup = new PlayerLookup(service, baseUrl, false, platformUserId.ToString(CultureInfo.InvariantCulture), usePpv3);
            if (platformUserId == 0)
            {
                lookup.Finish(PlayerLookupOutcome.NotFound, error: "The game's platform user id is not known.");
            }
            else
            {
                lookup.GoToProfile();
            }

            return lookup;
        }

        public static PlayerLookup ForOverride(LeaderboardService service, string? baseUrl, PlayerOverride? input, bool usePpv3 = true)
        {
            if (input == null || input.Kind != PlayerOverrideKind.Query)
            {
                var invalid = new PlayerLookup(service, baseUrl, true, string.Empty, usePpv3);
                invalid.Finish(PlayerLookupOutcome.NotFound, error: "The override is not an id, alias, name or supported profile link.");
                return invalid;
            }

            var lookup = new PlayerLookup(service, baseUrl, true, input.Query, usePpv3, input.FromLink);
            if (service == LeaderboardService.ScoreSaber && !input.IsNumeric)
            {
                // A unique /u/ slug can belong to someone other than the player with this display name.
                string slug = input.Query.ToLowerInvariant();
                if (IsVanitySlug(slug))
                {
                    lookup.GoToProfile(slug);
                }
                else if (input.FromLink)
                {
                    lookup.Finish(PlayerLookupOutcome.NotFound, error: "Invalid ScoreSaber profile link.");
                }
                else
                {
                    lookup.GoToSearch();
                }
            }
            else
            {
                lookup.GoToProfile();
            }

            return lookup;
        }

        // ScoreSaber vanity URLs use 3–32 ASCII letters, digits or interior hyphens, with at least one letter.
        private static bool IsVanitySlug(string slug)
        {
            if (slug.Length < 3 || slug.Length > 32 || slug[0] == '-' || slug[slug.Length - 1] == '-') return false;
            bool hasLetter = false;
            foreach (char c in slug)
            {
                if (c >= 'a' && c <= 'z') hasLetter = true;
                else if (c != '-' && (c < '0' || c > '9')) return false;
            }

            return hasLetter;
        }

        public void Advance(PlayerLookupResponse response, string? body)
        {
            if (IsComplete) return;
            try
            {
                if (_step == Step.Profile)
                {
                    AdvanceProfile(response, body);
                }
                else
                {
                    AdvanceSearch(response, body);
                }
            }
            catch (Exception ex)
            {
                Finish(PlayerLookupOutcome.Error, error: "Unexpected failure: " + ex.Message);
            }
        }

        private void AdvanceProfile(PlayerLookupResponse response, string? body)
        {
            switch (response)
            {
                case PlayerLookupResponse.Success:
                    bool parsed = _beatLeader != null
                        ? PlayerApiParser.TryParseBeatLeaderPlayer(body, out LeaderboardPlayer? player, out string? error)
                        : PlayerApiParser.TryParseScoreSaberPlayer(body, out player, out error);
                    if (parsed)
                    {
                        Finish(PlayerLookupOutcome.Found, player);
                    }
                    else
                    {
                        Finish(PlayerLookupOutcome.Error, error: error);
                    }

                    return;
                case PlayerLookupResponse.NotFound:
                    if (_searchOnProfileMiss)
                    {
                        GoToSearch();
                    }
                    else
                    {
                        Finish(PlayerLookupOutcome.NotFound, error: "No account was found for this profile.");
                    }

                    return;
                case PlayerLookupResponse.Rejected:
                    if (_searchOnProfileMiss)
                    {
                        GoToSearch();
                    }
                    else
                    {
                        Finish(IsOverride ? PlayerLookupOutcome.NotFound : PlayerLookupOutcome.Error,
                            error: "The leaderboard refused the profile request.");
                    }

                    return;
                default:
                    Finish(PlayerLookupOutcome.Error, error: "The player request failed.");
                    return;
            }
        }

        private void AdvanceSearch(PlayerLookupResponse response, string? body)
        {
            if (response != PlayerLookupResponse.Success)
            {
                if (_searchPage > 1)
                {
                    Finish(PlayerLookupOutcome.Error, error: "The name search failed on page " + _searchPage + ".");
                }
                else if (response == PlayerLookupResponse.Failed)
                {
                    Finish(PlayerLookupOutcome.Error, error: "The name search failed.");
                }
                else
                {
                    Finish(PlayerLookupOutcome.NotFound, error: "The name search found nothing or refused the name.");
                }

                return;
            }

            bool parsed = _beatLeader != null
                ? PlayerApiParser.TryParseBeatLeaderSearchPage(body, out PlayerSearchPage page, out string? error)
                : PlayerApiParser.TryParseScoreSaberSearchPage(body, out page, out error);
            if (!parsed)
            {
                Finish(PlayerLookupOutcome.Error, error: error);
                return;
            }

            _searchResults.AddRange(page.Players);
            _searchEntriesRead += page.EntryCount;

            PlayerNameMatchOutcome match = PlayerNameMatch.Select(_searchResults, Query, out LeaderboardPlayer? player, out int count);
            if (match == PlayerNameMatchOutcome.Several)
            {
                Finish(PlayerLookupOutcome.Ambiguous, matchCount: count, error: count + " players have this name.");
                return;
            }

            if (HasMorePages(page))
            {
                if (_searchPage < MaxSearchPages)
                {
                    GoToSearchPage(_searchPage + 1);
                    return;
                }

                string total = page.Total.HasValue ? page.Total.Value.ToString(CultureInfo.InvariantCulture) : "more";
                Finish(PlayerLookupOutcome.TooManyMatches, matchCount: count,
                    error: "Only " + _searchEntriesRead + " of " + total + " players containing this name were searched (" + count + " exact).");
                return;
            }

            if (match == PlayerNameMatchOutcome.Single)
            {
                Finish(PlayerLookupOutcome.Found, player);
            }
            else
            {
                Finish(PlayerLookupOutcome.NotFound, error: "No player has exactly this name (" + _searchEntriesRead + " searched).");
            }
        }

        private bool HasMorePages(PlayerSearchPage page)
        {
            int pageSize = page.ItemsPerPage ?? (_beatLeader != null ? BeatLeaderSearchCount : ScoreSaberSearchPageSize);
            bool full = page.EntryCount > 0 && page.EntryCount >= pageSize;
            return full && (!page.Total.HasValue || _searchEntriesRead < page.Total.Value);
        }

        private void GoToProfile(string? vanitySlug = null)
        {
            _step = Step.Profile;
            NextUrl = _beatLeader != null ? _beatLeader.PlayerUrl(Query)
                : vanitySlug != null ? _scoreSaber!.PlayerVanityUrl(vanitySlug) : _scoreSaber!.PlayerBasicUrl(Query);
            if (NextUrl == null) Finish(PlayerLookupOutcome.NotFound, error: "The value cannot be sent as a player id.");
        }

        private void GoToSearch() => GoToSearchPage(1);

        private void GoToSearchPage(int page)
        {
            _step = Step.Search;
            _searchPage = page;
            NextUrl = _beatLeader != null
                ? _beatLeader.PlayerSearchUrl(Query, BeatLeaderSearchCount, page)
                : _scoreSaber!.PlayerSearchUrl(Query, page);
            if (NextUrl == null) Finish(PlayerLookupOutcome.NotFound, error: "The value cannot be sent as a search.");
        }

        private void Finish(PlayerLookupOutcome outcome, LeaderboardPlayer? player = null, int matchCount = 0, string? error = null)
        {
            _step = Step.Done;
            NextUrl = null;
            Result = new PlayerLookupResult(outcome, outcome == PlayerLookupOutcome.Found ? player : null, matchCount, IsOverride, Query, error);
        }
    }
}
