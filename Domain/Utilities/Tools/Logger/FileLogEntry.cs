using System;

namespace Core.Utilities.Tools.Logger
{
    /// <summary>Уровень сообщения для выбора сохраняемых диагностических полей.</summary>
    public enum FileLogLevel
    {
        /// <summary>Обычное сообщение.</summary>
        Info,
        /// <summary>Предупреждение.</summary>
        Warning,
        /// <summary>Ошибка.</summary>
        Error,
        /// <summary>Исключение.</summary>
        Exception
    }

    /// <summary>Исходный вызов журнала, доступный фильтру файловой записи.</summary>
    public readonly struct FileLogEntry
    {
        /// <summary>Уровень сообщения.</summary>
        public FileLogLevel Level { get; }

        /// <summary>Исходный текст, если вызов содержал сообщение.</summary>
        public string Message { get; }

        /// <summary>Отправитель, если он был указан.</summary>
        public object Sender { get; }

        /// <summary>Исходное исключение для вызова <see cref="ILoggerService.LogException"/>.</summary>
        public Exception Exception { get; }

        internal FileLogEntry(FileLogLevel level, string message, object sender, Exception exception)
        {
            Level = level;
            Message = message;
            Sender = sender;
            Exception = exception;
        }
    }
}
