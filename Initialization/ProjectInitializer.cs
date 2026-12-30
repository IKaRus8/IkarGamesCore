using System;
using System.Linq;
using Core.Initialization.Interfaces;
using Core.Utilities.Tools.Logger;
using Cysharp.Threading.Tasks;
using UniRx;

namespace Core.Initialization
{
    public class ProjectInitializer : IProjectInitializer
    {
        private readonly InitializationStep[][] _phases;

        private readonly ReactiveProperty<float> _progress = new(0f);
        public IObservable<float> OnProgress => _progress; // read-only

        public ProjectInitializer(params InitializationStep[][] phases)
        {
            _phases = phases;
        }

        public async UniTask InitializeAsync()
        {
            var total = _phases.Sum(phase => phase.Length);
            var completed = 0;

            for (var index = 0; index < _phases.Length; index++)
            {
                var tasks = _phases[index].Select(async entry =>
                {
                    try
                    {
                        await entry.Service.InitializeAsync();
                    }
                    catch (Exception e) when (!entry.IsRequired)
                    {
                        CustomLogger.LogError($"❌ {entry.Service.GetType().Name} failed: {e}", this);
                    }
                    finally
                    {
                        completed++;
                        _progress.Value = (float)completed / total;
                    }
                });

                await UniTask.WhenAll(tasks);

                CustomLogger.Log($"--- Phase {index + 1} completed ---", this);
            }

            _progress.Value = 1f;

            CustomLogger.Log("✅ All services initialized.", this);
        }
    }
}
