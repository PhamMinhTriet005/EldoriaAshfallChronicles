using System;
using System.Collections.Generic;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.Network;
using UnityEngine;

namespace Eldoria.Integration
{
    /// <summary>
    /// Unified Dark-Fantasy modal for Ashen Sanctuary NPC services and Mastery Skill Tree [K]:
    /// - Tab 0 (Goro, Blacksmith): +0..+10 Equipment Enhancement, Reroll, Rare->EmberForged, EmberForged->Prismatic
    /// - Tab 1 (Elder Ren, Material Broker): Two-way Ash Shards <-> Unstable Ember <-> Ember Sparks Exchange
    /// - Tab 2 (Master Kuro, Skill Mentor / [K]): 3-Branch, 9-Node Mastery Skill Tree + Bonus Spark Points + Respec
    /// - Tab 3 (Archon Soryu, Fusion Oracle): Optional Lv.15+ Class Fusion -> Hellblade & 100 Ash Shard Revert (Lv.20 MAX)
    /// </summary>
    public sealed class SanctuaryNpcOverlayUI : MonoBehaviour
    {
        private PlayerCombatant player;
        private PlayerProgression progression;
        private PlayerWallet wallet;
        private PlayerInventory inventory;
        private EquipmentStatBridge statBridge;

        private bool isOpen;
        private SanctuaryNpcKind activeTab = SanctuaryNpcKind.SkillMentor;
        private int selectedItemIndex;
        private string feedbackMessage = string.Empty;
        private bool confirmEvolve;
        private CharacterClassType? confirmRevertTarget;

        private readonly LootGenerator forgeGenerator = new LootGenerator();
        private readonly List<ItemInstance> forgeItemList = new List<ItemInstance>(32);
        private Vector2 itemListScroll;

        private static Texture2D darkBgTex;
        private static Texture2D wellBgTex;
        private static Texture2D slotBgTex;
        private static Texture2D hoverBgTex;
        private static Texture2D goldBorderTex;
        private static Texture2D bronzeBorderTex;
        private static Texture2D emeraldBorderTex;
        private static Texture2D btnPrimaryTex;
        private static Texture2D btnEmberTex;

        private GUIStyle headerStyle;
        private GUIStyle subHeaderStyle;
        private GUIStyle bodyStyle;
        private GUIStyle centerStyle;
        private GUIStyle buttonStyle;

        public bool IsOpen => isOpen;
        public SanctuaryNpcKind ActiveTab => activeTab;

        public void BindPlayer(
            PlayerCombatant combatant,
            PlayerInventory inv,
            PlayerWallet wlt,
            PlayerProgression prog,
            EquipmentStatBridge bridge)
        {
            player = combatant;
            inventory = inv;
            wallet = wlt;
            progression = prog;
            statBridge = bridge;
        }

        public void Open(SanctuaryNpcKind tab)
        {
            activeTab = tab;
            isOpen = true;
            confirmEvolve = false;
            confirmRevertTarget = null;
            feedbackMessage = string.Empty;
            if (tab == SanctuaryNpcKind.Blacksmith)
                RefreshForgeItemList();
        }

        public void ToggleSkillTree()
        {
            if (isOpen && activeTab == SanctuaryNpcKind.SkillMentor)
                Close();
            else
                Open(SanctuaryNpcKind.SkillMentor);
        }

        public void Close()
        {
            isOpen = false;
            confirmEvolve = false;
            confirmRevertTarget = null;
        }

        private void OnGUI()
        {
            if (!isOpen)
                return;

            EnsureResources();

            float w = Mathf.Min(860f, Screen.width - 36f);
            float h = Mathf.Min(610f, Screen.height - 40f);
            Rect modal = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);

            GUI.DrawTexture(modal, darkBgTex);
            DrawBorder(modal, goldBorderTex, 1.8f);

            // Header bar
            string tabTitle = activeTab switch
            {
                SanctuaryNpcKind.Blacksmith => "GORO, EMBER FORGEMASTER — EQUIPMENT UPGRADE & FORGE",
                SanctuaryNpcKind.MaterialBroker => "ELDER REN, ASH ALCHEMIST — MATERIAL EXCHANGE",
                SanctuaryNpcKind.SkillMentor => "MASTER KURO — MASTERY SKILL TREE [K]",
                SanctuaryNpcKind.FusionOracle => "ARCHON SORYU — SOUL-BINDING CLASS FUSION (LV.15+ · MAX LV.20)",
                _ => "SANCTUARY SERVICES"
            };
            GUI.Label(new Rect(modal.x + 16f, modal.y + 10f, modal.width - 110f, 24f), $"<color=#F4C430><b>{tabTitle}</b></color>", headerStyle);

