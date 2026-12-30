using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Core.Saves;
using Core.Saves.Interfaces;
using Core.Utilities.Tools.Logger;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Zenject;
using Object = UnityEngine.Object;

namespace Core.Tests.EditMode
{
    public sealed class SaveLifecycleTests
    {
        [UnityTest]
        public IEnumerator RealtimeAutosaveRetriesAfterWriteAndLoggerFailuresAndStopsAfterDispose()
        {
            yield return new EnterPlayMode();

            using var directory = new TemporarySaveDirectory();
            var directPath = directory.GetPath("direct.json");
            var injectedPath = directory.GetPath("injected.json");
            var previousTimeScale = Time.timeScale;
            var loggerField = typeof(CustomLogger).GetField("_service", BindingFlags.Static | BindingFlags.NonPublic);
            var previousLogger = loggerField.GetValue(null);
            var logger = new FailingLogger();
            try
            {
                Time.timeScale = 0;
                CustomLogger.SetService(logger);
                var started = Time.realtimeSinceStartupAsDouble;
                using var direct = new SaveService(directPath);
                var container = InstallSaves(injectedPath);
                using var owner = container.Resolve<IDisposable>();
                var injected = container.Resolve<ISaveService>();

                var blockedWrite = Directory.CreateDirectory(directPath + ".tmp");
                try
                {
                    direct.Set("progress", 11);
                    injected.Set("progress", 22);
                    while ((!File.Exists(injectedPath) || logger.Errors == 0) &&
                           Time.realtimeSinceStartupAsDouble < started + 5)
                    {
                        yield return null;
                    }

                    Assert.That(Time.realtimeSinceStartupAsDouble - started, Is.GreaterThanOrEqualTo(2.8d));
                    Assert.That(logger.Errors, Is.EqualTo(1));
                    Assert.That(File.Exists(directPath), Is.False);
                    Assert.That(ReadProgress(injectedPath), Is.EqualTo(22));
                }
                finally
                {
                    blockedWrite.Delete();
                }

                injected.Set("progress", 23);
                while (!File.Exists(directPath) && Time.realtimeSinceStartupAsDouble < started + 9)
                    yield return null;

                Assert.That(Time.realtimeSinceStartupAsDouble - logger.FirstError, Is.GreaterThanOrEqualTo(2.8d));
                Assert.That(ReadProgress(directPath), Is.EqualTo(11));
                while (ReadProgress(injectedPath) != 23 && Time.realtimeSinceStartupAsDouble < started + 9)
                    yield return null;

                Assert.That(ReadProgress(injectedPath), Is.EqualTo(23));
                direct.Set("progress", 12);
                injected.Set("progress", 24);
                direct.Dispose();
                owner.Dispose();
                Assert.That(ReadProgress(directPath), Is.EqualTo(12));
                Assert.That(ReadProgress(injectedPath), Is.EqualTo(24));

                direct.Set("progress", 13);
                injected.Set("progress", 25);
                var disposedAt = Time.realtimeSinceStartupAsDouble;
                while (Time.realtimeSinceStartupAsDouble < disposedAt + 3.2d)
                    yield return null;

                Assert.That(Time.timeScale, Is.Zero);
                Assert.That(ReadProgress(directPath), Is.EqualTo(12));
                Assert.That(ReadProgress(injectedPath), Is.EqualTo(24));
                Assert.That(logger.Errors, Is.EqualTo(1));
            }
            finally
            {
                loggerField.SetValue(null, previousLogger);
                Time.timeScale = previousTimeScale;
            }
        }

