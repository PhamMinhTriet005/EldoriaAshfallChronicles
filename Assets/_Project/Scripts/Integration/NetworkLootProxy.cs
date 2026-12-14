using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.Network;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.Integration
{
    /// <summary>
    /// Client-side networked representation of Host's WorldLootDrop.
    /// Renders the matching item/currency/potion icon + rarity beam, supports auto-pickup for currencies/orbs
    /// and [G] interaction for gear, forwarding pickup claims authoritatively to Host.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NetworkLootProxy : MonoBehaviour, IInteractable
    {
        private static Sprite fallbackIconSprite;
        private static Sprite beamSprite;

        public static System.Func<NetworkLootProxy, bool> OnInteractIntercept;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetProxyStaticHooks()
        {
            OnInteractIntercept = null;
        }

        private NetworkLootSyncController syncOwner;
        private CircleCollider2D triggerCol;
        private SpriteRenderer iconRenderer;
        private SpriteRenderer beamRenderer;

        private float spawnTime;
        private float pickupRetryTimer;
        private float lockExpireLocalTime;
        private bool isConsumed;

        public int LootId { get; private set; }
        public byte ZoneByte { get; private set; }
        public WorldDropKind DropKind { get; private set; }
        public int CurrencyAmount { get; private set; }
        public ItemInstance Item { get; private set; }
        public ulong OwnerClientId { get; private set; }
        public string OwnerName { get; private set; } = string.Empty;
        public bool IsPartyShared { get; private set; }
        public bool IsConsumed => isConsumed;

        public bool IsLockedForLocalPlayer(out float remainingSeconds)
        {
            if (IsPartyShared || string.IsNullOrEmpty(OwnerName) || lockExpireLocalTime <= Time.time)
            {
                remainingSeconds = 0f;
                return false;
            }

            ulong localId = WorldLootDrop.ResolveLocalClientId != null
                ? WorldLootDrop.ResolveLocalClientId()
                : CoreInterfaceBridge.GetLocalClientIdOrDefault();
            if (localId == OwnerClientId)
            {
                remainingSeconds = 0f;
                return false;
            }

            remainingSeconds = Mathf.Max(0f, lockExpireLocalTime - Time.time);
            return remainingSeconds > 0f;
        }

        public string InteractPrompt
        {
            get
            {
                string basePrompt;
                if (DropKind == WorldDropKind.GearItem && Item != null)
                    basePrompt = $"[G] Pick up {Item.DisplayName} ({Item.Rarity})";
                else if (DropKind == WorldDropKind.AshShards)
                    basePrompt = $"[G] {CurrencyAmount} Ash Shards";
                else if (DropKind == WorldDropKind.UnstableEmber)
                    basePrompt = $"[G] {CurrencyAmount} Unstable Ember";
                else
                    basePrompt = "[G] Health Potion Orb";

                if (IsLockedForLocalPlayer(out float rem))
                    return $"{basePrompt} — {WorldLootDrop.FormatLockedPrompt(OwnerName, rem)}";
                return basePrompt;
            }
        }

        public void Initialize(NetworkLootState state, ItemInstance reconstructedItem, NetworkLootSyncController owner)
        {
            syncOwner = owner;
            LootId = state.LootId;
            ZoneByte = state.ZoneByte;
            DropKind = (WorldDropKind)Mathf.Clamp(state.DropKindByte, 0, (int)WorldDropKind.PotionOrb);
            CurrencyAmount = state.CurrencyAmount;
            Item = reconstructedItem;
            OwnerClientId = state.OwnerClientId;
            OwnerName = state.OwnerName ?? string.Empty;
            IsPartyShared = state.IsPartyShared;
            lockExpireLocalTime = (!state.IsPartyShared && state.LockSecondsRemaining > 0f)
                ? Time.time + state.LockSecondsRemaining
                : 0f;
            spawnTime = Time.time;

            gameObject.name = DropKind == WorldDropKind.GearItem && Item != null
                ? $"NetLoot_{Item.DisplayName}_{LootId}"
                : $"NetLoot_{DropKind}_{LootId}";
            transform.position = state.Position;

            triggerCol = GetComponent<CircleCollider2D>();
            if (triggerCol == null)
                triggerCol = gameObject.AddComponent<CircleCollider2D>();
            triggerCol.isTrigger = true;
            triggerCol.radius = 0.65f;

            SetupVisuals();
        }

        public void ApplySnapshot(NetworkLootState state)
        {
            ZoneByte = state.ZoneByte;
            OwnerClientId = state.OwnerClientId;
            OwnerName = state.OwnerName ?? string.Empty;
            IsPartyShared = state.IsPartyShared;
            lockExpireLocalTime = (!state.IsPartyShared && state.LockSecondsRemaining > 0f)
                ? Time.time + state.LockSecondsRemaining
                : 0f;
            if (Vector2.Distance(transform.position, state.Position) > 0.25f)
                transform.position = state.Position;
        }

        public void MarkConsumed()
        {
            isConsumed = true;
            if (triggerCol != null)
                triggerCol.enabled = false;
        }

        public bool CanInteract(ulong clientId) => !isConsumed;

        public void InteractServer(ulong clientId)
        {
            if (isConsumed || syncOwner == null)
                return;

            if (IsLockedForLocalPlayer(out float rem))
            {
                CombatEvents.RaiseStatusBanner(WorldLootDrop.FormatLockedMessage(OwnerName, rem));
                return;
            }

            if (OnInteractIntercept != null && OnInteractIntercept(this))
                return;

            TryRequestPickup();
        }

        public bool RequestPickupFromUi(PlayerCombatant knownPlayer = null)
        {
            pickupRetryTimer = 0f;
            return TryRequestPickup(knownPlayer);
        }

        private void Update()
        {
            if (isConsumed)
                return;

            if (DropKind == WorldDropKind.GearItem && Item != null && ItemInstance.IsRainbowRarity(Item.Rarity))
            {
                Color rainbow = ItemInstance.GetAnimatedRarityColor(ItemRarity.Prismatic, Time.time, 0.1f);
                if (iconRenderer != null)
                    iconRenderer.color = iconRenderer.sprite != GetFallbackIconSprite() ? Color.Lerp(Color.white, rainbow, 0.35f) : rainbow;
                if (beamRenderer != null)
                    beamRenderer.color = new Color(rainbow.r, rainbow.g, rainbow.b, 0.80f);
            }

            if (syncOwner == null)
                return;

            if (pickupRetryTimer > 0f)
                pickupRetryTimer -= Time.deltaTime;

            if (DropKind == WorldDropKind.GearItem || Time.time - spawnTime < 0.35f || pickupRetryTimer > 0f)
                return;

            if (IsLockedForLocalPlayer(out _))
                return;

            int playerLayer = PhysicsLayers.PlayerLayer;
            if (playerLayer < 0)
                return;

            Collider2D hit = Physics2D.OverlapCircle(transform.position, 1.15f, 1 << playerLayer);
            if (hit != null && hit.TryGetComponent(out PlayerCombatant pc) && !pc.IsDead)
                TryRequestPickup(pc);
        }

        private bool TryRequestPickup(PlayerCombatant knownPlayer = null)
        {
            if (pickupRetryTimer > 0f || isConsumed || syncOwner == null)
                return false;

            if (IsLockedForLocalPlayer(out float rem))
            {
                CombatEvents.RaiseStatusBanner(WorldLootDrop.FormatLockedMessage(OwnerName, rem));
                pickupRetryTimer = 0.35f;
                return false;
            }

            PlayerCombatant player = knownPlayer != null ? knownPlayer : FindFirstObjectByType<PlayerCombatant>(FindObjectsInactive.Exclude);
            if (player == null || player.IsDead)
                return false;

            if (DropKind == WorldDropKind.GearItem)
            {
                PlayerInventory inv = player.GetComponent<PlayerInventory>();
                if (inv == null || inv.Container.Bag.Count >= InventoryContainer.BagCapacity)
                {
                    CombatEvents.RaiseStatusBanner("Inventory full! Salvage gear [I] first.");
                    pickupRetryTimer = 0.5f;
                    return false;
                }
            }
            else if (DropKind == WorldDropKind.PotionOrb && player.PotionCharges >= PlayerCombatant.MaxPotionCharges)
            {
                pickupRetryTimer = 0.5f;
                return false;
            }

            pickupRetryTimer = 0.5f;
            syncOwner.RequestPickup(LootId);
            return true;
        }

        private void SetupVisuals()
        {
            int playerSortingId = SortingLayer.NameToID("Player");

            Sprite icon = null;
            Color tint = Color.white;
            bool showBeam = false;

            switch (DropKind)
            {
                case WorldDropKind.GearItem:
                    if (Item != null)
                    {
                        icon = Item.CachedIcon != null ? Item.CachedIcon : ItemIconRegistry.GetIcon(Item.BaseData?.IconResourceKey);
                        tint = ItemInstance.GetRarityColor(Item.Rarity);
                    }
                    showBeam = true;
                    break;
                case WorldDropKind.UnstableEmber:
                    icon = ItemIconRegistry.GetCurrencyIcon(CurrencyType.UnstableEmber);
                    tint = new Color32(0xFF, 0x6B, 0x1A, 0xFF);
                    showBeam = true;
                    break;
                case WorldDropKind.AshShards:
                    icon = ItemIconRegistry.GetCurrencyIcon(CurrencyType.AshShards);
                    tint = new Color(0.82f, 0.85f, 0.90f, 1f);
                    break;
                case WorldDropKind.PotionOrb:
                    icon = ItemIconRegistry.GetPotionOrbIcon();
                    tint = new Color32(0x3A, 0x5F, 0x43, 0xFF);
                    break;
            }

            iconRenderer = GetComponent<SpriteRenderer>();
            if (iconRenderer == null)
                iconRenderer = gameObject.AddComponent<SpriteRenderer>();
            iconRenderer.sprite = icon != null ? icon : GetFallbackIconSprite();
            iconRenderer.color = icon != null ? Color.Lerp(Color.white, tint, 0.2f) : tint;
            if (playerSortingId != 0)
                iconRenderer.sortingLayerID = playerSortingId;
            iconRenderer.sortingOrder = 8;
            transform.localScale = icon == null ? Vector3.one * 0.45f : Vector3.one * 0.85f;

            if (showBeam && beamRenderer == null)
            {
                var beamGo = new GameObject("RarityBeam");
                beamGo.transform.SetParent(transform, false);
                beamGo.transform.localPosition = new Vector3(0f, 0.85f, 0f);
                beamGo.transform.localScale = new Vector3(0.22f, 1.8f, 1f);
                beamRenderer = beamGo.AddComponent<SpriteRenderer>();
                beamRenderer.sprite = GetBeamSprite();
                beamRenderer.color = new Color(tint.r, tint.g, tint.b, 0.68f);
                if (playerSortingId != 0)
                    beamRenderer.sortingLayerID = playerSortingId;
                beamRenderer.sortingOrder = 7;
            }
        }

        private static Sprite GetFallbackIconSprite()
        {
            if (fallbackIconSprite != null) return fallbackIconSprite;
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                bool border = x == 0 || y == 0 || x == 15 || y == 15;
                tex.SetPixel(x, y, border ? Color.white : new Color(0.8f, 0.8f, 0.8f, 0.85f));
            }
            tex.Apply();
            fallbackIconSprite = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            return fallbackIconSprite;
        }

        private static Sprite GetBeamSprite()
        {
            if (beamSprite != null) return beamSprite;
            var tex = new Texture2D(4, 32, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < 32; y++)
            {
                float alpha = Mathf.Pow(1f - (y / 31f), 1.6f);
                for (int x = 0; x < 4; x++)
                {
                    float edge = (x == 0 || x == 3) ? 0.45f : 1f;
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha * edge));
                }
            }
            tex.Apply();
            beamSprite = Sprite.Create(tex, new Rect(0, 0, 4, 32), new Vector2(0.5f, 0.1f), 16f);
            return beamSprite;
        }
    }
}
