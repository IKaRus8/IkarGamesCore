using System;
using UnityEngine;

namespace Core.Audio
{
    internal sealed class AudioServiceUpdate : MonoBehaviour
    {
        internal Action<float> AdvanceFade;
        internal Action Release;

        private void Update() => AdvanceFade?.Invoke(Time.unscaledDeltaTime);

        private void OnDestroy() => Release?.Invoke();
    }
}
