using Core.Initialization.Interfaces;

namespace Core.Initialization
{
    /// <summary>Один сервис в явно заданной группе запуска.</summary>
    public readonly struct InitializationStep
    {
        /// <summary>Сервис, который нужно подготовить.</summary>
        public IInitializableAsync Service { get; }

        /// <summary>Если true, ошибка сервиса прерывает запуск.</summary>
        public bool IsRequired { get; }

        /// <summary>Создаёт шаг и определяет, прерывает ли его ошибка запуск.</summary>
        public InitializationStep(IInitializableAsync service, bool isRequired = false)
        {
            Service = service;
            IsRequired = isRequired;
        }
    }
}