            if (GUI.Button(new Rect(modal.xMax - 86f, modal.y + 10f, 72f, 24f), "Close", buttonStyle))
            {
                Close();
                return;
            }

            // Tab Strip
            float tabW = (modal.width - 32f - 18f) / 4f;
            DrawTabButton(new Rect(modal.x + 16f, modal.y + 42f, tabW, 28f), "Blacksmith", SanctuaryNpcKind.Blacksmith);
            DrawTabButton(new Rect(modal.x + 16f + (tabW + 6f), modal.y + 42f, tabW, 28f), "Exchange", SanctuaryNpcKind.MaterialBroker);
            DrawTabButton(new Rect(modal.x + 16f + (tabW + 6f) * 2f, modal.y + 42f, tabW, 28f), "Skill Tree [K]", SanctuaryNpcKind.SkillMentor);
            DrawTabButton(new Rect(modal.x + 16f + (tabW + 6f) * 3f, modal.y + 42f, tabW, 28f), "Class Fusion", SanctuaryNpcKind.FusionOracle);

            // Currency summary strip
            int ash = wallet != null ? wallet.AshShards : 0;
            int ember = wallet != null ? wallet.UnstableEmber : 0;
            int sparks = wallet != null ? wallet.EmberSparks : 0;
            int lv = player != null ? player.Level : 1;
            Rect curBar = new Rect(modal.x + 16f, modal.y + 76f, modal.width - 32f, 24f);
            GUI.DrawTexture(curBar, wellBgTex);
            DrawBorder(curBar, bronzeBorderTex, 1f);
            GUI.Label(
                curBar,
                $"<color=#DCE6F5><b>Lv.{lv}/{CombatFormulas.MaxLevel}</b></color>   ·   " +
                $"<color=#E8DFD0>Ash Shards: <b>{ash}</b></color>   ·   " +
                $"<color=#FF944D>Unstable Ember: <b>{ember}</b></color>   ·   " +
                $"<color=#68FF9E>Ember Sparks: <b>{sparks}</b></color>",
                centerStyle);

            Rect bodyRect = new Rect(modal.x + 16f, modal.y + 108f, modal.width - 32f, modal.height - 152f);
            switch (activeTab)
            {
                case SanctuaryNpcKind.Blacksmith:
                    DrawBlacksmithBody(bodyRect);
                    break;
                case SanctuaryNpcKind.MaterialBroker:
                    DrawExchangeBody(bodyRect);
                    break;
                case SanctuaryNpcKind.SkillMentor:
                    DrawSkillTreeBody(bodyRect);
                    break;
                case SanctuaryNpcKind.FusionOracle:
                    DrawFusionBody(bodyRect);
                    break;
            }

            // Status footer
            Rect footRect = new Rect(modal.x + 16f, modal.yMax - 36f, modal.width - 32f, 24f);
            if (!string.IsNullOrEmpty(feedbackMessage))
                GUI.Label(footRect, $"<color=#F4C430>{feedbackMessage}</color>", centerStyle);
        }

        private void DrawTabButton(Rect r, string label, SanctuaryNpcKind kind)
        {
            bool active = activeTab == kind;
            GUI.DrawTexture(r, active ? btnEmberTex : slotBgTex);
            DrawBorder(r, active ? goldBorderTex : bronzeBorderTex, active ? 1.5f : 1f);
            if (GUI.Button(r, active ? $"<color=#F4C430><b>{label}</b></color>" : label, buttonStyle))
            {
                activeTab = kind;
                confirmEvolve = false;
                confirmRevertTarget = null;
                feedbackMessage = string.Empty;
                if (kind == SanctuaryNpcKind.Blacksmith)
                    RefreshForgeItemList();
            }
        }

        // ─── Tab 0: Blacksmith (+0..+10 Upgrade & Ember Forge) ──────────────────────

