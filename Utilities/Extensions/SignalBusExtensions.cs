using System;
using JetBrains.Annotations;
using Zenject;

namespace Core.Utilities.Extensions
{
    public static class SignalBusExtensions
    {
        private class SignalBusSubscription<TSignal> : IDisposable
        {
            private readonly Action _unsubscribeAction;

            public SignalBusSubscription(SignalBus signalBus, [NotNull] Action<TSignal> callback)
            {
                signalBus.Subscribe(callback);
                _unsubscribeAction = () => signalBus.TryUnsubscribeSafe(callback);
            }

            public SignalBusSubscription(SignalBus signalBus, [NotNull] Action callback)
            {
                signalBus.Subscribe<TSignal>(callback);
                _unsubscribeAction = () => signalBus.TryUnsubscribeSafe<TSignal>(callback);
            }

            public void Dispose()
            {
                _unsubscribeAction?.Invoke();
            }
        }

        public static IDisposable SubscribeRx<TSignal>(this SignalBus signalBus, Action<TSignal> callback)
        {
            return new SignalBusSubscription<TSignal>(signalBus, callback);
        }

        public static IDisposable SubscribeRx<TSignal>(this SignalBus signalBus, Action callback)
        {
            return new SignalBusSubscription<TSignal>(signalBus, callback);
        }

        public static void TryUnsubscribeSafe<TSignal>(this SignalBus signalBus, Action<TSignal> callback)
        {
            try
            {
                signalBus.TryUnsubscribe(callback);
            }
            catch
            {
                // ignored
            }
        }

        public static void TryUnsubscribeSafe<TSignal>(this SignalBus signalBus, Action callback)
        {
            try
            {
                signalBus.TryUnsubscribe<TSignal>(callback);
            }
            catch
            {
                // ignored
            }
        }

        public static void TryUnsubscribeSafe(this SignalBus signalBus, Type signalType, Action<object> callback)
        {
            try
            {
                signalBus.TryUnsubscribe(signalType, callback);
            }
            catch
            {
                // ignored
            }
        }

    }
}