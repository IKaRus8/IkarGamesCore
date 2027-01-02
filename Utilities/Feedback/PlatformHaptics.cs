#if UNITY_ANDROID && !UNITY_EDITOR && CORE_ANDROID_JNI
using UnityEngine;
using UnityEngine.Android;
#elif UNITY_IOS && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Core.Utilities.Feedback
{
    /// <summary>Воспроизводит тактильные сигналы через системные средства Android и iOS.</summary>
    public sealed class PlatformHaptics
    {
        /// <summary>
        /// Передаёт сигнал платформе с учётом поддержки устройства и системных настроек.
        /// В Editor, на других платформах и на Android без Android JNI вызов пропускается.
        /// </summary>
        public void Play(HapticCue cue)
        {
#if UNITY_ANDROID && !UNITY_EDITOR && CORE_ANDROID_JNI
            try
            {
                AndroidApplication.InvokeOnUIThread(() => PlayAndroid(cue));
            }
            catch (AndroidJavaException)
            {
                // Системный интерфейс Android недоступен.
            }
#elif UNITY_IOS && !UNITY_EDITOR
            IkarGamesCorePlayHaptic((int)cue);
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR && CORE_ANDROID_JNI
        private static void PlayAndroid(HapticCue cue)
        {
            // android.view.HapticFeedbackConstants
            const int longPress = 0;
            const int virtualKey = 1;
            const int keyboardTap = 3;
            const int contextClick = 6;
            const int confirm = 16;
            const int reject = 17;

            try
            {
                using var window = AndroidApplication.currentActivity?.Call<AndroidJavaObject>("getWindow");
                using var view = window?.Call<AndroidJavaObject>("getDecorView");
                if (view == null)
                    return;

                var effect = cue switch
                {
                    HapticCue.Selection => keyboardTap,
                    HapticCue.Impact => longPress,
                    HapticCue.Success => SupportsConfirmation() ? confirm : virtualKey,
                    HapticCue.Error => SupportsConfirmation() ? reject : contextClick,
                    _ => -1
                };
                if (effect >= 0)
                    view.Call<bool>("performHapticFeedback", effect);
            }
            catch (AndroidJavaException)
            {
                // Окно или системный отклик могут быть недоступны при смене состояния Activity.
            }
        }

        private static bool SupportsConfirmation()
        {
            using var version = new AndroidJavaClass("android.os.Build$VERSION");
            return version.GetStatic<int>("SDK_INT") >= 30;
        }
#elif UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void IkarGamesCorePlayHaptic(int cue);
#endif
    }
}