        private void DrawBlacksmithBody(Rect area)
        {
            RefreshForgeItemList();
            float leftW = 310f;
            Rect listRect = new Rect(area.x, area.y, leftW, area.height);
            Rect detailRect = new Rect(area.x + leftW + 12f, area.y, area.width - leftW - 12f, area.height);

            GUI.DrawTexture(listRect, wellBgTex);
            DrawBorder(listRect, bronzeBorderTex, 1.2f);
            GUI.Label(new Rect(listRect.x + 10f, listRect.y + 6f, listRect.width - 20f, 20f), "<color=#E8C56E><b>SELECT GEAR TO UPGRADE</b></color>", subHeaderStyle);

            if (forgeItemList.Count == 0)
            {
                GUI.Label(new Rect(listRect.x + 12f, listRect.y + 40f, listRect.width - 24f, 60f),
                    "<color=#9AA5B8>No equipment in Bag or Equipped slots yet.</color>", bodyStyle);
                GUI.DrawTexture(detailRect, wellBgTex);
                DrawBorder(detailRect, bronzeBorderTex, 1.2f);
                return;
            }

            selectedItemIndex = Mathf.Clamp(selectedItemIndex, 0, forgeItemList.Count - 1);
            Rect innerView = new Rect(0f, 0f, listRect.width - 24f, Mathf.Max(listRect.height - 34f, forgeItemList.Count * 36f));
            itemListScroll = GUI.BeginScrollView(new Rect(listRect.x + 4f, listRect.y + 30f, listRect.width - 8f, listRect.height - 36f), itemListScroll, innerView);
            for (int i = 0; i < forgeItemList.Count; i++)
            {
                ItemInstance it = forgeItemList[i];
                bool isSel = i == selectedItemIndex;
                Rect row = new Rect(4f, i * 36f, innerView.width - 8f, 32f);
                GUI.DrawTexture(row, isSel ? hoverBgTex : slotBgTex);
                DrawBorder(row, isSel ? goldBorderTex : bronzeBorderTex, isSel ? 1.4f : 0.8f);
                string eqTag = IsEquipped(it) ? "<color=#68FF9E>[EQ]</color> " : string.Empty;
                string title = ItemInstance.FormatColoredTitle(it.Rarity, it.DisplayName, Time.unscaledTime);
                if (GUI.Button(row, $"{eqTag}{title}", buttonStyle))
                    selectedItemIndex = i;
            }
            GUI.EndScrollView();

            ItemInstance sel = forgeItemList[selectedItemIndex];
            GUI.DrawTexture(detailRect, wellBgTex);
            DrawBorder(detailRect, bronzeBorderTex, 1.2f);

            string coloredTitle = ItemInstance.FormatColoredTitle(sel.Rarity, sel.DisplayName, Time.unscaledTime);
            GUI.Label(new Rect(detailRect.x + 14f, detailRect.y + 10f, detailRect.width - 28f, 24f), $"<b>{coloredTitle}</b>", headerStyle);
            GUI.Label(
                new Rect(detailRect.x + 14f, detailRect.y + 36f, detailRect.width - 28f, 20f),
                $"<color=#B8C4D4>{sel.Rarity} · iLv.{sel.ItemLevel} · {sel.Slot} · Enhancement +{sel.EnhancementLevel}/{ItemInstance.MaxEnhancementLevel}</color>",
                bodyStyle);

            float multNow = sel.EnhancementMultiplier;
            float multNext = 1f + Mathf.Min(ItemInstance.MaxEnhancementLevel, sel.EnhancementLevel + 1) * ItemInstance.EnhancementBonusPerLevel;
            string statPreview =
                $"Current Base Stat Bonus: <color=#68FF9E><b>+{(multNow - 1f) * 100f:0}%</b></color>\n" +
                (sel.EnhancementLevel < ItemInstance.MaxEnhancementLevel
                    ? $"Next Tier (+{sel.EnhancementLevel + 1}): <color=#F4C430><b>+{(multNext - 1f) * 100f:0}%</b></color> (+8% Damage/Armor/HP/Crit/Poise)"
                    : "<color=#F4C430><b>MAX ENHANCEMENT (+10 · +80% Base Stats) REACHED</b></color>");

            GUI.Label(new Rect(detailRect.x + 14f, detailRect.y + 62f, detailRect.width - 28f, 160f),
                statPreview + "\n\n" + sel.BuildDetailedTooltip(), bodyStyle);

            // Enhancement button
            float btnY = detailRect.y + 240f;
            if (!sel.IsIdentified)
            {
                if (GUI.Button(new Rect(detailRect.x + 14f, btnY, 220f, 36f), "Identify Item", buttonStyle))
                {
                    if (inventory != null && inventory.IdentifyItem(sel))
                        feedbackMessage = $"Identified {sel.DisplayName}.";
                }
                return;
            }

            bool canEnh = EmberForgeService.CanEnhance(sel);
            EmberForgeService.GetEnhanceCost(sel.EnhancementLevel, out int enhAsh, out int enhEmber);
            string costStr = enhEmber > 0 ? $"{enhAsh} Ash + {enhEmber} Ember" : $"{enhAsh} Ash";
            bool hasEnhFunds = wallet != null && wallet.AshShards >= enhAsh && wallet.UnstableEmber >= enhEmber;

            GUI.enabled = canEnh && hasEnhFunds;
            string enhLabel = canEnh ? $"Enhance +{sel.EnhancementLevel} -> +{sel.EnhancementLevel + 1} ({costStr})" : "Max Enhanced (+10)";
            Rect enhRect = new Rect(detailRect.x + 14f, btnY, detailRect.width - 28f, 38f);
            GUI.DrawTexture(enhRect, canEnh && hasEnhFunds ? btnPrimaryTex : slotBgTex);
            DrawBorder(enhRect, goldBorderTex, 1.4f);
            if (GUI.Button(enhRect, $"<b>{enhLabel}</b>", buttonStyle))
            {
                if (EmberForgeService.TryEnhanceEquipment(sel, wallet))
                {
                    inventory?.NotifyItemsMutated();
                    statBridge?.ApplyEquipmentToPlayer();
                    feedbackMessage = $"Enhanced {sel.DisplayName}! ({costStr})";
                }
            }
            GUI.enabled = true;

            // Secondary Forge Actions: Reroll & Rarity Ascensions
            float row2Y = btnY + 48f;
            float halfW = (detailRect.width - 36f) * 0.5f;
            int rerollCost = EmberForgeService.GetRerollCostAshShards(sel.Rarity);
            bool canReroll = EmberForgeService.CanReroll(sel) && wallet != null && wallet.AshShards >= rerollCost;
            GUI.enabled = canReroll;
            if (GUI.Button(new Rect(detailRect.x + 14f, row2Y, halfW, 34f),
                rerollCost > 0 ? $"Reroll Affixes ({rerollCost} Ash)" : "Reroll (Magic+)", buttonStyle))
            {
                if (EmberForgeService.TryRerollAffixes(sel, wallet, forgeGenerator))
                {
                    inventory?.NotifyItemsMutated();
                    statBridge?.ApplyEquipmentToPlayer();
                    feedbackMessage = $"Rerolled affixes on {sel.DisplayName}.";
                }
            }
            GUI.enabled = true;

            if (EmberForgeService.CanAscendToPrismatic(sel))
            {
                bool canAsc = wallet != null && wallet.UnstableEmber >= EmberForgeService.AscendEmberForgedToPrismaticCost;
                GUI.enabled = canAsc;
                if (GUI.Button(new Rect(detailRect.x + 22f + halfW, row2Y, halfW, 34f),
                    $"Ascend Prismatic ({EmberForgeService.AscendEmberForgedToPrismaticCost} Ember)", buttonStyle))
                {
                    if (EmberForgeService.TryAscendToPrismatic(sel, wallet, forgeGenerator))
                    {
                        inventory?.NotifyItemsMutated();
                        statBridge?.ApplyEquipmentToPlayer();
                        feedbackMessage = $"Ascended {sel.DisplayName} to PRISMATIC!";
                    }
                }
                GUI.enabled = true;
            }
            else
            {
                bool canUp = EmberForgeService.CanUpgradeToEmberForged(sel) && wallet != null && wallet.UnstableEmber >= EmberForgeService.UpgradeRareToEmberForgedCost;
                GUI.enabled = canUp;
                if (GUI.Button(new Rect(detailRect.x + 22f + halfW, row2Y, halfW, 34f),
                    $"Forge Ember-Forged ({EmberForgeService.UpgradeRareToEmberForgedCost} Ember)", buttonStyle))
                {
                    if (EmberForgeService.TryUpgradeRareToEmberForged(sel, wallet, forgeGenerator))
                    {
                        inventory?.NotifyItemsMutated();
                        statBridge?.ApplyEquipmentToPlayer();
                        feedbackMessage = $"Upgraded {sel.DisplayName} to Ember-Forged!";
                    }
                }
                GUI.enabled = true;
            }
        }

