using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Core.Saves.Interfaces;
using Core.Utilities.Tools.Logger;
using Cysharp.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;
using Zenject;

namespace Core.Saves
{
    /// <summary>Подключает файловое сохранение к проектному контексту Unity.</summary>
    public sealed class SaveService : ISaveService, IDisposable
    {
        public const string FileName = "save.json";
        public const string FilePathId = "Core.Saves.FilePath";

        private readonly JsonSaveStore _store;
        private readonly CancellationTokenSource _autosaveCancellation;
        private readonly SaveApplicationPauseReceiver _pauseReceiver;
        private bool _disposed;

        [Inject]
        private SaveService(List<JsonConverter> converters, [Inject(Id = FilePathId, Optional = true)] string filePath)
            : this(filePath ?? Path.Combine(Application.persistentDataPath, FileName), converters.ToArray()) { }

        public SaveService() : this(Path.Combine(Application.persistentDataPath, FileName)) { }

        public SaveService(string filePath) : this(filePath, Array.Empty<JsonConverter>()) { }

        public SaveService(string filePath, params JsonConverter[] converters)
        {
            _store = new JsonSaveStore(filePath, converters);

            if (Application.isPlaying)
            {
                _pauseReceiver = SaveApplicationPauseReceiver.Register(this);
                _autosaveCancellation = new CancellationTokenSource();
                RunAutosaveAsync(_autosaveCancellation.Token).Forget();
            }
        }

        /// <inheritdoc />
        public bool IsPreparingChanges => _store.IsPreparingChanges;
        /// <inheritdoc />
        public T Get<T>(string key, T defaultValue = default, bool includePreparedChanges = true) =>
            _store.Get(key, defaultValue, includePreparedChanges);

        /// <inheritdoc />
        public void Set<T>(string key, T value) => _store.Set(key, value);

        /// <inheritdoc />
        public bool Exists(string key) => _store.Exists(key);

        /// <inheritdoc />
        public void Delete(string key) => _store.Delete(key);

        /// <inheritdoc />
        public void DeleteAll() => _store.DeleteAll();

        /// <inheritdoc />
        public void StageBatch(Action operation) => _store.StageBatch(operation);

        /// <inheritdoc />
        public bool TryStage(Func<ISaveTransaction, bool> prepare)
        {
            if (prepare == null)
                throw new ArgumentNullException(nameof(prepare));

            return _store.TryStage(transaction => prepare(new OwnedTransaction(this, transaction)));
        }

        /// <inheritdoc />
        public void Flush() => _store.Flush();

        /// <summary>Останавливает автосохранение и записывает отложенные изменения. Ошибка записи передаётся вызывающему.</summary>
        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            if (_pauseReceiver)
                _pauseReceiver.Unregister(this);
            _autosaveCancellation?.Cancel();
            _autosaveCancellation?.Dispose();
            Flush();
        }

        private async UniTask RunAutosaveAsync(CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    await UniTask.Delay(TimeSpan.FromSeconds(3), DelayType.Realtime, cancellationToken: cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    TryFlush();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Завершение владельца отменяет ожидающую запись.
            }
        }

        private sealed class OwnedTransaction : ISaveTransaction
        {
            private readonly SaveService _owner;
            private readonly ISaveTransaction _transaction;

            internal OwnedTransaction(SaveService owner, ISaveTransaction transaction)
            {
                _owner = owner;
                _transaction = transaction;
            }

            public bool IsActiveFor(ISaveService saves) =>
                ReferenceEquals(saves, _owner) && _transaction.IsActiveFor(_owner._store);

            public bool TryStage(string key, Func<bool> stage, Action onAccepted, Action<Action<Exception>> notify) =>
                _transaction.TryStage(key, stage, onAccepted, notify);
        }

        internal void TryFlush()
        {
            try
            {
                Flush();
            }
            catch (Exception exception)
            {
                try
                {
                    CustomLogger.LogError($"Save failed; retrying on the next interval. {exception}", this);
                }
                catch
                {
                    // Ошибка журнала не должна прерывать автосохранение и доставку паузы другим владельцам.
                }
            }
        }
    }
}
