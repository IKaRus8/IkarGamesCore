using System.Threading;
using Core.ResourceLoader.Interfaces;
using Cysharp.Threading.Tasks;

namespace Core.ResourceLoader
{
    public class Lifetime : ILifetime
    {
        public bool IsOngoing => !_disposed;

        public CancellationToken CancellationToken => _cts.Token;

        private readonly CancellationTokenSource _cts = new();
        private bool _disposed;

        public async UniTask WaitForEnd()
            => await UniTask.WaitUntil(() => !IsOngoing, PlayerLoopTiming.PreUpdate);

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            try
            {
                _cts.Cancel();
            }
            finally
            {
                _cts.Dispose();
            }
        }
    }
}