        // ─── Tab 1: Material Exchange (Ash <-> Ember <-> Sparks) ──────────────────

        private void DrawExchangeBody(Rect area)
        {
            GUI.DrawTexture(area, wellBgTex);
            DrawBorder(area, bronzeBorderTex, 1.2f);
            GUI.Label(
                new Rect(area.x + 14f, area.y + 10f, area.width - 28f, 24f),
                "<color=#E8DFD0>Convert crafting materials freely between <b>Ash Shards</b>, <b>Unstable Ember</b>, and <b>Ember Sparks</b>.</color>",
                bodyStyle);

            DrawExchangeRow(new Rect(area.x + 14f, area.y + 46f, area.width - 28f, 82f),
                CurrencyExchangeKind.AshToEmber,
                "Condense Ash Shards into Unstable Ember",
                "50 Ash Shards  ->  5 Unstable Ember",
                "Used for +6..+10 Gear Upgrades, Ember-Forged & Prismatic Ascension.");

            DrawExchangeRow(new Rect(area.x + 14f, area.y + 138f, area.width - 28f, 82f),
                CurrencyExchangeKind.EmberToAsh,
                "Refine Unstable Ember into Ash Shards",
                "5 Unstable Ember  ->  40 Ash Shards",
                "Used for +1..+5 Gear Upgrades, Affix Rerolls, Tree Respec & Class Revert.");

            DrawExchangeRow(new Rect(area.x + 14f, area.y + 230f, area.width - 28f, 82f),
                CurrencyExchangeKind.EmberToSparks,
                "Crystallize Unstable Ember into Ember Sparks",
                "100 Unstable Ember  ->  1 Ember Spark",
                "Forge permanent Ember Sparks mid-season without triggering Ashfall Reset.");

            DrawExchangeRow(new Rect(area.x + 14f, area.y + 322f, area.width - 28f, 82f),
                CurrencyExchangeKind.SparksToEmber,
                "Shatter Ember Sparks into Unstable Ember",
                "1 Ember Spark  ->  80 Unstable Ember",
                "Convert account-wide Ember Sparks back into crafting fuel anytime.");
        }

