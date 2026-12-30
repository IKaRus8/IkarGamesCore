using System;

namespace Core.Utilities.Tools.Logger
{
    public static class CustomLogger
    {
        private static ILoggerService _service;

        /// <summary>Подключает реализацию журнала приложения.</summary>
        public static void SetService(ILoggerService service)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
        }

        public static void Log(string message, object sender = null) => _service?.Log(message, sender);

        public static void LogWarning(string message, object sender = null) => _service?.LogWarning(message, sender);

        public static void LogError(string message, object sender = null) => _service?.LogError(message, sender);

        public static void LogException(Exception exception) => _service?.LogException(exception);
    }
}
