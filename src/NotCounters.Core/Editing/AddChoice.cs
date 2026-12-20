using System.Collections.Generic;
using System.Linq;
using NotCounters.Core.Config;
using NotCounters.Core.Counters;

namespace NotCounters.Core.Editing
{
    internal sealed class AddChoice
    {
        // Keep these together on the first page, even when several vanilla rows can be restored.
        private static readonly string[] FirstRows =
        {
            CounterTypeIds.Pp, CounterTypeIds.PersonalBest,
        };

        private AddChoice(CounterTypeDescriptor counter)
        {
            Id = counter.TypeId;
            DisplayName = counter.DisplayName;
            Description = counter.Description;
            Category = counter.Category;
            Source = CounterCatalog.GetCustom(counter.TypeId)?.Source;
        }

        private AddChoice(VanillaElementDescriptor element)
        {
            Id = element.Id;
            DisplayName = element.DisplayName;
            Description = "Brings the vanilla " + element.DisplayName + " back where it was, with its settings.";
        }

        public string Id { get; }
        public string DisplayName { get; }
        public string Description { get; }
        public string? Source { get; }
        public CounterCategory? Category { get; }
        public bool IsVanilla => !Category.HasValue;

        public static IEnumerable<AddChoice> ForLayout(HudLayout layout)
        {
            foreach (var type in FirstRows)
                if (CounterCatalog.GetDescriptor(type) is CounterTypeDescriptor counter)
                    yield return new AddChoice(counter);

            foreach (var id in VanillaElementPresence.RemovedIds(layout))
                if (VanillaElementCatalog.Get(id) is VanillaElementDescriptor element)
                    yield return new AddChoice(element);

            foreach (var descriptor in CounterCatalog.Descriptors
                         .Where(d => !FirstRows.Contains(d.TypeId)).OrderBy(d => d.Category))
                yield return new AddChoice(descriptor);
        }
    }
}
