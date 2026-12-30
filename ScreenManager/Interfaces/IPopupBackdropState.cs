namespace Core.ScreenManager.Interfaces
{
    /// <summary>Состояние общей подложки под видимыми попапами.</summary>
    public interface IPopupBackdropState
    {
        /// <summary>Подложка активна от показа первого попапа до закрытия последнего.</summary>
        bool IsActive { get; }
    }
}
