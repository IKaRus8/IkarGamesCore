using System;
using System.Threading;
using Core.ResourceLoader.Interfaces;
using Cysharp.Threading.Tasks;

namespace Core.ResourceLoader
{
    /// <summary>Время жизни ресурсов и подписок с явным завершением.</summary>
    public class Lifetime : ILifetime
    {
        private readonly object _gate = new();
        private readonly CancellationTokenSource _cts = new();
        private CancellationTokenRegistration _ownerRegistration;
        private bool _disposed;
        private bool _ended;

        /// <summary>Создаёт независимое время жизни.</summary>
        public Lifetime()
        {
            CancellationToken = _cts.Token;
        }

        /// <inheritdoc />
        public bool IsOngoing => !Volatile.Read(ref _disposed);

        /// <inheritdoc />
        /// <remarks>После завершения остаётся доступен как отменённый токен.</remarks>
        public CancellationToken CancellationToken { get; }

        /// <summary>
        /// Создаёт дочернее время жизни, которое завершается вместе с владельцем или при собственном Dispose.
        /// Завершение дочернего времени жизни не отменяет владельца. Для завершённого владельца результат сразу завершён.
        /// </summary>
        public static Lifetime CreateChild(ILifetime owner)
        {
            if (owner == null)
                throw new ArgumentNullException(nameof(owner));

            var child = new Lifetime();
            try
            {
                if (owner.IsOngoing)
                    child.AttachOwner(owner.CancellationToken);

                if (!owner.IsOngoing)
                    child.Dispose();

                return child;
            }
            catch (ObjectDisposedException) when (!owner.IsOngoing)
            {
                child.Dispose();
                return child;
            }
            catch
            {
                child.Dispose();
                throw;
            }
        }

        /// <inheritdoc />
        /// <remarks>Ожидание завершается после выполнения обработчиков отмены.</remarks>
        public UniTask WaitForEnd() => Volatile.Read(ref _ended)
            ? UniTask.CompletedTask
            : UniTask.WaitUntil(() => Volatile.Read(ref _ended), PlayerLoopTiming.PreUpdate);

        /// <inheritdoc />
        public void Dispose()
        {
            CancellationTokenRegistration registration;
            lock (_gate)
            {
                if (_disposed)
                    return;

                Volatile.Write(ref _disposed, true);
                registration = _ownerRegistration;
                _ownerRegistration = default;
            }

            try
            {
                registration.Dispose();
                _cts.Cancel();
            }
            finally
            {
                _cts.Dispose();
                Volatile.Write(ref _ended, true);
            }
        }

        private void AttachOwner(CancellationToken ownerToken)
        {
            var registration = ownerToken.Register(static child => ((Lifetime)child).Dispose(), this);
            lock (_gate)
            {
                if (!_disposed)
                {
                    _ownerRegistration = registration;
                    return;
                }
            }

            registration.Dispose();
        }
    }
}
