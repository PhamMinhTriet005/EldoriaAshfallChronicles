using System.Collections;
using System.Collections.Generic;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.Combat.Inventory
{
    public enum WorldDropKind
    {
        GearItem,
        AshShards,
        UnstableEmber,
        PotionOrb
    }

    /// <summary>
    /// World pickup implementing IInteractable (G key via PlayerController) with GDD §6.1/6.2
    /// vertical rarity beams (White, Blue, Gold #F4C430, Ember Orange #FF6B1A), auto-pickup for
    /// currencies/orbs, tiered despawn lifetimes, and a global floor cap to keep grinding maps clean.
    /// </summary>
    [DisallowMultipleComponent]
    public class WorldLootDrop : MonoBehaviour, IInteractable
    {
        public const float DefaultOwnershipLockSeconds = 10f;
        public const float CommonLifetimeSeconds = 60f;
        public const float RareLifetimeSeconds = 90f;
        public const float LegendaryLifetimeSeconds = 120f;
        public const float MythicLifetimeSeconds = 180f;
        public const float DespawnWarningSeconds = 8f;
        public const int MaxActiveFloorDrops = 48;

        private static readonly List<WorldLootDrop> ActiveDrops = new List<WorldLootDrop>(64);
        private static Sprite fallbackIconSprite;
        private static Sprite beamSprite;

        [SerializeField] private WorldDropKind dropKind = WorldDropKind.GearItem;
        [SerializeField] private int currencyAmount;
        [SerializeField] private float autoPickupRadius = 1.15f;
        [SerializeField] private float lifetimeSeconds = CommonLifetimeSeconds;
        [SerializeField] private AudioClip pickupClip;

        private ItemInstance item;
        private SpriteRenderer iconRenderer;
        private SpriteRenderer beamRenderer;
        private Color baseIconColor = Color.white;
        private Color baseBeamColor = Color.white;
        private float spawnTime;
        private Vector2 startPos;
        private Vector2 targetPos;
        private bool consumed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetLootStaticHooks()
        {
            OnInteractIntercept = null;
            ResolveLocalClientId = null;
            ArePartyMatesResolver = null;
            MaxActiveDropsOverrideForTests = -1;
            ActiveDrops.Clear();
        }

        public static System.Func<WorldLootDrop, bool> OnInteractIntercept;
        public static System.Func<ulong> ResolveLocalClientId;
        public static System.Func<ulong, ulong, bool> ArePartyMatesResolver;
        public static int MaxActiveDropsOverrideForTests { get; set; } = -1;

        public ulong OwnerClientId { get; private set; }
        public string OwnerName { get; private set; } = string.Empty;
        public float OwnershipUnlockTime { get; private set; }
        public bool IsPartyShared { get; private set; }
        public bool HasOwnershipLock => !IsPartyShared && !string.IsNullOrEmpty(OwnerName) && Time.time < OwnershipUnlockTime;
        public float OwnershipRemainingSeconds => HasOwnershipLock ? Mathf.Max(0f, OwnershipUnlockTime - Time.time) : 0f;

        public ItemInstance Item => item;
        public WorldDropKind DropKind => dropKind;
        public int CurrencyAmount => currencyAmount;
        public CurrencyType Currency => dropKind == WorldDropKind.UnstableEmber ? CurrencyType.UnstableEmber : CurrencyType.AshShards;
        public bool IsConsumed => consumed;
        public float LifetimeSeconds => lifetimeSeconds;
        public float RemainingLifetimeSeconds => lifetimeSeconds > 0f ? Mathf.Max(0f, (spawnTime + lifetimeSeconds) - Time.time) : float.PositiveInfinity;
        public static int ActiveDropCount
        {
            get
            {
                PruneNullDrops();
                return ActiveDrops.Count;
            }
        }

        public void SetLifetime(float seconds) => lifetimeSeconds = seconds;

        public static float GetDefaultLifetime(WorldDropKind kind, ItemRarity rarity)
        {
            if (kind == WorldDropKind.GearItem)
            {
                return rarity switch
                {
                    ItemRarity.Prismatic => MythicLifetimeSeconds,
                    ItemRarity.EmberForged => LegendaryLifetimeSeconds,
                    ItemRarity.Rare => RareLifetimeSeconds,
                    _ => CommonLifetimeSeconds
                };
            }
            return kind == WorldDropKind.UnstableEmber ? RareLifetimeSeconds : CommonLifetimeSeconds;
        }

        private int GetEvictionPriority()
        {
            if (dropKind == WorldDropKind.GearItem && item != null)
            {
                return item.Rarity switch
                {
                    ItemRarity.Prismatic => 6,
                    ItemRarity.EmberForged => 5,
                    ItemRarity.Rare => 4,
                    ItemRarity.Magic => 2,
                    _ => 1
                };
            }
            return dropKind == WorldDropKind.UnstableEmber ? 3 : 0;
        }

        public void ConfigureOwnership(ulong ownerClientId, string ownerName, float lockDurationSeconds, bool isPartyShared)
        {
            OwnerClientId = ownerClientId;
            OwnerName = ownerName ?? string.Empty;
            IsPartyShared = isPartyShared;
            OwnershipUnlockTime = (!isPartyShared && !string.IsNullOrEmpty(OwnerName) && lockDurationSeconds > 0f)
                ? Time.time + lockDurationSeconds
                : 0f;
        }

        public bool CanBeLootedBy(ulong claimerClientId, bool isPartyMateWithOwner, out float remainingSeconds)
        {
            if (IsPartyShared || !HasOwnershipLock || claimerClientId == OwnerClientId)
            {
                remainingSeconds = 0f;
                return true;
            }

            remainingSeconds = OwnershipRemainingSeconds;
            return false;
        }

        public bool CanLocalPlayerLoot(out float remainingSeconds)
        {
            ulong localId = ResolveLocalClientId != null ? ResolveLocalClientId() : 0UL;
            bool sameParty = ArePartyMatesResolver != null && ArePartyMatesResolver(OwnerClientId, localId);
            return CanBeLootedBy(localId, sameParty, out remainingSeconds);
        }

        public static string FormatLockedMessage(string ownerName, float remainingSeconds)
        {
            int secs = Mathf.Max(1, Mathf.CeilToInt(remainingSeconds));
            return $"This item belongs to {ownerName} ({secs}s left)";
        }

        public static string FormatLockedPrompt(string ownerName, float remainingSeconds)
        {
            int secs = Mathf.Max(1, Mathf.CeilToInt(remainingSeconds));
            return $"Belongs to {ownerName} ({secs}s)";
        }

        public string InteractPrompt
        {
            get
            {
                string basePrompt;
                if (dropKind == WorldDropKind.GearItem && item != null)
                    basePrompt = $"[G] Pick up {item.DisplayName} ({item.Rarity})";
                else if (dropKind == WorldDropKind.AshShards)
                    basePrompt = $"[G] {currencyAmount} Ash Shards";
                else if (dropKind == WorldDropKind.UnstableEmber)
                    basePrompt = $"[G] {currencyAmount} Unstable Ember";
                else
                    basePrompt = "[G] Health Potion Orb";

                if (!CanLocalPlayerLoot(out float rem))
                    return $"{basePrompt} — {FormatLockedPrompt(OwnerName, rem)}";
                return basePrompt;
            }
        }

        public static WorldLootDrop SpawnGear(ItemInstance rolledItem, Vector2 position, Sprite icon = null, AudioClip sfx = null)
        {
            if (rolledItem == null) return null;
            WorldLootDrop drop = CreateBase("Loot_" + rolledItem.DisplayName, position, sfx);
            drop.dropKind = WorldDropKind.GearItem;
            drop.item = rolledItem;
            drop.lifetimeSeconds = GetDefaultLifetime(WorldDropKind.GearItem, rolledItem.Rarity);
            Sprite resolvedIcon = icon != null
                ? icon
                : (rolledItem.CachedIcon != null ? rolledItem.CachedIcon : ItemIconRegistry.GetIcon(rolledItem.BaseData?.IconResourceKey));
            if (rolledItem.CachedIcon == null && resolvedIcon != null) rolledItem.CachedIcon = resolvedIcon;
            drop.SetupVisuals(resolvedIcon, ItemInstance.GetRarityColor(rolledItem.Rarity), showBeam: true);
            RegisterAndEnforceCap(drop);
            return drop;
        }

        public static WorldLootDrop SpawnCurrency(CurrencyType currency, int amount, Vector2 position, Sprite icon = null, AudioClip sfx = null)
        {
            if (amount <= 0) return null;
            WorldDropKind kind = currency == CurrencyType.UnstableEmber ? WorldDropKind.UnstableEmber : WorldDropKind.AshShards;
            Color tint = currency == CurrencyType.UnstableEmber
                ? new Color32(0xFF, 0x6B, 0x1A, 0xFF)
                : new Color(0.82f, 0.85f, 0.90f, 1f);

            WorldLootDrop drop = CreateBase($"Drop_{currency}_{amount}", position, sfx);
            drop.dropKind = kind;
            drop.currencyAmount = amount;
            drop.lifetimeSeconds = GetDefaultLifetime(kind, ItemRarity.Common);
            Sprite resolvedIcon = icon != null ? icon : ItemIconRegistry.GetCurrencyIcon(currency);
            drop.SetupVisuals(resolvedIcon, tint, showBeam: currency == CurrencyType.UnstableEmber);
            RegisterAndEnforceCap(drop);
            return drop;
        }

        public static WorldLootDrop SpawnPotionOrb(Vector2 position, Sprite icon = null, AudioClip sfx = null)
        {
            WorldLootDrop drop = CreateBase("Drop_PotionOrb", position, sfx);
            drop.dropKind = WorldDropKind.PotionOrb;
            drop.lifetimeSeconds = GetDefaultLifetime(WorldDropKind.PotionOrb, ItemRarity.Common);
            Sprite resolvedIcon = icon != null ? icon : ItemIconRegistry.GetPotionOrbIcon();
            drop.SetupVisuals(resolvedIcon, new Color32(0x3A, 0x5F, 0x43, 0xFF), showBeam: false);
            RegisterAndEnforceCap(drop);
            return drop;
        }

        private static WorldLootDrop CreateBase(string name, Vector2 position, AudioClip sfx)
        {
            var go = new GameObject(name);
            Vector2 scatter = Random.insideUnitCircle * 0.75f;
            go.transform.position = position;

            var col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.65f;

            var drop = go.AddComponent<WorldLootDrop>();
            drop.startPos = position;
            drop.targetPos = position + scatter;
            drop.spawnTime = Time.time;
            drop.pickupClip = sfx;
            return drop;
        }

        private void SetupVisuals(Sprite icon, Color rarityColor, bool showBeam)
        {
            int playerSortingId = SortingLayer.NameToID("Player");

            iconRenderer = gameObject.AddComponent<SpriteRenderer>();
            iconRenderer.sprite = icon != null ? icon : GetFallbackIconSprite();
            baseIconColor = icon != null ? Color.Lerp(Color.white, rarityColor, 0.2f) : rarityColor;
            iconRenderer.color = baseIconColor;
            if (playerSortingId != 0) iconRenderer.sortingLayerID = playerSortingId;
            iconRenderer.sortingOrder = 8;
            if (icon == null) transform.localScale = Vector3.one * 0.45f;
            else transform.localScale = Vector3.one * 0.85f;

            if (showBeam)
            {
                var beamGo = new GameObject("RarityBeam");
                beamGo.transform.SetParent(transform, false);
                beamGo.transform.localPosition = new Vector3(0f, 0.85f, 0f);
                beamGo.transform.localScale = new Vector3(0.22f, 1.8f, 1f);
                beamRenderer = beamGo.AddComponent<SpriteRenderer>();
                beamRenderer.sprite = GetBeamSprite();
                baseBeamColor = new Color(rarityColor.r, rarityColor.g, rarityColor.b, 0.68f);
                beamRenderer.color = baseBeamColor;
                if (playerSortingId != 0) beamRenderer.sortingLayerID = playerSortingId;
                beamRenderer.sortingOrder = 7;
            }
        }

        private static void RegisterAndEnforceCap(WorldLootDrop added)
        {
            PruneNullDrops();
            if (added != null && !ActiveDrops.Contains(added))
                ActiveDrops.Add(added);

            int cap = MaxActiveDropsOverrideForTests > 0 ? MaxActiveDropsOverrideForTests : MaxActiveFloorDrops;
            while (ActiveDrops.Count > cap)
            {
                WorldLootDrop victim = PickEvictionCandidate(added);
                if (victim == null)
                    break;
                victim.ExpireDespawn();
            }
        }

        private static WorldLootDrop PickEvictionCandidate(WorldLootDrop exclude)
        {
            WorldLootDrop best = null;
            int bestPriority = int.MaxValue;
            float oldestSpawn = float.MaxValue;

            for (int i = 0; i < ActiveDrops.Count; i++)
            {
                WorldLootDrop candidate = ActiveDrops[i];
                if (candidate == null || candidate == exclude || candidate.consumed || candidate.lifetimeSeconds <= 0f)
                    continue;

                int prio = candidate.GetEvictionPriority();
                if (prio < bestPriority || (prio == bestPriority && candidate.spawnTime < oldestSpawn))
                {
                    bestPriority = prio;
                    oldestSpawn = candidate.spawnTime;
                    best = candidate;
                }
            }

            return best;
        }

        private static void PruneNullDrops()
        {
            for (int i = ActiveDrops.Count - 1; i >= 0; i--)
            {
                if (ActiveDrops[i] == null || ActiveDrops[i].consumed)
                    ActiveDrops.RemoveAt(i);
            }
        }

        public bool EvaluateLifecycle(float currentTime)
        {
            if (consumed)
                return false;

            if (dropKind == WorldDropKind.GearItem && item != null && ItemInstance.IsRainbowRarity(item.Rarity))
            {
                Color rainbow = ItemInstance.GetAnimatedRarityColor(ItemRarity.Prismatic, currentTime, 0.1f);
                baseIconColor = iconRenderer != null && iconRenderer.sprite != GetFallbackIconSprite()
                    ? Color.Lerp(Color.white, rainbow, 0.35f)
                    : rainbow;
                baseBeamColor = new Color(rainbow.r, rainbow.g, rainbow.b, 0.80f);
                if (iconRenderer != null) iconRenderer.color = baseIconColor;
                if (beamRenderer != null) beamRenderer.color = baseBeamColor;
            }

            if (lifetimeSeconds <= 0f)
                return false;

            float remaining = (spawnTime + lifetimeSeconds) - currentTime;
            if (remaining <= 0f)
            {
                ExpireDespawn();
                return true;
            }

            if (remaining <= DespawnWarningSeconds)
            {
                float alpha = 0.28f + 0.72f * (0.5f + 0.5f * Mathf.Sin(currentTime * 18f));
                if (iconRenderer != null)
                {
                    Color c = baseIconColor;
                    c.a = baseIconColor.a * alpha;
                    iconRenderer.color = c;
                }
                if (beamRenderer != null)
                {
                    Color b = baseBeamColor;
                    b.a = baseBeamColor.a * alpha;
                    beamRenderer.color = b;
                }
            }

            return false;
        }

        public void ExpireDespawn()
        {
            if (consumed) return;
            consumed = true;
            ActiveDrops.Remove(this);
            if (Application.isPlaying)
                Destroy(gameObject);
            else
                DestroyImmediate(gameObject);
        }

        private void OnDestroy()
        {
            ActiveDrops.Remove(this);
        }

        private void Update()
        {
            if (consumed) return;
            if (EvaluateLifecycle(Time.time)) return;

            float age = Time.time - spawnTime;
            if (age < 0.25f)
            {
                float t = age / 0.25f;
                Vector2 pos = Vector2.Lerp(startPos, targetPos, t);
                pos.y += Mathf.Sin(t * Mathf.PI) * 0.45f;
                transform.position = pos;
            }

            if (dropKind != WorldDropKind.GearItem && age > 0.3f)
            {
                if (!CanLocalPlayerLoot(out _)) return;

                int playerLayer = PhysicsLayers.PlayerLayer;
                if (playerLayer >= 0)
                {
                    Collider2D hit = Physics2D.OverlapCircle(transform.position, autoPickupRadius, 1 << playerLayer);
                    if (hit != null && hit.TryGetComponent(out PlayerCombatant pc) && !pc.IsDead)
                    {
                        TryCollectBy(pc.gameObject);
                    }
                }
            }
        }

        public bool CanInteract(ulong clientId) => !consumed;

        public void InteractServer(ulong clientId)
        {
            if (consumed) return;
            bool sameParty = ArePartyMatesResolver != null && ArePartyMatesResolver(OwnerClientId, clientId);
            if (!CanBeLootedBy(clientId, sameParty, out float rem))
            {
                CombatEvents.RaiseStatusBanner(FormatLockedMessage(OwnerName, rem));
                return;
            }
            if (OnInteractIntercept != null && OnInteractIntercept(this)) return;

            int playerLayer = PhysicsLayers.PlayerLayer;
            Collider2D hit = playerLayer >= 0
                ? Physics2D.OverlapCircle(transform.position, 2.2f, 1 << playerLayer)
                : null;

            GameObject playerGo = hit != null ? hit.gameObject : GameObject.FindWithTag("Player");
            if (playerGo != null) TryCollectBy(playerGo);
        }

        public void ConsumeSilent()
        {
            if (consumed) return;
            consumed = true;
            ActiveDrops.Remove(this);
            if (pickupClip != null) AudioSource.PlayClipAtPoint(pickupClip, transform.position, 0.7f);
            if (Application.isPlaying)
                Destroy(gameObject);
            else
                DestroyImmediate(gameObject);
        }

        private void TryCollectBy(GameObject playerGo)
        {
            if (consumed || playerGo == null) return;

            switch (dropKind)
            {
                case WorldDropKind.GearItem:
                    PlayerInventory inv = playerGo.GetComponentInParent<PlayerInventory>();
                    if (inv == null || !inv.AddItem(item))
                    {
                        CombatEvents.RaiseStatusBanner("Inventory full! Salvage gear [I] first.");
                        return;
                    }
                    CombatEvents.RaiseStatusBanner($"Looted: {item.DisplayName}");
                    break;

                case WorldDropKind.AshShards:
                    PlayerWallet w1 = playerGo.GetComponentInParent<PlayerWallet>();
                    w1?.Add(CurrencyType.AshShards, currencyAmount);
                    break;

                case WorldDropKind.UnstableEmber:
                    PlayerWallet w2 = playerGo.GetComponentInParent<PlayerWallet>();
                    w2?.Add(CurrencyType.UnstableEmber, currencyAmount);
                    CombatEvents.RaiseStatusBanner($"+{currencyAmount} Unstable Ember");
                    break;

                case WorldDropKind.PotionOrb:
                    PlayerCombatant pc = playerGo.GetComponentInParent<PlayerCombatant>();
                    if (pc == null || pc.PotionCharges >= PlayerCombatant.MaxPotionCharges) return;
                    pc.RefillPotion(1);
                    CombatEvents.RaiseStatusBanner("Potion Refilled (+1)");
                    break;
            }

            consumed = true;
            ActiveDrops.Remove(this);
            if (pickupClip != null) AudioSource.PlayClipAtPoint(pickupClip, transform.position, 0.7f);
            Destroy(gameObject);
        }

        private static Sprite GetFallbackIconSprite()
        {
            if (fallbackIconSprite != null) return fallbackIconSprite;
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                bool border = x == 0 || y == 0 || x == 15 || y == 15;
                tex.SetPixel(x, y, border ? new Color(0.15f, 0.15f, 0.18f, 1f) : Color.white);
            }
            tex.Apply();
            fallbackIconSprite = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            return fallbackIconSprite;
        }

        private static Sprite GetBeamSprite()
        {
            if (beamSprite != null) return beamSprite;
            var tex = new Texture2D(8, 32, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < 32; y++)
            {
                float alphaY = 1f - (y / 31f);
                for (int x = 0; x < 8; x++)
                {
                    float dx = Mathf.Abs(x - 3.5f) / 3.5f;
                    float alphaX = Mathf.Clamp01(1f - dx * dx);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alphaY * alphaX));
                }
            }
            tex.Apply();
            beamSprite = Sprite.Create(tex, new Rect(0, 0, 8, 32), new Vector2(0.5f, 0.5f), 16f);
            return beamSprite;
        }
    }
}
