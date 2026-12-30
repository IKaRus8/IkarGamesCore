using System;
using System.Collections.Generic;
using System.IO;
using Core.Saves.Interfaces;
using Core.Utilities.Tools.Logger;
using Newtonsoft.Json;
using UniRx;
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
        private readonly CompositeDisposable _subscriptions = new();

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
                Observable.Interval(TimeSpan.FromSeconds(3), Scheduler.MainThreadIgnoreTimeScale)
                    .Subscribe(_ => TryFlush()).AddTo(_subscriptions);
                Observable.EveryApplicationPause().Where(paused => paused)
                    .Subscribe(_ => TryFlush()).AddTo(_subscriptions);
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

        public void Dispose()
        {
            _subscriptions.Dispose();
            Flush();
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

        private void TryFlush()
        {
            try
            {
                Flush();
            }
            catch (Exception exception)
            {
                CustomLogger.LogError($"Save failed; retrying on the next interval. {exception}", this);
            }
        }
    }
}
