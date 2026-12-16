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
        private Vector2 lootScroll;
        private int hoveredLootIndex = -1;
        private static Texture2D darkPanelTex;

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
        private GUIStyle eliteTagStyle;

        private void OnEnable()
        {
            CombatEvents.StatusBanner += OnStatusBanner;
            WorldLootDrop.OnInteractIntercept = OnWorldLootInteract;
        }

        private void OnDisable()
        {
            CombatEvents.StatusBanner -= OnStatusBanner;
            if (WorldLootDrop.OnInteractIntercept == OnWorldLootInteract)
                WorldLootDrop.OnInteractIntercept = null;
        }

        private bool OnWorldLootInteract(WorldLootDrop drop)
        {
            if (drop == null) return false;
            return M2LootPopupState.OpenForNearbyDrops(drop.transform.position, 2.8f);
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
            if (player == null) return null;

            EnemyBase[] enemies = FindObjectsByType<EnemyBase>(FindObjectsInactive.Exclude);
            IBossHudSource best = null;
            float bestDist = float.MaxValue;
            Vector2 playerPos = player.transform.position;

            for (int i = 0; i < enemies.Length; i++)
            {
                if (!(enemies[i] is IBossHudSource hudBoss) || hudBoss.IsDead) continue;
                float dist = Vector2.Distance(playerPos, hudBoss.Transform.position);
                float threshold = ReferenceEquals(hudBoss, activeBoss) ? 24.0f : 18.0f;
                if (dist > threshold) continue;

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

            if (M2LootPopupState.IsOpen)
            {
                if (kb.escapeKey.wasPressedThisFrame || (player != null && Vector2.Distance(player.transform.position, M2LootPopupState.AnchorPosition) > 4.5f))
                {
                    M2LootPopupState.Close();
                }
                else if (kb.eKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
                {
                    M2LootPopupState.TakeAll(inventory, wallet, player);
                }
            }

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
                    EnemyBase[] enemies = FindObjectsByType<EnemyBase>(FindObjectsInactive.Exclude);
                    for (int i = 0; i < enemies.Length; i++)
                    {
                        enemies[i]?.RefreshPlayerScalingNow();
                    }
                    OnStatusBanner($"Party / Proximity Player Count N = {next} (Mob HP x{1f + CombatFormulas.PlayerHpScalePerExtraPlayer * (next - 1):0.00})");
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
            DrawHubPortalLabels();
            DrawEliteAffixTags();
            DrawBossBar();
            DrawInteractPrompt();
            DrawBanner();

            if (M2LootPopupState.IsOpen) DrawLootPopup();
            if (inventoryOpen) DrawInventoryAndForgeWindow();
            if (DungeonRunManager.Active != null && DungeonRunManager.Active.ExtractionModalOpen) DrawExtractionModal();
        }

        private void EnsureStyles()
        {
            headerStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, richText = true };
            smallStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 12, richText = true, wordWrap = true };
            warningStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };
            eliteTagStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };
        }

        private void DrawEliteAffixTags()
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            CorruptedEliteDecorator[] elites = FindObjectsByType<CorruptedEliteDecorator>(FindObjectsInactive.Exclude);
            for (int i = 0; i < elites.Length; i++)
            {
                CorruptedEliteDecorator elite = elites[i];
                if (elite == null || elite.Affixes == null || elite.Affixes.Count == 0) continue;
                EnemyBase enemy = elite.GetComponent<EnemyBase>();
                if (enemy == null || enemy.IsDead) continue;

                string richTag = CorruptedEliteDecorator.FormatAffixRichTag(elite.Affixes);
                if (string.IsNullOrEmpty(richTag)) continue;

                Vector3 worldPos = enemy.transform.position + new Vector3(0f, 0.72f * enemy.transform.localScale.y, 0f);
                Vector3 sp = cam.WorldToScreenPoint(worldPos);
                if (sp.z <= 0f) continue;

                float guiY = Screen.height - sp.y;
                Rect box = new Rect(sp.x - 80f, guiY - 10f, 160f, 20f);
                GUI.Box(box, GUIContent.none);
                GUI.Label(box, richTag, eliteTagStyle);
            }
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

            GUILayout.Label("<color=#CCCCCC>[WASD] Move  [LMB/RMB/Q/E/R] Skills  [Space] Dodge  [1/F] Potion  [G] Loot/Use  [I] Bag/Forge\n[F1/F2/F3] Class  [F5] Reset  [F7] Refill+Currency  [F8] LvUp  [F9] Realm  [F10] N=1..4</color>", smallStyle);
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
                    string text = inter.InteractPrompt;
                    if (inter is WorldLootDrop)
                    {
                        int count = M2LootPopupState.CountNearbyDrops(player.transform.position, 2.8f);
                        if (count > 1) text = $"[G] Open Loot Pile ({count} items)";
                    }
                    GUI.Box(new Rect((Screen.width - 480) * 0.5f, Screen.height - 95, 480, 32), text);
                    return;
                }
            }
        }

        private void DrawLootPopup()
        {
            if (darkPanelTex == null)
            {
                darkPanelTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                darkPanelTex.SetPixel(0, 0, new Color(0.08f, 0.08f, 0.11f, 0.96f));
                darkPanelTex.Apply();
            }

            const float w = 360f;
            const float h = 340f;
            float x = Mathf.Clamp(Screen.width * 0.55f, 16f, Mathf.Max(16f, Screen.width - w - 16f));
            float y = Mathf.Clamp((Screen.height - h) * 0.5f, 20f, Mathf.Max(20f, Screen.height - h - 20f));
            Rect panel = new Rect(x, y, w, h);

            GUI.DrawTexture(panel, darkPanelTex);
            GUILayout.BeginArea(panel, GUI.skin.window);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"<color=#F4C430><b>{M2LootPopupState.Title}</b></color>", headerStyle);
            GUILayout.FlexibleSpace();
            GUILayout.Label($"<b>{M2LootPopupState.Entries.Count}</b> item(s)", smallStyle);
            GUILayout.EndHorizontal();

            lootScroll = GUILayout.BeginScrollView(lootScroll, GUILayout.Height(196f));
            List<LootPopupEntry> entries = M2LootPopupState.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                LootPopupEntry entry = entries[i];
                if (entry == null) continue;

                GUILayout.BeginHorizontal(GUI.skin.box, GUILayout.Height(36f));
                Rect iconRect = GUILayoutUtility.GetRect(28f, 28f, GUILayout.Width(28f), GUILayout.Height(28f));
                Sprite sp = entry.Item != null && entry.Item.CachedIcon != null
                    ? entry.Item.CachedIcon
                    : ItemIconRegistry.GetIcon(entry.IconKey);
                Color displayColor = entry.IsRainbow
                    ? ItemInstance.GetAnimatedRarityColor(ItemRarity.Prismatic, Time.unscaledTime, i * 0.1f)
                    : entry.RarityColor;
                DrawSpriteOrSwatch(iconRect, sp, displayColor);

                string coloredTitle = entry.IsRainbow
                    ? ItemInstance.FormatRainbowRichText(entry.DisplayLabel, Time.unscaledTime)
                    : $"<color=#{ColorUtility.ToHtmlStringRGB(displayColor)}>{entry.DisplayLabel}</color>";
                if (GUILayout.Button($"<b>{coloredTitle}</b>\n<size=10><color=#BBBBBB>{entry.Subtitle}</color></size>", smallStyle, GUILayout.Height(32f)))
                {
                    M2LootPopupState.TakeEntry(i, inventory, wallet, player);
                    GUILayout.EndHorizontal();
                    break;
                }
                if (Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                {
                    hoveredLootIndex = i;
                }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();

            int previewIdx = (hoveredLootIndex >= 0 && hoveredLootIndex < entries.Count) ? hoveredLootIndex : 0;
            string preview = entries.Count > 0 && entries[previewIdx] != null ? entries[previewIdx].QuickStats : string.Empty;
            GUILayout.Box(string.IsNullOrEmpty(preview) ? "Click an item row to loot it, or press [E]/[Space] to Loot All." : preview, smallStyle, GUILayout.Height(46f));

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Loot All [E / Space]", GUILayout.Height(30f)))
            {
                M2LootPopupState.TakeAll(inventory, wallet, player);
            }
            if (GUILayout.Button("Close [Esc]", GUILayout.Height(30f), GUILayout.Width(105f)))
            {
                M2LootPopupState.Close();
            }
            GUILayout.EndHorizontal();

            GUILayout.EndArea();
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
                string titleHtml = ItemInstance.FormatColoredTitle(item.Rarity, item.DisplayName, Time.unscaledTime);
                GUILayout.BeginHorizontal();
                Rect iconBox = GUILayoutUtility.GetRect(22, 22, GUILayout.Width(22), GUILayout.Height(22));
                DrawItemSprite(iconBox, item);
                if (GUILayout.Button($"{titleHtml} ({item.Slot})", smallStyle))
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
                if (EmberForgeService.CanAscendToPrismatic(selectedItem) && GUILayout.Button($"Forge: Ascend ({EmberForgeService.AscendEmberForgedToPrismaticCost} Ember)"))
                {
                    pendingConfirmationItem = selectedItem;
                    pendingConfirmationAction = "Ascend";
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
                    else if (pendingConfirmationAction == "Ascend")
                    {
                        EmberForgeService.TryAscendToPrismatic(pendingConfirmationItem, wallet, forgeGenerator);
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

        private void DrawHubPortalLabels()
        {
            M2MapModeController mapCtrl = FindAnyObjectByType<M2MapModeController>();
            if (mapCtrl == null || mapCtrl.CurrentMode != SandboxMapMode.EntranceHub) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            DrawWorldPortalLabel(cam, M2EntranceHubBuilder.LeftPortalPosition + new Vector2(0f, 1.55f),
                "<color=#FF8866><b>FORGOTTEN CRYPT</b></color>\n<color=#E8DFD0>(5-Zone Dungeon)</color>");
            DrawWorldPortalLabel(cam, M2EntranceHubBuilder.RightPortalPosition + new Vector2(0f, 1.55f),
                "<color=#66D9FF><b>CONTESTED FRONTIER</b></color>\n<color=#E8DFD0>(Open Map · Ignis-Vahl)</color>");
            DrawWorldPortalLabel(cam, M2EntranceHubBuilder.NorthPortalPosition + new Vector2(0f, 1.55f),
                "<color=#3EE68A><b>STORMVEIL SANCTUM</b></color>\n<color=#E8DFD0>(Ninja World · Twin Boss & Ryujin)</color>");
        }

        private void DrawWorldPortalLabel(Camera cam, Vector2 worldPos, string labelText)
        {
            Vector3 sp = cam.WorldToScreenPoint(new Vector3(worldPos.x, worldPos.y, 0f));
            if (sp.z <= 0f) return;
            float guiY = Screen.height - sp.y;
            Rect box = new Rect(sp.x - 105f, guiY - 24f, 210f, 44f);
            GUI.Box(box, GUIContent.none);
            GUI.Label(box, labelText, smallStyle);
        }

        private void DrawExtractionModal()
        {
            DungeonRunManager run = DungeonRunManager.Active;
            Rect modal = new Rect((Screen.width - 440) * 0.5f, (Screen.height - 310) * 0.5f, 440, 310);
            GUILayout.BeginArea(modal, "Forgotten Crypt Extraction Summary", GUI.skin.window);
            GUILayout.Label($"<b>Run Status:</b> {run.RunState}", headerStyle);
            GUILayout.Label($"<b>Enemies Defeated:</b> {run.EnemiesDefeated}", smallStyle);
            GUILayout.Label($"<b>XP Earned:</b> {run.XpEarnedThisRun}", smallStyle);
            if (wallet != null)
            {
                GUILayout.Label($"<b>Current Currencies:</b> {wallet.AshShards} Ash Shards | {wallet.UnstableEmber} Unstable Ember | {wallet.EmberSparks} Ember Sparks", smallStyle);
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Restart Forgotten Crypt (Dungeon)"))
            {
                run.ExtractionModalOpen = false;
                FindAnyObjectByType<M2DungeonBootstrap>()?.ResetFullDungeon();
            }
            if (GUILayout.Button("Enter Contested Frontier (Open Map)"))
            {
                run.ExtractionModalOpen = false;
                FindAnyObjectByType<M2MapModeController>()?.SwitchToOpenMap();
            }
            if (GUILayout.Button("Return to Ashen Sanctuary (Hub)"))
            {
                run.ExtractionModalOpen = false;
                FindAnyObjectByType<M2MapModeController>()?.SwitchToHub();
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
            Color tint = ItemInstance.IsRainbowRarity(item.Rarity)
                ? ItemInstance.GetAnimatedRarityColor(ItemRarity.Prismatic, Time.unscaledTime)
                : ItemInstance.GetRarityColor(item.Rarity);
            DrawSpriteOrSwatch(rect, sp, tint);
        }

        private static void DrawSpriteOrSwatch(Rect rect, Sprite sp, Color fallbackColor)
        {
            if (sp == null || sp.texture == null)
            {
                GUI.color = fallbackColor;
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
