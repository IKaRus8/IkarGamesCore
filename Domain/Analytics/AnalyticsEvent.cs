using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Core.Analytics
{
    /// <summary>Событие аналитики со схемой и полями, выбранными потребителем.</summary>
    public sealed class AnalyticsEvent
    {
        /// <summary>Имя события в схеме проекта.</summary>
        public string Name { get; }

        /// <summary>Копия полей, разрешённых для передачи получателю.</summary>
        public IReadOnlyDictionary<string, string> Properties { get; }

        /// <summary>Создаёт событие и копирует переданные поля.</summary>
        /// <param name="name">Непустое имя события.</param>
        /// <param name="properties">Поля события. Допускается пустой набор.</param>
        /// <exception cref="ArgumentException">Имя отсутствует или состоит из пробелов.</exception>
        public AnalyticsEvent(string name, IReadOnlyDictionary<string, string> properties = null)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("An analytics event name is required.", nameof(name));

            Name = name;
            var snapshot = new Dictionary<string, string>(StringComparer.Ordinal);
            if (properties != null)
            {
                foreach (var property in properties)
                    snapshot.Add(property.Key, property.Value);
            }

            Properties = new ReadOnlyDictionary<string, string>(snapshot);
        }
    }
}