        private void DrawExchangeRow(Rect row, CurrencyExchangeKind kind, string title, string rateLabel, string desc)
        {
            GUI.DrawTexture(row, slotBgTex);
            DrawBorder(row, bronzeBorderTex, 1f);

            GUI.Label(new Rect(row.x + 12f, row.y + 8f, row.width - 250f, 22f), $"<color=#F4C430><b>{title}</b></color>", subHeaderStyle);
            GUI.Label(new Rect(row.x + 12f, row.y + 30f, row.width - 250f, 20f), $"<color=#68FF9E><b>Rate: {rateLabel}</b></color>", bodyStyle);
            GUI.Label(new Rect(row.x + 12f, row.y + 52f, row.width - 250f, 20f), $"<color=#A9B8CC>{desc}</color>", bodyStyle);

            bool can1 = CurrencyExchangeService.CanExchange(kind, wallet, 1);
            GUI.enabled = can1;
            if (GUI.Button(new Rect(row.xMax - 220f, row.y + 22f, 100f, 36f), "Exchange x1", buttonStyle))
            {
                if (CurrencyExchangeService.TryExchange(kind, wallet, 1))
                    feedbackMessage = $"Exchanged: {rateLabel} (x1)";
            }
            GUI.enabled = CurrencyExchangeService.CanExchange(kind, wallet, 5);
            if (GUI.Button(new Rect(row.xMax - 112f, row.y + 22f, 100f, 36f), "Exchange x5", buttonStyle))
            {
                if (CurrencyExchangeService.TryExchange(kind, wallet, 5))
                    feedbackMessage = $"Exchanged: {rateLabel} (x5)";
            }
            GUI.enabled = true;
        }

        // ─── Tab 2: 3-Branch, 9-Node Mastery Skill Tree [K] ────────────────────────

