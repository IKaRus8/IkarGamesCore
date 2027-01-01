using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.UIElements;
using Zenject;

namespace Core.ScreenManager.Interfaces
{
    /// <summary>Вид представления в истории навигации.</summary>
    public enum ScreenKind
    {
        /// <summary>Полноэкранное представление.</summary>
        Window,
        /// <summary>Представление поверх текущего окна.</summary>
        Popup
    }

    /// <summary>Связывает идентификатор, адрес ресурса, контракт view и вид представления.</summary>
    public sealed class ScreenDefinition<T> where T : IBaseScreen
    {
        /// <summary>Создаёт описание. По умолчанию идентификатор совпадает с адресом.</summary>
        public ScreenDefinition(string address, ScreenKind kind = ScreenKind.Window, string id = null)
        {
            Id = id ?? address;
            Address = address;
            Kind = kind;
        }

        /// <summary>Уникальный идентификатор записи истории.</summary>
        public string Id { get; }

        /// <summary>Адрес префаба в Addressables.</summary>
        public string Address { get; }

        /// <summary>Вид представления.</summary>
        public ScreenKind Kind { get; }
    }

    /// <summary>Состояние одного представления в истории навигации.</summary>
    public readonly struct ScreenSnapshot
    {
        /// <summary>Фиксирует состояние записи истории в момент запроса.</summary>
        public ScreenSnapshot(string id, ScreenKind kind, bool isVisible, bool acceptsInput)
        {
            Id = id;
            Kind = kind;
            IsVisible = isVisible;
            AcceptsInput = acceptsInput;
        }

        /// <summary>Идентификатор записи истории.</summary>
        public string Id { get; }

        /// <summary>Вид представления.</summary>
        public ScreenKind Kind { get; }

        /// <summary>Присутствует ли представление на экране.</summary>
        public bool IsVisible { get; }

        /// <summary>Получает ли представление пользовательский ввод.</summary>
        public bool AcceptsInput { get; }
    }

    /// <summary>Управляет историей окон и попапов в главном потоке Unity.</summary>
    public interface IScreenManager
    {
        /// <summary>Открывает представление и возвращает его. Для уже занятого идентификатора возвращает default.</summary>
        /// <remarks>Сброс истории или смена контейнера во время показа возвращает default.</remarks>
        UniTask<T> ShowAsync<T>(
            ScreenDefinition<T> definition,
            CancellationToken token = default,
            IInstantiator instantiator = null) where T : IBaseScreen;

        /// <summary>Ждёт пустой истории и открывает представление. Для уже занятого идентификатора возвращает default.</summary>
        /// <remarks>Запрос, снятый при очистке истории или смене контейнера, возвращает default.</remarks>
        UniTask<T> EnqueueAsync<T>(ScreenDefinition<T> definition, CancellationToken token = default) where T : IBaseScreen;

        /// <summary>Закрывает указанное представление и сообщает, было ли оно в истории.</summary>
        bool Close(IBaseScreen view);

        /// <summary>Закрывает верхний слой и сообщает, был ли переход.</summary>
        bool Back();

        /// <summary>Закрывает историю и отменяет ожидающие показы.</summary>
        void CloseAll();

        /// <summary>Блокирует пользовательский ввод на сцене и в окнах до освобождения возвращённого объекта.</summary>
        /// <remarks>Блокировки складываются и действуют после закрытия истории. Вызывается при зарегистрированном контейнере.</remarks>
        IDisposable AcquireInputBlock();

        /// <summary>Подключает корень UI Toolkit сцены к общей блокировке ввода.</summary>
        /// <remarks>Освободите регистрацию при отключении представления. Каждый корень подключается одним владельцем.</remarks>
        IDisposable RegisterSceneInputRoot(VisualElement root);

        /// <summary>Возвращает снимок истории снизу вверх, включая скрытые окна.</summary>
        IReadOnlyList<ScreenSnapshot> GetSnapshot();
    }
}
