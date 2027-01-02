using System;
using Core.Utilities.Tools.Logger;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Core.Analytics
{
    /// <summary>Выводит подготовленные события аналитики в журнал проекта.</summary>
    public sealed class DebugAnalyticsReceiver : IAnalyticsReceiver
    {
        private readonly ILoggerService _logger;

        /// <summary>Подключает журнал для отладочного вывода.</summary>
        /// <param name="logger">Журнал, который принимает имена и разрешённые поля событий.</param>
        public DebugAnalyticsReceiver(ILoggerService logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <inheritdoc />
        public void Receive(AnalyticsEvent data)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));

            var properties = new JObject();
            foreach (var property in data.Properties)
                properties[property.Key] = new JValue(property.Value);

            var message = new JObject { ["name"] = data.Name, ["properties"] = properties };
            _logger.Log(message.ToString(Formatting.None), this);
        }
    }
}
