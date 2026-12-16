using Eldoria.Network;
using UnityEngine;
using UnityEngine.UI;

namespace Eldoria.UI
{
    /// <summary>
    /// UI panel for The Great Ashfall seasonal reset: shows 100:1 Ember->Sparks preview,
    /// Legacy Mastery progress, and confirmation dialog before executing reset.
    /// </summary>
    public sealed class SeasonalResetPanelUI : MonoBehaviour
    {
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private GameObject confirmRoot;
        [SerializeField] private Text summaryText;
        [SerializeField] private Text resultText;

        [SerializeField] private SeasonalResetManager resetManager;
        [SerializeField] private NetworkPlayerAvatar playerAvatar;

        public void Configure(
            GameObject root,
            GameObject confirmDialog,
            Text summary,
            Text result,
            SeasonalResetManager manager,
            NetworkPlayerAvatar avatar)
        {
            panelRoot = root;
            confirmRoot = confirmDialog;
            summaryText = summary;
            resultText = result;
            resetManager = manager;
            playerAvatar = avatar;
        }

        private void OnEnable()
        {
            M3EventBus.PlayerVitalsUpdated += HandleVitals;
        }

        private void OnDisable()
        {
            M3EventBus.PlayerVitalsUpdated -= HandleVitals;
        }

        private void Start()
        {
            if (panelRoot != null) panelRoot.SetActive(false);
            if (confirmRoot != null) confirmRoot.SetActive(false);
            RefreshSummary();
        }

        public void Open()
        {
            if (panelRoot != null) panelRoot.SetActive(true);
            if (confirmRoot != null) confirmRoot.SetActive(false);
            RefreshSummary();
        }

        public void Close()
        {
            if (confirmRoot != null) confirmRoot.SetActive(false);
            if (panelRoot != null) panelRoot.SetActive(false);
        }

        public void RequestTriggerReset()
        {
            if (confirmRoot != null)
                confirmRoot.SetActive(true);
            else
                ConfirmTriggerReset();
        }

        public void CancelTriggerReset()
        {
            if (confirmRoot != null)
                confirmRoot.SetActive(false);
        }

        public void ConfirmTriggerReset()
        {
            if (confirmRoot != null)
                confirmRoot.SetActive(false);

            if (resetManager == null)
                return;

            resetManager.TriggerAshfallReset(playerAvatar, out int sparksEarned);
            if (resultText != null)
                resultText.text = $"Season Ascended  ·  +{sparksEarned} Ember Sparks  ·  Mastery Lv.{resetManager.LegacyMasteryLevel}";

            RefreshSummary();
        }

        private void HandleVitals(PlayerVitalsSnapshot _) => RefreshSummary();

        private void RefreshSummary()
        {
            if (summaryText == null || resetManager == null)
                return;

            int unstable = playerAvatar != null ? playerAvatar.UnbankedEmber : 0;
            int previewSparks = resetManager.PreviewSparks(unstable);
            summaryText.text =
                $"SEASON {resetManager.SeasonNumber}\n" +
                $"Unstable Ember: {unstable}  ->  +{previewSparks} Ember Sparks\n" +
                $"Total Ember Sparks: {resetManager.TotalEmberSparks}  ·  Mastery Lv.{resetManager.LegacyMasteryLevel}";
        }
    }
}
