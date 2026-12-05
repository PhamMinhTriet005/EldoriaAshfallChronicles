using System.Collections.Generic;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.Gameplay
{
    /// <summary>
    /// Shows <see cref="SharedVfxSet"/> status effects on one unit (player, dummy or monster) by polling its
    /// state every frame: stun (<see cref="IStunnable"/>), burn (<see cref="IgniteStatus"/>), shield, heal and
    /// armor buff (<see cref="PlayerCombatant"/>). Visual only; added on demand with <see cref="Ensure"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StatusVfxDriver : MonoBehaviour
    {
        [Tooltip("Optional. Becomes SharedVfxSet.Active if no scene set one, so a prefab works in any scene.")]
        [SerializeField] private SharedVfxSet sharedVfx;

        private sealed class Loop
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public float Elapsed;
        }

        private IStunnable stunnable;
        private PlayerCombatant combatant;
        private IgniteStatus ignite;
        private SpriteRenderer unitSprite;
        private Collider2D[] colliders;

        private Loop stunLoop, burnLoop, shieldLoop;
        private float lastShield;
        private float healTickTimer;
        private bool wasHealing;

        // Armor buff scale with a constant world-space hitbox.
        private Vector3 baseScale;
        private float visualScale = 1f;
        private readonly Dictionary<Collider2D, (Vector2 size, Vector2 offset, float radius)> baseShapes =
            new Dictionary<Collider2D, (Vector2, Vector2, float)>();

        public float VisualScale => visualScale;

        public static StatusVfxDriver Ensure(GameObject unit)
        {
            if (unit == null) return null;
            return unit.TryGetComponent(out StatusVfxDriver driver) ? driver : unit.AddComponent<StatusVfxDriver>();
        }

        private void Awake()
        {
            if (sharedVfx != null && SharedVfxSet.Active == null) SharedVfxSet.Active = sharedVfx;
            stunnable = GetComponent<IStunnable>();
            combatant = GetComponent<PlayerCombatant>();
            ResolveUnitSprite();
            colliders = GetComponents<Collider2D>();
            baseScale = transform.localScale;
            foreach (Collider2D col in colliders)
            {
                switch (col)
                {
                    case CircleCollider2D c: baseShapes[col] = (Vector2.zero, c.offset, c.radius); break;
                    case BoxCollider2D b: baseShapes[col] = (b.size, b.offset, 0f); break;
                    case CapsuleCollider2D k: baseShapes[col] = (k.size, k.offset, 0f); break;
                }
            }
            if (combatant != null)
            {
                combatant.Healed += OnHealed;
                lastShield = combatant.Shield;
            }
        }

        private void OnDestroy()
        {
            if (combatant != null) combatant.Healed -= OnHealed;
        }

        private void OnDisable()
        {
            SetLoop(ref stunLoop, false, default);
            SetLoop(ref burnLoop, false, default);
            SetLoop(ref shieldLoop, false, default);
        }

        private void LateUpdate()
        {
            SharedVfxSet set = SharedVfxSet.Active;
            if (set == null) return;

            bool dead = combatant != null && combatant.IsDead;

            if (ignite == null) ignite = GetComponent<IgniteStatus>();
            SetLoop(ref stunLoop, !dead && stunnable != null && stunnable.IsStunned, set.StunLoop);
            SetLoop(ref burnLoop, !dead && ignite != null && ignite.enabled && ignite.StackCount > 0, set.BurnLoop);

            if (combatant != null)
            {
                float shield = combatant.Shield;
                if (shield > lastShield + 0.01f) SpriteVfx.Play(set.ShieldGain, transform.position, Vector2.right);
                lastShield = shield;
                SetLoop(ref shieldLoop, !dead && shield > 0f, set.ShieldLoop);

                if (wasHealing)
                {
                    healTickTimer -= Time.deltaTime;
                    if (healTickTimer <= -set.HealTickInterval) wasHealing = false; // no heal for a while: next one is a new burst
                }

                float target = combatant.ArmorBuff > 0f && !dead ? set.ArmorBuffVisualScale : 1f;
                visualScale = Mathf.MoveTowards(visualScale, target, set.ArmorBuffScaleSpeed * Time.deltaTime);
                ApplyVisualScale();
            }

            UpdateLoop(stunLoop, set.StunLoop);
            UpdateLoop(burnLoop, set.BurnLoop);
            UpdateLoop(shieldLoop, set.ShieldLoop);
        }

        private void OnHealed(float amount)
        {
            SharedVfxSet set = SharedVfxSet.Active;
            if (set == null) return;
            if (!wasHealing)
            {
                wasHealing = true;
                healTickTimer = set.HealTickInterval;
                SpriteVfx.Play(set.HealBurst, transform.position, Vector2.up);
                return;
            }
            if (healTickTimer <= 0f)
            {
                healTickTimer = set.HealTickInterval;
                Vector2 jitter = Random.insideUnitCircle * 0.3f;
                SpriteVfx.Play(set.HealTick, (Vector2)transform.position + jitter, Vector2.up);
            }
        }

        // ------------------------------------------------------------------ armor buff: bigger sprite, same hitbox

        private void ApplyVisualScale()
        {
            float current = transform.localScale.x / Mathf.Max(1e-4f, baseScale.x);
            if (Mathf.Abs(current - visualScale) < 1e-4f) return;

            transform.localScale = baseScale * visualScale;
            foreach (KeyValuePair<Collider2D, (Vector2 size, Vector2 offset, float radius)> pair in baseShapes)
            {
                (Vector2 size, Vector2 offset, float radius) = pair.Value;
                switch (pair.Key)
                {
                    case CircleCollider2D c: c.radius = radius / visualScale; c.offset = offset / visualScale; break;
                    case BoxCollider2D b: b.size = size / visualScale; b.offset = offset / visualScale; break;
                    case CapsuleCollider2D k: k.size = size / visualScale; k.offset = offset / visualScale; break;
                }
            }
        }

        // ------------------------------------------------------------------ looping status effects

        private void SetLoop(ref Loop loop, bool active, in LoopVfx vfx)
        {
            if (active && vfx.IsValid)
            {
                if (loop == null)
                {
                    var go = new GameObject("StatusVfx");
                    go.transform.SetParent(transform, false);
                    loop = new Loop { Transform = go.transform, Renderer = go.AddComponent<SpriteRenderer>() };
                    if (SpriteVfx.UnlitMaterial != null) loop.Renderer.sharedMaterial = SpriteVfx.UnlitMaterial;
                }
                if (!loop.Transform.gameObject.activeSelf)
                {
                    loop.Elapsed = 0f;
                    loop.Transform.gameObject.SetActive(true);
                }
            }
            else if (loop != null && loop.Transform != null && loop.Transform.gameObject.activeSelf)
            {
                loop.Transform.gameObject.SetActive(false);
            }
        }

        private void UpdateLoop(Loop loop, in LoopVfx vfx)
        {
            if (unitSprite == null) ResolveUnitSprite(); // e.g. moved to a child after a class change
            if (loop == null || loop.Transform == null || !loop.Transform.gameObject.activeSelf || !vfx.IsValid) return;

            loop.Elapsed += Time.deltaTime;
            int index = (int)(loop.Elapsed * Mathf.Max(1f, vfx.FrameRate)) % vfx.Frames.Length;
            loop.Renderer.sprite = vfx.Frames[index];
            loop.Renderer.color = new Color(1f, 1f, 1f, vfx.Alpha > 0f ? vfx.Alpha : 1f);
            if (unitSprite != null)
            {
                loop.Renderer.sortingLayerID = unitSprite.sortingLayerID;
                loop.Renderer.sortingOrder = unitSprite.sortingOrder + (vfx.BehindUnit ? -1 : 2);
            }

            // World-space size and placement regardless of the unit's own scale (e.g. armor buff growth).
            Vector2 anchor = transform.position;
            if (vfx.AboveHead) anchor.y = TopOfUnit() + 0.15f;
            loop.Transform.position = anchor + vfx.Offset;
            Vector3 parent = transform.lossyScale;
            float s = vfx.Scale > 0f ? vfx.Scale : 1f;
            loop.Transform.localScale = new Vector3(s / Mathf.Max(1e-4f, Mathf.Abs(parent.x)), s / Mathf.Max(1e-4f, Mathf.Abs(parent.y)), 1f);
        }

        /// <summary>The unit's body renderer (players keep it on a "Visual" child), never one of our own loop renderers.</summary>
        private void ResolveUnitSprite()
        {
            if (TryGetComponent(out PlayerController pc) && pc.BodySprite != null) { unitSprite = pc.BodySprite; return; }
            unitSprite = GetComponent<SpriteRenderer>();
            if (unitSprite != null) return;
            foreach (SpriteRenderer sr in GetComponentsInChildren<SpriteRenderer>(true))
                if (sr.gameObject.name != "StatusVfx") { unitSprite = sr; return; }
        }

        private float TopOfUnit()
        {
            float top = transform.position.y;
            if (unitSprite != null && unitSprite.sprite != null) top = Mathf.Max(top, unitSprite.bounds.max.y);
            foreach (Collider2D col in colliders)
                if (col != null && col.enabled) top = Mathf.Max(top, col.bounds.max.y);
            return top;
        }
    }
}
