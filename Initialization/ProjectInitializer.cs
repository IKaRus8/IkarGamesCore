using System;
using System.Linq;
using System.Runtime.ExceptionServices;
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
        private bool _isInitializing;

        /// <inheritdoc />
        public long AttemptId { get; private set; }

        /// <inheritdoc />
        public float Progress { get; private set; }

        /// <summary>Создаёт инициализатор с этапами запуска и общей шиной уведомлений.</summary>
        public ProjectInitializer(IEventBus eventBus, params InitializationStep[][] phases)
        {
            _eventBus = eventBus;
            _phases = phases;
        }

        /// <inheritdoc />
        public async UniTask InitializeAsync()
        {
            await UniTask.SwitchToMainThread();

            if (_isInitializing)
            {
                throw new InvalidOperationException("Project initialization is already running.");
            }

            _isInitializing = true;
            try
            {
                AttemptId++;
                await InitializePhasesAsync();
            }
            finally
            {
                _isInitializing = false;
            }
        }

        private async UniTask InitializePhasesAsync()
        {
            SetProgress(0f);
            var total = _phases.Sum(phase => phase.Length);
            var completed = 0;

            for (var index = 0; index < _phases.Length; index++)
            {
                ExceptionDispatchInfo requiredFailure = null;
                ExceptionDispatchInfo publicationFailure = null;
                var tasks = _phases[index].Select(async entry =>
                {
                    try
                    {
                        await using (UniTask.ReturnToMainThread())
                        {
                            await entry.Service.InitializeAsync();
                        }
                    }
                    catch (Exception e) when (entry.IsRequired)
                    {
                        requiredFailure ??= ExceptionDispatchInfo.Capture(e);
                    }
                    catch (Exception e)
                    {
                        try
                        {
                            CustomLogger.LogError($"❌ {entry.Service.GetType().Name} failed: {e}", this);
                        }
                        catch (Exception)
                        {
                            // Сбой журнала не должен прерывать инициализацию.
                        }
                    }
                    finally
                    {
                        completed++;
                        try
                        {
                            SetProgress((float)completed / total);
                        }
                        catch (Exception e)
                        {
                            publicationFailure ??= ExceptionDispatchInfo.Capture(e);
                        }
                    }
                });

                await UniTask.WhenAll(tasks);
                (requiredFailure ?? publicationFailure)?.Throw();

                CustomLogger.Log($"--- Phase {index + 1} completed ---", this);
            }

            SetProgress(1f);

            CustomLogger.Log("✅ All services initialized.", this);
        }

        private void SetProgress(float progress)
        {
            if (Progress == progress)
            {
                return;
            }

            Progress = progress;
            _eventBus.Publish(new InitializationProgressChanged(AttemptId, progress));
        }
    }
}
