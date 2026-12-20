using System;
using System.Collections.Generic;
using NotCounters.Api;
using NotCounters.Contracts;
using NotCounters.Core.Config;
using NotCounters.Core.Counters;
using NotCounters.Core.Stats;
using NotCounters.Util;
using SiraUtil.Logging;
using UnityEngine;
using Zenject;
using Object = UnityEngine.Object;

namespace NotCounters.Hud
{
    internal sealed class CounterManager : IInitializable, ITickable, IDisposable
    {
        private const int FaultThreshold = 3;

        private const float PeriodicRenderInterval = 1f;

        private readonly SiraLog _log;
        private readonly HudLayoutSource _layouts;
        private readonly IHudAnchorProvider _anchors;
        private readonly IStatsSource? _stats;
        private readonly HudStyleFactory _styles;
        private readonly IEditableElementRegistry _registry;
        private readonly DiContainer _container;
        private readonly StatsSnapshot _emptyStats = new StatsSnapshot();
        private readonly List<CounterSlot> _slots = new List<CounterSlot>();

        // a custom counter can ask for a render from any thread
        private volatile bool _renderRequested;
        private float _nextPeriodicRender;
        private bool _initialized;

        public CounterManager(
            SiraLog log,
            HudLayoutSource layouts,
            IHudAnchorProvider anchors,
            HudStyleFactory styles,
            IEditableElementRegistry registry,
            DiContainer container,
            [InjectOptional] IStatsSource? stats)
        {
            _log = log;
            _layouts = layouts;
            _anchors = anchors;
            _styles = styles;
            _registry = registry;
            _container = container;
            _stats = stats;
        }

        private StatsSnapshot Stats => _stats?.Current ?? _emptyStats;

        public void Initialize()
        {
            Safe.Invoke("hud:counters-init", () =>
            {
                if (_stats == null)
                {
                    _log.Warn("No IStatsSource bound; counters render without data.");
                }
                else
                {
                    _stats.Updated += HandleStatsUpdated;
                }

                _layouts.Changed += HandleLayoutChanged;
                _initialized = true;
                Synchronize();
            });
        }

        public void Tick()
        {
            if (_slots.Count == 0)
            {
                return;
            }

            try
            {
                TickRender();
            }
            catch (Exception ex)
            {
                Safe.Report("hud:counters-tick", ex);
            }
        }

        private void TickRender()
        {
            TickCustomCounters();

            var now = Time.unscaledTime;
            if (_renderRequested || now >= _nextPeriodicRender)
            {
                _renderRequested = false;
                _nextPeriodicRender = now + PeriodicRenderInterval;
                RenderAll();
            }

            foreach (var slot in _slots)
            {
                if (slot.View == null)
                {
                    continue;
                }

                try
                {
                    slot.View.Flush();
                }
                catch (Exception ex)
                {
                    Safe.Report(slot.FlushKey, ex);
                }
            }
        }

        private void TickCustomCounters()
        {
            foreach (var slot in _slots)
            {
                if (slot.Faulted || !(slot.Presenter is CustomCounter counter))
                {
                    continue;
                }

                try
                {
                    counter.Tick();
                    slot.TickFailures = 0;
                }
                catch (Exception ex)
                {
                    Safe.Report("hud:counter-tick:" + slot.Settings.Type, ex);
                    if (++slot.TickFailures >= FaultThreshold)
                    {
                        Fault(slot, $"failed {FaultThreshold} times in Tick");
                    }
                }
            }
        }

        public void Dispose()
        {
            if (_stats != null)
            {
                _stats.Updated -= HandleStatsUpdated;
            }

            _layouts.Changed -= HandleLayoutChanged;
            for (var i = _slots.Count - 1; i >= 0; i--)
            {
                RemoveSlot(i);
            }
        }

        private void HandleStatsUpdated() => _renderRequested = true;

        private void RequestRender() => _renderRequested = true;

        private void HandleLayoutChanged()
        {
            if (_initialized)
            {
                Synchronize();
            }
        }

        private void Synchronize()
        {
            var wanted = new List<CounterSettings>();
            if (_layouts.IsEnabled)
            {
                var layout = Safe.Invoke("hud:counters-layout", _layouts.GetLayout, null!);
                if (layout != null)
                {
                    foreach (var settings in layout.Counters)
                    {
                        if (settings != null && (settings.Enabled || _layouts.IsEditSession))
                        {
                            wanted.Add(settings);
                        }
                    }
                }
            }

            var wantedIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var settings in wanted)
            {
                wantedIds.Add(settings.Id);
            }

            for (var i = _slots.Count - 1; i >= 0; i--)
            {
                if (!wantedIds.Contains(_slots[i].Settings.Id))
                {
                    RemoveSlot(i);
                }
            }

            foreach (var settings in wanted)
            {
                var index = _slots.FindIndex(s => string.Equals(s.Settings.Id, settings.Id, StringComparison.Ordinal));
                if (index >= 0 && string.Equals(_slots[index].Settings.Type, settings.Type, StringComparison.Ordinal))
                {
                    UpdateSlot(_slots[index], settings);
                    continue;
                }

                if (index >= 0)
                {
                    RemoveSlot(index);
                }

                Safe.Invoke("hud:counter-create:" + settings.Type, () => CreateSlot(settings));
            }

