using Eldoria.AI;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;
using UnityEngine.UI;

namespace Eldoria.Integration
{
    public enum DamageNumberKind
    {
        NormalHit = 0,
        CritHit = 1,
        BossHit = 2,
        BossCritHit = 3,
        PlayerDamaged = 4,
        PlayerHealed = 5
    }

    /// <summary>
    /// Pooled world-space floating combat text for player hits, crits, boss damage,
    /// player damage taken, and potion/skill healing. Lives purely in Integration
    /// without modifying M1/M2 code, and stays readable under heavy mob swarms via
    /// priority-based pool eviction, deterministic fan spreading, and damage/heal coalescing.
    /// </summary>
    public sealed class FloatingDamageNumbersController : MonoBehaviour
    {
        public const int PoolCapacity = 32;
        public const int CrowdSpeedupThreshold = 16;

        private const float WorldCanvasScale = 0.014f;
        private const int BaseFontSize = 28;
        private const float CrowdAgeMultiplier = 1.65f;
        private const float PlayerDamageCoalesceWindow = 0.12f;
        private const float HealBatchInterval = 0.35f;
        private const float HealIdleFlushDelay = 0.15f;

        private readonly struct StyleSpec
        {
            public readonly Color Color;
            public readonly float BaseScale;
            public readonly float PeakScale;
            public readonly float Lifetime;
            public readonly int Priority;
            public readonly float RiseSpeed;
            public readonly float HorizontalSpeed;

            public StyleSpec(
                Color color,
                float baseScale,
                float peakScale,
                float lifetime,
                int priority,
                float riseSpeed,
                float horizontalSpeed)
            {
                Color = color;
                BaseScale = baseScale;
                PeakScale = peakScale;
                Lifetime = lifetime;
                Priority = priority;
                RiseSpeed = riseSpeed;
                HorizontalSpeed = horizontalSpeed;
            }
        }

        private sealed class FloatingEntry
        {
            public RectTransform Rect;
            public Text Label;
            public DamageNumberKind Kind;
            public Color BaseColor;
            public Vector3 StartPosition;
            public Vector3 Velocity;
            public float BaseScale;
            public float PeakScale;
            public float Age;
            public float MaxLifetime;
            public int Priority;
            public int SequenceId;
            public bool Active;
        }

        private static readonly StyleSpec[] Styles =
        {
            // NormalHit
            new StyleSpec(new Color32(0xFF, 0xF6, 0xE5, 0xFF), 1.00f, 1.15f, 0.68f, 1, 1.15f, 0.45f),
            // CritHit
            new StyleSpec(new Color32(0xFF, 0xB8, 0x30, 0xFF), 1.32f, 1.62f, 0.85f, 3, 1.40f, 0.65f),
            // BossHit
            new StyleSpec(new Color32(0xFF, 0xEB, 0xD2, 0xFF), 1.12f, 1.28f, 0.78f, 3, 1.22f, 0.50f),
            // BossCritHit
            new StyleSpec(new Color32(0xFF, 0x98, 0x1A, 0xFF), 1.46f, 1.80f, 0.92f, 4, 1.50f, 0.72f),
            // PlayerDamaged
            new StyleSpec(new Color32(0xFF, 0x3B, 0x4E, 0xFF), 1.18f, 1.42f, 0.80f, 4, 1.28f, 0.35f),
            // PlayerHealed
            new StyleSpec(new Color32(0x3D, 0xFF, 0x88, 0xFF), 1.10f, 1.30f, 0.80f, 3, 1.18f, 0.28f)
        };

        // Upper-hemisphere fan angles (deg from +Y) to prevent overlapping texts during AoE cleaves.
        private static readonly float[] FanAnglesDeg = { -52f, 52f, -28f, 28f, -10f, 10f, -40f, 40f };

        private readonly FloatingEntry[] pool = new FloatingEntry[PoolCapacity];
        private Canvas worldCanvas;
        private Font uiFont;
        private bool initialized;
        private bool worldVisible = true;
        private int activeCount;
        private int sequenceCounter;
        private int spreadCursor;