        private void DrawSkillTreeBody(Rect area)
        {
            if (statBridge == null)
            {
                GUI.DrawTexture(area, wellBgTex);
                GUI.Label(new Rect(area.x + 16f, area.y + 20f, area.width - 32f, 40f), "Load a hero to access Mastery Skill Tree.", bodyStyle);
                return;
            }

            LegacyAccountState legacy = statBridge.LegacyState;
            legacy.EnsureSkillTreeArray();
            int level = player != null ? player.Level : 1;
            int available = legacy.GetAvailablePoints(level);
            int total = legacy.GetTotalEarnedPoints(level);
            int spent = legacy.GetSpentPoints();

            // Top point budget bar
            Rect bar = new Rect(area.x, area.y, area.width, 40f);
            GUI.DrawTexture(bar, wellBgTex);
            DrawBorder(bar, bronzeBorderTex, 1.1f);
            GUI.Label(
                new Rect(bar.x + 12f, bar.y + 9f, 370f, 22f),
                $"<color=#68FF9E><b>Available Points: {available}</b></color>  <color=#B8C4D4>(Spent {spent}/{total} · +{legacy.LegacyBonusMasteryPoints} Spark Bonus)</color>",
                bodyStyle);

            bool canBuyBonus = wallet != null && wallet.EmberSparks >= MasterySkillTree.BonusPointCostSparks;
            GUI.enabled = canBuyBonus;
            if (GUI.Button(new Rect(bar.xMax - 332f, bar.y + 6f, 178f, 28f),
                $"+1 Perm Point ({MasterySkillTree.BonusPointCostSparks} Spark)", buttonStyle))
            {
                if (legacy.TryBuyBonusMasteryPoint(wallet))
                {
                    statBridge.NotifyLegacyChanged();
                    feedbackMessage = $"Unlocked +1 Permanent Mastery Point! (Bonus: +{legacy.LegacyBonusMasteryPoints})";
                }
            }
            GUI.enabled = spent > 0 && wallet != null && wallet.AshShards >= MasterySkillTree.RespecCostAshShards;
            if (GUI.Button(new Rect(bar.xMax - 146f, bar.y + 6f, 136f, 28f),
                $"Respec ({MasterySkillTree.RespecCostAshShards} Ash)", buttonStyle))
            {
                if (legacy.TryRespecTree(wallet))
                {
                    statBridge.NotifyLegacyChanged();
                    feedbackMessage = "Skill Tree reset! All Mastery Points refunded.";
                }
            }
            GUI.enabled = true;

            // 3 Branch Columns
            float colW = (area.width - 20f) / 3f;
            float colY = area.y + 48f;
            float colH = area.height - 48f;
            string[] branchTitles = { "PATH OF EMBER (OFFENSE)", "PATH OF IRON (DEFENSE)", "PATH OF TEMPEST (AGILITY)" };
            string[] branchColors = { "#FF8855", "#66C8FF", "#68FF9E" };

            for (int b = 0; b < 3; b++)
            {
                Rect col = new Rect(area.x + b * (colW + 10f), colY, colW, colH);
                GUI.DrawTexture(col, wellBgTex);
                DrawBorder(col, b == 2 ? emeraldBorderTex : bronzeBorderTex, 1.1f);
                GUI.Label(new Rect(col.x + 8f, col.y + 8f, col.width - 16f, 22f),
                    $"<color={branchColors[b]}><b>{branchTitles[b]}</b></color>", centerStyle);

                int tierIdx = 0;
                for (int n = 0; n < MasterySkillTree.Nodes.Length; n++)
                {
                    MasteryNodeSpec spec = MasterySkillTree.Nodes[n];
                    if (spec.BranchIndex != b) continue;

                    Rect card = new Rect(col.x + 10f, col.y + 36f + tierIdx * 116f, col.width - 20f, 108f);
                    tierIdx++;
                    int rank = legacy.GetNodeRank(spec.Id);
                    bool canUp = legacy.CanUpgradeNode(spec.Id, level, out string reason);

                    GUI.DrawTexture(card, rank > 0 ? hoverBgTex : slotBgTex);
                    DrawBorder(card, rank >= spec.MaxRank ? goldBorderTex : bronzeBorderTex, rank > 0 ? 1.3f : 0.9f);

                    GUI.Label(new Rect(card.x + 8f, card.y + 6f, card.width - 16f, 20f),
                        $"<color=#F4C430><b>{spec.Title}</b></color>  <color=#68FF9E>[{rank}/{spec.MaxRank}]</color>", subHeaderStyle);
                    GUI.Label(new Rect(card.x + 8f, card.y + 28f, card.width - 16f, 34f),
                        $"<color=#DCE6F5>{spec.Summary}</color>", bodyStyle);

                    if (canUp)
                    {
                        if (GUI.Button(new Rect(card.x + 8f, card.yMax - 34f, card.width - 16f, 26f), "Upgrade (+1 Pt)", buttonStyle))
                        {
                            if (legacy.TryUpgradeNode(spec.Id, level))
                            {
                                statBridge.NotifyLegacyChanged();
                                feedbackMessage = $"{spec.Title} upgraded to Rank {legacy.GetNodeRank(spec.Id)}/{spec.MaxRank}!";
                            }
                        }
                    }
                    else
                    {
                        GUI.Label(new Rect(card.x + 8f, card.yMax - 30f, card.width - 16f, 22f),
                            $"<color=#9AA5B8>{reason}</color>", centerStyle);
                    }
                }
            }
        }

        // ─── Tab 3: Optional Lv.15+ Class Fusion (Max Level 20) ───────────────────

