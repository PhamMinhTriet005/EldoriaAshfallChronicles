using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    public enum SfxBus { Sfx, BossAlert, UI }

    /// <summary>
    /// Pooled SFX + crossfading BGM with sidechain-style ducking (-4 dB on BGM during boss wind-ups, GDD 6.3).
    /// Asset IDs follow GDD Table 6.2 and map onto CC0 Kenney audio files.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        static readonly Dictionary<string, string[]> map = new Dictionary<string, string[]>
        {
            { "sfx_swing", new[] { "drawKnife1", "drawKnife2", "drawKnife3" } },
            { "sfx_cleave_hit", new[] { "impactPunch_medium_000", "impactPunch_medium_001", "impactPunch_medium_002" } },
            { "sfx_heavy_hit", new[] { "impactPunch_heavy_000", "impactPunch_heavy_001", "impactPunch_heavy_002" } },
            { "sfx_slam", new[] { "impactMining_000", "impactMining_001", "impactMining_002" } },
            { "sfx_ember_cast", new[] { "phaserUp1", "phaserUp2", "phaserUp3" } },
            { "sfx_fireball", new[] { "phaserDown1", "phaserDown2" } },
            { "sfx_explosion", new[] { "lowDown", "impactMining_003" } },
            { "sfx_dodge", new[] { "cloth1", "cloth2", "cloth3" } },
            { "sfx_potion", new[] { "bookFlip1", "powerUp2" } },
            { "sfx_shield", new[] { "impactMetal_heavy_000", "impactMetal_heavy_001" } },
            { "sfx_block", new[] { "impactMetal_medium_000", "impactMetal_medium_001" } },
            { "sfx_player_hurt", new[] { "impactSoft_heavy_000", "impactSoft_heavy_001", "impactSoft_heavy_002" } },
            { "sfx_husk_burst", new[] { "impactSoft_medium_000", "impactSoft_medium_001" } },
            { "sfx_priest_chant", new[] { "pepSound1", "pepSound2" } },
            { "sfx_arrow", new[] { "laser4", "laser5" } },
            { "sfx_boss_telegraph", new[] { "impactBell_heavy_000", "impactBell_heavy_001" } },
            { "sfx_poise_break", new[] { "impactGlass_heavy_000", "impactGlass_heavy_001" } },
            { "sfx_boss_roar", new[] { "lowThreeTone", "zapThreeToneDown" } },
            { "sfx_drop_ash", new[] { "handleCoins", "handleCoins2" } },
            { "sfx_drop_item", new[] { "dropLeather", "metalClick" } },
            { "sfx_drop_legendary", new[] { "jingles_HIT05", "jingles_HIT06" } },
            { "sfx_ui_click", new[] { "metalClick", "metalLatch" } },
            { "sfx_ui_forge", new[] { "impactPlate_heavy_000", "impactPlate_heavy_001" } },
            { "sfx_ui_open", new[] { "bookOpen" } },
            { "sfx_ui_close", new[] { "bookClose" } },
            { "sfx_level_up", new[] { "jingles_NES03" } },
            { "sfx_death", new[] { "jingles_NES14" } },
            { "sfx_victory", new[] { "jingles_NES09" } },
            { "sfx_portal", new[] { "phaseJump1", "phaseJump2" } },
            { "sfx_door", new[] { "doorOpen_1", "doorOpen_2" } },
            { "sfx_chest", new[] { "creak1", "creak2" } },
            { "sfx_step", new[] { "footstep_concrete_000", "footstep_concrete_001", "footstep_concrete_002", "footstep_concrete_003" } },
            { "sfx_spikes", new[] { "knifeSlice", "knifeSlice2" } },
            { "sfx_ignite", new[] { "zap1", "zap2" } },
            { "sfx_heal", new[] { "powerUp5", "powerUp6" } },
            { "sfx_chat", new[] { "tone1" } },
            { "sfx_pvp", new[] { "zapTwoTone", "zapTwoTone2" } },
            { "vo_fight", new[] { "fight" } },
            { "vo_victory", new[] { "you_win" } },
            { "vo_lose", new[] { "you_lose" } },
        };

        readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        readonly List<AudioSource> pool = new List<AudioSource>();
        AudioSource bgmA, bgmB;
        bool aActive = true;
        float duck = 1f;
        float duckTimer;
        string currentBgm;
        float fade = 1f;

        void Awake()
        {
            for (int i = 0; i < 20; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                pool.Add(s);
            }
            bgmA = gameObject.AddComponent<AudioSource>();
            bgmB = gameObject.AddComponent<AudioSource>();
            bgmA.loop = bgmB.loop = true;
            bgmA.playOnAwake = bgmB.playOnAwake = false;
        }

        AudioClip Load(string file)
        {
            AudioClip c;
            if (cache.TryGetValue(file, out c)) return c;
            c = Resources.Load<AudioClip>("Audio/Sfx/" + file);
            if (c == null) c = Resources.Load<AudioClip>("Audio/Music/" + file);
            cache[file] = c;
            return c;
        }

        public void Play(string id, float volume = 1f, SfxBus bus = SfxBus.Sfx, float pitchVar = 0.08f)
        {
            string[] files;
            if (!map.TryGetValue(id, out files)) files = new[] { id };
            var clip = Load(files[Random.Range(0, files.Length)]);
            if (clip == null) return;
            AudioSource src = null;
            foreach (var s in pool) if (!s.isPlaying) { src = s; break; }
            if (src == null) src = pool[Random.Range(0, pool.Count)];
            var set = Game.I != null ? Game.I.settings : null;
            float busVol = 1f;
            if (set != null)
            {
                busVol = set.master * (bus == SfxBus.BossAlert ? set.bossAlerts : set.sfx);
            }
            src.clip = clip;
            src.volume = volume * busVol;
            src.pitch = 1f + Random.Range(-pitchVar, pitchVar); // ±8% pitch variation (GDD 6.3)
            src.Play();
        }

        /// <summary>Duck BGM by -4 dB for the given duration (boss wind-up telegraphs).</summary>
        public void Duck(float seconds)
        {
            duck = Mathf.Pow(10f, -4f / 20f);
            duckTimer = Mathf.Max(duckTimer, seconds);
        }

        public void PlayMusic(string id)
        {
            if (currentBgm == id) return;
            currentBgm = id;
            var clip = Resources.Load<AudioClip>("Audio/Music/" + id);
            var next = aActive ? bgmB : bgmA;
            next.clip = clip;
            next.volume = 0f;
            if (clip != null) next.Play();
            aActive = !aActive;
            fade = 0f;
        }

        void Update()
        {
            if (duckTimer > 0) { duckTimer -= Time.unscaledDeltaTime; if (duckTimer <= 0) duck = 1f; }
            fade = Mathf.MoveTowards(fade, 1f, Time.unscaledDeltaTime / 1.5f);
            var set = Game.I != null ? Game.I.settings : null;
            float vol = set != null ? set.master * set.bgm : 0.6f;
            var active = aActive ? bgmA : bgmB;
            var other = aActive ? bgmB : bgmA;
            active.volume = vol * fade * duck * 0.55f;
            other.volume = vol * (1f - fade) * duck * 0.55f;
            if (fade >= 1f && other.isPlaying) other.Stop();
        }
    }
}
