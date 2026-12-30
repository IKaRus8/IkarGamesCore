using System;
using System.Collections.Generic;
using Core.Saves.Interfaces;
using Core.Utilities.Tools.Logger;

namespace Core.Saves
{
    /// <summary>Координирует синхронную транзакцию для реализации ISaveService.</summary>
    public sealed class SaveTransaction
    {
        /// <summary>Хранилище готовит изменения или уведомляет о принятых изменениях.</summary>
        public bool IsRunning { get; private set; }

        /// <summary>
        /// Выполняет операцию в изоляции хранилища. isolate синхронно вызывает переданную операцию один раз,
        /// подтверждает её записи только при true и возвращает результат после принятия или отката.
        /// </summary>
        public bool TryStage(ISaveService saves, Func<ISaveTransaction, bool> prepare, Func<Func<bool>, bool> isolate)
        {
            if (IsRunning)
                throw new InvalidOperationException("Cannot prepare changes during an active save transaction.");
            if (saves == null)
                throw new ArgumentNullException(nameof(saves));
            if (prepare == null)
                throw new ArgumentNullException(nameof(prepare));
            if (isolate == null)
                throw new ArgumentNullException(nameof(isolate));

            IsRunning = true;
            try
            {
                IReadOnlyList<Change> changes = null;
                var started = false;
                bool Prepare()
                {
                    if (started)
                        throw new InvalidOperationException("Cannot prepare the same transaction more than once.");
                    started = true;

                    var token = new Token(saves);
                    try
                    {
                        if (!prepare(token))
                            return false;
                    }
                    finally
                    {
                        changes = token.Close();
                    }

                    foreach (var change in changes)
                        if (!change.Stage())
                            return false;

                    return true;
                }

                if (!isolate(Prepare))
                    return false;

                foreach (var change in changes)
                {
                    try { change.OnAccepted(); }
                    catch (Exception error) { change.UpdateError = error; }
                }

                foreach (var change in changes)
                {
                    if (change.UpdateError != null)
                    {
                        ReportAcceptedError("an in-memory update failed", change.UpdateError);
                        continue;
                    }

                    try { change.Notify(ReportNotificationError); }
                    catch (Exception error) { ReportNotificationError(error); }
                }

                return true;
            }
            finally
            {
                IsRunning = false;
            }
        }

        private static void ReportNotificationError(Exception error) =>
            ReportAcceptedError("a notification failed", error);

        private static void ReportAcceptedError(string message, Exception error)
        {
            try { CustomLogger.LogError($"Save transaction was accepted but {message}. {error}"); }
            catch (Exception)
            {
                // Ошибка журнала не прерывает доставку подтверждённых изменений.
            }
        }

        private sealed class Token : ISaveTransaction
        {
            private ISaveService _saves;
            private List<Change> _changes = new();
            private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

            internal Token(ISaveService saves) => _saves = saves;

            public bool IsActiveFor(ISaveService saves) => _saves != null && ReferenceEquals(_saves, saves);

            public bool TryStage(string key, Func<bool> stage, Action onAccepted, Action<Action<Exception>> notify)
            {
                if (_saves == null)
                    return false;
                if (string.IsNullOrEmpty(key))
                    throw new ArgumentException("A save key is required.", nameof(key));
                if (stage == null)
                    throw new ArgumentNullException(nameof(stage));
                if (onAccepted == null)
                    throw new ArgumentNullException(nameof(onAccepted));
                if (notify == null)
                    throw new ArgumentNullException(nameof(notify));
                if (!_keys.Add(key))
                    return false;

                _changes.Add(new Change(stage, onAccepted, notify));
                return true;
            }

            internal IReadOnlyList<Change> Close()
            {
                var changes = _changes;
                _saves = null;
                _changes = null;
                _keys.Clear();
                return changes;
            }
        }

        private sealed class Change
        {
            internal readonly Func<bool> Stage;
            internal readonly Action OnAccepted;
            internal readonly Action<Action<Exception>> Notify;
            internal Exception UpdateError;

            internal Change(Func<bool> stage, Action onAccepted, Action<Action<Exception>> notify)
            {
                Stage = stage;
                OnAccepted = onAccepted;
                Notify = notify;
            }
        }
    }
}