        private void DrawFusionBody(Rect area)
        {
            GUI.DrawTexture(area, wellBgTex);
            DrawBorder(area, goldBorderTex, 1.3f);

            if (player == null)
            {
                GUI.Label(new Rect(area.x + 16f, area.y + 20f, area.width - 32f, 40f), "No active hero bound.", bodyStyle);
                return;
            }

            CharacterClassType curClass = player.ClassType;
            int level = player.Level;

            GUI.Label(
                new Rect(area.x + 16f, area.y + 12f, area.width - 32f, 44f),
                $"<color=#DCE6F5>Current Class: <color=#F4C430><b>{curClass}</b></color> · Level <b>{level}/{CombatFormulas.MaxLevel} MAX</b>\n" +
                "<color=#9AA5B8>Note: Both Base Classes (Ash-Warden / Flame-Weaver) and Fusion Class (Hellblade) share a strict Max Level of 20. Fusion is optional!</color></color>",
                bodyStyle);

            if (ClassEvolutionService.IsBaseClass(curClass))
            {
                bool canFuse = ClassEvolutionService.CanEvolveToFusion(curClass, level, out string reason);
                Rect previewBox = new Rect(area.x + 16f, area.y + 70f, area.width - 32f, 210f);
                GUI.DrawTexture(previewBox, slotBgTex);
                DrawBorder(previewBox, goldBorderTex, 1.2f);
                GUI.Label(
                    new Rect(previewBox.x + 14f, previewBox.y + 12f, previewBox.width - 28f, 186f),
                    "<color=#FF7755><b>HELLBLADE — OPTIONAL LV.15+ SOUL-BINDING FUSION</b></color>\n\n" +
                    "• Blends Ash-Warden vanguard durability with Flame-Weaver molten sorcery.\n" +
                    "• Unlocks Ultimate Skill <b>[R] Soulfire Cataclysm</b> while keeping your exact Level (15..20), XP, Gear & Skill Tree.\n" +
                    "• You may stay a Pure Base Class all the way to <b>Level 20 MAX</b> if you prefer, or revert later for 100 Ash Shards.\n\n" +
                    (canFuse ? "<color=#68FF9E><b>Ready to Evolve! Choose carefully below:</b></color>" : $"<color=#F4C430><b>{reason}</b></color>"),
                    bodyStyle);

                if (canFuse)
                {
                    if (!confirmEvolve)
                    {
                        GUI.DrawTexture(new Rect(area.x + 16f, area.y + 300f, 280f, 42f), btnPrimaryTex);
                        if (GUI.Button(new Rect(area.x + 16f, area.y + 300f, 280f, 42f), "<b>Evolve into Hellblade (Free)</b>", buttonStyle))
                            confirmEvolve = true;
                    }
                    else
                    {
                        if (GUI.Button(new Rect(area.x + 16f, area.y + 300f, 260f, 42f), "<color=#68FF9E><b>CONFIRM FUSION -> HELLBLADE</b></color>", buttonStyle))
                        {
                            if (ClassEvolutionService.TryEvolveToHellblade(player, out string msg))
                            {
                                SyncAvatarAndSaveAfterClassChange();
                                feedbackMessage = msg;
                            }
                            confirmEvolve = false;
                        }
                        if (GUI.Button(new Rect(area.x + 288f, area.y + 300f, 140f, 42f), "Cancel", buttonStyle))
                            confirmEvolve = false;
                    }
                }

                if (GUI.Button(new Rect(area.xMax - 236f, area.y + 300f, 220f, 42f), "Stay Pure Base Class", buttonStyle))
                    Close();
            }
            else if (ClassEvolutionService.IsFusionClass(curClass))
            {
                Rect activeBox = new Rect(area.x + 16f, area.y + 70f, area.width - 32f, 180f);
                GUI.DrawTexture(activeBox, slotBgTex);
                DrawBorder(activeBox, emeraldBorderTex, 1.2f);
                GUI.Label(
                    new Rect(activeBox.x + 14f, activeBox.y + 14f, activeBox.width - 28f, 150f),
                    "<color=#68FF9E><b>ACTIVE FUSION: HELLBLADE (SOUL-BOUND)</b></color>\n\n" +
                    "• Your Soulfire Cataclysm [R] ultimate is awakened.\n" +
                    $"• Maximum Level Cap remains <b>{CombatFormulas.MaxLevel}</b> (same as all Base Classes).\n" +
                    $"• If you wish to return to a pure Base Class, Archon Soryu can unbind your soul for <b>{ClassEvolutionService.RevertToBaseCostAshShards} Ash Shards</b> (preserving Level, XP & Gear).",
                    bodyStyle);

                bool hasFunds = wallet != null && wallet.AshShards >= ClassEvolutionService.RevertToBaseCostAshShards;
                if (confirmRevertTarget == null)
                {
                    GUI.enabled = hasFunds;
                    if (GUI.Button(new Rect(area.x + 16f, area.y + 272f, 250f, 42f),
                        $"Revert -> Ash-Warden ({ClassEvolutionService.RevertToBaseCostAshShards} Ash)", buttonStyle))
                        confirmRevertTarget = CharacterClassType.AshWarden;

                    if (GUI.Button(new Rect(area.x + 278f, area.y + 272f, 250f, 42f),
                        $"Revert -> Flame-Weaver ({ClassEvolutionService.RevertToBaseCostAshShards} Ash)", buttonStyle))
                        confirmRevertTarget = CharacterClassType.FlameWeaver;
                    GUI.enabled = true;
                }
                else
                {
                    GUI.enabled = hasFunds;
                    if (GUI.Button(new Rect(area.x + 16f, area.y + 272f, 280f, 42f),
                        $"<color=#F4C430><b>CONFIRM REVERT -> {confirmRevertTarget}</b></color>", buttonStyle))
                    {
                        if (ClassEvolutionService.TryRevertToBaseClass(player, confirmRevertTarget.Value, wallet, out string msg))
                        {
                            SyncAvatarAndSaveAfterClassChange();
                            feedbackMessage = msg;
                        }
                        confirmRevertTarget = null;
                    }
                    GUI.enabled = true;
                    if (GUI.Button(new Rect(area.x + 308f, area.y + 272f, 130f, 42f), "Cancel", buttonStyle))
                        confirmRevertTarget = null;
                }
            }
        }

