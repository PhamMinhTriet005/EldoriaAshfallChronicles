using System.Collections.Generic;
using Eldoria.Core;
using Eldoria.Network;
using UnityEngine;

namespace Eldoria.Audio
{
    /// <summary>
    /// Manages 4 audio buses (Master, BGM, Combat SFX, Boss Alerts), zone/boss BGM routing,
    /// and -4 dB sidechain ducking during boss alerts.
    /// </summary>
    public sealed class AudioMixManager : MonoBehaviour
    {
        public const float BossDuckDecibels = -4f;
        public static readonly float BossDuckLinearGain = Mathf.Pow(10f, BossDuckDecibels / 20f); // ~0.6309573

        [Header("Audio Sources")]
        [SerializeField] private AudioSource bgmSource;
        [SerializeField] private AudioSource sfxSource;
        [SerializeField] private AudioSource bossAlertSource;

        [Header("BGM Clips (75 / 135 / 145 BPM)")]
        [SerializeField] private AudioClip bgmSanctuaryHub;
        [SerializeField] private AudioClip bgmCryptCombat;
        [SerializeField] private AudioClip bgmBossMalakor;

        [Header("SFX Clips")]
        [SerializeField] private AudioClip sfxBossTelegraph;
        [SerializeField] private AudioClip sfxCleaveHit;
        [SerializeField] private AudioClip sfxCritHit;
        [SerializeField] private AudioClip sfxDashWhoosh;
        [SerializeField] private AudioClip sfxDropAsh;
        [SerializeField] private AudioClip sfxDropLegendary;
        [SerializeField] private AudioClip sfxEmberCast;
        [SerializeField] private AudioClip sfxHuskBurst;
        [SerializeField] private AudioClip sfxPotion;
        [SerializeField] private AudioClip sfxShieldBlock;
        [SerializeField] private AudioClip sfxUiForge;

        [Header("Bus Volumes [0..1]")]
        [SerializeField, Range(0f, 1f)] private float masterVolume = 0.85f;
        [SerializeField, Range(0f, 1f)] private float bgmVolume = 0.65f;
        [SerializeField, Range(0f, 1f)] private float combatSfxVolume = 0.85f;
        [SerializeField, Range(0f, 1f)] private float bossAlertsVolume = 1.0f;

        [Header("Sidechain Ducking")]
        [SerializeField] private float duckHoldSeconds = 2.5f;
        [SerializeField] private float duckFadeSpeed = 8f;

        private readonly Dictionary<AudioCueId, AudioClip> cueMap = new Dictionary<AudioCueId, AudioClip>();
        private float duckRemaining;
        private float currentDuckGain = 1f;
        private AudioCueId activeBgmCue = AudioCueId.BgmHub75Bpm;

        public bool IsDuckingActive => duckRemaining > 0f;
        public float CurrentDuckLinearGain => currentDuckGain;
        public AudioCueId ActiveBgmCue => activeBgmCue;
        public float CurrentEffectiveBgmVolume => Mathf.Clamp01(masterVolume) * Mathf.Clamp01(bgmVolume) * currentDuckGain;

        public static float ComputeEffectiveBgmVolume(float master, float bgm, bool isDucking)
        {
            float baseVol = Mathf.Clamp01(master) * Mathf.Clamp01(bgm);
            return isDucking ? baseVol * BossDuckLinearGain : baseVol;
        }

        private void Awake()
        {
            EnsureSources();
            RebuildCueMap();
        }

        private void OnEnable()
        {
            M3EventBus.ZoneChanged += HandleZoneChanged;
            M3EventBus.BossStatusUpdated += HandleBossStatusUpdated;
            M3EventBus.BossAlertTriggered += HandleBossAlertTriggered;
            M3EventBus.DamageDealtFeedback += HandleDamageFeedback;
            M3EventBus.AshfallResetExecuted += HandleAshfallReset;
        }

        private void OnDisable()
        {
            M3EventBus.ZoneChanged -= HandleZoneChanged;
            M3EventBus.BossStatusUpdated -= HandleBossStatusUpdated;
            M3EventBus.BossAlertTriggered -= HandleBossAlertTriggered;
            M3EventBus.DamageDealtFeedback -= HandleDamageFeedback;
            M3EventBus.AshfallResetExecuted -= HandleAshfallReset;
        }

        private void Start()
        {
            PlayBgm(AudioCueId.BgmHub75Bpm);
        }

        private void Update()
        {
            if (duckRemaining > 0f)
                duckRemaining = Mathf.Max(0f, duckRemaining - Time.deltaTime);

            float targetDuck = duckRemaining > 0f ? BossDuckLinearGain : 1f;
            currentDuckGain = Mathf.MoveTowards(currentDuckGain, targetDuck, duckFadeSpeed * Time.deltaTime);

            if (bgmSource != null)
                bgmSource.volume = CurrentEffectiveBgmVolume;
        }

        public void ConfigureClips(
            AudioClip hub,
            AudioClip crypt,
            AudioClip boss,
            AudioClip bossTelegraph,
            AudioClip cleaveHit,
            AudioClip critHit,
            AudioClip dashWhoosh,
            AudioClip dropAsh,
            AudioClip dropLegendary,
            AudioClip emberCast,
            AudioClip huskBurst,
            AudioClip potion,
            AudioClip shieldBlock,
            AudioClip uiForge)
        {
            bgmSanctuaryHub = hub;
            bgmCryptCombat = crypt;
            bgmBossMalakor = boss;
            sfxBossTelegraph = bossTelegraph;
            sfxCleaveHit = cleaveHit;
            sfxCritHit = critHit;
            sfxDashWhoosh = dashWhoosh;
            sfxDropAsh = dropAsh;
            sfxDropLegendary = dropLegendary;
            sfxEmberCast = emberCast;
            sfxHuskBurst = huskBurst;
            sfxPotion = potion;
            sfxShieldBlock = shieldBlock;
            sfxUiForge = uiForge;
            RebuildCueMap();
        }