        // Swarm coalescing state for player damage taken.
        private float playerDamageWindow;
        private int pendingPlayerDamage;
        private bool pendingPlayerCrit;
        private Vector3 pendingPlayerDamagePos;

        // Batching state for frame-by-frame potion / continuous healing.
        private float pendingHealAmount;
        private float healBatchTimer;
        private float healIdleTimer;
        private Vector3 pendingHealPos;

        public int ActiveCount => activeCount;

        public void SetWorldVisible(bool visible)
        {
            if (worldVisible == visible)
                return;

            worldVisible = visible;
            if (worldCanvas != null)
                worldCanvas.enabled = visible;

            if (!visible)
                ClearAll();
        }

        public void ClearAll()
        {
            pendingPlayerDamage = 0;
            pendingPlayerCrit = false;
            playerDamageWindow = 0f;
            pendingHealAmount = 0f;
            healBatchTimer = 0f;
            healIdleTimer = 0f;

            for (int i = 0; i < PoolCapacity; i++)
            {
                FloatingEntry entry = pool[i];
                if (entry == null || !entry.Active) continue;
                entry.Active = false;
                if (entry.Rect != null)
                    entry.Rect.gameObject.SetActive(false);
            }
            activeCount = 0;
        }

        public void ShowSkillHit(HitResult hit)
        {
            if (!worldVisible || hit.FinalDamage <= 0)
                return;

            bool isBoss = false;
            bool isElite = false;
            if (hit.Target is EnemyBase enemy)
            {
                isBoss = enemy.Role == EnemyRole.Boss;
                isElite = enemy.IsElite;
            }
            else if (hit.Target is NetworkEnemyProxy proxy)
            {
                isBoss = proxy.IsBoss;
                isElite = proxy.IsElite;
            }

            DamageNumberKind kind;
            if (isBoss)
                kind = hit.IsCrit ? DamageNumberKind.BossCritHit : DamageNumberKind.BossHit;
            else
                kind = hit.IsCrit ? DamageNumberKind.CritHit : DamageNumberKind.NormalHit;

            int priorityOverride = isElite && !hit.IsCrit && !isBoss ? 2 : -1;
            Vector3 pos = new Vector3(hit.Point.x, hit.Point.y + (isBoss ? 0.65f : 0.45f), 0f);
            SpawnNumber(pos, hit.FinalDamage, kind, priorityOverride);
        }

        public void ShowPlayerDamaged(Vector3 playerPosition, int finalDamage, bool isCrit)
        {
            if (!worldVisible || finalDamage <= 0)
                return;

            Vector3 spawnPos = playerPosition + new Vector3(0f, 0.85f, 0f);
            if (playerDamageWindow <= 0f)
            {
                // First hit renders immediately with zero lag; subsequent hits within 0.12s coalesce.
                SpawnNumber(spawnPos, finalDamage, DamageNumberKind.PlayerDamaged, isCrit ? 4 : -1, isCrit);
                playerDamageWindow = PlayerDamageCoalesceWindow;
                return;
            }

            pendingPlayerDamage += finalDamage;
            pendingPlayerCrit |= isCrit;
            pendingPlayerDamagePos = spawnPos;
        }

        public void ShowPlayerHealed(Vector3 playerPosition, float amount)
        {
            if (!worldVisible || amount <= 0f)
                return;

            pendingHealAmount += amount;
            pendingHealPos = playerPosition + new Vector3(0f, 0.95f, 0f);
            healIdleTimer = HealIdleFlushDelay;

            if (healBatchTimer <= 0f && pendingHealAmount >= 1f)
            {
                int whole = Mathf.FloorToInt(pendingHealAmount);
                pendingHealAmount -= whole;
                SpawnNumber(pendingHealPos, whole, DamageNumberKind.PlayerHealed);
                healBatchTimer = HealBatchInterval;
            }
        }

