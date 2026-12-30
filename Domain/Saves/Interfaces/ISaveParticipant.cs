namespace Core.Saves.Interfaces
{
    /// <summary>Владелец данных, которые можно изменить в общей операции сохранения.</summary>
    public interface ISaveParticipant
    {
        /// <summary>Проверяет, что все записи участника идут через переданное сохранение.</summary>
        bool Uses(ISaveService saves);
    }
}
