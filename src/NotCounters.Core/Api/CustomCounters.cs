using System;
using NotCounters.Core.Counters;

namespace NotCounters.Api
{
    public static class CustomCounters
    {
        // Call once from your plugin's [Init] or [OnStart]. The id has to look like "YourMod.counterName".
        public static void Register<TCounter>(CounterTypeDescriptor descriptor)
            where TCounter : CustomCounter =>
            Register(descriptor, typeof(TCounter));

        public static void Register(CounterTypeDescriptor descriptor, Type counterType) =>
            CounterCatalog.Register(new CustomCounterType(descriptor, counterType));

        public static bool IsRegistered(string typeId) => CounterCatalog.GetCustom(typeId) != null;
    }
}
