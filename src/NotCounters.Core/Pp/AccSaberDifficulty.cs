using System;
using NotCounters.Core.Leaderboards;

namespace NotCounters.Core.Pp
{
    public sealed record AccSaberDifficulty
    {
        public double Complexity { get; init; }
        public string Category { get; init; } = string.Empty;
        public int MaxScore { get; init; }
    }

    public sealed class AccSaberCurve
    {
        private readonly PpCurve _curve;
        private readonly double _scale;
        private readonly double _shift;

        internal AccSaberCurve(PpCurve curve, double scale, double shift)
        {
            _curve = curve;
            _scale = scale;
            _shift = shift;
        }

        // Reduced sample for the synthetic editor play only. Live play needs the full API curve.
        public static AccSaberCurve Preview { get; } = new AccSaberCurve(new PpCurve(new[]
        {
            new CurvePoint(1, 1), new CurvePoint(0.998802, 0.881036), new CurvePoint(0.995193, 0.711632),
            new CurvePoint(0.990362, 0.595173), new CurvePoint(0.979515, 0.457693), new CurvePoint(0.96505, 0.353482),
            new CurvePoint(0.950574, 0.275745), new CurvePoint(0.934905, 0.19954), new CurvePoint(0, 0),
        }), 61, -18);

        // AccSaber Reloaded PlatformScoreMapper.BANNED_MODIFIER_CODES (NO, NB, SS, SC).
        public static bool Allows(ModifierSet modifiers) =>
            !modifiers.IsLeaderboardIncompatible && !modifiers.NoWalls && !modifiers.NoBombs
            && modifiers.SongSpeed != SongSpeed.Slower && !modifiers.SmallNotes;

        public double? Calculate(double accuracy, AccSaberDifficulty map, ModifierSet modifiers, bool energyReachedZero)
        {
            if (!Allows(modifiers) || !PpNumerics.IsFinite(accuracy) || map.MaxScore <= 0 || !(map.Complexity > 0)) return null;
            accuracy = PpNumerics.Clamp(accuracy, 0, 1);
            if (modifiers.NoFail && energyReachedZero)
            {
                // NF halves the projected integer score, including rounding odd scores up.
                double raw = Math.Floor(accuracy * map.MaxScore + 0.5);
                accuracy = Math.Floor(raw * 0.5 + 0.5) / map.MaxScore;
            }

            // Match the backend's APCalculationService and Rounding.round for nonnegative values.
            double roundedAccuracy = Math.Floor(accuracy * 1e10 + 0.5) / 1e10;
            double ap = _curve.Multiplier(roundedAccuracy) * (map.Complexity - _shift) * _scale;
            return PpNumerics.IsFinite(ap) && ap >= 0 ? Math.Floor(ap * 1e6 + 0.5) / 1e6 : null;
        }
    }
}
