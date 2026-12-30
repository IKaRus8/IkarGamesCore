using System.Collections.Generic;
using UnityEngine;

namespace Core.Saves
{
    internal sealed class SaveApplicationPauseReceiver : MonoBehaviour
    {
        private static SaveApplicationPauseReceiver _instance;
        private readonly List<SaveService> _services = new();

        internal static SaveApplicationPauseReceiver Register(SaveService service)
        {
            if (!_instance)
            {
                var host = new GameObject(nameof(SaveApplicationPauseReceiver));
                DontDestroyOnLoad(host);
                _instance = host.AddComponent<SaveApplicationPauseReceiver>();
            }

            if (!_instance._services.Contains(service))
                _instance._services.Add(service);
            return _instance;
        }

        internal void Unregister(SaveService service) => _services.Remove(service);

        private void OnApplicationPause(bool paused)
        {
            if (!paused)
                return;

            foreach (var service in _services.ToArray())
            {
                // Сериализация может завершить один сервис или создать другой во время записи.
                if (_services.Contains(service))
                    service.TryFlush();
            }
        }

        private void OnDestroy()
        {
            _services.Clear();
            if (ReferenceEquals(_instance, this))
                _instance = null;
        }
    }
}
