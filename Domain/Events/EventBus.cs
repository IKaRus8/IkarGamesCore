using System;
using System.Collections.Generic;
using System.Threading;
using Core.Events.Interfaces;
using Core.Utilities.Tools.Logger;

namespace Core.Events
{
    /// <summary>Синхронная шина типизированных уведомлений.</summary>
    public sealed class EventBus : IEventBus, IDisposable
    {
        private readonly Dictionary<Type, IDisposable> _channels = new();
        private bool _disposed;

        /// <inheritdoc />
        public IDisposable Subscribe<TEvent>(Action<TEvent> handler, CancellationToken cancellationToken = default)
        {
            EnsureActive();
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (!_channels.TryGetValue(typeof(TEvent), out var channel))
            {
                channel = new Channel<TEvent>();
                _channels.Add(typeof(TEvent), channel);
            }

            return ((Channel<TEvent>)channel).Subscribe(handler, cancellationToken);
        }

        /// <inheritdoc />
        public void Publish<TEvent>(TEvent message)
        {
            EnsureActive();
            if (_channels.TryGetValue(typeof(TEvent), out var channel))
            {
                ((Channel<TEvent>)channel).Publish(message);
            }
        }

        /// <summary>Завершает все подписки и освобождает шину.</summary>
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
            private readonly List<Subscription> _subscriptions = new();

            public IDisposable Subscribe(Action<TEvent> handler, CancellationToken token)
            {
                return new Subscription(this, handler, token);
            }

            public void Publish(TEvent message)
            {
                foreach (var subscription in Snapshot())
                {
                    subscription.Invoke(message);
                }
            }

            public void Dispose()
            {
                foreach (var subscription in Snapshot())
                {
                    subscription.Dispose();
                }
            }

            private Subscription[] Snapshot()
            {
                lock (_subscriptions)
                {
                    return _subscriptions.ToArray();
                }
            }

            private void Add(Subscription subscription)
            {
                lock (_subscriptions)
                {
                    _subscriptions.Add(subscription);
                }
            }

            private void Remove(Subscription subscription)
            {
                lock (_subscriptions)
                {
                    _subscriptions.Remove(subscription);
                }
            }

            private sealed class Subscription : IDisposable
            {
                private readonly Channel<TEvent> _channel;
                private readonly CancellationToken _token;
                private readonly CancellationTokenRegistration _registration;
                private Action<TEvent> _handler;

                public Subscription(Channel<TEvent> channel, Action<TEvent> handler, CancellationToken token)
                {
                    _channel = channel;
                    _handler = handler;
                    _token = token;
                    channel.Add(this);
                    _registration = token.Register(Unsubscribe);
                }

                public void Invoke(TEvent message)
                {
                    var handler = Volatile.Read(ref _handler);
                    if (handler == null || _token.IsCancellationRequested)
                    {
                        return;
                    }

                    try
                    {
                        handler(message);
                    }
                    catch (Exception exception)
                    {
                        try
                        {
                            CustomLogger.LogException(exception);
                        }
                        catch (Exception)
                        {
                            // Сбой журнала не должен прерывать доставку.
                        }
                    }
                }

                public void Dispose()
                {
                    Unsubscribe();
                    _registration.Dispose();
                }

                private void Unsubscribe()
                {
                    if (Interlocked.Exchange(ref _handler, null) != null)
                    {
                        _channel.Remove(this);
                    }
                }
            }
        }
    }
}
