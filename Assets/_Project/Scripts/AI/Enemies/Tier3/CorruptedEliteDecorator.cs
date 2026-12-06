using System.Collections.Generic;
using Eldoria.Core;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Tier 3 Corrupted Elite Decorator (GDD §3.4 &amp; Table 4.2):
    /// Promotes any Tier 1 or Tier 2 EnemyBase into a Corrupted Champion:
    /// 1.3x sprite scale, glowing aura, 2.5x HP, 1.4x DMG, Mass = 2.5,
    /// modified by 1-2 ARPG affixes: Molten, Vampiric (20% lifesteal), or Hasted (+35% move/attack speed).
    /// </summary>
    [DisallowMultipleComponent]
    public class CorruptedEliteDecorator : MonoBehaviour
    {
        public static readonly Color EliteAuraColor = new Color32(0xF4, 0xC4, 0x30, 0xFF);
        public static readonly EliteAffix[] AllGddAffixes = { EliteAffix.Molten, EliteAffix.Vampiric, EliteAffix.Hasted };

        private static readonly System.Random SharedRng = new System.Random();

        [SerializeField] private List<EliteAffix> affixes = new List<EliteAffix>();

        private EnemyBase enemy;
        private bool applied;

        public IReadOnlyList<EliteAffix> Affixes => affixes;

        private void Awake()
        {
            enemy = GetComponent<EnemyBase>();
        }

        private void Start()
        {
            if (!applied && enemy != null)
            {
                if (affixes.Count == 0)
                {
                    RollProceduralAffixes(SharedRng, affixes);
                }
                ApplyTo(enemy, affixes);
            }
        }

        public static void RollProceduralAffixes(System.Random rng, List<EliteAffix> output, int count = 0)
        {
            output.Clear();
            System.Random rollRng = rng ?? SharedRng;
            int targetCount = count > 0 ? Mathf.Clamp(count, 1, 2) : rollRng.Next(1, 3);
            var available = new List<EliteAffix>(AllGddAffixes);
            for (int i = 0; i < targetCount && available.Count > 0; i++)
            {
                int idx = rollRng.Next(0, available.Count);
                output.Add(available[idx]);
                available.RemoveAt(idx);
            }
        }

        public static CorruptedEliteDecorator Promote(EnemyBase target, params EliteAffix[] fixedAffixes)
        {
            if (target == null) return null;
            var dec = target.GetComponent<CorruptedEliteDecorator>();
            if (dec == null) dec = target.gameObject.AddComponent<CorruptedEliteDecorator>();

            dec.affixes.Clear();
            if (fixedAffixes != null && fixedAffixes.Length > 0)
            {
                for (int i = 0; i < fixedAffixes.Length && i < 2; i++)
                {
                    if (fixedAffixes[i] != EliteAffix.None) dec.affixes.Add(fixedAffixes[i]);
                }
            }
            if (dec.affixes.Count == 0) RollProceduralAffixes(SharedRng, dec.affixes);

            dec.ApplyTo(target, dec.affixes);
            return dec;
        }

        public static string FormatAffixTag(IReadOnlyList<EliteAffix> affixes)
        {
            if (affixes == null || affixes.Count == 0) return string.Empty;
            var parts = new List<string>(affixes.Count);
            for (int i = 0; i < affixes.Count; i++)
            {
                if (affixes[i] != EliteAffix.None) parts.Add(affixes[i].ToString());
            }
            return parts.Count > 0 ? "[" + string.Join(" · ", parts) + "]" : string.Empty;
        }

        public static string FormatAffixRichTag(IReadOnlyList<EliteAffix> affixes)
        {
            if (affixes == null || affixes.Count == 0) return string.Empty;
            var parts = new List<string>(affixes.Count);
            for (int i = 0; i < affixes.Count; i++)
            {
                switch (affixes[i])
                {
                    case EliteAffix.Molten:
                        parts.Add("<color=#FF6B1A>Molten</color>");
                        break;
                    case EliteAffix.Vampiric:
                        parts.Add("<color=#FF4D79>Vampiric</color>");
                        break;
                    case EliteAffix.Hasted:
                        parts.Add("<color=#40E0FF>Hasted</color>");
                        break;
                }
            }
            return parts.Count > 0 ? "[" + string.Join(" · ", parts) + "]" : string.Empty;
        }

        private void ApplyTo(EnemyBase target, List<EliteAffix> chosen)
        {
            if (applied || target == null) return;
            applied = true;
            enemy = target;

            target.ApplyElitePromotion(chosen, EliteAuraColor);

            if (chosen.Contains(EliteAffix.Vampiric))
            {
                target.DamageDealtToTarget += OnVampiricHit;
            }
            if (chosen.Contains(EliteAffix.Molten))
            {
                target.Died += OnMoltenDeath;
            }

            CreateAuraRing();
        }

        private void OnDestroy()
        {
            if (enemy != null)
            {
                enemy.DamageDealtToTarget -= OnVampiricHit;
                enemy.Died -= OnMoltenDeath;
            }
        }

        private void OnVampiricHit(int damageDealt, Transform victim)
        {
            if (enemy == null || enemy.IsDead || damageDealt <= 0) return;
            // GDD §3.4: Vampiric heals for 20% of damage dealt
            enemy.HealFromAlly(damageDealt * 0.20f);
        }

        private void OnMoltenDeath(EnemyBase deadEnemy)
        {
            // GDD §3.4: Molten spawns delayed fireballs on death
            Vector2 center = deadEnemy.transform.position;
            var payload = new DamagePayload
            {
                AttackerLevel = deadEnemy.Data.ZoneLevel,
                AttackerFaction = deadEnemy.Faction,
                WeaponDamage = deadEnemy.AttackDamage,
                SkillMultiplier = 1.25f,
                Type = DamageType.Fire,
                HitOrigin = center
            };

            for (int i = 0; i < 3; i++)
            {
                float angle = i * 120f * Mathf.Deg2Rad;
                Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 1.1f;
                DelayedHazardZone.SpawnDelayedBurst(
                    center + offset,
                    1.1f,
                    1.6f,
                    payload,
                    GroundTelegraph2D.EmberOrange,
                    knockback: 6f);
            }
        }

        private void CreateAuraRing()
        {
            var aura = new GameObject("EliteAura");
            aura.transform.SetParent(transform, false);
            aura.transform.localScale = Vector3.one * 1.45f;
            var sr = aura.AddComponent<SpriteRenderer>();
            sr.sprite = CreateRingSprite();
            sr.color = new Color(EliteAuraColor.r, EliteAuraColor.g, EliteAuraColor.b, 0.75f);
            M2VisualHelper.ApplySpriteSorting(sr, -2);
        }

        private static Sprite ringSprite;
        private static Sprite CreateRingSprite()
        {
            if (ringSprite != null) return ringSprite;
            const int s = 32;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            float half = s * 0.5f;
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                tex.SetPixel(x, y, (r >= 0.78f && r <= 1.0f) ? Color.white : Color.clear);
            }
            tex.Apply();
            ringSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            return ringSprite;
        }
    }
}