        public bool SpawnNumber(
            Vector3 worldPosition,
            int amount,
            DamageNumberKind kind,
            int priorityOverride = -1,
            bool forceCritSuffix = false)
        {
            if (!worldVisible || amount <= 0)
                return false;

            EnsureInitialized();

            StyleSpec style = Styles[(int)kind];
            int priority = priorityOverride > 0 ? priorityOverride : style.Priority;
            FloatingEntry entry = AcquireSlot(priority);
            if (entry == null)
                return false;

            float angleDeg = FanAnglesDeg[spreadCursor % FanAnglesDeg.Length];
            spreadCursor++;
            float jitterX = ((spreadCursor % 3) - 1) * 0.05f;
            float rad = angleDeg * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Sin(rad), Mathf.Cos(rad), 0f);

            entry.Kind = kind;
            entry.BaseColor = style.Color;
            entry.StartPosition = worldPosition + new Vector3(dir.x * 0.14f + jitterX, 0.04f, 0f);
            entry.Velocity = new Vector3(dir.x * style.HorizontalSpeed, dir.y * style.RiseSpeed, 0f);
            entry.BaseScale = style.BaseScale;
            entry.PeakScale = style.PeakScale;
            entry.Age = 0f;
            entry.MaxLifetime = style.Lifetime;
            entry.Priority = priority;
            entry.SequenceId = ++sequenceCounter;

            if (!entry.Active)
            {
                entry.Active = true;
                activeCount++;
            }

            entry.Label.text = FormatAmount(amount, kind, forceCritSuffix);
            entry.Label.color = style.Color;
            entry.Rect.position = entry.StartPosition;
            entry.Rect.localScale = Vector3.one * style.PeakScale;
            if (priority >= 3)
                entry.Rect.SetAsLastSibling();
            entry.Rect.gameObject.SetActive(true);
            return true;
        }

