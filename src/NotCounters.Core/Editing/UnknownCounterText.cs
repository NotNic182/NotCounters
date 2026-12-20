using NotCounters.Core.Counters;

namespace NotCounters.Core.Editing
{
    // a counter whose type nobody registered: an older NotCounters, or the mod that adds it is gone
    public static class UnknownCounterText
    {
        public static string RowState(string? typeId) =>
            CustomCounterType.IsCustomId(typeId) ? "counter, mod missing" : "counter, unsupported";

        public static string Note(string? typeId)
        {
            var owner = CustomCounterType.OwnerOf(typeId);
            return owner == null
                ? "This counter type is not supported by this version of NotCounters. It stays in your config but is not shown on the HUD."
                : "This counter comes from another mod (" + owner + ") that is not loaded. It stays in your config and comes back with that mod.";
        }
    }
}
