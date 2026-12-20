using System;
using System.Collections.Generic;
using NotCounters.Api;

namespace NotCounters.Core.Counters
{
    internal sealed class CustomCounterType
    {
        internal const int MaxTypeIdLength = 100;

        public CustomCounterType(CounterTypeDescriptor descriptor, Type counterType)
        {
            if (descriptor == null) throw new ArgumentNullException(nameof(descriptor));
            if (counterType == null) throw new ArgumentNullException(nameof(counterType));

            if (!IsCustomId(descriptor.TypeId))
            {
                throw new ArgumentException(
                    "Counter type id \"" + descriptor.TypeId + "\" has to look like \"YourMod.counterName\": letters, digits, - and _ with a dot in between, "
                    + MaxTypeIdLength + " characters at most.",
                    nameof(descriptor));
            }

            if (string.IsNullOrWhiteSpace(descriptor.DisplayName))
            {
                throw new ArgumentException("Counter \"" + descriptor.TypeId + "\" needs a display name.", nameof(descriptor));
            }

            if (!Enum.IsDefined(typeof(CounterCategory), descriptor.Category))
            {
                throw new ArgumentException("Counter \"" + descriptor.TypeId + "\" has an unknown category.", nameof(descriptor));
            }

            CheckOptions(descriptor);

            if (!typeof(CustomCounter).IsAssignableFrom(counterType) || counterType.IsAbstract || counterType.ContainsGenericParameters)
            {
                throw new ArgumentException(
                    counterType.FullName + " has to be a non-abstract class deriving from " + nameof(CustomCounter) + ".",
                    nameof(counterType));
            }

            Descriptor = descriptor;
            CounterType = counterType;
            Source = counterType.Assembly.GetName().Name ?? string.Empty;
        }

        public CounterTypeDescriptor Descriptor { get; }

        public Type CounterType { get; }

        // assembly of the mod that registered it
        public string Source { get; }

        // built-in ids never have a dot, so the two can't clash
        internal static bool IsCustomId(string? typeId)
        {
            if (typeId == null || typeId.Length == 0 || typeId.Length > MaxTypeIdLength)
            {
                return false;
            }

            var hasDot = false;
            for (var i = 0; i < typeId.Length; i++)
            {
                var c = typeId[i];
                if (c == '.')
                {
                    if (i == 0 || i == typeId.Length - 1 || typeId[i - 1] == '.')
                    {
                        return false;
                    }

                    hasDot = true;
                }
                else if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-'))
                {
                    return false;
                }
            }

            return hasDot;
        }

        // "MyMod.heartRate" -> "MyMod"
        internal static string? OwnerOf(string? typeId) =>
            IsCustomId(typeId) ? typeId!.Substring(0, typeId.LastIndexOf('.')) : null;

        private static void CheckOptions(CounterTypeDescriptor descriptor)
        {
            if (descriptor.Options == null)
            {
                throw new ArgumentException("Counter \"" + descriptor.TypeId + "\" has null options; leave them out instead.", nameof(descriptor));
            }

            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var option in descriptor.Options)
            {
                if (option == null || string.IsNullOrWhiteSpace(option.Key))
                {
                    throw new ArgumentException("Counter \"" + descriptor.TypeId + "\" has an option without a key.", nameof(descriptor));
                }

                var name = "Option \"" + option.Key + "\" of counter \"" + descriptor.TypeId + "\"";
                if (!keys.Add(option.Key))
                {
                    throw new ArgumentException(name + " is there twice.", nameof(descriptor));
                }

                if (option.DefaultValue == null)
                {
                    throw new ArgumentException(name + " needs a default value.", nameof(descriptor));
                }

                if (option.Kind == CounterOptionKind.Choice && (option.Choices == null || option.Choices.Count == 0))
                {
                    throw new ArgumentException(name + " has no choices.", nameof(descriptor));
                }
            }
        }
    }
}
