using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Core.ResourceLoader.Scenes
{
    /// <summary>
    /// Загружает сцены Addressables аддитивно и владеет ими до выгрузки.
    /// Вызывайте методы на главном потоке Unity.
    /// </summary>
    public sealed class AddressableSceneLoader
    {
        /// <summary>
        /// Выполняет аддитивную загрузку для загрузчика сцен.
        /// </summary>
        public interface IBackend
        {
            /// <summary>
            /// Загружает сцену по адресу и передаёт владение ею. При отказе освобождает ресурсы загрузки.
            /// </summary>
            UniTask<ILoadedScene> LoadAsync(string address);
        }

        /// <summary>
        /// Представляет одну загруженную сцену и ресурсы её загрузки.
        /// </summary>
        public interface ILoadedScene
        {
            /// <summary>
            /// Показывает, загружена ли ещё сцена.
            /// </summary>
            bool IsLoaded { get; }

            /// <summary>
            /// Делает сцену активной и возвращает признак успеха.
            /// </summary>
            bool SetActive();

            /// <summary>
            /// Выгружает сцену и освобождает ресурсы загрузки, включая случай внешней выгрузки.
            /// При отказе сохраняет возможность повторить вызов.
            /// </summary>
            UniTask UnloadAsync();
        }

        private readonly IBackend _backend;
        private readonly Dictionary<string, Entry> _scenes = new(StringComparer.Ordinal);
        private AsyncLazy _closing;
        private bool _closed;

        /// <summary>
        /// Создаёт загрузчик с адаптером Unity Addressables.
        /// </summary>
        public AddressableSceneLoader() : this(new UnityAddressableSceneBackend())
        {
        }

        /// <summary>
        /// Создаёт загрузчик с указанным адаптером.
        /// </summary>
        public AddressableSceneLoader(IBackend backend)
        {
            _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        }

        /// <summary>
        /// Возвращает признак того, что сцена была загружена этим экземпляром и всё ещё находится в Unity.
        /// </summary>
        public bool IsLoaded(string address)
        {
            ValidateAddress(address);
            return _scenes.TryGetValue(address, out var entry) && entry.Ready && entry.Scene.IsLoaded;
        }

        /// <summary>
        /// Загружает сцену аддитивно. Повторный вызов для загруженной сцены завершается сразу.
        /// Если токен отменён или начато закрытие, дожидается начатой загрузки и выгружает поздний результат.
        /// Ошибка выгрузки доступна вызывающему коду, а выгрузку можно повторить.
        /// </summary>
        /// <param name="address">Адрес сцены в Addressables.</param>
        /// <param name="token">Токен отмены запроса.</param>
        /// <exception cref="InvalidOperationException">По этому адресу уже выполняется операция или предыдущая отмена требует выгрузки.</exception>
        /// <exception cref="ObjectDisposedException">Закрытие загрузчика уже началось.</exception>
        /// <exception cref="OperationCanceledException">Запрос был остановлен, а поздний результат выгружен.</exception>
        public async UniTask LoadAsync(string address, CancellationToken token = default)
        {
            ValidateAddress(address);
            EnsureOpen();
            token.ThrowIfCancellationRequested();

            if (_scenes.TryGetValue(address, out var entry))
            {
                EnsureIdle(address, entry);
                if (entry.Scene.IsLoaded)
                {
                    if (entry.Ready)
                        return;

                    throw new InvalidOperationException($"Unload the canceled scene '{address}' before loading it again.");
                }
            }
            else
            {
                entry = new Entry();
                _scenes.Add(address, entry);
            }

            entry.Pending = new UniTaskCompletionSource();
            try
            {
                if (entry.Scene != null)
                {
                    await UnloadSceneAsync(entry);
                    ThrowIfStopped(token);
                }

                entry.Scene = await _backend.LoadAsync(address);
                if (_closed || token.IsCancellationRequested)
                {
                    await UnloadSceneAsync(entry);
                    ThrowIfStopped(token);
                }

                entry.Ready = true;
            }
            finally
            {
                FinishOperation(address, entry);
            }
        }

        /// <summary>
        /// Делает загруженную сцену активной. Если Unity отказывает, сцена остаётся доступной для выгрузки.
        /// </summary>
        /// <exception cref="InvalidOperationException">Сцена недоступна, занята другой операцией или Unity отказала в активации.</exception>
        /// <exception cref="ObjectDisposedException">Закрытие загрузчика уже началось.</exception>
        public void SetActiveScene(string address)
        {
            ValidateAddress(address);
            EnsureOpen();
            if (!_scenes.TryGetValue(address, out var entry) || !entry.Ready || !entry.Scene.IsLoaded)
                throw new InvalidOperationException($"Scene '{address}' is not loaded by this loader.");

            EnsureIdle(address, entry);
            if (!entry.Scene.SetActive())
                throw new InvalidOperationException($"Could not make scene '{address}' active.");
        }

        /// <summary>
        /// Выгружает сцену и освобождает ресурсы. Повторный вызов после выгрузки завершается сразу.
        /// Если выгрузка не удалась, её можно повторить.
        /// </summary>
        /// <exception cref="InvalidOperationException">По этому адресу уже выполняется операция или идёт закрытие загрузчика.</exception>
        public async UniTask UnloadAsync(string address)
        {
            ValidateAddress(address);
            if (_closing != null)
                throw new InvalidOperationException("The scene loader is closing.");

            if (!_scenes.TryGetValue(address, out var entry))
                return;

            EnsureIdle(address, entry);
            await UnloadEntryAsync(address, entry);
        }

        /// <summary>
        /// Прекращает приём загрузок, ждёт начатые операции и выгружает все сцены экземпляра.
        /// Параллельные вызовы ждут одно закрытие. При отказе можно снова вызвать закрытие для оставшихся сцен.
        /// </summary>
        /// <exception cref="AggregateException">Одну или несколько сцен не удалось выгрузить.</exception>
        public UniTask CloseAsync()
        {
            _closed = true;
            return (_closing ??= UniTask.Lazy(CloseCoreAsync)).Task;
        }

        private async UniTask CloseCoreAsync()
        {
            try
            {
                var entries = new List<KeyValuePair<string, Entry>>(_scenes);
                foreach (var pair in entries)
                {
                    if (pair.Value.Pending is { } pending)
                        await pending.Task;
                }

                var failures = new List<Exception>();
                foreach (var pair in entries)
                {
                    if (pair.Value.Scene == null)
                        continue;

                    try
                    {
                        await UnloadEntryAsync(pair.Key, pair.Value);
                    }
                    catch (Exception error)
                    {
                        failures.Add(error);
                    }
                }

                if (failures.Count > 0)
                    throw new AggregateException("Could not unload all scenes while closing the loader.", failures);
            }
            finally
            {
                _closing = null;
            }
        }

        private async UniTask UnloadEntryAsync(string address, Entry entry)
        {
            entry.Pending = new UniTaskCompletionSource();
            try
            {
                await UnloadSceneAsync(entry);
            }
            finally
            {
                FinishOperation(address, entry);
            }
        }

        private static async UniTask UnloadSceneAsync(Entry entry)
        {
            await entry.Scene.UnloadAsync();
            entry.Ready = false;
            entry.Scene = null;
        }

        private void FinishOperation(string address, Entry entry)
        {
            if (entry.Scene == null)
                _scenes.Remove(address);

            var pending = entry.Pending;
            entry.Pending = null;
            pending.TrySetResult();
        }

        private void ThrowIfStopped(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (_closed)
                throw new OperationCanceledException("The scene loader was closed during the load request.");
        }

        private void EnsureOpen()
        {
            if (_closed)
                throw new ObjectDisposedException(nameof(AddressableSceneLoader));
        }

        private static void EnsureIdle(string address, Entry entry)
        {
            if (entry.Pending != null)
                throw new InvalidOperationException($"A scene operation is already in progress for '{address}'.");
        }

        private static void ValidateAddress(string address)
        {
            if (string.IsNullOrWhiteSpace(address))
                throw new ArgumentException("A scene address is required.", nameof(address));
        }

        private sealed class Entry
        {
            public ILoadedScene Scene;
            public bool Ready;
            public UniTaskCompletionSource Pending;
        }
    }
}
