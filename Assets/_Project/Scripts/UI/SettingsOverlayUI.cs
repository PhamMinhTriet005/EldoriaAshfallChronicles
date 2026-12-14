using System;
using Eldoria.Audio;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

namespace Eldoria.UI
{
    /// <summary>
    /// ESC Settings overlay: never pauses online gameplay (Time.timeScale stays 1),
    /// supports auto-swapping keybind remaps, live sliders, and destructive-action confirmation.
    /// </summary>
    public sealed class SettingsOverlayUI : MonoBehaviour
    {
        [Header("Root & Controls")]
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private Slider aimSlider;
        [SerializeField] private Slider deadzoneSlider;
        [SerializeField] private Slider masterSlider;
        [SerializeField] private Slider bgmSlider;
        [SerializeField] private Slider sfxSlider;
        [SerializeField] private Slider bossSlider;
        [SerializeField] private Slider allyVfxSlider;
        [SerializeField] private Text statusText;
        [SerializeField] private Text[] keybindLabels;

        [Header("Confirmation Dialog")]
        [SerializeField] private GameObject confirmDialogRoot;
        [SerializeField] private Text confirmDialogText;

        [Header("Dependencies")]
        [SerializeField] private SettingsManager settingsManager;
        [SerializeField] private ScreenFlowController screenFlow;
        [SerializeField] private TutorialOverlayUI tutorialOverlay;

        private string listeningAction;
        private Action pendingConfirmAction;
        private bool isOpen;
        private bool suppressSliderCallbacks;

        public bool IsOpen => isOpen;

        public void Configure(
            GameObject root,
            Slider aim,
            Slider deadzone,
            Slider master,
            Slider bgm,
            Slider sfx,
            Slider boss,
            Slider allyVfx,
            Text status,
            Text[] keyLabels,
            GameObject confirmRoot,
            Text confirmText,
            SettingsManager manager,
            ScreenFlowController flow)
        {
            panelRoot = root;
            aimSlider = aim;
            deadzoneSlider = deadzone;
            masterSlider = master;
            bgmSlider = bgm;
            sfxSlider = sfx;
            bossSlider = boss;
            allyVfxSlider = allyVfx;
            statusText = status;
            keybindLabels = keyLabels;
            confirmDialogRoot = confirmRoot;
            confirmDialogText = confirmText;
            settingsManager = manager;
            screenFlow = flow;

            BindSliderListeners();
        }

        private void Start()
        {
            RefreshControls();
            BindSliderListeners();
            SetOpen(false);
            if (confirmDialogRoot != null)
                confirmDialogRoot.SetActive(false);
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            if (!string.IsNullOrEmpty(listeningAction))
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    listeningAction = null;
                    SetStatus("Rebind cancelled.");
                    RefreshControls();
                    return;
                }

                foreach (KeyControl keyControl in kb.allKeys)
                {
                    if (keyControl != null && keyControl.wasPressedThisFrame && keyControl.keyCode != Key.None)
                    {
                        if (settingsManager != null && settingsManager.RebindKey(listeningAction, keyControl.keyCode, out string swapped))
                        {
                            string actionLabel = FormatActionLabel(listeningAction);
                            string msg = string.IsNullOrEmpty(swapped)
                                ? $"{actionLabel} bound to {keyControl.keyCode}"
                                : $"{actionLabel} bound to {keyControl.keyCode} (swapped with {FormatActionLabel(swapped)})";
                            SetStatus(msg);
                        }
                        listeningAction = null;
                        RefreshControls();
                        return;
                    }
                }
                return;
            }

            if (!isOpen)
            {
                if (tutorialOverlay == null)
                    tutorialOverlay = FindFirstObjectByType<TutorialOverlayUI>(FindObjectsInactive.Include);
                if (tutorialOverlay != null && (tutorialOverlay.IsOpen || tutorialOverlay.LastClosedFrame == Time.frameCount))
                    return;

                if (screenFlow != null && screenFlow.IsAnySubModalOpen && kb.escapeKey.wasPressedThisFrame)
                {
                    screenFlow.CloseTopSubModal();
                    return;
                }
                if (screenFlow != null && screenFlow.LastSubModalClosedFrame == Time.frameCount)
                    return;
            }

