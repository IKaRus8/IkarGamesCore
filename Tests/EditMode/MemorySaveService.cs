using System;
using System.Collections.Generic;
using Core.Saves;
using Core.Saves.Interfaces;

namespace Core.Tests.EditMode
{
    internal sealed class MemorySaveService : ISaveService
    {
        private readonly Dictionary<string, object> _saved = new();
        private Dictionary<string, object> _pending = new();
        private Dictionary<string, object> _prepared;
        private List<(string Key, object Value)> _isolatedWrites;
        private int _batchDepth;
        private readonly SaveTransaction _transaction = new();

        public bool IsPreparingChanges => _transaction.IsRunning;

        private Dictionary<string, object> CurrentValues => _prepared ?? _pending;

        public List<(string Key, object Value)> Writes { get; } = new();
        public Action<string> OnRead { get; set; }
        public Action<string> OnWrite { get; set; }
        public Action<int> BeforeFlush { get; set; }
        public int FlushCount { get; private set; }

        public void Seed<T>(string key, T value) => _saved[key] = value;

        public T Get<T>(string key, T defaultValue = default, bool includePreparedChanges = true)
        {
            OnRead?.Invoke(key);
            var values = includePreparedChanges ? CurrentValues : _pending;
            return values.TryGetValue(key, out var value) || _saved.TryGetValue(key, out value)
                ? (T)value : defaultValue;
        }

        public void Set<T>(string key, T value)
        {
            CurrentValues[key] = value;
            if (_isolatedWrites != null)
            {
                _isolatedWrites.Add((key, value));
                return;
            }

            Writes.Add((key, value));
            OnWrite?.Invoke(key);
        }

        public bool Exists(string key) => CurrentValues.ContainsKey(key) || _saved.ContainsKey(key);

        public void Delete(string key)
        {
            EnsureCanDelete();
            _pending.Remove(key);
            _saved.Remove(key);
        }

        public void DeleteAll()
        {
            EnsureCanDelete();
            _pending.Clear();
            _saved.Clear();
        }

        public void StageBatch(Action operation)
        {
            _batchDepth++;
            try
            {
                operation();
            }
            finally
            {
                _batchDepth--;
            }
        }

        public bool TryStage(Func<ISaveTransaction, bool> prepare) =>
            _transaction.TryStage(this, prepare, Isolate);

        private bool Isolate(Func<bool> prepare)
        {
            _prepared = new Dictionary<string, object>(_pending);
            _isolatedWrites = new List<(string Key, object Value)>();
            try
            {
                if (!prepare())
                    return false;

                Writes.AddRange(_isolatedWrites);
                _pending = _prepared;
                return true;
            }
            finally
            {
                _prepared = null;
                _isolatedWrites = null;
            }
        }

        private void EnsureCanDelete()
        {
            if (IsPreparingChanges)
                throw new InvalidOperationException("Cannot delete saved values during isolated preparation.");
        }

        public void Flush()
        {
            if (_batchDepth != 0 || IsPreparingChanges)
            {
                return;
            }

            FlushCount++;
            BeforeFlush?.Invoke(FlushCount);
            foreach (var entry in _pending)
            {
                _saved[entry.Key] = entry.Value;
            }

            _pending.Clear();
        }
    }
}
