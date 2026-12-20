using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Newtonsoft.Json.Linq;
using NotCounters.Core.Pp;

namespace NotCounters.Core.Leaderboards
{
    public static class AccSaberApi
    {
        private const string BaseUrl = "https://api.accsaber.com/v1";
        // /v1/categories assigns the same score curve to True, Standard and Tech Acc.
        private const string ScoreCurveId = "acc00000-0000-0000-0000-000000000001";
        public static string CurveUrl => BaseUrl + "/curves/" + ScoreCurveId;

        public static string? MapUrl(LevelIdentity level) => level.IsValid
            ? BaseUrl + "/maps/hash/" + level.Hash + "?difficulty=" + DifficultyName(level)
            : null;

        private static string DifficultyName(LevelIdentity level) =>
            level.DifficultyName == "ExpertPlus" ? "EXPERT_PLUS" : level.DifficultyName.ToUpperInvariant();

        public static bool TryParseMap(string? body, LevelIdentity level, out AccSaberDifficulty? difficulty,
            [NotNullWhen(false)] out string? error)
        {
            difficulty = null;
            if (!JsonRead.TryParse(body, out var root, out error)) return false;
            if (!string.Equals(JsonRead.String(JsonRead.Prop(root, "songHash")), level.Hash, StringComparison.OrdinalIgnoreCase)
                || JsonRead.Prop(root, "difficulties") is not JArray difficulties)
            {
                error = "Invalid or mismatched AccSaber map.";
                return false;
            }

            string expected = DifficultyName(level);
            foreach (var entry in difficulties)
            {
                if (JsonRead.String(JsonRead.Prop(entry, "difficulty")) != expected
                    || !string.Equals(JsonRead.String(JsonRead.Prop(entry, "characteristic")), level.Characteristic,
                        StringComparison.OrdinalIgnoreCase)
                    || JsonRead.String(JsonRead.Prop(entry, "status")) != "RANKED"
                    || JsonRead.Prop(entry, "deactivatedAt") != null
                    || JsonRead.Bool(JsonRead.Prop(entry, "active")) == false) continue;

                string? category = JsonRead.String(JsonRead.Prop(entry, "categoryId")) switch
                {
                    "b0000000-0000-0000-0000-000000000001" => "True Acc",
                    "b0000000-0000-0000-0000-000000000002" => "Standard Acc",
                    "b0000000-0000-0000-0000-000000000003" => "Tech Acc",
                    _ => null,
                };
                if (category == null || JsonRead.Double(JsonRead.Prop(entry, "complexity")) is not double complexity
                    || complexity <= 0 || JsonRead.Int(JsonRead.Prop(entry, "maxScore")) is not int maxScore || maxScore <= 0)
                {
                    error = "AccSaber ranked difficulty has an unknown category or missing rating data.";
                    return false;
                }

                difficulty = new AccSaberDifficulty { Category = category, Complexity = complexity, MaxScore = maxScore };
                return true;
            }

            // The map exists, but this characteristic/difficulty is not ranked.
            return true;
        }

        public static bool TryParseCurve(string? body, [NotNullWhen(true)] out AccSaberCurve? curve,
            [NotNullWhen(false)] out string? error)
        {
            curve = null;
            if (!JsonRead.TryParse(body, out var root, out error)) return false;
            if (JsonRead.String(JsonRead.Prop(root, "id")) != ScoreCurveId
                || JsonRead.String(JsonRead.Prop(root, "type")) != "POINT_LOOKUP"
                || JsonRead.Double(JsonRead.Prop(root, "scale")) is not double scale || scale <= 0
                || JsonRead.Double(JsonRead.Prop(root, "shift")) is not double shift
                || JsonRead.Prop(root, "points") is not JArray points || points.Count < 2)
            {
                error = "Invalid AccSaber score curve.";
                return false;
            }

            var table = new List<CurvePoint>(points.Count);
            double lastX = -1, lastY = 0;
            foreach (var point in points)
            {
                if (JsonRead.Double(JsonRead.Prop(point, "x")) is not double x || x <= lastX
                    || JsonRead.Double(JsonRead.Prop(point, "y")) is not double y || y < lastY)
                {
                    error = "Invalid or unordered AccSaber curve points.";
                    return false;
                }

                table.Add(new CurvePoint(x, y));
                lastX = x;
                lastY = y;
            }

            if (table[0].X != 0 || table[0].Y != 0 || lastX != 1 || lastY != 1)
            {
                error = "Incomplete AccSaber score curve.";
                return false;
            }

            table.Reverse(); // PpCurve expects descending accuracy.
            curve = new AccSaberCurve(new PpCurve(table), scale, shift);
            return true;
        }
    }
}
