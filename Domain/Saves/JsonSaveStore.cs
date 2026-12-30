using System;
using System.Collections.Generic;
using System.Linq;
using Core.Inventory;
using Core.Resources;
using Core.Resources.Interfaces;
using Core.Rewards;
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
        private Dictionary<string, object> _prepared;
        private Dictionary<string, object> _writing;
        private int _batchDepth;
        private readonly SaveTransaction _transaction = new();

        /// <inheritdoc />
        public bool IsPreparingChanges => _transaction.IsRunning;

        private Dictionary<string, object> CurrentValues => _prepared ?? _pending;

        /// <summary>Открывает сохранение по указанному пути с конвертерами потребителя.</summary>
        public JsonSaveStore(string filePath, params JsonConverter[] converters)
        {
            _file = new JsonSaveFile(filePath);
            foreach (var converter in converters)
                _serializer.Converters.Add(converter);
            _serializer.Converters.Add(new PendingRewardReader());
        }

        /// <inheritdoc />
        public T Get<T>(string key, T defaultValue = default, bool includePreparedChanges = true)
        {
            if (!IsValidKey(key, nameof(Get)))
                return defaultValue;

            var values = includePreparedChanges ? CurrentValues : _pending;
            if (values.TryGetValue(key, out var value) ||
                (_writing != null && _writing.TryGetValue(key, out value)))
                return (T)value;

            return _file.Values.TryGetValue(key, out var token) ? token.ToObject<T>(_serializer) : defaultValue;
        }

        /// <inheritdoc />
        public void Set<T>(string key, T value)
        {
            if (IsValidKey(key, nameof(Set)))
                CurrentValues[key] = value;
        }

        /// <inheritdoc />
        public bool Exists(string key) =>
            IsValidKey(key, nameof(Exists)) &&
            (CurrentValues.ContainsKey(key) || _writing?.ContainsKey(key) == true || _file.Values.ContainsKey(key));

        /// <inheritdoc />
        public void Delete(string key)
        {
            if (!IsValidKey(key, nameof(Delete)))
                return;

            EnsureCanDelete();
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
            EnsureCanDelete();
            _file.Clear();
            _pending.Clear();
        }

        private void EnsureCanDelete()
        {
            if (_writing != null || IsPreparingChanges)
                throw new InvalidOperationException("Cannot delete saved values during serialization or isolated preparation.");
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
        public bool TryStage(Func<ISaveTransaction, bool> prepare)
        {
            if (_writing != null)
                throw new InvalidOperationException("Cannot prepare isolated changes during serialization.");

            return _transaction.TryStage(this, prepare, Isolate);
        }

        private bool Isolate(Func<bool> prepare)
        {
            _prepared = new Dictionary<string, object>(_pending);
            try
            {
                if (!prepare())
                    return false;

                _pending = _prepared;
                return true;
            }
            finally
            {
                _prepared = null;
            }
        }

        /// <inheritdoc />
        public void Flush()
        {
            if (_batchDepth > 0 || IsPreparingChanges || _writing != null || _pending.Count == 0)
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

        private sealed class PendingRewardReader : JsonConverter
        {
            public override bool CanConvert(Type objectType) => objectType == typeof(InventoryItem);

            public override bool CanWrite => false;

            public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) =>
                throw new NotSupportedException();

            public override object ReadJson(JsonReader reader, Type objectType, object existingValue,
                JsonSerializer serializer)
            {
                var item = JObject.Load(reader);
                if (item[nameof(InventoryItem.Type)] is not JValue { Type: JTokenType.String } type ||
                    !string.Equals((string)type, PendingReward.ResourceType, StringComparison.Ordinal))
                    throw new JsonSerializationException("Unknown inventory item type. Register a converter for this item.");

                if (item[nameof(InventoryItem.Id)] is not JValue { Type: JTokenType.String } id ||
                    string.IsNullOrEmpty((string)id) ||
                    item[nameof(PendingReward.Source)] is not JValue source ||
                    source.Type is not (JTokenType.String or JTokenType.Null) ||
                    item[nameof(ConsumableInventoryItem.Amount)] is not JValue { Type: JTokenType.Integer } amount ||
                    (decimal)amount != 1)
                    throw new JsonSerializationException("Invalid pending reward entry.");

                return new PendingReward((string)id, (string)source,
                    ReadReward(item[nameof(PendingReward.Reward)], serializer));
            }

            private static IResourceModel ReadReward(JToken token, JsonSerializer serializer)
            {
                var targetType = IsDefaultChoice(token) ? typeof(ChoiceReward) : typeof(ResourceModel);
                var converter = serializer.Converters.FirstOrDefault(candidate => candidate.CanConvert(targetType));
                if (converter?.CanRead == true)
                    return token?.ToObject(targetType, serializer) as IResourceModel
                        ?? throw new JsonSerializationException("Invalid pending reward resource.");

                if (token is not JObject reward ||
                    reward[nameof(ResourceModel.Type)] is not JValue { Type: JTokenType.String } type ||
                    string.IsNullOrWhiteSpace((string)type) ||
                    reward[nameof(ResourceModel.Id)] is not JValue id ||
                    id.Type is not (JTokenType.String or JTokenType.Null) ||
                    !IsResourceAmount(reward[nameof(ResourceModel.Amount)]))
                    throw new JsonSerializationException("Invalid pending reward resource.");

                var amount = (float)reward[nameof(ResourceModel.Amount)];
                var options = reward[nameof(ChoiceReward.Options)];
                if (options == null)
                    return new ResourceModel((string)type, (string)id, amount);

                if (options is not JArray choices || (string)id != string.Empty || amount != 1)
                    throw new JsonSerializationException("Invalid pending reward choice.");

                return new ChoiceReward((string)type,
                    choices.Select(option => option.Type == JTokenType.Null ? null : ReadReward(option, serializer)));
            }

            private static bool IsDefaultChoice(JToken token) =>
                token is JObject reward &&
                reward[nameof(ChoiceReward.Options)] is JArray &&
                reward[nameof(ResourceModel.Type)] is JValue { Type: JTokenType.String } type &&
                !string.IsNullOrWhiteSpace((string)type) &&
                reward[nameof(ResourceModel.Id)] is JValue { Type: JTokenType.String } id &&
                (string)id == string.Empty &&
                reward[nameof(ResourceModel.Amount)] is JValue { Type: JTokenType.Integer or JTokenType.Float } amount &&
                (double)amount == 1;

            private static bool IsResourceAmount(JToken amount) =>
                amount?.Type is JTokenType.Integer or JTokenType.Float ||
                amount?.Type == JTokenType.String && (string)amount is "NaN" or "Infinity" or "-Infinity";
        }
    }
}