            _renderRequested = false;
            _nextPeriodicRender = Time.unscaledTime + PeriodicRenderInterval;
            RenderAll();
        }

        private void CreateSlot(CounterSettings settings)
        {
            var descriptor = CounterCatalog.GetDescriptor(settings.Type);
            var presenter = CounterCatalog.Get(settings.Type);
            var custom = CounterCatalog.GetCustom(settings.Type);
            if (descriptor == null || (presenter == null && custom == null))
            {
                Safe.WarnOnce("hud:unknown-counter:" + settings.Type, $"[NotCounters] Unknown counter type '{settings.Type}' skipped.");
                return;
            }

            var view = CounterView.Create(_anchors, settings, descriptor, _styles, _layouts.IsEditSession);
            var slot = new CounterSlot(settings, presenter, view);
            _slots.Add(slot);
            _registry.Register(view);
            if (custom != null)
            {
                StartCustom(slot, custom);
            }
        }

        private void StartCustom(CounterSlot slot, CustomCounterType type)
        {
            CustomCounter? counter = null;
            try
            {
                counter = (CustomCounter)_container.Instantiate(type.CounterType);
                counter.Attach(type.Descriptor, slot.Settings, _layouts.IsEditSession, RequestRender);
                counter.Initialize();
                slot.Presenter = counter;
            }
            catch (Exception ex)
            {
                Safe.Report("hud:counter-start:" + slot.Settings.Type, ex);
                if (counter != null)
                {
                    StopCustom(counter, slot.Settings.Type);
                }

                Fault(slot, $"from {type.Source} could not start");
            }
        }

        private static void StopCustom(CustomCounter counter, string type)
        {
            counter.Detach();
            Safe.Invoke("hud:counter-dispose:" + type, counter.Dispose);
        }

        private void UpdateSlot(CounterSlot slot, CounterSettings settings)
        {
            slot.Settings = settings;
            Safe.Invoke("hud:counter-style:" + settings.Type, () => slot.View.ApplySettings(settings, slot.View.Descriptor));

            if (!_layouts.IsEditSession || !slot.Faulted)
            {
                return;
            }

            // no presenter is a custom counter that never started; that one stays off
            if (slot.Presenter == null)
            {
                var showErrors = _layouts.Global.ShowErrorsInCounters;
                Safe.Invoke("hud:counter-fault:" + settings.Type, () => slot.View.ShowFault(showErrors));
                return;
            }

            slot.Faulted = false;
            slot.ConsecutiveFailures = 0;
            slot.TickFailures = 0;
            Safe.Invoke("hud:counter-unfault:" + settings.Type, slot.View.ClearFault);
        }

        private void RemoveSlot(int index)
        {
            var slot = _slots[index];
            _slots.RemoveAt(index);
            _registry.Unregister(slot.View);
            if (slot.Presenter is CustomCounter counter)
            {
                StopCustom(counter, slot.Settings.Type);
            }

            if (slot.View != null)
            {
                Object.Destroy(slot.View.gameObject);
            }
        }

        private void RenderAll()
        {
            var stats = Stats;
            foreach (var slot in _slots)
            {
                if (!slot.Faulted && slot.Presenter != null)
                {
                    Render(slot, slot.Presenter, stats);
                }
            }
        }

        private void Render(CounterSlot slot, ICounterPresenter presenter, StatsSnapshot stats)
        {
            try
            {
                var render = presenter.Render(stats, slot.Settings);
                var composed = CounterTextComposer.Compose(render, slot.Settings, slot.View.Descriptor);
                slot.View.ShowContent(composed);
                slot.ConsecutiveFailures = 0;
            }
            catch (Exception ex)
            {
                Safe.Report("hud:counter-render:" + slot.Settings.Type, ex);
                if (++slot.ConsecutiveFailures < FaultThreshold)
                {
                    return;
                }

                Fault(slot, $"failed {FaultThreshold} times in a row");
            }
        }

        private void Fault(CounterSlot slot, string what)
        {
            slot.Faulted = true;
            _log.Warn($"Counter '{slot.Settings.Type}' ({slot.Settings.Id}) {what} and is disabled for this level.");
            var showErrors = _layouts.Global.ShowErrorsInCounters;
            Safe.Invoke("hud:counter-fault:" + slot.Settings.Type, () => slot.View.ShowFault(showErrors));
        }

        private sealed class CounterSlot
        {
            public CounterSlot(CounterSettings settings, ICounterPresenter? presenter, CounterView view)
            {
                Settings = settings;
                Presenter = presenter;
                View = view;
                FlushKey = "hud:counter-flush:" + settings.Type;
            }

            public string FlushKey { get; }

            public CounterSettings Settings { get; set; }

            // the shared one for a built-in counter, its own CustomCounter for one from another mod
            public ICounterPresenter? Presenter { get; set; }

            public CounterView View { get; }

            public int ConsecutiveFailures { get; set; }

            public int TickFailures { get; set; }

            public bool Faulted { get; set; }
        }
    }
}