        [UnityTest]
        public IEnumerator SharedPauseReceiverFlushesEachLiveSaveOnceAndSurvivesOwnerReplacement()
        {
            yield return new EnterPlayMode();

            using var directory = new TemporarySaveDirectory();
            var directPath = directory.GetPath("direct.json");
            var injectedPath = directory.GetPath("injected.json");
            var replacementPath = directory.GetPath("replacement.json");
            var finalPath = directory.GetPath("final.json");
            var originalScene = SceneManager.GetActiveScene();
            var otherScene = SceneManager.CreateScene(nameof(SharedPauseReceiverFlushesEachLiveSaveOnceAndSurvivesOwnerReplacement));
            SaveService replacement = null;
            try
            {
                using var direct = new SaveService(directPath);
                var receiver = FindPauseReceiver();
                Assert.That(receiver.gameObject.scene, Is.Not.EqualTo(originalScene));
                Assert.That(SceneManager.SetActiveScene(otherScene), Is.True);

                var container = InstallSaves(injectedPath);
                using var owner = container.Resolve<IDisposable>();
                var injected = container.Resolve<ISaveService>();
                Assert.That(owner, Is.SameAs(injected));
                Assert.That(FindPauseReceiver(), Is.SameAs(receiver));

                direct.Set("progress", 11);
                injected.Set("progress", 21);
                direct.Set("probe", new SaveProbe(() => direct.Set("progress", 12)));
                injected.Set("probe", new SaveProbe(() => injected.Set("progress", 22)));
                receiver.SendMessage("OnApplicationPause", false);
                Assert.That(File.Exists(directPath), Is.False);
                Assert.That(File.Exists(injectedPath), Is.False);

                receiver.SendMessage("OnApplicationPause", true);
                Assert.That(ReadProgress(directPath), Is.EqualTo(11));
                Assert.That(ReadProgress(injectedPath), Is.EqualTo(21));

                receiver.SendMessage("OnApplicationPause", true);
                Assert.That(ReadProgress(directPath), Is.EqualTo(12));
                Assert.That(ReadProgress(injectedPath), Is.EqualTo(22));

                injected.Set("progress", 23);
                direct.Set("probe", new SaveProbe(() =>
                {
                    owner.Dispose();
                    injected.Set("progress", 24);
                    replacement = new SaveService(replacementPath);
                    replacement.Set("progress", 31);
                }));
                receiver.SendMessage("OnApplicationPause", true);
                Assert.That(ReadProgress(injectedPath), Is.EqualTo(23));
                Assert.That(replacement, Is.Not.Null);
                Assert.That(File.Exists(replacementPath), Is.False);
                Assert.That(FindPauseReceiver(), Is.SameAs(receiver));

                receiver.SendMessage("OnApplicationPause", true);
                Assert.That(ReadProgress(replacementPath), Is.EqualTo(31));
                Assert.That(ReadProgress(injectedPath), Is.EqualTo(23));

                direct.Set("progress", 13);
                direct.Dispose();
                replacement.Dispose();
                Assert.That(ReadProgress(directPath), Is.EqualTo(13));
                direct.Set("progress", 14);
                replacement.Set("progress", 32);

                using var final = new SaveService(finalPath);
                final.Set("progress", 41);
                Assert.That(FindPauseReceiver(), Is.SameAs(receiver));
                receiver.SendMessage("OnApplicationPause", true);
                Assert.That(ReadProgress(finalPath), Is.EqualTo(41));
                Assert.That(ReadProgress(directPath), Is.EqualTo(13));
                Assert.That(ReadProgress(replacementPath), Is.EqualTo(31));
            }
            finally
            {
                replacement?.Dispose();
                SceneManager.SetActiveScene(originalScene);
                SceneManager.UnloadSceneAsync(otherScene);
            }
        }

        [Test]
        public void DisposeReportsFinalWriteFailureAndDoesNotRetry()
        {
            using var directory = new TemporarySaveDirectory();
            var path = directory.GetPath("save.json");
            using var saves = new SaveService(path);
            saves.Set("progress", 17);
            var blockedWrite = Directory.CreateDirectory(path + ".tmp");
            try
            {
                var error = Assert.Catch<Exception>(saves.Dispose);
                Assert.That(error, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
                Assert.That(File.Exists(path), Is.False);
            }
            finally
            {
                blockedWrite.Delete();
            }

            saves.Dispose();
            Assert.That(File.Exists(path), Is.False);

            saves.Flush();
            Assert.That(ReadProgress(path), Is.EqualTo(17));
        }

        [UnityTearDown]
        public IEnumerator RestoreEditMode()
        {
            if (Application.isPlaying)
                yield return new ExitPlayMode();
        }

        private static DiContainer InstallSaves(string path)
        {
            var container = new DiContainer();
            container.BindInstance(path).WithId(SaveService.FilePathId);
            SavesInstaller.Install(container);
            return container;
        }

        private static MonoBehaviour FindPauseReceiver()
        {
            var receivers = Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(behaviour => behaviour.GetType().FullName == "Core.Saves.SaveApplicationPauseReceiver")
                .ToArray();
            Assert.That(receivers, Has.Length.EqualTo(1));
            return receivers[0];
        }

        private static int ReadProgress(string path) => new JsonSaveStore(path).Get("progress", -1);

        private sealed class TemporarySaveDirectory : IDisposable
        {
            private readonly string _path = Directory.CreateDirectory(
                Path.Combine(Path.GetTempPath(), $"Core.SaveLifecycle.{Guid.NewGuid():N}")).FullName;

            public string GetPath(string name) => Path.Combine(_path, name);

            public void Dispose() => Directory.Delete(_path, recursive: true);
        }

        private sealed class SaveProbe
        {
            private readonly Action _onSerializing;

            public SaveProbe(Action onSerializing) => _onSerializing = onSerializing;

            public bool Saved => true;

            [OnSerializing]
            private void OnSerializing(StreamingContext context) => _onSerializing();
        }

        private sealed class FailingLogger : ILoggerService
        {
            public int Errors { get; private set; }
            public double FirstError { get; private set; }

            public void Log(string message, object sender = null) { }
            public void LogWarning(string message, object sender = null) { }

            public void LogError(string message, object sender = null)
            {
                if (Errors++ == 0)
                    FirstError = Time.realtimeSinceStartupAsDouble;
                throw new InvalidOperationException("Test logger failed.");
            }

            public void LogException(Exception exception) => throw exception;
        }
    }
}
