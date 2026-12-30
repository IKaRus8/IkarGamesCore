using System;

namespace Core.Saves.Interfaces
{
    /// <summary>
    /// Читает, записывает и удаляет значения сохранений по строковым ключам.
    /// </summary>
    public interface ISaveService
    {
        internal const string InventoryKey = "save.inventory";

        /// <summary>
        /// Возвращает сохраненное значение или значение по умолчанию.
        /// </summary>
        T Get<T>(string key, T defaultValue = default);

        /// <summary>
        /// Ставит значение в очередь на сохранение.
        /// </summary>
        void Set<T>(string key, T value);

        /// <summary>
        /// Проверяет наличие значения в очереди или постоянном хранилище.
        /// </summary>
        bool Exists(string key);

        /// <summary>
        /// Удаляет значение из очереди и постоянного хранилища.
        /// </summary>
        void Delete(string key);

        /// <summary>
        /// Удаляет все значения из очереди и постоянного хранилища.
        /// Состояние систем в памяти не сбрасывается: после вызова сессию нужно перезапустить.
        /// </summary>
        void DeleteAll();

        /// <summary>
        /// Ставит синхронные изменения в одну группу для следующей записи.
        /// Запрос записи внутри операции откладывается до завершения пакета.
        /// </summary>
        void StageBatch(Action operation);

        /// <summary>
        /// Записывает ожидающие изменения одной заменой файла.
        /// Внутри группы или текущей записи новый проход откладывается.
        /// </summary>
        void Flush();
    }
}
