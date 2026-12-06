using System.Collections.Generic;
using System.Linq;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.PhysicsSystems;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Eldoria.AI.Sandbox
{
    /// <summary>
    /// Self-contained Member 2 Sandbox UI (HUD, Boss Poise Bar, Inventory/Salvage/Ember Forge/Ashfall Reset,
    /// Extraction Summary, and Sandbox hotkeys) leaving M3's Scripts/UI/ untouched.
    /// </summary>
    public class M2SandboxUI : MonoBehaviour
    {
        private bool inventoryOpen;
        private ItemInstance selectedItem;
        private ItemInstance pendingConfirmationItem;
        private string pendingConfirmationAction; // "Salvage" or "Upgrade"
        private string bannerText = string.Empty;
        private float bannerTimer;

        private readonly LootGenerator forgeGenerator = new LootGenerator();
        private Vector2 bagScroll;

        private PlayerCombatant player;
        private PlayerController controller;
        private PlayerProgression progression;
        private PlayerInventory inventory;
        private PlayerWallet wallet;
        private EquipmentStatBridge statBridge;
        private IBossHudSource activeBoss;

        private GUIStyle headerStyle;
        private GUIStyle smallStyle;
        private GUIStyle warningStyle;

        private void OnEnable()
        {
            CombatEvents.StatusBanner += OnStatusBanner;
        }

        private void OnDisable()
        {
            CombatEvents.StatusBanner -= OnStatusBanner;
        }

        private void OnStatusBanner(string msg)
        {
            bannerText = msg;
            bannerTimer = 4.0f;
        }

        private void RefreshRefs()
        {
            if (player == null)
            {
                player = FindAnyObjectByType<PlayerCombatant>();
                if (player != null)
                {
                    controller = player.GetComponent<PlayerController>();
                    progression = player.GetComponent<PlayerProgression>();
                    inventory = player.GetComponent<PlayerInventory>();
                    wallet = player.GetComponent<PlayerWallet>();
                    statBridge = player.GetComponent<EquipmentStatBridge>();
                }
            }
            activeBoss = FindBestActiveBoss();
        }

        private IBossHudSource FindBestActiveBoss()
        {
            EnemyBase[] enemies = FindObjectsByType<EnemyBase>(FindObjectsInactive.Exclude);
            IBossHudSource best = null;
            float bestDist = float.MaxValue;
            Vector2 playerPos = player != null ? (Vector2)player.transform.position : Vector2.zero;

            for (int i = 0; i < enemies.Length; i++)
            {
                if (!(enemies[i] is IBossHudSource hudBoss) || hudBoss.IsDead) continue;
                float dist = player != null ? Vector2.Distance(playerPos, hudBoss.Transform.position) : 0f;
                bool engaged = hudBoss.CurrentHP < hudBoss.MaxHP;
                if (hudBoss is IgnisVahlAI && !engaged && dist > 26f) continue;

                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = hudBoss;
                }
            }
            return best;
        }

        private void Update()
        {
            RefreshRefs();
            if (bannerTimer > 0f) bannerTimer -= Time.deltaTime;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.iKey.wasPressedThisFrame)
            {
                inventoryOpen = !inventoryOpen;
                pendingConfirmationItem = null;
            }

            if (player != null)
            {
                if (kb.f1Key.wasPressedThisFrame) player.ApplyClass(CharacterClassType.AshWarden, player.Level);
                if (kb.f2Key.wasPressedThisFrame) player.ApplyClass(CharacterClassType.FlameWeaver, player.Level);
                if (kb.f3Key.wasPressedThisFrame) player.ApplyClass(CharacterClassType.Hellblade, Mathf.Max(15, player.Level));
                if (kb.f5Key.wasPressedThisFrame) FindAnyObjectByType<M2DungeonBootstrap>()?.ResetFullDungeon();
                if (kb.f8Key.wasPressedThisFrame)
                {
                    if (progression != null && progression.XpToNextLevel > 0) progression.GrantXP(progression.XpToNextLevel);
                    else player.LevelUp();
                }
                if (kb.f10Key.wasPressedThisFrame && DifficultyScaler.Active != null)
                {
                    int next = (DifficultyScaler.Active.InstancePlayerCount % 4) + 1;
                    DifficultyScaler.Active.InstancePlayerCount = next;
                    DifficultyScaler.Active.SimulatedExtraOpenWorldPlayers = next - 1;
                    OnStatusBanner($"Party / Proximity Player Count N = {next}");
                }
                if (kb.f7Key.wasPressedThisFrame)
                {
                    player.AddEmber(player.MaxEmber);
                    if (wallet != null)
                    {
                        wallet.Add(CurrencyType.AshShards, 100);
                        wallet.Add(CurrencyType.UnstableEmber, 120);
                    }
                    OnStatusBanner("Sandbox Refill: Max Ember + 100 Ash Shards + 120 Unstable Ember");
                }
            }
        }

        private void OnGUI()
        {
            RefreshRefs();
            EnsureStyles();

            DrawTopLeftHud();
            DrawBossBar();
            DrawInteractPrompt();
            DrawBanner();

            if (inventoryOpen) DrawInventoryAndForgeWindow();
            if (DungeonRunManager.Active != null && DungeonRunManager.Active.ExtractionModalOpen) DrawExtractionModal();
        }

        private void EnsureStyles()
        {
            headerStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, richText = true };
            smallStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 12, richText = true, wordWrap = true };
            warningStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };
        }

        private void DrawTopLeftHud()
        {
            if (player == null) return;
            GUILayout.BeginArea(new Rect(10, 10, 420, 175), GUI.skin.box);

            string soul = player.Level >= 15 ? "<color=#00A8E8>[Soul-Bound]</color>" : "(Lv15 Hybrid)";
            GUILayout.Label($"<b>{player.ClassType}</b> Lv.{player.Level} {soul}   HP: {player.CurrentHP}/{player.MaxHP}   Shield: {player.Shield:0}", headerStyle);

            int xp = progression != null ? progression.CurrentXP : 0;
            int req = progression != null ? progression.XpToNextLevel : 0;
            GUILayout.Label($"ATK: {player.Attack:0.#}   Armor: {player.Armor:0.#}   Ember: {player.Ember:0}/{player.MaxEmber:0}   XP: {xp}/{(req > 0 ? req.ToString() : "MAX")}", smallStyle);

            if (wallet != null)
            {
                GUILayout.Label($"Potions: {player.PotionCharges}/{PlayerCombatant.MaxPotionCharges}  |  Shards: <b>{wallet.AshShards}</b>  |  Unstable: <color=#FF6B1A><b>{wallet.UnstableEmber}</b></color>  |  Sparks: <color=#F4C430><b>{wallet.EmberSparks}</b></color>", smallStyle);
            }

            if (DungeonRunManager.Active != null)
            {
                float t = Mathf.Max(0f, DungeonRunManager.Active.RiftTimeRemaining);
                int mins = Mathf.FloorToInt(t / 60f);
                int secs = Mathf.FloorToInt(t % 60f);
                int nPlayers = DifficultyScaler.Active != null ? DifficultyScaler.Active.InstancePlayerCount : 1;
                GUILayout.Label($"Zone: <b>{DungeonRunManager.Active.CurrentZoneName}</b>   Rift: {mins:00}:{secs:00}   N={nPlayers}", smallStyle);
            }

            GUILayout.Label("<color=#CCCCCC>[WASD] Move  [LMB/RMB/Q/E/R] Skills  [Space] Dodge  [1/F] Potion  [G] Loot/Use  [I] Bag/Forge\n[F1/F2/F3] Class  [F5] Reset  [F7] Refill+Currency  [F8] LvUp  [F9] Crypt Map  [F10] N=1..4</color>", smallStyle);
            GUILayout.EndArea();
        }

        private void DrawBossBar()
        {
            if (activeBoss == null || activeBoss.IsDead) return;
            float w = 500f;
            bool hasSub = !string.IsNullOrEmpty(activeBoss.StatusSubtitle);
            float h = hasSub ? 114f : 92f;
            float x = Screen.width >= 990f ? Mathf.Max(440f, (Screen.width - w) * 0.5f) : (Screen.width - w) * 0.5f;
            float y = Screen.width >= 990f ? 12f : Mathf.Max(195f, Screen.height - 215f);
            GUILayout.BeginArea(new Rect(x, y, w, h), GUI.skin.box);
            GUILayout.Label($"<color=#FF6B1A><b>{activeBoss.BossName} (Phase {activeBoss.Phase})</b></color> — HP: {activeBoss.CurrentHP}/{activeBoss.MaxHP}", warningStyle);

            float hpFrac = activeBoss.MaxHP > 0 ? (float)activeBoss.CurrentHP / activeBoss.MaxHP : 0f;
            Rect hpRect = GUILayoutUtility.GetRect(w - 20, 14);
            DrawBar(hpRect, hpFrac, new Color32(0xD9, 0x1E, 0x36, 0xFF));

            float poiseFrac = activeBoss.MaxPoise > 0 ? (activeBoss.IsStaggered ? 1f : activeBoss.CurrentPoise / activeBoss.MaxPoise) : 0f;
            Rect poiseRect = GUILayoutUtility.GetRect(w - 20, 10);
            DrawBar(poiseRect, poiseFrac, activeBoss.IsStaggered ? Color.magenta : new Color32(0xF4, 0xC4, 0x30, 0xFF));

            if (hasSub)
            {
                GUILayout.Label($"<color=#F4C430><b>{activeBoss.StatusSubtitle}</b></color>", warningStyle);
            }
            if (!string.IsNullOrEmpty(activeBoss.ActiveWarningText))
            {
                GUILayout.Label($"<color=#D91E36><b>! {activeBoss.ActiveWarningText} !</b></color>", warningStyle);
            }
            GUILayout.EndArea();
        }

        private static void DrawBar(Rect rect, float fill, Color color)
        {
            GUI.color = new Color(0.15f, 0.15f, 0.18f, 0.9f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = color;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(fill), rect.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private void DrawInteractPrompt()
        {
            if (player == null) return;
            Collider2D[] hits = Physics2D.OverlapCircleAll(player.transform.position, 1.8f);
            for (int i = 0; i < hits.Length; i++)
            {
                IInteractable inter = hits[i].GetComponentInParent<IInteractable>();
                if (inter != null && inter.CanInteract(player.ClientId))
                {
                    GUI.Box(new Rect((Screen.width - 360) * 0.5f, Screen.height - 95, 360, 32), inter.InteractPrompt);
                    return;
                }
            }
        }

        private void DrawBanner()
        {
            if (bannerTimer <= 0f || string.IsNullOrEmpty(bannerText)) return;
            GUI.Box(new Rect((Screen.width - 620) * 0.5f, 112, 620, 34), bannerText);
        }

        private void DrawInventoryAndForgeWindow()
        {
            if (inventory == null || wallet == null) return;
            Rect win = new Rect(Screen.width - 540, 12, 528, Screen.height - 24);
            GUILayout.BeginArea(win, "Inventory, Ember Forge & Seasonal Legacy [I]", GUI.skin.window);

            GUILayout.Label($"<b>Currencies:</b> Shards={wallet.AshShards} | Unstable Ember={wallet.UnstableEmber} | Permanent Ember Sparks={wallet.EmberSparks} (Season {(statBridge != null ? statBridge.LegacyState.SeasonNumber : 1)})", smallStyle);

            // Equipped slots
            GUILayout.Label("<b>Equipped Gear:</b>", headerStyle);
            ItemSlotType[] slots = { ItemSlotType.Weapon, ItemSlotType.Armor, ItemSlotType.Helm, ItemSlotType.Boots, ItemSlotType.Accessory };
            GUILayout.BeginHorizontal();
            foreach (ItemSlotType s in slots)
            {
                ItemInstance eq = inventory.Container.GetEquipped(s);
                string label = eq != null ? $"{s}:\n{eq.DisplayName}" : $"{s}:\n(Empty)";
                GUILayout.BeginVertical(GUILayout.Width(96));
                if (eq != null)
                {
                    Rect iconRect = GUILayoutUtility.GetRect(24, 24, GUILayout.Width(24), GUILayout.Height(24));
                    DrawItemSprite(iconRect, eq);
                }
                if (GUILayout.Button(label, GUILayout.Height(40)))
                {
                    if (eq != null) selectedItem = eq;
                }
                GUILayout.EndVertical();
            }
            GUILayout.EndHorizontal();

            // Bag items
            GUILayout.Label($"<b>Bag ({inventory.Container.Bag.Count}/{InventoryContainer.BagCapacity}):</b>", headerStyle);
            bagScroll = GUILayout.BeginScrollView(bagScroll, GUILayout.Height(160));
            foreach (ItemInstance item in inventory.Container.Bag)
            {
                string hex = ColorUtility.ToHtmlStringRGB(ItemInstance.GetRarityColor(item.Rarity));
                GUILayout.BeginHorizontal();
                Rect iconBox = GUILayoutUtility.GetRect(22, 22, GUILayout.Width(22), GUILayout.Height(22));
                DrawItemSprite(iconBox, item);
                if (GUILayout.Button($"<color=#{hex}>{item.DisplayName}</color> ({item.Slot})", smallStyle))
                {
                    selectedItem = item;
                    pendingConfirmationItem = null;
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();

            // Selected item inspector & actions
            if (selectedItem != null)
            {
                GUILayout.BeginHorizontal(GUI.skin.box);
                Rect previewRect = GUILayoutUtility.GetRect(38, 38, GUILayout.Width(38), GUILayout.Height(38));
                DrawItemSprite(previewRect, selectedItem);
                GUILayout.Label(selectedItem.BuildDetailedTooltip(), smallStyle, GUILayout.MinHeight(104));
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                if (!selectedItem.IsIdentified && GUILayout.Button("Identify"))
                {
                    inventory.IdentifyItem(selectedItem);
                }
                if (inventory.Container.Bag.Contains(selectedItem) && GUILayout.Button("Equip"))
                {
                    inventory.EquipItem(selectedItem);
                }
                if (!inventory.Container.Bag.Contains(selectedItem) && inventory.Container.GetEquipped(selectedItem.Slot) == selectedItem && GUILayout.Button("Unequip"))
                {
                    inventory.UnequipSlot(selectedItem.Slot);
                }
                if (EmberForgeService.CanReroll(selectedItem))
                {
                    int rerollCost = EmberForgeService.GetRerollCostAshShards(selectedItem.Rarity);
                    if (GUILayout.Button($"Forge: Reroll ({rerollCost} Shards)"))
                    {
                        EmberForgeService.TryRerollAffixes(selectedItem, wallet, forgeGenerator);
                        inventory.Recompute();
                    }
                }
                if (EmberForgeService.CanUpgradeToEmberForged(selectedItem) && GUILayout.Button($"Forge: Upgrade ({EmberForgeService.UpgradeRareToEmberForgedCost} Ember)"))
                {
                    pendingConfirmationItem = selectedItem;
                    pendingConfirmationAction = "Upgrade";
                }
                if (inventory.Container.Bag.Contains(selectedItem) && GUILayout.Button($"Salvage (+{selectedItem.GetSalvageAshShardValue()})"))
                {
                    if (selectedItem.RequiresDestructiveConfirmation)
                    {
                        pendingConfirmationItem = selectedItem;
                        pendingConfirmationAction = "Salvage";
                    }
                    else
                    {
                        inventory.SalvageItem(selectedItem, out _);
                        selectedItem = null;
                    }
                }
                GUILayout.EndHorizontal();
            }

            if (pendingConfirmationItem != null)
            {
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label($"<color=#D91E36><b>Confirm {pendingConfirmationAction} on {pendingConfirmationItem.DisplayName}? (Irreversible)</b></color>", smallStyle);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("CONFIRM"))
                {
                    if (pendingConfirmationAction == "Salvage")
                    {
                        inventory.SalvageItem(pendingConfirmationItem, out _);
                        if (selectedItem == pendingConfirmationItem) selectedItem = null;
                    }
                    else if (pendingConfirmationAction == "Upgrade")
                    {
                        EmberForgeService.TryUpgradeRareToEmberForged(pendingConfirmationItem, wallet, forgeGenerator);
                        inventory.Recompute();
                    }
                    pendingConfirmationItem = null;
                }
                if (GUILayout.Button("Cancel")) pendingConfirmationItem = null;
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }

            // Seasonal Reset & Legacy Perks
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (statBridge != null && GUILayout.Button($"Legacy +5% Speed ({LegacyAccountState.MoveSpeedPerkCostSparks} Spark)"))
            {
                statBridge.LegacyState.TryUnlockMoveSpeedPerk(wallet);
                statBridge.ApplyEquipmentToPlayer();
            }
            if (GUILayout.Button("Trigger Ashfall Reset (100:1 Sparks)"))
            {
                SeasonalLegacyService.TriggerAshfallReset(statBridge != null ? statBridge.LegacyState : null, wallet, inventory, progression);
                selectedItem = null;
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawExtractionModal()
        {
            DungeonRunManager run = DungeonRunManager.Active;
            Rect modal = new Rect((Screen.width - 440) * 0.5f, (Screen.height - 280) * 0.5f, 440, 280);
            GUILayout.BeginArea(modal, "Dungeon Extraction Summary", GUI.skin.window);
            GUILayout.Label($"<b>Run Status:</b> {run.RunState}", headerStyle);
            GUILayout.Label($"<b>Enemies Defeated:</b> {run.EnemiesDefeated}", smallStyle);
            GUILayout.Label($"<b>XP Earned:</b> {run.XpEarnedThisRun}", smallStyle);
            if (wallet != null)
            {
                GUILayout.Label($"<b>Current Currencies:</b> {wallet.AshShards} Ash Shards | {wallet.UnstableEmber} Unstable Ember | {wallet.EmberSparks} Ember Sparks", smallStyle);
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Restart 5-Zone Dungeon"))
            {
                run.ExtractionModalOpen = false;
                FindAnyObjectByType<M2DungeonBootstrap>()?.ResetFullDungeon();
            }
            if (GUILayout.Button("Enter Forgotten Crypt Open Map [F9]"))
            {
                run.ExtractionModalOpen = false;
                FindAnyObjectByType<M2MapModeController>()?.SwitchToOpenMap();
            }
            if (GUILayout.Button("Close"))
            {
                run.ExtractionModalOpen = false;
            }
            GUILayout.EndArea();
        }

        private static void DrawItemSprite(Rect rect, ItemInstance item)
        {
            if (item == null) return;
            Sprite sp = item.CachedIcon != null ? item.CachedIcon : ItemIconRegistry.GetIcon(item.BaseData != null ? item.BaseData.IconResourceKey : null);
            if (sp == null || sp.texture == null)
            {
                GUI.color = ItemInstance.GetRarityColor(item.Rarity);
                GUI.DrawTexture(new Rect(rect.x + 4, rect.y + 4, rect.width - 8, rect.height - 8), Texture2D.whiteTexture);
                GUI.color = Color.white;
                return;
            }

            Texture2D tex = sp.texture;
            Rect r = sp.textureRect;
            Rect uv = new Rect(r.x / tex.width, r.y / tex.height, r.width / tex.width, r.height / tex.height);
            GUI.DrawTextureWithTexCoords(rect, tex, uv, alphaBlend: true);
        }
    }
}
