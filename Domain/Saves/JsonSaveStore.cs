using System;
using System.Collections.Generic;
using Core.Saves.Interfaces;
using Core.Utilities.Tools.Logger;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Core.Saves
{
    /// <summary>Хранит текущие значения, отложенные изменения и снимок файла сохранения.</summary>
    public sealed class JsonSaveStore : ISaveService
    {
        private readonly JsonSaveFile _file;
        private readonly JsonSerializer _serializer = new() { DateParseHandling = DateParseHandling.None };
        private Dictionary<string, object> _pending = new();
        private Dictionary<string, object> _writing;
        private int _batchDepth;

        /// <summary>Открывает сохранение по указанному пути с конвертерами потребителя.</summary>
        public JsonSaveStore(string filePath, params JsonConverter[] converters)
        {
            _file = new JsonSaveFile(filePath);
            foreach (var converter in converters)
                _serializer.Converters.Add(converter);
        }

        /// <inheritdoc />
        public T Get<T>(string key, T defaultValue = default)
        {
            if (!IsValidKey(key, nameof(Get)))
                return defaultValue;

            if (_pending.TryGetValue(key, out var value) ||
                (_writing != null && _writing.TryGetValue(key, out value)))
                return (T)value;

            return _file.Values.TryGetValue(key, out var token) ? token.ToObject<T>(_serializer) : defaultValue;
        }

        /// <inheritdoc />
        public void Set<T>(string key, T value)
        {
            if (IsValidKey(key, nameof(Set)))
                _pending[key] = value;
        }

        /// <inheritdoc />
        public bool Exists(string key) =>
            IsValidKey(key, nameof(Exists)) &&
            (_pending.ContainsKey(key) || _writing?.ContainsKey(key) == true || _file.Values.ContainsKey(key));

        /// <inheritdoc />
        public void Delete(string key)
        {
            if (!IsValidKey(key, nameof(Delete)))
                return;

            EnsureNotWriting();
            if (_file.Values.ContainsKey(key))
            {
                var next = (JObject)_file.Values.DeepClone();
                next.Remove(key);
                _file.Commit(next);
            }
            _pending.Remove(key);
        }

        /// <inheritdoc />
        public void DeleteAll()
        {
            EnsureNotWriting();
            _file.Clear();
            _pending.Clear();
        }

        private void EnsureNotWriting()
        {
            if (_writing != null)
                throw new InvalidOperationException("Cannot delete saved values during serialization.");
        }

        /// <inheritdoc />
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

        /// <inheritdoc />
        public void Flush()
        {
            if (_batchDepth > 0 || _writing != null || _pending.Count == 0)
                return;

            _writing = _pending;
            _pending = new Dictionary<string, object>();
            try
            {
                var next = (JObject)_file.Values.DeepClone();
                foreach (var entry in _writing)
                    next[entry.Key] = entry.Value == null ? JValue.CreateNull() : JToken.FromObject(entry.Value, _serializer);

                _file.Commit(next);
            }
            catch
            {
                // Новое Set из callback сериализации имеет приоритет при повторе записи.
                foreach (var entry in _writing)
                    _pending.TryAdd(entry.Key, entry.Value);

                throw;
            }
            finally
            {
                _writing = null;
            }
        }

        private bool IsValidKey(string key, string operation)
        {
            if (!string.IsNullOrEmpty(key))
                return true;

            CustomLogger.LogError($"SaveService.{operation} ignored: key is null or empty.");
            return false;
        }
    }
}
