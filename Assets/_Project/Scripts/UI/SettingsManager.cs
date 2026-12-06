using System;
using System.Collections.Generic;
using Eldoria.Audio;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Eldoria.UI
{
    /// <summary>
    /// Pure settings model supporting GDD ranges (Aim 0.1-3.0x, Deadzone 5-25%, Audio buses,
    /// Ally VFX opacity) and conflict-free auto-swapping keybind remaps.
    /// </summary>
    [Serializable]
    public sealed class SettingsState
    {
        public const float MinAimSensitivity = 0.1f;
        public const float MaxAimSensitivity = 3.0f;
        public const float MinDeadzone = 0.05f;
        public const float MaxDeadzone = 0.25f;
        public const float MinAllyVfxOpacity = 0.10f;
        public const float MaxAllyVfxOpacity = 1.00f;

        public float AimSensitivity = 1.0f;
        public float Deadzone = 0.10f;
        public float MasterVolume = 0.85f;
        public float BgmVolume = 0.65f;
        public float CombatSfxVolume = 0.85f;
        public float BossAlertsVolume = 1.00f;
        public float AllyVfxOpacity = 0.75f;

        private readonly Dictionary<string, Key> keybinds = new Dictionary<string, Key>(StringComparer.Ordinal);

        public static readonly string[] OrderedActions =
        {
            "Skill1",
            "Skill2",
            "Hybrid",
            "Potion",
            "Interact",
            "PvPToggle"
        };

        public SettingsState()
        {
            ResetToDefaults();
        }

        public void ResetToDefaults()
        {
            AimSensitivity = 1.0f;
            Deadzone = 0.10f;
            MasterVolume = 0.85f;
            BgmVolume = 0.65f;
            CombatSfxVolume = 0.85f;
            BossAlertsVolume = 1.00f;
            AllyVfxOpacity = 0.75f;

            keybinds.Clear();
            keybinds["Skill1"] = Key.Q;
            keybinds["Skill2"] = Key.E;
            keybinds["Hybrid"] = Key.R;
            keybinds["Potion"] = Key.Digit1;
            keybinds["Interact"] = Key.F;
            keybinds["PvPToggle"] = Key.P;
        }

        public Key GetKey(string actionName)
        {
            return keybinds.TryGetValue(actionName, out Key key) ? key : Key.None;
        }

        /// <summary>
        /// Assigns <paramref name="newKey"/> to <paramref name="actionName"/>. If another action
        /// already uses <paramref name="newKey"/>, automatically swaps their bindings.
        /// </summary>
        public bool RebindKey(string actionName, Key newKey, out string swappedAction)
        {
            swappedAction = null;
            if (string.IsNullOrEmpty(actionName) || newKey == Key.None || newKey == Key.Escape)
                return false;

            if (!keybinds.TryGetValue(actionName, out Key previousKey))
                return false;

            foreach (KeyValuePair<string, Key> pair in keybinds)
            {
                if (pair.Key != actionName && pair.Value == newKey)
                {
                    swappedAction = pair.Key;
                    break;
                }
            }

            if (!string.IsNullOrEmpty(swappedAction))
                keybinds[swappedAction] = previousKey;

            keybinds[actionName] = newKey;
            return true;
        }

        public void ClampValues()
        {
            AimSensitivity = Mathf.Clamp(AimSensitivity, MinAimSensitivity, MaxAimSensitivity);
            Deadzone = Mathf.Clamp(Deadzone, MinDeadzone, MaxDeadzone);
            MasterVolume = Mathf.Clamp01(MasterVolume);
            BgmVolume = Mathf.Clamp01(BgmVolume);
            CombatSfxVolume = Mathf.Clamp01(CombatSfxVolume);
            BossAlertsVolume = Mathf.Clamp01(BossAlertsVolume);
            AllyVfxOpacity = Mathf.Clamp(AllyVfxOpacity, MinAllyVfxOpacity, MaxAllyVfxOpacity);
        }
    }

    /// <summary>
    /// Persists and broadcasts user settings and live audio levels via PlayerPrefs.
    /// </summary>
    public sealed class SettingsManager : MonoBehaviour
    {
        private const string PrefPrefix = "Eldoria.M3.Settings.";

        [SerializeField] private AudioMixManager audioMixManager;

        private readonly SettingsState state = new SettingsState();

        public event Action SettingsChanged;

        public SettingsState State => state;

        private void Awake()
        {
            Load();
            ApplyToAudio();
        }

        public void Configure(AudioMixManager audioManager)
        {
            audioMixManager = audioManager;
            ApplyToAudio();
        }

        public void SetAimSensitivity(float value)
        {
            state.AimSensitivity = value;
            state.ClampValues();
            SaveAndNotify();
        }

        public void SetDeadzone(float value)
        {
            state.Deadzone = value;
            state.ClampValues();
            SaveAndNotify();
        }

        public void SetAllyVfxOpacity(float value)
        {
            state.AllyVfxOpacity = value;
            state.ClampValues();
            SaveAndNotify();
        }

        public void SetBusVolume(AudioBus bus, float value)
        {
            float clamped = Mathf.Clamp01(value);
            switch (bus)
            {
                case AudioBus.Master: state.MasterVolume = clamped; break;
                case AudioBus.Bgm: state.BgmVolume = clamped; break;
                case AudioBus.CombatSfx: state.CombatSfxVolume = clamped; break;
                case AudioBus.BossAlerts: state.BossAlertsVolume = clamped; break;
            }
            ApplyToAudio();
            SaveAndNotify();
        }

        public bool RebindKey(string actionName, Key newKey, out string swappedAction)
        {
            bool changed = state.RebindKey(actionName, newKey, out swappedAction);
            if (changed)
                SaveAndNotify();
            return changed;
        }

        public void ResetToDefaults()
        {
            state.ResetToDefaults();
            ApplyToAudio();
            SaveAndNotify();
        }

        public void Save()
        {
            state.ClampValues();
            PlayerPrefs.SetFloat(PrefPrefix + "Aim", state.AimSensitivity);
            PlayerPrefs.SetFloat(PrefPrefix + "Deadzone", state.Deadzone);
            PlayerPrefs.SetFloat(PrefPrefix + "Master", state.MasterVolume);
            PlayerPrefs.SetFloat(PrefPrefix + "Bgm", state.BgmVolume);
            PlayerPrefs.SetFloat(PrefPrefix + "Sfx", state.CombatSfxVolume);
            PlayerPrefs.SetFloat(PrefPrefix + "Boss", state.BossAlertsVolume);
            PlayerPrefs.SetFloat(PrefPrefix + "AllyVfx", state.AllyVfxOpacity);

            foreach (string action in SettingsState.OrderedActions)
                PlayerPrefs.SetInt(PrefPrefix + "Key." + action, (int)state.GetKey(action));

            PlayerPrefs.Save();
        }

        public void Load()
        {
            state.ResetToDefaults();
            if (PlayerPrefs.HasKey(PrefPrefix + "Aim")) state.AimSensitivity = PlayerPrefs.GetFloat(PrefPrefix + "Aim", 1.0f);
            if (PlayerPrefs.HasKey(PrefPrefix + "Deadzone")) state.Deadzone = PlayerPrefs.GetFloat(PrefPrefix + "Deadzone", 0.10f);
            if (PlayerPrefs.HasKey(PrefPrefix + "Master")) state.MasterVolume = PlayerPrefs.GetFloat(PrefPrefix + "Master", 0.85f);
            if (PlayerPrefs.HasKey(PrefPrefix + "Bgm")) state.BgmVolume = PlayerPrefs.GetFloat(PrefPrefix + "Bgm", 0.65f);
            if (PlayerPrefs.HasKey(PrefPrefix + "Sfx")) state.CombatSfxVolume = PlayerPrefs.GetFloat(PrefPrefix + "Sfx", 0.85f);
            if (PlayerPrefs.HasKey(PrefPrefix + "Boss")) state.BossAlertsVolume = PlayerPrefs.GetFloat(PrefPrefix + "Boss", 1.00f);
            if (PlayerPrefs.HasKey(PrefPrefix + "AllyVfx")) state.AllyVfxOpacity = PlayerPrefs.GetFloat(PrefPrefix + "AllyVfx", 0.75f);

            foreach (string action in SettingsState.OrderedActions)
            {
                string keyPref = PrefPrefix + "Key." + action;
                if (PlayerPrefs.HasKey(keyPref))
                {
                    Key loaded = (Key)PlayerPrefs.GetInt(keyPref, (int)state.GetKey(action));
                    state.RebindKey(action, loaded, out _);
                }
            }

            state.ClampValues();
        }

        private void ApplyToAudio()
        {
            if (audioMixManager == null)
                return;

            audioMixManager.SetBusVolume(AudioBus.Master, state.MasterVolume);
            audioMixManager.SetBusVolume(AudioBus.Bgm, state.BgmVolume);
            audioMixManager.SetBusVolume(AudioBus.CombatSfx, state.CombatSfxVolume);
            audioMixManager.SetBusVolume(AudioBus.BossAlerts, state.BossAlertsVolume);
        }

        private void SaveAndNotify()
        {
            Save();
            SettingsChanged?.Invoke();
        }
    }
}
