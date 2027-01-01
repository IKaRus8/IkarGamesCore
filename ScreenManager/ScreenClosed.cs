using Core.ScreenManager.Interfaces;

namespace Core.ScreenManager
{
    /// <summary>Сообщение о закрытии представления после обновления истории и слоёв.</summary>
    public readonly struct ScreenClosed
    {
        internal ScreenClosed(string id, ScreenKind kind)
        {
            Id = id;
            Kind = kind;
        }

        /// <summary>Идентификатор определения закрытого представления.</summary>
        public string Id { get; }

        /// <summary>Вид закрытого представления.</summary>
        public ScreenKind Kind { get; }
    }
}
