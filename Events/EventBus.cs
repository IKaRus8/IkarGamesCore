using System;
using System.Collections.Generic;
using System.Threading;
using Core.Events.Interfaces;
using Core.ResourceLoader.Interfaces;

namespace Core.Events
{
    public sealed class EventBus : IEventBus, IDisposable
    {
        private readonly Dictionary<Type, IDisposable> _channels = new();
        private bool _disposed;

        public IDisposable Subscribe<TEvent>(Action<TEvent> handler, ILifetime lifetime)
        {
            EnsureActive();
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            if (lifetime == null)
            {
                throw new ArgumentNullException(nameof(lifetime));
            }

            if (!lifetime.IsOngoing)
            {
                throw new OperationCanceledException(new CancellationToken(canceled: true));
            }

            var token = lifetime.CancellationToken;
            token.ThrowIfCancellationRequested();

            if (!_channels.TryGetValue(typeof(TEvent), out var channel))
            {
                channel = new Channel<TEvent>();
                _channels.Add(typeof(TEvent), channel);
            }

            return ((Channel<TEvent>)channel).Subscribe(handler, token);
        }

        public void Publish<TEvent>(TEvent message)
        {
            EnsureActive();
            if (_channels.TryGetValue(typeof(TEvent), out var channel))
            {
                ((Channel<TEvent>)channel).Publish(message);
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (var channel in _channels.Values)
            {
                channel.Dispose();
            }

            _channels.Clear();
        }

        private void EnsureActive()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(EventBus));
            }
        }

        private sealed class Channel<TEvent> : IDisposable
        {
            private readonly List<Subscription<TEvent>> _subscriptions = new();

            public IDisposable Subscribe(Action<TEvent> handler, CancellationToken token)
            {
                return new Subscription<TEvent>(_subscriptions, handler, token);
            }

            public void Publish(TEvent message)
            {
                foreach (var subscription in _subscriptions.ToArray())
                {
                    subscription.Invoke(message);
                }
            }

            public void Dispose()
            {
                while (_subscriptions.Count > 0)
                {
                    _subscriptions[^1].Dispose();
                }
            }
        }

        private sealed class Subscription<TEvent> : IDisposable
        {
            private List<Subscription<TEvent>> _subscriptions;
            private Action<TEvent> _handler;
            private CancellationToken _token;
            private CancellationTokenRegistration _registration;

            public Subscription(List<Subscription<TEvent>> subscriptions, Action<TEvent> handler, CancellationToken token)
            {
                _subscriptions = subscriptions;
                _handler = handler;
                _token = token;
                subscriptions.Add(this);
                _registration = token.Register(Dispose);
            }

            public void Invoke(TEvent message)
            {
                if (!_token.IsCancellationRequested)
                {
                    _handler?.Invoke(message);
                }
            }

            public void Dispose()
            {
                if (_handler == null)
                {
                    return;
                }

                _handler = null;
                _subscriptions.Remove(this);
                _subscriptions = null;
                _token = default;
                _registration.Dispose();
                _registration = default;
            }
        }
    }
}