        public void ConfigureSources(AudioSource bgm, AudioSource sfx, AudioSource bossAlert)
        {
            bgmSource = bgm;
            sfxSource = sfx;
            bossAlertSource = bossAlert;
            EnsureSources();
        }

        public void SetBusVolume(AudioBus bus, float normalizedVolume)
        {
            float clamped = Mathf.Clamp01(normalizedVolume);
            switch (bus)
            {
                case AudioBus.Master:
                    masterVolume = clamped;
                    break;
                case AudioBus.Bgm:
                    bgmVolume = clamped;
                    break;
                case AudioBus.CombatSfx:
                    combatSfxVolume = clamped;
                    break;
                case AudioBus.BossAlerts:
                    bossAlertsVolume = clamped;
                    break;
            }

            if (bgmSource != null)
                bgmSource.volume = CurrentEffectiveBgmVolume;
        }

        public float GetBusVolume(AudioBus bus)
        {
            return bus switch
            {
                AudioBus.Master => masterVolume,
                AudioBus.Bgm => bgmVolume,
                AudioBus.CombatSfx => combatSfxVolume,
                AudioBus.BossAlerts => bossAlertsVolume,
                _ => 1f
            };
        }

        public void PlayBgm(AudioCueId bgmCue)
        {
            activeBgmCue = bgmCue;
            EnsureSources();
            RebuildCueMap();

            if (!cueMap.TryGetValue(bgmCue, out AudioClip clip) || clip == null)
                return;

            if (bgmSource.clip == clip && bgmSource.isPlaying)
                return;

            bgmSource.clip = clip;
            bgmSource.loop = true;
            bgmSource.volume = CurrentEffectiveBgmVolume;
            bgmSource.Play();
        }

        public void PlaySfx(AudioCueId sfxCue)
        {
            EnsureSources();
            RebuildCueMap();

            if (!cueMap.TryGetValue(sfxCue, out AudioClip clip) || clip == null)
                return;

            float volume = Mathf.Clamp01(masterVolume) * Mathf.Clamp01(combatSfxVolume);
            sfxSource.PlayOneShot(clip, volume);
        }

        public void TriggerBossAlert(string _ = null)
        {
            EnsureSources();
            RebuildCueMap();

            duckRemaining = duckHoldSeconds;
            currentDuckGain = BossDuckLinearGain;
            if (bgmSource != null)
                bgmSource.volume = CurrentEffectiveBgmVolume;

            if (cueMap.TryGetValue(AudioCueId.SfxBossAlert, out AudioClip clip) && clip != null)
            {
                float alertVol = Mathf.Clamp01(masterVolume) * Mathf.Clamp01(bossAlertsVolume);
                bossAlertSource.PlayOneShot(clip, alertVol);
            }
        }

        private void HandleZoneChanged(ZoneId zone)
        {
            AudioCueId cue = zone == ZoneId.SanctuaryOfCinders
                ? AudioCueId.BgmHub75Bpm
                : AudioCueId.BgmCrypt135Bpm;
            PlayBgm(cue);
        }

        private void HandleBossStatusUpdated(BossStatusSnapshot snapshot)
        {
            if (snapshot.IsActive && snapshot.CurrentHP > 0)
                PlayBgm(AudioCueId.BgmBoss145Bpm);
        }

        private void HandleBossAlertTriggered(string label) => TriggerBossAlert(label);

        private void HandleDamageFeedback(DamagePayload payload, int finalDamage, bool isCrit)
        {
            PlaySfx(isCrit ? AudioCueId.SfxCritHit : AudioCueId.SfxHitImpact);
        }

        private void HandleAshfallReset(int unstableEmberSpent, int emberSparksGained)
        {
            PlaySfx(AudioCueId.SfxAshfallReset);
        }

        private void EnsureSources()
        {
            if (bgmSource == null)
            {
                bgmSource = gameObject.AddComponent<AudioSource>();
                bgmSource.playOnAwake = false;
                bgmSource.loop = true;
            }

            if (sfxSource == null)
            {
                sfxSource = gameObject.AddComponent<AudioSource>();
                sfxSource.playOnAwake = false;
            }

            if (bossAlertSource == null)
            {
                bossAlertSource = gameObject.AddComponent<AudioSource>();
                bossAlertSource.playOnAwake = false;
            }
        }

        private void RebuildCueMap()
        {
            cueMap[AudioCueId.BgmHub75Bpm] = bgmSanctuaryHub;
            cueMap[AudioCueId.BgmCrypt135Bpm] = bgmCryptCombat;
            cueMap[AudioCueId.BgmBoss145Bpm] = bgmBossMalakor;
            cueMap[AudioCueId.SfxUiClick] = sfxUiForge;
            cueMap[AudioCueId.SfxUiConfirm] = sfxDropAsh;
            cueMap[AudioCueId.SfxMeleeSwing] = sfxCleaveHit;
            cueMap[AudioCueId.SfxFireCast] = sfxEmberCast;
            cueMap[AudioCueId.SfxHitImpact] = sfxHuskBurst;
            cueMap[AudioCueId.SfxCritHit] = sfxCritHit;
            cueMap[AudioCueId.SfxDash] = sfxDashWhoosh;
            cueMap[AudioCueId.SfxShieldBlock] = sfxShieldBlock;
            cueMap[AudioCueId.SfxPotionDrink] = sfxPotion;
            cueMap[AudioCueId.SfxBossAlert] = sfxBossTelegraph;
            cueMap[AudioCueId.SfxAshfallReset] = sfxUiForge;
        }
    }
}
