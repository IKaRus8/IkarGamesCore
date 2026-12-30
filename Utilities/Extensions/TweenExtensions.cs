using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;

namespace Core.Utilities.Extensions
{
    public static class TweenExtensions
    {
        public static async UniTask PlayUntilFinished(this Tween tween, CancellationToken token)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                tween.SetRecyclable(false).Play();
                await UniTask.WaitWhile(() => tween.IsActive() && !tween.IsComplete(),
                    cancellationToken: token, cancelImmediately: true);
                token.ThrowIfCancellationRequested();
            }
            finally
            {
                tween.Kill();
            }
        }
    }
}
