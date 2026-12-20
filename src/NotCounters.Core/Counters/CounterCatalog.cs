using System;
using System.Collections.Generic;
using NotCounters.Core.Counters.Presenters;

namespace NotCounters.Core.Counters
{
    public static class CounterCatalog
    {
        private static readonly ICounterPresenter[] Presenters =
        {
            new AccuracyPresenter(),
            new ScorePresenter(),
            new ComboPresenter(),
            new MissedNotesPresenter(),
            new FcAccuracyPresenter(),
            new BestPossibleAccuracyPresenter(),
            new PersonalBestPresenter(),
            new NotesLeftPresenter(),
            new PpPresenter(),
            new CutAccuracyPresenter(),
            new TimingDeviationPresenter(),
            new SwingSpeedPresenter(),
            new SwingQualityPresenter(),
            new EnergyPresenter(),
            new SongTimePresenter(),
            new WallsHitPresenter(),
            new BombsHitPresenter(),
            new PausesPresenter(),
            new MapInfoPresenter(),
            new ClockPresenter(),
            new FailIndicatorPresenter(),
            new MultiplierPresenter(),
        };

        private static readonly object RegisterGate = new object();

        // replaced as a whole on every registration, so readers never see a half-built one
        private static volatile Index _index = new Index(new CustomCounterType[0]);

        // Keep the existing presenter API for callers that only need built-ins.
        public static IReadOnlyList<ICounterPresenter> All => Presenters;

        public static IReadOnlyList<CounterTypeDescriptor> Descriptors => _index.Descriptors;

        // built-in counters only; custom ones are made per placed counter, see GetCustom
        public static ICounterPresenter? Get(string typeId) =>
            typeId != null && _index.BuiltIn.TryGetValue(typeId, out var presenter) ? presenter : null;

        public static CounterTypeDescriptor? GetDescriptor(string typeId) =>
            typeId != null && _index.ByType.TryGetValue(typeId, out var descriptor) ? descriptor : null;

        public static bool IsKnown(string typeId) => GetDescriptor(typeId) != null;

        internal static CustomCounterType? GetCustom(string typeId) =>
            typeId != null && _index.Custom.TryGetValue(typeId, out var custom) ? custom : null;

        internal static CounterOptionDescriptor? FindOption(string typeId, string key)
        {
            if (typeId == null || key == null || !_index.OptionsByType.TryGetValue(typeId, out var options))
            {
                return null;
            }

            return options.TryGetValue(key, out var option) ? option : null;
        }

        internal static void Register(CustomCounterType type)
        {
            if (type == null) throw new ArgumentNullException(nameof(type));

            lock (RegisterGate)
            {
                var index = _index;
                if (index.BuiltIn.ContainsKey(type.Descriptor.TypeId))
                {
                    throw new InvalidOperationException("Counter type id \"" + type.Descriptor.TypeId + "\" is a built-in counter.");
                }

                var custom = new List<CustomCounterType>(index.Custom.Count + 1);
                var replaced = false;
                foreach (var existing in index.CustomInOrder)
                {
                    if (!string.Equals(existing.Descriptor.TypeId, type.Descriptor.TypeId, StringComparison.Ordinal))
                    {
                        custom.Add(existing);
                        continue;
                    }

                    // the same class again is fine, a mod that turns off and on registers twice
                    if (existing.CounterType != type.CounterType)
                    {
                        throw new InvalidOperationException(
                            "Counter type id \"" + type.Descriptor.TypeId + "\" is already taken by " + existing.CounterType.FullName
                            + " (" + existing.Source + ").");
                    }

                    custom.Add(type);
                    replaced = true;
                }

                if (!replaced)
                {
                    custom.Add(type);
                }

                _index = new Index(custom.ToArray());
            }
        }

        internal static bool Unregister(string typeId)
        {
            lock (RegisterGate)
            {
                var index = _index;
                if (typeId == null || !index.Custom.ContainsKey(typeId))
                {
                    return false;
                }

                var custom = new List<CustomCounterType>(index.Custom.Count);
                foreach (var existing in index.CustomInOrder)
                {
                    if (!string.Equals(existing.Descriptor.TypeId, typeId, StringComparison.Ordinal))
                    {
                        custom.Add(existing);
                    }
                }

                _index = new Index(custom.ToArray());
                return true;
            }
        }

        private sealed class Index
        {
            public Index(CustomCounterType[] custom)
            {
                CustomInOrder = custom;
                var descriptors = new List<CounterTypeDescriptor>(Presenters.Length + custom.Length);
                foreach (var presenter in Presenters)
                {
                    BuiltIn[presenter.Descriptor.TypeId] = presenter;
                    descriptors.Add(presenter.Descriptor);
                }

                foreach (var type in custom)
                {
                    Custom[type.Descriptor.TypeId] = type;
                    descriptors.Add(type.Descriptor);
                }

                foreach (var descriptor in descriptors)
                {
                    ByType[descriptor.TypeId] = descriptor;
                    var options = new Dictionary<string, CounterOptionDescriptor>(StringComparer.Ordinal);
                    foreach (var option in descriptor.Options)
                    {
                        options[option.Key] = option;
                    }

                    OptionsByType[descriptor.TypeId] = options;
                }

                Descriptors = descriptors.AsReadOnly();
            }

            public IReadOnlyList<CounterTypeDescriptor> Descriptors { get; }

            public CustomCounterType[] CustomInOrder { get; }

            public Dictionary<string, ICounterPresenter> BuiltIn { get; } = new Dictionary<string, ICounterPresenter>(StringComparer.Ordinal);

            public Dictionary<string, CustomCounterType> Custom { get; } = new Dictionary<string, CustomCounterType>(StringComparer.Ordinal);

            public Dictionary<string, CounterTypeDescriptor> ByType { get; } = new Dictionary<string, CounterTypeDescriptor>(StringComparer.Ordinal);

            public Dictionary<string, Dictionary<string, CounterOptionDescriptor>> OptionsByType { get; } =
                new Dictionary<string, Dictionary<string, CounterOptionDescriptor>>(StringComparer.Ordinal);
        }
    }
}
