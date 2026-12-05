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

        private SpriteRenderer padVisual;
        private float cycleTimer;
        private bool telegraphActive;

        public void Configure(TrapKind trapKind, Vector2 size, int zLevel, float interval = 3.2f, float offset = 0f)
        {
            kind = trapKind;
            areaSize = size;
            zoneLevel = zLevel;
            cycleInterval = interval;
            phaseOffset = offset;
            cycleTimer = offset;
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
            if (padVisual == null) padVisual = gameObject.AddComponent<SpriteRenderer>();
            padVisual.sprite = CreatePadSprite();
            padVisual.color = kind == TrapKind.LavaVent
                ? new Color32(0xFF, 0x6B, 0x1A, 0x88)
                : new Color32(0x45, 0x48, 0x56, 0xAA);
            padVisual.sortingOrder = 1;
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
            if (PhysicsLayers.PlayerLayer < 0) return;

            var req = new HitRequest
            {
                Payload = new DamagePayload
                {
                    AttackerLevel = zoneLevel,
                    AttackerFaction = FactionType.Neutral,
                    WeaponDamage = CombatFormulas.ScaleMobDamage(baseDamage, zoneLevel),
                    SkillMultiplier = 1f,
                    CritChance = 0f,
                    Type = kind == TrapKind.LavaVent ? DamageType.Fire : DamageType.Physical,
                    HitOrigin = transform.position
                },
                TargetMask = 1 << PhysicsLayers.PlayerLayer,
                ObstacleMask = PhysicsLayers.ObstacleMask,
                RequireLineOfSight = false,
                KnockbackImpulse = knockbackImpulse,
                KnockbackOrigin = transform.position
            };
            HitQuery2D.Box(transform.position, areaSize, 0f, req);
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