        private void Update()
        {
            Tick(Time.deltaTime);
        }

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f)
                return;

            TickCoalescing(deltaTime);

            if (activeCount <= 0)
                return;

            float lowPriorityRate = activeCount >= CrowdSpeedupThreshold ? CrowdAgeMultiplier : 1f;

            for (int i = 0; i < PoolCapacity; i++)
            {
                FloatingEntry entry = pool[i];
                if (entry == null || !entry.Active)
                    continue;

                float ageRate = entry.Priority <= 1 ? lowPriorityRate : 1f;
                entry.Age += deltaTime * ageRate;

                if (entry.Age >= entry.MaxLifetime)
                {
                    ReleaseSlot(entry);
                    continue;
                }

                float t = Mathf.Clamp01(entry.Age / entry.MaxLifetime);

                // Smooth upward deceleration arc.
                float moveEase = 1f - (1f - t) * (1f - t);
                entry.Rect.position = entry.StartPosition + entry.Velocity * (moveEase * entry.MaxLifetime * 0.65f);

                // Quick punch-in scale settle over first 18% of lifetime.
                float scale = t < 0.18f
                    ? Mathf.Lerp(entry.PeakScale, entry.BaseScale, t / 0.18f)
                    : entry.BaseScale;
                entry.Rect.localScale = Vector3.one * scale;

                // Hold crisp alpha for the first 55%, then fade smoothly.
                float alpha = t <= 0.55f ? 1f : 1f - Mathf.Clamp01((t - 0.55f) / 0.45f);
                Color c = entry.BaseColor;
                c.a = alpha;
                entry.Label.color = c;
            }
        }

        private void TickCoalescing(float deltaTime)
        {
            if (playerDamageWindow > 0f)
            {
                playerDamageWindow -= deltaTime;
                if (playerDamageWindow <= 0f && pendingPlayerDamage > 0)
                {
                    int dmg = pendingPlayerDamage;
                    bool crit = pendingPlayerCrit;
                    Vector3 pos = pendingPlayerDamagePos;
                    pendingPlayerDamage = 0;
                    pendingPlayerCrit = false;
                    SpawnNumber(pos, dmg, DamageNumberKind.PlayerDamaged, crit ? 4 : -1, crit);
                    playerDamageWindow = PlayerDamageCoalesceWindow;
                }
            }

            if (healBatchTimer > 0f)
                healBatchTimer -= deltaTime;

            if (pendingHealAmount > 0f)
            {
                healIdleTimer -= deltaTime;
                if (healBatchTimer <= 0f && pendingHealAmount >= 1f)
                {
                    int whole = Mathf.FloorToInt(pendingHealAmount);
                    pendingHealAmount -= whole;
                    SpawnNumber(pendingHealPos, whole, DamageNumberKind.PlayerHealed);
                    healBatchTimer = HealBatchInterval;
                }
                else if (healIdleTimer <= 0f)
                {
                    int finalHeal = Mathf.RoundToInt(pendingHealAmount);
                    pendingHealAmount = 0f;
                    if (finalHeal > 0)
                        SpawnNumber(pendingHealPos, finalHeal, DamageNumberKind.PlayerHealed);
                }
            }
        }

        private FloatingEntry AcquireSlot(int incomingPriority)
        {
            FloatingEntry bestFallback = null;

            for (int i = 0; i < PoolCapacity; i++)
            {
                FloatingEntry entry = pool[i];
                if (!entry.Active)
                    return entry;

                if (bestFallback == null || IsBetterEvictionCandidate(entry, bestFallback))
                    bestFallback = entry;
            }

            // Never let low-priority creep spam overwrite an active Boss/Crit/Player number.
            if (bestFallback != null && bestFallback.Priority > incomingPriority)
                return null;

            return bestFallback;
        }

        private static bool IsBetterEvictionCandidate(FloatingEntry candidate, FloatingEntry currentBest)
        {
            if (candidate.Priority != currentBest.Priority)
                return candidate.Priority < currentBest.Priority;
            return candidate.SequenceId < currentBest.SequenceId;
        }

        private void ReleaseSlot(FloatingEntry entry)
        {
            if (!entry.Active)
                return;

            entry.Active = false;
            activeCount = Mathf.Max(0, activeCount - 1);
            if (entry.Rect != null)
                entry.Rect.gameObject.SetActive(false);
        }

        private void EnsureInitialized()
        {
            if (initialized)
                return;

            initialized = true;
            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var canvasGo = new GameObject("FloatingDamageNumbersCanvas");
            canvasGo.transform.SetParent(transform, false);
            canvasGo.transform.position = Vector3.zero;
            canvasGo.transform.rotation = Quaternion.identity;
            canvasGo.transform.localScale = Vector3.one * WorldCanvasScale;

            worldCanvas = canvasGo.AddComponent<Canvas>();
            worldCanvas.renderMode = RenderMode.WorldSpace;
            worldCanvas.overrideSorting = true;
            worldCanvas.sortingLayerID = M2VisualHelper.EntitySortingLayerId;
            worldCanvas.sortingOrder = 120;
            worldCanvas.enabled = worldVisible;

            for (int i = 0; i < PoolCapacity; i++)
                pool[i] = CreatePooledEntry(canvasGo.transform, i);
        }

        private FloatingEntry CreatePooledEntry(Transform parent, int index)
        {
            var go = new GameObject($"DmgNum_{index}");
            go.transform.SetParent(parent, false);
            go.SetActive(false);

            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(180f, 60f);

            var label = go.AddComponent<Text>();
            label.font = uiFont;
            label.fontSize = BaseFontSize;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;

            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.92f);
            outline.effectDistance = new Vector2(1.4f, -1.4f);

            return new FloatingEntry
            {
                Rect = rect,
                Label = label,
                Active = false
            };
        }

        private static string FormatAmount(int amount, DamageNumberKind kind, bool forceCritSuffix)
        {
            switch (kind)
            {
                case DamageNumberKind.CritHit:
                case DamageNumberKind.BossCritHit:
                    return $"{amount}!";
                case DamageNumberKind.PlayerDamaged:
                    return forceCritSuffix ? $"-{amount}!" : $"-{amount}";
                case DamageNumberKind.PlayerHealed:
                    return $"+{amount}";
                default:
                    return amount.ToString();
            }
        }
    }
}
