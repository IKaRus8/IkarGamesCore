using System;
using System.Collections.Generic;
using Core.Saves.Interfaces;

namespace Core.Tests.EditMode
{
    internal sealed class MemorySaveService : ISaveService
    {
        private readonly Dictionary<string, object> _saved = new();
        private readonly Dictionary<string, object> _pending = new();
        private int _batchDepth;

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
            Writes.Add((key, value));
            OnWrite?.Invoke(key);
        }

        public bool Exists(string key) => _pending.ContainsKey(key) || _saved.ContainsKey(key);

        public void Delete(string key)
        {
            _pending.Remove(key);
            _saved.Remove(key);
        }

        public void DeleteAll()
        {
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

        public void Flush()
        {
            if (_batchDepth != 0)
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
