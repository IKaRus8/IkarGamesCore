using System;
using System.Collections.Generic;
using System.IO;
using Core.Currencies;
using Core.Events;
using Core.Purchase;
using Core.ResourceLoader;
using Core.ResourceLoader.Interfaces;
using Core.Rewards;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace IkarGames.Samples.Economy
{
    /// <summary>Открывает автономный пример покупки и отложенного выбора награды.</summary>
    public sealed class EconomyWindow : EditorWindow
    {
        private EconomyProfile _profile;
        private ILifetime _lifetime;
        private Label _balance;
        private Button _buy;
        private Label _pendingTitle;
        private ScrollView _pending;
        private HelpBox _status;
        private Button _retrySave;
        private string _message;
        private HelpBoxMessageType _messageType;

        private static string ProfilePath =>
            Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "IkarGamesCore",
                "Samples", "Economy", "profile.json"));

        [MenuItem("Tools/IkarGames Core/Economy")]
        private static void Open() => GetWindow<EconomyWindow>("Economy");

        private void CreateGUI()
        {
            ReleaseProfile();
            BuildView();

            try
            {
                _profile = new EconomyProfile(ProfilePath);
                _lifetime = new Lifetime();

                RenderBalance(_profile.Balance);
                RenderPendingRewards(_profile.ReadPendingRewards());
                _profile.Events.Subscribe<CurrencyBalanceChanged>(OnBalanceChanged, _lifetime);
                _profile.Events.Subscribe<EconomyProfile.PendingRewardsChanged>(
                    _ => RenderPendingRewards(_profile.ReadPendingRewards()), _lifetime);

                RenderStatus();
            }
            catch (Exception error)
            {
                ReleaseProfile();
                ShowResult($"Could not open the sample profile. {error.Message}", HelpBoxMessageType.Error);
            }
        }

        private void BuildView()
        {
            minSize = new Vector2(310, 260);

            var root = rootVisualElement;
            root.Clear();
            root.style.paddingLeft = 16;
            root.style.paddingRight = 16;
            root.style.paddingTop = 14;
            root.style.paddingBottom = 14;

            var toolbar = new VisualElement();
            toolbar.style.flexDirection = FlexDirection.Row;
            toolbar.style.alignItems = Align.Center;
            toolbar.style.justifyContent = Justify.SpaceBetween;
            toolbar.style.marginBottom = 16;

            var wallet = new VisualElement();
            wallet.Add(new Label("Balance"));
            _balance = new Label("—") { name = "economy-balance" };
            _balance.style.fontSize = 24;
            _balance.style.unityFontStyleAndWeight = FontStyle.Bold;
            wallet.Add(_balance);
            toolbar.Add(wallet);

            _buy = new Button(Buy) { name = "economy-buy", text = $"Buy ({EconomyProfile.Price} coins)" };
            _buy.style.minHeight = 28;
            toolbar.Add(_buy);
            root.Add(toolbar);

            _pendingTitle = new Label("Pending rewards") { name = "economy-pending-title" };
            _pendingTitle.style.unityFontStyleAndWeight = FontStyle.Bold;
            _pendingTitle.style.marginBottom = 4;
            root.Add(_pendingTitle);

            _pending = new ScrollView { name = "economy-pending" };
            _pending.style.flexGrow = 1;
            root.Add(_pending);

            _status = new HelpBox { name = "economy-status" };
            root.Add(_status);

            _retrySave = new Button(RetrySave) { name = "economy-retry-save", text = "Retry save" };
            _retrySave.style.alignSelf = Align.FlexStart;
            root.Add(_retrySave);

            _message = string.Empty;
        }

        private void Buy()
        {
            var result = _profile.Buy();
            if (result.IsSuccess)
                ShowResult("Purchase accepted. Choose a reward from the queue.", HelpBoxMessageType.Info);
            else if (result.Reason == PurchaseResultReason.NotEnoughResources)
                ShowResult($"You need {EconomyProfile.Price} coins to buy this reward.", HelpBoxMessageType.Warning);
            else
                ShowResult($"Purchase declined ({result.Reason}).", HelpBoxMessageType.Error);
        }

        private void Claim(string claimId, int optionIndex)
        {
            if (_profile.TryClaimReward(claimId, optionIndex))
                ShowResult("Reward claimed.", HelpBoxMessageType.Info);
            else
                ShowResult("This choice is unavailable or has already been claimed.", HelpBoxMessageType.Warning);
        }

        private void RetrySave()
        {
            if (_profile.TrySave())
                ShowResult("Profile saved.", HelpBoxMessageType.Info);
            else
                RenderStatus();
        }

        private void OnBalanceChanged(CurrencyBalanceChanged change)
        {
            if (change.CurrencyId == EconomyProfile.CoinId)
                RenderBalance(_profile.Balance);
        }

        private void RenderBalance(float balance) => _balance.text = $"{balance:0.##} coins";

        private void RenderPendingRewards(IReadOnlyList<PendingReward> rewards)
        {
            _pending.Clear();
            _pendingTitle.text = $"Pending rewards ({rewards.Count})";
            if (rewards.Count == 0)
            {
                _pending.Add(new Label("No rewards to claim."));
                return;
            }

            foreach (var entry in rewards)
            {
                if (entry.Reward is not ChoiceReward choice)
                {
                    _pending.Add(new Label("Unsupported reward in the sample profile."));
                    continue;
                }

                var group = new VisualElement();
                group.style.flexDirection = FlexDirection.Row;
                group.style.flexWrap = Wrap.Wrap;
                group.style.marginBottom = 6;
                group.tooltip = $"Claim ID {entry.Id}";

                for (var index = 0; index < choice.Options.Count; index++)
                {
                    var optionIndex = index;
                    var option = choice.Options[index];
                    var button = new Button(() => Claim(entry.Id, optionIndex))
                    {
                        name = $"economy-choice-{index}",
                        text = option == null ? "Unavailable choice" : $"Choose +{option.Amount:0.##} coins"
                    };
                    button.SetEnabled(option != null);
                    group.Add(button);
                }

                _pending.Add(group);
            }
        }

        private void ShowResult(string message, HelpBoxMessageType type)
        {
            _message = message;
            _messageType = type;
            RenderStatus();
        }

        private void RenderStatus()
        {
            var saveError = _profile?.SaveError;
            var canUseProfile = _profile != null && saveError == null;
            _buy.SetEnabled(canUseProfile);
            _pending.SetEnabled(canUseProfile);
            _retrySave.style.display = saveError == null ? DisplayStyle.None : DisplayStyle.Flex;

            if (saveError != null)
            {
                var error = $"Could not save the sample profile. Retry save to keep the current balance and queue. {saveError}";
                _status.text = string.IsNullOrEmpty(_message) ? error : $"{_message}\n{error}";
                _status.messageType = HelpBoxMessageType.Error;
            }
            else
            {
                _status.text = _message;
                _status.messageType = _messageType;
            }

            _status.style.display = string.IsNullOrEmpty(_status.text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void OnDisable() => ReleaseProfile();

        private void ReleaseProfile()
        {
            _lifetime?.Dispose();
            _lifetime = null;

            if (_profile == null)
                return;

            if (_profile.SaveError != null && !_profile.TrySave())
                Debug.LogWarning($"Economy sample could not save its profile at '{ProfilePath}'. {_profile.SaveError}");

            _profile.Dispose();
            _profile = null;
        }
    }
}
