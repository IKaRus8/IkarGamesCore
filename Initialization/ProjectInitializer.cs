using System;
using System.Linq;
using Core.Events.Interfaces;
using Core.Initialization.Interfaces;
using Core.Utilities.Tools.Logger;
using Cysharp.Threading.Tasks;

namespace Core.Initialization
{
    public class ProjectInitializer : IProjectInitializer
    {
        private readonly InitializationStep[][] _phases;
        private readonly IEventBus _eventBus;

        /// <inheritdoc />
        public Guid OwnerId { get; } = Guid.NewGuid();

        /// <inheritdoc />
        public long AttemptId { get; private set; }

        /// <inheritdoc />
        public float Progress { get; private set; }

        /// <summary>Создаёт инициализатор с этапами запуска и общей шиной уведомлений.</summary>
        public ProjectInitializer(IEventBus eventBus, params InitializationStep[][] phases)
        {
            _eventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
            _phases = phases;
        }

        /// <inheritdoc />
        public async UniTask InitializeAsync()
        {
            await UniTask.SwitchToMainThread();

            var attemptId = ++AttemptId;
            SetProgress(attemptId, 0f);
            var total = _phases.Sum(phase => phase.Length);
            var completed = 0;

            for (var index = 0; index < _phases.Length; index++)
            {
                var tasks = _phases[index].Select(async entry =>
                {
                    try
                    {
                        await using (UniTask.ReturnToMainThread())
                        {
                            await entry.Service.InitializeAsync();
                        }
                    }
                    catch (Exception e) when (!entry.IsRequired)
                    {
                        CustomLogger.LogError($"❌ {entry.Service.GetType().Name} failed: {e}", this);
                    }
                    finally
                    {
                        completed++;
                        SetProgress(attemptId, (float)completed / total);
                    }
                });

                await UniTask.WhenAll(tasks);

                CustomLogger.Log($"--- Phase {index + 1} completed ---", this);
            }

            SetProgress(attemptId, 1f);

            CustomLogger.Log("✅ All services initialized.", this);
        }

        private void SetProgress(long attemptId, float progress)
        {
            if (attemptId != AttemptId || Progress == progress)
            {
                return;
            }

            Progress = progress;
            _eventBus.Publish(new InitializationProgressChanged(OwnerId, attemptId, progress));
        }
    }
}
