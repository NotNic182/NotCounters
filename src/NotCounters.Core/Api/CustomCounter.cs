using System;
using NotCounters.Core.Config;
using NotCounters.Core.Counters;
using NotCounters.Core.Formatting;
using NotCounters.Core.Stats;

namespace NotCounters.Api
{
    // Base class for a counter another mod adds, see docs/CustomCounters.md.
    // One is made through Zenject for every one the player placed, in each level and in the editor.
    public abstract class CustomCounter : ICounterPresenter, IDisposable
    {
        private CounterTypeDescriptor? _descriptor;
        private CounterSettings? _settings;
        private Action? _requestRender;

        public CounterTypeDescriptor Descriptor => _descriptor ?? throw NotStarted(nameof(Descriptor));

        // what the player set up for this one; can be a different object after an edit
        public CounterSettings Settings => _settings ?? throw NotStarted(nameof(Settings));

        // true in the live editor, where there is no real play going on
        public bool IsPreview { get; private set; }

        // after injection, before the first Render
        public virtual void Initialize()
        {
        }

        // every frame
        public virtual void Tick()
        {
        }

        // on the main thread, whenever NotCounters' stats change, at least once a second, and after RequestRender
        public abstract CounterRender Render(StatsSnapshot stats);

        public virtual void Dispose()
        {
        }

        // call when your own data changed; fine from any thread
        protected void RequestRender() => _requestRender?.Invoke();

        protected int Decimals => NumberFormatting.ClampDecimals(Settings.Style?.Decimals ?? Descriptor.DefaultDecimals);

        protected bool GetBool(string key) => CounterOptions.GetBool(Settings, key);

        protected int GetInt(string key) => CounterOptions.GetInt(Settings, key);

        protected float GetFloat(string key) => CounterOptions.GetFloat(Settings, key);

        protected string GetString(string key) => CounterOptions.GetString(Settings, key);

        protected string GetChoice(string key) => CounterOptions.GetChoice(Settings, key);

        protected ColorValue GetColor(string key) => CounterOptions.GetColor(Settings, key);

        CounterRender ICounterPresenter.Render(StatsSnapshot stats, CounterSettings settings)
        {
            if (settings != null)
            {
                _settings = settings;
            }

            return Render(stats);
        }

        internal void Attach(CounterTypeDescriptor descriptor, CounterSettings settings, bool isPreview, Action requestRender)
        {
            _descriptor = descriptor ?? throw new ArgumentNullException(nameof(descriptor));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            IsPreview = isPreview;
            _requestRender = requestRender;
        }

        internal void Detach() => _requestRender = null;

        private static InvalidOperationException NotStarted(string member) =>
            new InvalidOperationException(member + " is not set yet in the constructor; use Initialize().");
    }
}
