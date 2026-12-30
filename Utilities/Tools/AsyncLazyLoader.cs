using System;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Core.Utilities.Tools
{
    public class AsyncLazyLoader<T>
    {
        private readonly Func<UniTask<T>> _loadFunc;
        private readonly object _lock = new();
        private UniTaskCompletionSource<T> _tcs;
        private bool _isCompleted;
        private T _value;

        public AsyncLazyLoader(Func<UniTask<T>> loadFunc)
        {
            _loadFunc = loadFunc ?? throw new ArgumentNullException(nameof(loadFunc));
        }

        public bool IsLoaded => _isCompleted;
        public T Value => _isCompleted ? _value : throw new InvalidOperationException("Value not loaded yet.");

        /// <summary>
        /// Возвращает загруженный объект или ждёт загрузку.
        /// Загрузка выполняется один раз, остальные ждут её завершения.
        /// </summary>
        public UniTask<T> GetAsync(CancellationToken token = default)
        {
            if (_isCompleted)
                return UniTask.FromResult(_value);

            lock (_lock)
            {
                if (_tcs != null)
                    return WaitForCompletion(token);

                _tcs = new UniTaskCompletionSource<T>();
                _ = LoadInternalAsync();
                return WaitForCompletion(token);
            }
        }

        /// <summary>
        /// Сбрасывает текущее состояние (если нужно повторно загрузить).
        /// </summary>
        public void Reset()
        {
            lock (_lock)
            {
                _isCompleted = false;
                _value = default;
                _tcs = null;
            }
        }

        private async UniTaskVoid LoadInternalAsync()
        {
            try
            {
                var result = await _loadFunc();
                lock (_lock)
                {
                    _isCompleted = true;
                    _value = result;
                    _tcs.TrySetResult(result);
                }
            }
            catch (Exception ex)
            {
                lock (_lock)
                {
                    _tcs.TrySetException(ex);
                    _tcs = null; // позволяем повторить
                }
            }
        }

        private async UniTask<T> WaitForCompletion(CancellationToken token)
        {
            if (token.CanBeCanceled)
            {
                using (token.Register(() => _tcs?.TrySetCanceled(token)))
                {
                    return await _tcs.Task;
                }
            }

            return await _tcs.Task;
        }
    }
}