        private void SyncAvatarAndSaveAfterClassChange()
        {
            if (player == null) return;
            statBridge?.ApplyEquipmentToPlayer();

            NetworkPlayerAvatar av = NetworkPlayerAvatar.LocalInstance;
            if (av != null)
            {
                av.ApplyLocalSelection(av.DisplayName, player.ClassType, av.Faction);
                av.SetProgression(player.Level, progression != null ? progression.CurrentXP : 0, progression != null ? progression.XpToNextLevel : 0);
            }

            PlayerProgressSyncController sync = FindFirstObjectByType<PlayerProgressSyncController>(FindObjectsInactive.Include);
            sync?.SaveNow(immediate: true);
        }

        private void RefreshForgeItemList()
        {
            forgeItemList.Clear();
            if (inventory == null) return;
            foreach (KeyValuePair<ItemSlotType, ItemInstance> kvp in inventory.Container.Equipped)
            {
                if (kvp.Value != null) forgeItemList.Add(kvp.Value);
            }
            IReadOnlyList<ItemInstance> bag = inventory.Container.Bag;
            for (int i = 0; i < bag.Count; i++)
            {
                if (bag[i] != null) forgeItemList.Add(bag[i]);
            }
        }

        private bool IsEquipped(ItemInstance item) =>
            inventory != null && item != null && inventory.Container.GetEquipped(item.Slot) == item;

        private void EnsureResources()
        {
            if (darkBgTex == null) darkBgTex = MakeSolid(new Color(0.055f, 0.065f, 0.095f, 0.98f));
            if (wellBgTex == null) wellBgTex = MakeSolid(new Color(0.038f, 0.045f, 0.070f, 0.96f));
            if (slotBgTex == null) slotBgTex = MakeSolid(new Color(0.095f, 0.11f, 0.16f, 0.98f));
            if (hoverBgTex == null) hoverBgTex = MakeSolid(new Color(0.15f, 0.18f, 0.25f, 1f));
            if (goldBorderTex == null) goldBorderTex = MakeSolid(new Color(0.86f, 0.67f, 0.30f, 1f));
            if (bronzeBorderTex == null) bronzeBorderTex = MakeSolid(new Color(0.55f, 0.42f, 0.20f, 0.95f));
            if (emeraldBorderTex == null) emeraldBorderTex = MakeSolid(new Color(0.24f, 0.92f, 0.56f, 0.95f));
            if (btnPrimaryTex == null) btnPrimaryTex = MakeSolid(new Color(0.66f, 0.25f, 0.11f, 1f));
            if (btnEmberTex == null) btnEmberTex = MakeSolid(new Color(0.45f, 0.24f, 0.09f, 1f));

            if (headerStyle == null)
            {
                headerStyle = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold, richText = true };
                headerStyle.normal.textColor = new Color(0.95f, 0.93f, 0.88f, 1f);
            }
            if (subHeaderStyle == null)
            {
                subHeaderStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, richText = true };
                subHeaderStyle.normal.textColor = new Color(0.94f, 0.92f, 0.88f, 1f);
            }
            if (bodyStyle == null)
            {
                bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, richText = true, wordWrap = true };
                bodyStyle.normal.textColor = new Color(0.88f, 0.90f, 0.94f, 1f);
            }
            if (centerStyle == null)
            {
                centerStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleCenter, richText = true };
                centerStyle.normal.textColor = new Color(0.92f, 0.92f, 0.94f, 1f);
            }
            if (buttonStyle == null)
            {
                buttonStyle = new GUIStyle(GUI.skin.button)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    richText = true
                };
                buttonStyle.normal.background = slotBgTex;
                buttonStyle.hover.background = hoverBgTex;
                buttonStyle.active.background = hoverBgTex;
                buttonStyle.normal.textColor = new Color(0.94f, 0.92f, 0.88f, 1f);
                buttonStyle.hover.textColor = new Color(0.96f, 0.80f, 0.38f, 1f);
            }
        }

        private static void DrawBorder(Rect rect, Texture2D tex, float t)
        {
            if (tex == null) return;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, t), tex);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - t, rect.width, t), tex);
            GUI.DrawTexture(new Rect(rect.x, rect.y, t, rect.height), tex);
            GUI.DrawTexture(new Rect(rect.xMax - t, rect.y, t, rect.height), tex);
        }

        private static Texture2D MakeSolid(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false, linear: true);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }
    }
}
