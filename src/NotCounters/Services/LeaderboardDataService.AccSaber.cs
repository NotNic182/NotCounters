using System;
using System.Collections.Generic;
using NotCounters.Contracts;
using NotCounters.Core.Leaderboards;
using NotCounters.Core.Pp;
using NotCounters.Core.Stats;
using NotCounters.Util;

namespace NotCounters.Services
{
    internal sealed partial class LeaderboardDataService
    {
        private readonly LeaderboardCache<LevelIdentity, AccSaberResult> _accResults =
            new LeaderboardCache<LevelIdentity, AccSaberResult>(TimeSpan.FromHours(1));
        private readonly Dictionary<LevelIdentity, List<Action<AccSaberResult>>> _accPending =
            new Dictionary<LevelIdentity, List<Action<AccSaberResult>>>();
        private readonly List<Action<AccSaberCurve?>> _accCurveWaiters = new List<Action<AccSaberCurve?>>();
        private AccSaberCurve? _accCurve;

        // Keep the AP request independent so it never holds up PP, map stars or personal bests.
        public IDisposable RequestAccSaber(LevelIdentity level, Action<AccSaberResult>? onComplete)
        {
            if (_disposed) return ListenerSubscription.None;
            if (_accResults.TryGet(level, out AccSaberResult? cached))
            {
                onComplete?.Invoke(cached);
                return ListenerSubscription.None;
            }

            bool start = !_accPending.TryGetValue(level, out var listeners);
            if (listeners == null) _accPending[level] = listeners = new List<Action<AccSaberResult>>();
            if (onComplete != null) listeners.Add(onComplete);
            if (start)
            {
                try
                {
                    StartAccSaber(level);
                }
                catch (Exception ex)
                {
                    Safe.Report("AccSaber.Request", ex);
                    CompleteAccSaber(level, new AccSaberResult(PpStatus.Error));
                }
            }
            return onComplete == null ? ListenerSubscription.None : new ListenerSubscription<AccSaberResult>(listeners, onComplete);
        }

        private void StartAccSaber(LevelIdentity level)
        {
            string? url = AccSaberApi.MapUrl(level);
            if (url == null)
            {
                CompleteAccSaber(level, new AccSaberResult(PpStatus.NotFound));
                return;
            }

            if (TryReadDisk(url, out string body) && AccSaberApi.TryParseMap(body, level, out var map, out _))
            {
                OnAccSaberMap(level, map);
                return;
            }

            _scheduler.Enqueue(LeaderboardService.AccSaber, url, response =>
            {
                if (_disposed) return;
                try
                {
                    if (response.Outcome == LeaderboardRequestOutcome.NotFound)
                    {
                        CompleteAccSaber(level, new AccSaberResult(PpStatus.Unranked));
                        return;
                    }

                    string? error = null;
                    if (response.Outcome == LeaderboardRequestOutcome.Success &&
                        AccSaberApi.TryParseMap(response.Http.Body, level, out var difficulty, out error))
                    {
                        WriteDisk(url, response.Http.Body);
                        OnAccSaberMap(level, difficulty);
                        return;
                    }
                    _log.Warn($"AccSaber map lookup failed for {level} ({error ?? response.Reason}).");
                }
                catch (Exception ex)
                {
                    Safe.Report("AccSaber.Map", ex);
                }
                CompleteAccSaber(level, new AccSaberResult(PpStatus.Error));
            });
        }

        private void OnAccSaberMap(LevelIdentity level, AccSaberDifficulty? map)
        {
            if (map == null)
            {
                CompleteAccSaber(level, new AccSaberResult(PpStatus.Unranked));
                return;
            }

            if (_accCurve == null && _accCurveWaiters.Count == 0 && TryReadDisk(AccSaberApi.CurveUrl, out string body))
                AccSaberApi.TryParseCurve(body, out _accCurve, out _);

            void Finish(AccSaberCurve? curve) => CompleteAccSaber(level, curve == null
                ? new AccSaberResult(PpStatus.Error)
                : new AccSaberResult(PpStatus.Ranked, map, curve));

            if (_accCurve != null)
            {
                Finish(_accCurve);
                return;
            }

            _accCurveWaiters.Add(Finish);
            if (_accCurveWaiters.Count > 1) return;
            _scheduler.Enqueue(LeaderboardService.AccSaber, AccSaberApi.CurveUrl, response =>
            {
                if (_disposed) return;
                try
                {
                    string? error = null;
                    if (response.Outcome == LeaderboardRequestOutcome.Success &&
                        AccSaberApi.TryParseCurve(response.Http.Body, out _accCurve, out error))
                        WriteDisk(AccSaberApi.CurveUrl, response.Http.Body);
                    else
                        _log.Warn($"AccSaber AP curve unavailable ({error ?? response.Reason}).");
                }
                finally
                {
                    var waiters = _accCurveWaiters.ToArray();
                    _accCurveWaiters.Clear();
                    foreach (var ready in waiters) Safe.Invoke("AccSaber.Curve", () => ready(_accCurve));
                }
            });
        }

        private void CompleteAccSaber(LevelIdentity level, AccSaberResult result)
        {
            if (!_accPending.TryGetValue(level, out var listeners)) return;
            _accPending.Remove(level);
            _accResults.Set(level, result, result.Status == PpStatus.Error ? ErrorRetryDelay : (TimeSpan?)null);
            if (result.Status == PpStatus.Ranked)
                _log.Debug($"AccSaber {level}: {result.Difficulty!.Category}, complexity {result.Difficulty.Complexity}.");
            foreach (var listener in listeners.ToArray()) Safe.Invoke("AccSaber.Callback", () => listener(result));
            listeners.Clear();
        }
    }
}
