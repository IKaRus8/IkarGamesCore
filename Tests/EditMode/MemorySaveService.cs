using System;
using System.Collections.Generic;
using Core.Saves.Interfaces;

namespace Core.Tests.EditMode
{
    internal sealed class MemorySaveService : ISaveService
    {
        private readonly Dictionary<string, object> _saved = new();
        private Dictionary<string, object> _pending = new();
        private List<(string Key, object Value)> _isolatedWrites;
        private int _batchDepth;

        public bool IsPreparingChanges => _isolatedWrites != null;

        public List<(string Key, object Value)> Writes { get; } = new();
        public Action<string> OnRead { get; set; }
        public Action<string> OnWrite { get; set; }
        public Action<int> BeforeFlush { get; set; }
        public int FlushCount { get; private set; }

        public void Seed<T>(string key, T value) => _saved[key] = value;

        public T Get<T>(string key, T defaultValue = default)
        {
            OnRead?.Invoke(key);
            return _pending.TryGetValue(key, out var value) || _saved.TryGetValue(key, out value)
                ? (T)value : defaultValue;
        }

        public void Set<T>(string key, T value)
        {
            _pending[key] = value;
            if (_isolatedWrites != null)
            {
                _isolatedWrites.Add((key, value));
                return;
            }

            Writes.Add((key, value));
            OnWrite?.Invoke(key);
        }

        public bool Exists(string key) => _pending.ContainsKey(key) || _saved.ContainsKey(key);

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

        public bool TryStage(Func<bool> prepare)
        {
            if (_isolatedWrites != null)
                throw new InvalidOperationException("An isolated preparation is already open.");

            var previous = _pending;
            _pending = new Dictionary<string, object>(previous);
            _isolatedWrites = new List<(string Key, object Value)>();
            var accepted = false;
            try
            {
                accepted = prepare();
                if (accepted)
                    Writes.AddRange(_isolatedWrites);
                return accepted;
            }
            finally
            {
                if (!accepted)
                    _pending = previous;
                _isolatedWrites = null;
            }
        }

        private void EnsureCanDelete()
        {
            if (_isolatedWrites != null)
                throw new InvalidOperationException("Cannot delete saved values during isolated preparation.");
        }

        public void Flush()
        {
            if (_batchDepth != 0 || _isolatedWrites != null)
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