            if (kb.escapeKey.wasPressedThisFrame)
                Toggle();
        }

        public void SetTutorialOverlay(TutorialOverlayUI tutorial) => tutorialOverlay = tutorial;

        public void Toggle() => SetOpen(!isOpen);

        public void SetOpen(bool open)
        {
            isOpen = open;
            if (open)
                RefreshControls();

            if (panelRoot != null)
                panelRoot.SetActive(open);

            if (!open && confirmDialogRoot != null)
                confirmDialogRoot.SetActive(false);

            // Note: Online gameplay must NOT pause (Time.timeScale remains 1.0).
            if (open)
                RefreshControls();
        }

        public void BeginRebind(int actionIndex)
        {
            if (actionIndex < 0 || actionIndex >= SettingsState.OrderedActions.Length)
                return;

            listeningAction = SettingsState.OrderedActions[actionIndex];
            SetStatus($"Press a key for {FormatActionLabel(listeningAction)} (ESC to cancel)");
            RefreshControls();
        }

        public void RequestResetDefaults()
        {
            ShowConfirm("Restore all settings and keybinds to defaults?", () =>
            {
                settingsManager?.ResetToDefaults();
                RefreshControls();
                SetStatus("Defaults restored.");
            });
        }

        public void RequestDisconnectToLogin()
        {
            ShowConfirm("Leave the current realm and return to the title screen?", () =>
            {
                SetOpen(false);
                screenFlow?.ReturnToLoginDisconnected();
            });
        }

        public void RequestExitGame()
        {
            ShowConfirm("Save your progress and exit Eldoria?", () =>
            {
                SetOpen(false);
                screenFlow?.ExitGameClicked();
            });
        }

        public void ConfirmPendingAction()
        {
            Action callback = pendingConfirmAction;
            pendingConfirmAction = null;
            if (confirmDialogRoot != null)
                confirmDialogRoot.SetActive(false);
            callback?.Invoke();
        }

        public void CancelPendingAction()
        {
            pendingConfirmAction = null;
            if (confirmDialogRoot != null)
                confirmDialogRoot.SetActive(false);
        }

        private void ShowConfirm(string prompt, Action onConfirm)
        {
            pendingConfirmAction = onConfirm;
            if (confirmDialogText != null)
                confirmDialogText.text = prompt;
            if (confirmDialogRoot != null)
                confirmDialogRoot.SetActive(true);
        }

        private void BindSliderListeners()
        {
            if (aimSlider != null)
            {
                aimSlider.minValue = SettingsState.MinAimSensitivity;
                aimSlider.maxValue = SettingsState.MaxAimSensitivity;
                aimSlider.onValueChanged.RemoveAllListeners();
                aimSlider.onValueChanged.AddListener(v => { if (!suppressSliderCallbacks) { settingsManager?.SetAimSensitivity(v); UpdateStatusNumeric(); } });
            }
            if (deadzoneSlider != null)
            {
                deadzoneSlider.minValue = SettingsState.MinDeadzone;
                deadzoneSlider.maxValue = SettingsState.MaxDeadzone;
                deadzoneSlider.onValueChanged.RemoveAllListeners();
                deadzoneSlider.onValueChanged.AddListener(v => { if (!suppressSliderCallbacks) { settingsManager?.SetDeadzone(v); UpdateStatusNumeric(); } });
            }
            if (masterSlider != null)
            {
                masterSlider.minValue = 0f; masterSlider.maxValue = 1f;
                masterSlider.onValueChanged.RemoveAllListeners();
                masterSlider.onValueChanged.AddListener(v => { if (!suppressSliderCallbacks) { settingsManager?.SetBusVolume(AudioBus.Master, v); UpdateStatusNumeric(); } });
            }
            if (bgmSlider != null)
            {
                bgmSlider.minValue = 0f; bgmSlider.maxValue = 1f;
                bgmSlider.onValueChanged.RemoveAllListeners();
                bgmSlider.onValueChanged.AddListener(v => { if (!suppressSliderCallbacks) { settingsManager?.SetBusVolume(AudioBus.Bgm, v); UpdateStatusNumeric(); } });
            }
            if (sfxSlider != null)
            {
                sfxSlider.minValue = 0f; sfxSlider.maxValue = 1f;
                sfxSlider.onValueChanged.RemoveAllListeners();
                sfxSlider.onValueChanged.AddListener(v => { if (!suppressSliderCallbacks) { settingsManager?.SetBusVolume(AudioBus.CombatSfx, v); UpdateStatusNumeric(); } });
            }
            if (bossSlider != null)
            {
                bossSlider.minValue = 0f; bossSlider.maxValue = 1f;
                bossSlider.onValueChanged.RemoveAllListeners();
                bossSlider.onValueChanged.AddListener(v => { if (!suppressSliderCallbacks) { settingsManager?.SetBusVolume(AudioBus.BossAlerts, v); UpdateStatusNumeric(); } });
            }
            if (allyVfxSlider != null)
            {
                allyVfxSlider.minValue = SettingsState.MinAllyVfxOpacity;
                allyVfxSlider.maxValue = SettingsState.MaxAllyVfxOpacity;
                allyVfxSlider.onValueChanged.RemoveAllListeners();
                allyVfxSlider.onValueChanged.AddListener(v => { if (!suppressSliderCallbacks) { settingsManager?.SetAllyVfxOpacity(v); UpdateStatusNumeric(); } });
            }
        }

        private void RefreshControls()
        {
            if (settingsManager == null)
                return;

            suppressSliderCallbacks = true;
            try
            {
                SettingsState s = settingsManager.State;
                if (aimSlider != null) aimSlider.SetValueWithoutNotify(s.AimSensitivity);
                if (deadzoneSlider != null) deadzoneSlider.SetValueWithoutNotify(s.Deadzone);
                if (masterSlider != null) masterSlider.SetValueWithoutNotify(s.MasterVolume);
                if (bgmSlider != null) bgmSlider.SetValueWithoutNotify(s.BgmVolume);
                if (sfxSlider != null) sfxSlider.SetValueWithoutNotify(s.CombatSfxVolume);
                if (bossSlider != null) bossSlider.SetValueWithoutNotify(s.BossAlertsVolume);
                if (allyVfxSlider != null) allyVfxSlider.SetValueWithoutNotify(s.AllyVfxOpacity);

                if (keybindLabels != null)
                {
                    for (int i = 0; i < keybindLabels.Length && i < SettingsState.OrderedActions.Length; i++)
                    {
                        if (keybindLabels[i] == null) continue;
                        string action = SettingsState.OrderedActions[i];
                        string value = listeningAction == action ? "<Press Key>" : s.GetKey(action).ToString();
                        keybindLabels[i].text = $"{FormatActionLabel(action)}: {value}";
                    }
                }

                if (string.IsNullOrEmpty(listeningAction))
                    UpdateStatusNumeric();
            }
            finally
            {
                suppressSliderCallbacks = false;
            }
        }

        private void UpdateStatusNumeric()
        {
            if (settingsManager == null || !string.IsNullOrEmpty(listeningAction))
                return;

            SetStatus(string.Empty);
        }

        private static string FormatActionLabel(string action) => action switch
        {
            "Skill1" => "Ability 1",
            "Skill2" => "Ability 2",
            "Hybrid" => "Ultimate",
            "PvPToggle" => "PvP Flag",
            _ => action
        };

        private void SetStatus(string text)
        {
            if (statusText != null)
                statusText.text = text;
        }
    }
}
