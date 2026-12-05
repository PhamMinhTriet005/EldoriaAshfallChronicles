using System.Collections.Generic;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    public enum TrapKind
    {
        KnockbackSpikes,
        LavaVent
    }

    /// <summary>
    /// Rhythmic environmental hazard for Dungeon Zone 2 &amp; Zone 3 narrow corridor (GDD §4.2):
    /// renders a 0.9s high-contrast red box telegraph before triggering damage + knockback impulse.
    /// Supports both standalone pads (Lava Vents) and invisible triggers overlaid directly onto
    /// Triet's painted WalkInFront spike tiles (showPadVisual = false).
    /// </summary>
    public class DungeonTrapHazard : MonoBehaviour
    {
        [SerializeField] private TrapKind kind = TrapKind.KnockbackSpikes;
        [SerializeField] private Vector2 areaSize = new Vector2(2.6f, 2.0f);
        [SerializeField] private int zoneLevel = 3;
        [SerializeField] private float cycleInterval = 3.2f;
        [SerializeField] private float telegraphDuration = 0.9f;
        [SerializeField] private float baseDamage = 22f;
        [SerializeField] private float knockbackImpulse = 9.5f;
        [SerializeField] private float phaseOffset;
        [SerializeField] private bool showPadVisual = true;

        private SpriteRenderer padVisual;
        private float cycleTimer;
        private bool telegraphActive;

        public Vector2 AreaSize => areaSize;
        public bool ShowPadVisual => showPadVisual;

        public void Configure(TrapKind trapKind, Vector2 size, int zLevel, float interval = 3.2f, float offset = 0f, bool showPad = true)
        {
            kind = trapKind;
            areaSize = size;
            zoneLevel = zLevel;
            cycleInterval = interval;
            phaseOffset = offset;
            cycleTimer = offset;
            showPadVisual = showPad;
            SetupVisual();
        }

        private void Awake()
        {
            cycleTimer = phaseOffset;
            SetupVisual();
        }

        private void SetupVisual()
        {
            padVisual = GetComponent<SpriteRenderer>();
            if (!showPadVisual)
            {
                if (padVisual != null) padVisual.enabled = false;
                transform.localScale = Vector3.one;
                return;
            }

            if (padVisual == null) padVisual = gameObject.AddComponent<SpriteRenderer>();
            padVisual.enabled = true;
            padVisual.sprite = CreatePadSprite();
            padVisual.color = kind == TrapKind.LavaVent
                ? new Color32(0xFF, 0x6B, 0x1A, 0x88)
                : new Color32(0x45, 0x48, 0x56, 0xAA);
            M2VisualHelper.ApplySpriteSorting(padVisual, -6);
            transform.localScale = new Vector3(areaSize.x, areaSize.y, 1f);
        }

        private void Update()
        {
            if (telegraphActive) return;

            cycleTimer += Time.deltaTime;
            if (cycleTimer >= cycleInterval)
            {
                cycleTimer = 0f;
                TriggerTrapCycle();
            }
        }

        private void TriggerTrapCycle()
        {
            telegraphActive = true;
            GroundTelegraph2D.SpawnBox(transform.position, areaSize, telegraphDuration, GroundTelegraph2D.WarningRed, () =>
            {
                telegraphActive = false;
                DeliverTrapHit();
            });
        }

        private void DeliverTrapHit()
        {
            // Brief active strike flash right on top of the painted spike/vent area
            GroundTelegraph2D.SpawnBox(transform.position, areaSize, 0.18f, new Color32(0xFF, 0x35, 0x35, 0xDD), null);

            var payload = new DamagePayload
            {
                AttackerLevel = zoneLevel,
                AttackerFaction = FactionType.Neutral,
                WeaponDamage = CombatFormulas.ScaleMobDamage(baseDamage, zoneLevel),
                SkillMultiplier = 1f,
                CritChance = 0f,
                Type = kind == TrapKind.LavaVent ? DamageType.Fire : DamageType.Physical,
                HitOrigin = transform.position
            };
            EnemyHitQuery2D.Box(transform.position, areaSize, payload, knockbackImpulse, requireLoS: false);
        }

        /// <summary>
        /// Groups contiguous 4-connected grid cells (each cell occupying [x, x+1] x [y, y+1] in world space)
        /// into sorted world-space Bounds clusters matching painted map trap patches.
        /// </summary>
        public static List<Bounds> ExtractTrapClusterBounds(IReadOnlyCollection<Vector2Int> trapCells)
        {
            var result = new List<Bounds>();
            if (trapCells == null || trapCells.Count == 0) return result;

            var remaining = new HashSet<Vector2Int>(trapCells);
            var dirs = new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

            foreach (Vector2Int start in trapCells)
            {
                if (!remaining.Remove(start)) continue;

                var q = new Queue<Vector2Int>();
                q.Enqueue(start);
                int minX = start.x, maxX = start.x;
                int minY = start.y, maxY = start.y;

                while (q.Count > 0)
                {
                    Vector2Int cur = q.Dequeue();
                    if (cur.x < minX) minX = cur.x;
                    if (cur.x > maxX) maxX = cur.x;
                    if (cur.y < minY) minY = cur.y;
                    if (cur.y > maxY) maxY = cur.y;

                    for (int i = 0; i < dirs.Length; i++)
                    {
                        Vector2Int nxt = cur + dirs[i];
                        if (remaining.Remove(nxt))
                        {
                            q.Enqueue(nxt);
                        }
                    }
                }

                Vector3 center = new Vector3((minX + maxX + 1) * 0.5f, (minY + maxY + 1) * 0.5f, 0f);
                Vector3 size = new Vector3((maxX - minX + 1), (maxY - minY + 1), 1f);
                result.Add(new Bounds(center, size));
            }

            result.Sort((a, b) => a.center.y.CompareTo(b.center.y));
            return result;
        }

        private static Sprite padSprite;
        private static Sprite CreatePadSprite()
        {
            if (padSprite != null) return padSprite;
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                bool rim = x == 0 || y == 0 || x == 15 || y == 15;
                bool spike = (x == 4 || x == 11) && (y == 4 || y == 11);
                tex.SetPixel(x, y, rim || spike ? Color.white : new Color(1f, 1f, 1f, 0.35f));
            }
            tex.Apply();
            padSprite = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            return padSprite;
        }
    }
}
