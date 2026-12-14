using System;
using System.Collections.Generic;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.Network;
using Eldoria.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Eldoria.Integration
{
    /// <summary>
    /// Dark Fantasy uGUI Bag &amp; Ember Forge overlay for the integrated world, matching M3 HUD styling
    /// while reading/mutating M2 PlayerInventory, PlayerWallet, and LegacyAccountState directly.
    /// </summary>
    public sealed class InventoryBagOverlayUI : MonoBehaviour
    {
        private static readonly Color CardBg = new Color(0.07f, 0.08f, 0.12f, 0.98f);
        private static readonly Color WellBg = new Color(0.045f, 0.055f, 0.085f, 0.96f);
        private static readonly Color SlotBg = new Color(0.09f, 0.105f, 0.155f, 1f);
        private static readonly Color BtnPrimary = new Color(0.70f, 0.26f, 0.12f, 1f);
        private static readonly Color BtnSecondary = new Color(0.14f, 0.16f, 0.22f, 1f);
        private static readonly Color BtnEmber = new Color(0.48f, 0.26f, 0.09f, 1f);
        private static readonly Color TextLight = new Color(0.94f, 0.93f, 0.90f, 1f);
        private static readonly Color TextMuted = new Color(0.68f, 0.71f, 0.77f, 1f);
        private static readonly Color AccentGold = new Color(0.90f, 0.71f, 0.30f, 1f);
        private static readonly Color BronzeTrim = new Color(0.66f, 0.49f, 0.22f, 1f);
        private static readonly Color GoldTrim = new Color(0.86f, 0.67f, 0.30f, 1f);
        private static readonly Color SelectedBorder = new Color(0.24f, 0.92f, 0.60f, 1f);
        private static readonly Color DimBorder = new Color(0.22f, 0.24f, 0.32f, 0.9f);

        private static readonly ItemSlotType[] EquipSlotsOrder =
        {
            ItemSlotType.Weapon,
            ItemSlotType.Armor,
            ItemSlotType.Helm,
            ItemSlotType.Boots,
            ItemSlotType.Accessory
        };

        private sealed class SlotView
        {
            public Image Background;
            public Outline Border;
            public Image Icon;
            public Image FallbackSwatch;
            public Text TagText;
            public Text FooterText;
            public bool IsRainbow;
            public bool IsSelected;
        }

        private enum ConfirmKind
        {
            None,
            Upgrade,
            Ascend,
            Salvage,
            AshfallReset
        }

        private readonly LootGenerator forgeGenerator = new LootGenerator();
        private readonly SlotView[] equipViews = new SlotView[EquipSlotsOrder.Length];
        private readonly SlotView[] bagViews = new SlotView[InventoryContainer.BagCapacity];

        private ScreenFlowController screenFlow;
        private PlayerCombatant player;
        private PlayerInventory inventory;
        private PlayerWallet wallet;
        private PlayerProgression progression;
        private EquipmentStatBridge statBridge;

        private GameObject bagTopButtonGo;
        private Outline bagTopOutline;
        private Text bagTopLabel;

        private GameObject overlayRoot;
        private Text capacityText;
        private Text ashShardsText;
        private Text unstableEmberText;
        private Image unstableEmberIcon;
        private Text emberSparksText;
        private Text seasonText;

        private Image previewIcon;
        private Image previewFallbackSwatch;
        private Outline previewOutline;
        private Text previewNameText;
        private Text previewMetaText;
        private Text previewStatsText;
        private Text statusFeedbackText;

        private Button btnIdentify;
        private Button btnEquipToggle;
        private Text btnEquipToggleLabel;
        private Button btnReroll;
        private Text btnRerollLabel;
        private Button btnUpgrade;
        private Text btnUpgradeLabel;
        private Button btnSalvage;
        private Text btnSalvageLabel;
        private Button btnLegacySpeed;

        private GameObject confirmBox;
        private Text confirmPromptText;

        private Font regularFont;
        private Font boldFont;
        private Sprite uiSprite;
        private bool built;

        private ItemInstance selectedItem;
        private ConfirmKind pendingConfirm;
        private ItemInstance pendingItem;
        private string statusMessage = string.Empty;

        public bool IsOpen => overlayRoot != null && overlayRoot.activeSelf;

        public event Action<bool> VisibilityChanged;

        public void Configure(ScreenFlowController flow)
        {
            screenFlow = flow;
            EnsureUiBuilt();
        }

        public void BindPlayer(
            PlayerCombatant combatant,
            PlayerInventory inv,
            PlayerWallet wlt,
            PlayerProgression prog,
            EquipmentStatBridge bridge)
        {
            if (inventory == inv && wallet == wlt && player == combatant)
                return;

            UnsubscribeModelEvents();

            player = combatant;
            inventory = inv;
            wallet = wlt;
            progression = prog;
            statBridge = bridge;

            if (inventory != null)
                inventory.Container.Changed += HandleModelChanged;
            if (wallet != null)
                wallet.Changed += HandleModelChanged;

            EnsureUiBuilt();
            Refresh();
        }

        public void Toggle() => SetOpen(!IsOpen);

        public void SetOpen(bool open)
        {
            EnsureUiBuilt();
            if (overlayRoot == null)
                return;

            if (open && screenFlow != null && screenFlow.CurrentScreen != GameScreenId.Combat)
                return;

            if (!open)
                ClearPendingConfirm();

            overlayRoot.SetActive(open);
            UpdateTopButtonStyle(open);

            if (open)
            {
                statusMessage = string.Empty;
                Refresh();
            }

            VisibilityChanged?.Invoke(open);
        }

        private void Update()
        {
            if (!built || !IsOpen)
                return;

            float t = Time.unscaledTime;
            for (int i = 0; i < equipViews.Length; i++)
                AnimateRainbowSlotView(equipViews[i], t, i * 0.1f);
            for (int i = 0; i < bagViews.Length; i++)
                AnimateRainbowSlotView(bagViews[i], t, i * 0.06f);

            if (selectedItem != null && ItemInstance.IsRainbowRarity(selectedItem.Rarity))
            {
                Color c = ItemInstance.GetAnimatedRarityColor(ItemRarity.Prismatic, t);
                if (previewOutline != null) previewOutline.effectColor = c;
                if (previewNameText != null)
                {
                    previewNameText.color = Color.white;
                    string title = (!selectedItem.IsIdentified && selectedItem.BaseData != null)
                        ? $"{selectedItem.BaseData.BaseName} (Unidentified)"
                        : selectedItem.DisplayName;
                    previewNameText.text = ItemInstance.FormatRainbowRichText(title, t);
                }
                if (previewFallbackSwatch != null && previewIcon != null && !previewIcon.enabled)
                    previewFallbackSwatch.color = c;
            }
        }

        private static void AnimateRainbowSlotView(SlotView view, float t, float offset)
        {
            if (view == null || !view.IsRainbow)
                return;
            Color c = ItemInstance.GetAnimatedRarityColor(ItemRarity.Prismatic, t, offset);
            if (view.Background != null)
            {
                view.Background.color = new Color(
                    Mathf.Lerp(SlotBg.r, c.r, 0.18f),
                    Mathf.Lerp(SlotBg.g, c.g, 0.18f),
                    Mathf.Lerp(SlotBg.b, c.b, 0.18f),
                    1f);
            }
            if (view.Border != null && !view.IsSelected)
                view.Border.effectColor = c;
            if (view.FallbackSwatch != null && view.Icon != null && !view.Icon.enabled)
                view.FallbackSwatch.color = c;
        }

        public void Refresh()
        {
            if (!built)
                return;

            int bagCount = inventory != null ? inventory.Container.Bag.Count : 0;
            if (bagTopLabel != null)
                bagTopLabel.text = bagCount > 0 ? $"Bag ({bagCount}) [I]" : "Bag [I]";

            if (!IsOpen)
                return;

            if (capacityText != null)
                capacityText.text = $"Bag: {bagCount} / {InventoryContainer.BagCapacity}";

            RefreshCurrencies();
            RefreshEquippedSlots();
            RefreshBagGrid();
            RefreshInspector();
            RefreshConfirmBar();
        }

        private void OnDestroy()
        {
            UnsubscribeModelEvents();
        }

        private void UnsubscribeModelEvents()
        {
            if (inventory != null)
                inventory.Container.Changed -= HandleModelChanged;
            if (wallet != null)
                wallet.Changed -= HandleModelChanged;
        }

        private void HandleModelChanged()
        {
            Refresh();
        }

        private void EnsureUiBuilt()
        {
            if (built)
                return;

            GameObject combatScreen = FindSceneObjectByName("Screen_Combat");
            GameObject settingsOverlayGo = FindSceneObjectByName("Overlay_Settings");
            if (combatScreen == null)
                return;

            Transform canvasTr = combatScreen.transform.parent;
            if (canvasTr == null)
                return;

            ResolveThemeAssets(combatScreen);
            BuildTopBarBagButton(combatScreen);
            BuildBagOverlayCard(canvasTr, settingsOverlayGo);

            built = true;
            overlayRoot.SetActive(false);
            UpdateTopButtonStyle(false);
            Refresh();
        }

        private void ResolveThemeAssets(GameObject combatScreen)
        {
            Transform settingsBtnTr = combatScreen.transform.Find("Btn_EscSettings");
            if (settingsBtnTr != null)
            {
                if (settingsBtnTr.TryGetComponent(out Image img))
                    uiSprite = img.sprite;

                Text txt = settingsBtnTr.GetComponentInChildren<Text>(true);
                if (txt != null && txt.font != null)
                    boldFont = txt.font;
            }

            Transform topBarTr = combatScreen.transform.Find("TopBar/PartyRoster");
            if (topBarTr != null && topBarTr.TryGetComponent(out Text partyTxt) && partyTxt.font != null)
                regularFont = partyTxt.font;

            if (regularFont == null)
                regularFont = boldFont != null ? boldFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (boldFont == null)
                boldFont = regularFont;
        }

        private void BuildTopBarBagButton(GameObject combatScreen)
        {
            Transform existing = combatScreen.transform.Find("Btn_InventoryBag");
            if (existing != null)
                Destroy(existing.gameObject);

            Button btn = CreateButton(
                combatScreen, "Btn_InventoryBag", "Bag [I]", BtnSecondary, boldFont,
                new Vector2(-482f, 495f), new Vector2(138f, 38f), Toggle);

            bagTopButtonGo = btn.gameObject;
            bagTopOutline = AddOutline(bagTopButtonGo, BronzeTrim, 1.2f);
            bagTopLabel = btn.GetComponentInChildren<Text>(true);
        }

        private void BuildBagOverlayCard(Transform canvasTr, GameObject settingsOverlayGo)
        {
            Transform existing = canvasTr.Find("Overlay_InventoryBag");
            if (existing != null)
                Destroy(existing.gameObject);

            overlayRoot = new GameObject("Overlay_InventoryBag", typeof(RectTransform), typeof(Image));
            overlayRoot.transform.SetParent(canvasTr, false);
            if (settingsOverlayGo != null)
                overlayRoot.transform.SetSiblingIndex(settingsOverlayGo.transform.GetSiblingIndex());

            RectTransform rootRt = overlayRoot.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;
            overlayRoot.GetComponent<Image>().color = new Color(0.02f, 0.03f, 0.05f, 0.84f);

            GameObject card = CreateBox(overlayRoot, "BagCard", CardBg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(800f, 760f));
            AddOutline(card, GoldTrim, 1.8f);

            // Header
            Text title = CreateText(card, "Title", "INVENTORY & EMBER FORGE", 22, AccentGold, boldFont, new Vector2(-110f, 344f), new Vector2(500f, 34f));
            title.alignment = TextAnchor.MiddleLeft;
            capacityText = CreateText(card, "Capacity", "Bag: 0 / 24", 15, TextMuted, boldFont, new Vector2(240f, 344f), new Vector2(160f, 28f));
            capacityText.alignment = TextAnchor.MiddleRight;

            Button closeX = CreateButton(card, "Btn_CloseX", "X", BtnSecondary, boldFont, new Vector2(354f, 344f), new Vector2(34f, 30f), () => SetOpen(false));
            AddOutline(closeX.gameObject, BronzeTrim, 1.1f);
            CreateDivider(card, 320f, 756f, BronzeTrim);

            // Currency Bar
            GameObject currBar = CreateBox(card, "CurrencyBar", WellBg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 290f), new Vector2(756f, 40f));
            AddOutline(currBar, BronzeTrim, 1.1f);
            ashShardsText = CreateText(currBar, "AshShards", "Ash Shards: 0", 15, TextLight, boldFont, new Vector2(-262f, 0f), new Vector2(198f, 26f));
            ashShardsText.alignment = TextAnchor.MiddleLeft;

            GameObject emberIconGo = new GameObject("EmberIcon", typeof(RectTransform), typeof(Image));
            emberIconGo.transform.SetParent(currBar.transform, false);
            RectTransform emberIconRt = emberIconGo.GetComponent<RectTransform>();
            emberIconRt.anchoredPosition = new Vector2(-146f, 0f);
            emberIconRt.sizeDelta = new Vector2(20f, 20f);
            unstableEmberIcon = emberIconGo.GetComponent<Image>();
            unstableEmberIcon.preserveAspect = true;
            unstableEmberIcon.raycastTarget = false;
            unstableEmberIcon.enabled = false;

            unstableEmberText = CreateText(currBar, "UnstableEmber", "Unstable Ember: 0", 15, new Color(1f, 0.56f, 0.24f, 1f), boldFont, new Vector2(-24f, 0f), new Vector2(218f, 26f));
            unstableEmberText.alignment = TextAnchor.MiddleLeft;
            emberSparksText = CreateText(currBar, "EmberSparks", "Ember Sparks: 0", 15, AccentGold, boldFont, new Vector2(178f, 0f), new Vector2(178f, 26f));
            emberSparksText.alignment = TextAnchor.MiddleLeft;
            seasonText = CreateText(currBar, "Season", "Season 1", 14, TextMuted, boldFont, new Vector2(314f, 0f), new Vector2(102f, 26f));
            seasonText.alignment = TextAnchor.MiddleRight;

            // Left Column: Equipped + Bag Grid
            Text eqHdr = CreateText(card, "Hdr_Equipped", "EQUIPPED GEAR", 13, AccentGold, boldFont, new Vector2(-168f, 248f), new Vector2(420f, 20f));
            eqHdr.alignment = TextAnchor.MiddleLeft;

            for (int i = 0; i < EquipSlotsOrder.Length; i++)
            {
                int slotIdx = i;
                float x = -338f + i * 85f;
                equipViews[i] = CreateSlotView(
                    card, $"EquipSlot_{EquipSlotsOrder[i]}", new Vector2(x, 192f), new Vector2(78f, 86f), 40f,
                    () => SelectEquippedSlot(slotIdx), showFooter: true);
                equipViews[i].FooterText.text = FormatSlotShort(EquipSlotsOrder[i]);
            }

            Text bagHdr = CreateText(card, "Hdr_Bag", "BAG SLOTS", 13, AccentGold, boldFont, new Vector2(-303f, 128f), new Vector2(150f, 20f));
            bagHdr.alignment = TextAnchor.MiddleLeft;
            Text bagHint = CreateText(card, "Hint_Bag", "Click an item to inspect or forge", 13, TextMuted, regularFont, new Vector2(-82f, 128f), new Vector2(268f, 20f));
            bagHint.alignment = TextAnchor.MiddleRight;

            for (int i = 0; i < InventoryContainer.BagCapacity; i++)
            {
                int bagIdx = i;
                int row = i / 6;
                int col = i % 6;
                float x = -343f + col * 70f;
                float y = 80f - row * 70f;
                bagViews[i] = CreateSlotView(
                    card, $"BagSlot_{i}", new Vector2(x, y), new Vector2(64f, 64f), 42f,
                    () => SelectBagSlot(bagIdx), showFooter: false);
            }

            // Right Column: Inspector & Ember Forge
            Text inspHdr = CreateText(card, "Hdr_Inspector", "ITEM INSPECTOR & FORGE", 13, AccentGold, boldFont, new Vector2(220f, 248f), new Vector2(316f, 20f));
            inspHdr.alignment = TextAnchor.MiddleLeft;

            GameObject inspBox = CreateBox(card, "InspectorWell", WellBg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(220f, 36f), new Vector2(316f, 398f));
            AddOutline(inspBox, BronzeTrim, 1.2f);

            GameObject prevFrame = CreateBox(inspBox, "PreviewFrame", SlotBg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-116f, 152f), new Vector2(60f, 60f));
            previewOutline = AddOutline(prevFrame, DimBorder, 1.3f);
            previewFallbackSwatch = CreateBox(prevFrame, "Swatch", new Color(1f, 1f, 1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(34f, 34f)).GetComponent<Image>();
            previewFallbackSwatch.raycastTarget = false;
            GameObject prevIconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            prevIconGo.transform.SetParent(prevFrame.transform, false);
            prevIconGo.GetComponent<RectTransform>().sizeDelta = new Vector2(44f, 44f);
            previewIcon = prevIconGo.GetComponent<Image>();
            previewIcon.preserveAspect = true;
            previewIcon.raycastTarget = false;
            previewIcon.enabled = false;

            previewNameText = CreateText(inspBox, "ItemName", "No Item Selected", 16, TextLight, boldFont, new Vector2(36f, 166f), new Vector2(218f, 44f));
            previewNameText.alignment = TextAnchor.UpperLeft;
            previewMetaText = CreateText(inspBox, "ItemMeta", "Select an item from Bag or Equipped Gear", 13, TextMuted, regularFont, new Vector2(36f, 127f), new Vector2(218f, 26f));
            previewMetaText.alignment = TextAnchor.UpperLeft;

            CreateDivider(inspBox, 106f, 290f, new Color(0.35f, 0.28f, 0.16f, 0.7f));

            previewStatsText = CreateText(inspBox, "ItemStats", "", 14, TextLight, regularFont, new Vector2(0f, -15f), new Vector2(292f, 232f));
            previewStatsText.alignment = TextAnchor.UpperLeft;

            statusFeedbackText = CreateText(inspBox, "StatusFeedback", "", 13, AccentGold, boldFont, new Vector2(0f, -138f), new Vector2(292f, 24f));
            statusFeedbackText.alignment = TextAnchor.MiddleLeft;

            // Inline confirmation strip
            confirmBox = CreateBox(inspBox, "ConfirmBox", new Color(0.18f, 0.06f, 0.08f, 0.98f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -166f), new Vector2(292f, 52f));
            AddOutline(confirmBox, GoldTrim, 1.2f);
            confirmPromptText = CreateText(confirmBox, "Prompt", "Confirm?", 12, TextLight, boldFont, new Vector2(-52f, 0f), new Vector2(174f, 42f));
            confirmPromptText.alignment = TextAnchor.MiddleLeft;
            Button yesBtn = CreateButton(confirmBox, "Btn_Yes", "Confirm", BtnPrimary, boldFont, new Vector2(68f, 0f), new Vector2(58f, 30f), ExecutePendingConfirm);
            AddOutline(yesBtn.gameObject, GoldTrim, 1f);
            Button noBtn = CreateButton(confirmBox, "Btn_No", "No", BtnSecondary, boldFont, new Vector2(122f, 0f), new Vector2(38f, 30f), ClearPendingConfirm);
            AddOutline(noBtn.gameObject, BronzeTrim, 1f);
            confirmBox.SetActive(false);

            // Forge & Inventory Action Buttons (below Inspector well)
            btnIdentify = CreateActionButton(card, "Btn_Identify", "Identify", BtnSecondary, new Vector2(140f, -190f), new Vector2(152f, 34f), OnIdentifyClicked);
            btnEquipToggle = CreateActionButton(card, "Btn_Equip", "Equip", BtnSecondary, new Vector2(300f, -190f), new Vector2(152f, 34f), OnEquipToggleClicked);
            btnEquipToggleLabel = btnEquipToggle.GetComponentInChildren<Text>(true);

            btnReroll = CreateActionButton(card, "Btn_Reroll", "Reroll", BtnSecondary, new Vector2(140f, -230f), new Vector2(152f, 34f), OnRerollClicked);
            btnRerollLabel = btnReroll.GetComponentInChildren<Text>(true);

            btnUpgrade = CreateActionButton(card, "Btn_Upgrade", "Upgrade (25)", BtnEmber, new Vector2(300f, -230f), new Vector2(152f, 34f), OnUpgradeClicked);
            btnUpgradeLabel = btnUpgrade.GetComponentInChildren<Text>(true);

            btnSalvage = CreateActionButton(card, "Btn_Salvage", "Salvage", new Color(0.45f, 0.14f, 0.14f, 1f), new Vector2(220f, -270f), new Vector2(312f, 34f), OnSalvageClicked);
            btnSalvageLabel = btnSalvage.GetComponentInChildren<Text>(true);

            // Footer: Seasonal Legacy & Close
            CreateDivider(card, -304f, 756f, BronzeTrim);

            btnLegacySpeed = CreateActionButton(
                card, "Btn_LegacySpeed", "Skill Tree [K]", BtnSecondary,
                new Vector2(-246f, -338f), new Vector2(252f, 38f), OnLegacySpeedClicked);

            Button btnAshfall = CreateActionButton(
                card, "Btn_Ashfall", "Great Ashfall Reset (100:1)", BtnEmber,
                new Vector2(24f, -338f), new Vector2(252f, 38f), OnAshfallClicked);
            AddOutline(btnAshfall.gameObject, GoldTrim, 1.2f);

            Button btnCloseBottom = CreateActionButton(
                card, "Btn_CloseBag", "Close [I]", BtnPrimary,
                new Vector2(284f, -338f), new Vector2(176f, 38f), () => SetOpen(false));
            AddOutline(btnCloseBottom.gameObject, GoldTrim, 1.4f);
        }

        private void RefreshCurrencies()
        {
            int shards = wallet != null ? wallet.AshShards : 0;
            int ember = wallet != null ? wallet.UnstableEmber : 0;
            int sparks = wallet != null ? wallet.EmberSparks : 0;
            int season = statBridge != null ? statBridge.LegacyState.SeasonNumber : 1;

            if (ashShardsText != null) ashShardsText.text = $"Ash Shards: {shards}";
            if (unstableEmberText != null) unstableEmberText.text = $"Unstable Ember: {ember}";
            if (emberSparksText != null) emberSparksText.text = $"Ember Sparks: {sparks}";
            if (seasonText != null) seasonText.text = $"Season {season}";

            if (unstableEmberIcon != null && unstableEmberIcon.sprite == null)
            {
                Sprite emberSprite = ItemIconRegistry.GetCurrencyIcon(CurrencyType.UnstableEmber);
                if (emberSprite != null)
                {
                    unstableEmberIcon.sprite = emberSprite;
                    unstableEmberIcon.enabled = true;
                }
            }

            if (btnLegacySpeed != null)
                btnLegacySpeed.interactable = true;
        }

        private void RefreshEquippedSlots()
        {
            for (int i = 0; i < EquipSlotsOrder.Length; i++)
            {
                ItemInstance eq = inventory != null ? inventory.Container.GetEquipped(EquipSlotsOrder[i]) : null;
                ApplyItemToSlotView(equipViews[i], eq, isSelected: eq != null && eq == selectedItem);
            }
        }

        private void RefreshBagGrid()
        {
            IReadOnlyList<ItemInstance> bag = inventory != null ? inventory.Container.Bag : null;
            for (int i = 0; i < InventoryContainer.BagCapacity; i++)
            {
                ItemInstance item = (bag != null && i < bag.Count) ? bag[i] : null;
                ApplyItemToSlotView(bagViews[i], item, isSelected: item != null && item == selectedItem);
            }
        }

        private void ApplyItemToSlotView(SlotView view, ItemInstance item, bool isSelected)
        {
            if (view == null)
                return;

            if (item == null)
            {
                view.IsRainbow = false;
                view.IsSelected = isSelected;
                view.Background.color = SlotBg;
                view.Border.effectColor = isSelected ? SelectedBorder : DimBorder;
                view.Border.effectDistance = isSelected ? new Vector2(2.4f, -2.4f) : new Vector2(1.1f, -1.1f);
                view.Icon.enabled = false;
                view.FallbackSwatch.color = new Color(1f, 1f, 1f, 0f);
                view.TagText.text = string.Empty;
                return;
            }

            view.IsRainbow = ItemInstance.IsRainbowRarity(item.Rarity);
            view.IsSelected = isSelected;
            Color rarityColor = ItemInstance.GetAnimatedRarityColor(item.Rarity, Time.unscaledTime);
            view.Background.color = new Color(
                Mathf.Lerp(SlotBg.r, rarityColor.r, 0.14f),
                Mathf.Lerp(SlotBg.g, rarityColor.g, 0.14f),
                Mathf.Lerp(SlotBg.b, rarityColor.b, 0.14f),
                1f);
            view.Border.effectColor = isSelected ? SelectedBorder : rarityColor;
            view.Border.effectDistance = isSelected ? new Vector2(2.6f, -2.6f) : new Vector2(1.3f, -1.3f);

            Sprite sp = ResolveItemSprite(item);
            if (sp != null)
            {
                view.Icon.sprite = sp;
                view.Icon.enabled = true;
                view.FallbackSwatch.color = new Color(1f, 1f, 1f, 0f);
            }
            else
            {
                view.Icon.enabled = false;
                view.FallbackSwatch.color = rarityColor;
            }

            view.TagText.text = !item.IsIdentified ? "?" : string.Empty;
        }

        private void RefreshInspector()
        {
            if (selectedItem != null && inventory != null)
            {
                bool stillOwned = ContainsInBag(selectedItem) || IsCurrentlyEquipped(selectedItem);
                if (!stillOwned)
                    selectedItem = null;
            }

            if (selectedItem == null)
            {
                previewIcon.enabled = false;
                previewFallbackSwatch.color = new Color(1f, 1f, 1f, 0f);
                previewOutline.effectColor = DimBorder;
                previewNameText.color = TextLight;
                previewNameText.text = "No Item Selected";
                previewMetaText.text = "Click an equipped piece or bag item";
                previewStatsText.text = "Loot dropped gear with [G] Nearby Loot, then inspect items here to Identify, Equip, Reroll affixes, Upgrade to Ember-Forged, or Salvage for Ash Shards.";
                statusFeedbackText.text = statusMessage;

                SetButtonState(btnIdentify, false);
                SetButtonState(btnEquipToggle, false);
                if (btnEquipToggleLabel != null) btnEquipToggleLabel.text = "Equip";
                SetButtonState(btnReroll, false);
                if (btnRerollLabel != null) btnRerollLabel.text = "Reroll";
                SetButtonState(btnUpgrade, false);
                if (btnUpgradeLabel != null) btnUpgradeLabel.text = $"Upgrade ({EmberForgeService.UpgradeRareToEmberForgedCost})";
                SetButtonState(btnSalvage, false);
                if (btnSalvageLabel != null) btnSalvageLabel.text = "Salvage";
                return;
            }

            Color rarityColor = ItemInstance.GetAnimatedRarityColor(selectedItem.Rarity, Time.unscaledTime);
            bool isPrismatic = ItemInstance.IsRainbowRarity(selectedItem.Rarity);
            previewOutline.effectColor = rarityColor;
            previewNameText.color = isPrismatic ? Color.white : rarityColor;
            string rawTitle = (!selectedItem.IsIdentified && selectedItem.BaseData != null)
                ? $"{selectedItem.BaseData.BaseName} (Unidentified)"
                : selectedItem.DisplayName;
            previewNameText.text = isPrismatic
                ? ItemInstance.FormatRainbowRichText(rawTitle, Time.unscaledTime)
                : rawTitle;
            previewMetaText.text = $"{selectedItem.Rarity} · iLv {selectedItem.ItemLevel} · {selectedItem.Slot}";

            Sprite sp = ResolveItemSprite(selectedItem);
            if (sp != null)
            {
                previewIcon.sprite = sp;
                previewIcon.enabled = true;
                previewFallbackSwatch.color = new Color(1f, 1f, 1f, 0f);
            }
            else
            {
                previewIcon.enabled = false;
                previewFallbackSwatch.color = rarityColor;
            }

            previewStatsText.text = FormatStatsBody(selectedItem);
            statusFeedbackText.text = statusMessage;

            bool inBag = ContainsInBag(selectedItem);
            bool equipped = IsCurrentlyEquipped(selectedItem);
            int rerollCost = EmberForgeService.GetRerollCostAshShards(selectedItem.Rarity);
            bool canReroll = EmberForgeService.CanReroll(selectedItem) && wallet != null && wallet.AshShards >= rerollCost;
            bool canUpgrade = EmberForgeService.CanUpgradeToEmberForged(selectedItem) && wallet != null && wallet.UnstableEmber >= EmberForgeService.UpgradeRareToEmberForgedCost;
            bool canAscend = EmberForgeService.CanAscendToPrismatic(selectedItem) && wallet != null && wallet.UnstableEmber >= EmberForgeService.AscendEmberForgedToPrismaticCost;

            SetButtonState(btnIdentify, !selectedItem.IsIdentified);
            SetButtonState(btnEquipToggle, inBag || equipped);
            if (btnEquipToggleLabel != null) btnEquipToggleLabel.text = equipped ? "Unequip" : "Equip";

            SetButtonState(btnReroll, canReroll);
            if (btnRerollLabel != null) btnRerollLabel.text = rerollCost > 0 ? $"Reroll ({rerollCost})" : "Reroll";

            if (EmberForgeService.CanAscendToPrismatic(selectedItem))
            {
                SetButtonState(btnUpgrade, canAscend);
                if (btnUpgradeLabel != null) btnUpgradeLabel.text = $"Ascend ({EmberForgeService.AscendEmberForgedToPrismaticCost})";
            }
            else
            {
                SetButtonState(btnUpgrade, canUpgrade);
                if (btnUpgradeLabel != null) btnUpgradeLabel.text = $"Upgrade ({EmberForgeService.UpgradeRareToEmberForgedCost})";
            }

            SetButtonState(btnSalvage, inBag);
            if (btnSalvageLabel != null) btnSalvageLabel.text = $"Salvage (+{selectedItem.GetSalvageAshShardValue()})";
        }

        private void RefreshConfirmBar()
        {
            if (confirmBox == null)
                return;

            bool show = pendingConfirm != ConfirmKind.None &&
                        (pendingConfirm == ConfirmKind.AshfallReset || pendingItem != null);
            confirmBox.SetActive(show);
            if (!show || confirmPromptText == null)
                return;

            confirmPromptText.text = pendingConfirm switch
            {
                ConfirmKind.Upgrade => $"Upgrade {pendingItem.DisplayName}?",
                ConfirmKind.Ascend => $"Ascend {pendingItem.DisplayName} to Prismatic?",
                ConfirmKind.Salvage => $"Salvage {pendingItem.DisplayName}?",
                ConfirmKind.AshfallReset => "Reset season (100:1 Sparks)?",
                _ => "Confirm?"
            };
        }

        private void SelectEquippedSlot(int slotIdx)
        {
            if (inventory == null || slotIdx < 0 || slotIdx >= EquipSlotsOrder.Length)
                return;

            selectedItem = inventory.Container.GetEquipped(EquipSlotsOrder[slotIdx]);
            ClearPendingConfirm();
            statusMessage = string.Empty;
            Refresh();
        }

        private void SelectBagSlot(int bagIdx)
        {
            if (inventory == null || bagIdx < 0 || bagIdx >= inventory.Container.Bag.Count)
                return;

            selectedItem = inventory.Container.Bag[bagIdx];
            ClearPendingConfirm();
            statusMessage = string.Empty;
            Refresh();
        }

        private void OnIdentifyClicked()
        {
            if (inventory == null || selectedItem == null || selectedItem.IsIdentified)
                return;

            if (inventory.IdentifyItem(selectedItem))
                statusMessage = $"Identified {selectedItem.DisplayName}.";
            Refresh();
        }

        private void OnEquipToggleClicked()
        {
            if (inventory == null || selectedItem == null)
                return;

            if (ContainsInBag(selectedItem))
            {
                if (inventory.EquipItem(selectedItem))
                    statusMessage = $"Equipped {selectedItem.DisplayName}.";
            }
            else if (IsCurrentlyEquipped(selectedItem))
            {
                ItemInstance unequipped = selectedItem;
                if (inventory.UnequipSlot(selectedItem.Slot))
                    statusMessage = $"Unequipped {unequipped.DisplayName}.";
                else
                    statusMessage = "Bag is full (24/24).";
            }
            Refresh();
        }

        private void OnRerollClicked()
        {
            if (inventory == null || wallet == null || selectedItem == null)
                return;

            int cost = EmberForgeService.GetRerollCostAshShards(selectedItem.Rarity);
            if (EmberForgeService.TryRerollAffixes(selectedItem, wallet, forgeGenerator))
            {
                inventory.NotifyItemsMutated();
                statusMessage = $"Rerolled affixes (-{cost} Ash Shards).";
            }
            else
            {
                statusMessage = $"Cannot reroll (need {cost} Ash Shards).";
            }
            Refresh();
        }

        private void OnUpgradeClicked()
        {
            if (selectedItem == null)
                return;

            if (EmberForgeService.CanAscendToPrismatic(selectedItem))
            {
                pendingConfirm = ConfirmKind.Ascend;
                pendingItem = selectedItem;
                RefreshConfirmBar();
                return;
            }

            if (!EmberForgeService.CanUpgradeToEmberForged(selectedItem))
                return;

            pendingConfirm = ConfirmKind.Upgrade;
            pendingItem = selectedItem;
            RefreshConfirmBar();
        }

        private void OnSalvageClicked()
        {
            if (inventory == null || selectedItem == null || !ContainsInBag(selectedItem))
                return;

            if (selectedItem.RequiresDestructiveConfirmation)
            {
                pendingConfirm = ConfirmKind.Salvage;
                pendingItem = selectedItem;
                RefreshConfirmBar();
                return;
            }

            ExecuteSalvage(selectedItem);
        }

        private void OnLegacySpeedClicked()
        {
            WorldOverlayUI overlay = FindFirstObjectByType<WorldOverlayUI>(FindObjectsInactive.Include);
            if (overlay != null)
            {
                overlay.OpenSkillTreeFromBag();
                return;
            }
            SetOpen(false);
        }

        private void OnAshfallClicked()
        {
            pendingConfirm = ConfirmKind.AshfallReset;
            pendingItem = null;
            RefreshConfirmBar();
        }

        private void ExecutePendingConfirm()
        {
            ConfirmKind kind = pendingConfirm;
            ItemInstance item = pendingItem;
            ClearPendingConfirm();

            switch (kind)
            {
                case ConfirmKind.Upgrade:
                    if (item != null && inventory != null && wallet != null &&
                        EmberForgeService.TryUpgradeRareToEmberForged(item, wallet, forgeGenerator))
                    {
                        inventory.Recompute();
                        statusMessage = $"Upgraded to Ember-Forged: {item.DisplayName}!";
                    }
                    else
                    {
                        statusMessage = $"Upgrade failed (need {EmberForgeService.UpgradeRareToEmberForgedCost} Unstable Ember).";
                    }
                    break;

                case ConfirmKind.Ascend:
                    if (item != null && inventory != null && wallet != null &&
                        EmberForgeService.TryAscendToPrismatic(item, wallet, forgeGenerator))
                    {
                        inventory.Recompute();
                        statusMessage = $"Ascended to PRISMATIC: {item.DisplayName}!";
                    }
                    else
                    {
                        statusMessage = $"Ascension failed (need {EmberForgeService.AscendEmberForgedToPrismaticCost} Unstable Ember).";
                    }
                    break;

                case ConfirmKind.Salvage:
                    if (item != null)
                        ExecuteSalvage(item);
                    break;

                case ConfirmKind.AshfallReset:
                    AshfallResetInfo info = SeasonalLegacyService.TriggerAshfallReset(
                        statBridge != null ? statBridge.LegacyState : null, wallet, inventory, progression);
                    selectedItem = null;
                    statusMessage = $"Great Ashfall complete! +{info.EmberSparksGained} Ember Sparks.";
                    break;
            }

            Refresh();
        }

        private void ExecuteSalvage(ItemInstance item)
        {
            if (inventory == null || item == null)
                return;

            if (inventory.SalvageItem(item, out int shardsGained))
            {
                if (selectedItem == item)
                    selectedItem = null;
                statusMessage = $"Salvaged for +{shardsGained} Ash Shards.";
            }
        }

        private void ClearPendingConfirm()
        {
            pendingConfirm = ConfirmKind.None;
            pendingItem = null;
            if (confirmBox != null)
                confirmBox.SetActive(false);
        }

        private void UpdateTopButtonStyle(bool open)
        {
            if (bagTopButtonGo != null && bagTopButtonGo.TryGetComponent(out Image bg))
                bg.color = open ? new Color(0.24f, 0.20f, 0.13f, 1f) : BtnSecondary;
            if (bagTopOutline != null)
                bagTopOutline.effectColor = open ? GoldTrim : BronzeTrim;
            if (bagTopLabel != null)
                bagTopLabel.color = open ? AccentGold : TextLight;
        }

        private bool ContainsInBag(ItemInstance item)
        {
            if (inventory == null || item == null)
                return false;

            IReadOnlyList<ItemInstance> bag = inventory.Container.Bag;
            for (int i = 0; i < bag.Count; i++)
            {
                if (bag[i] == item)
                    return true;
            }
            return false;
        }

        private bool IsCurrentlyEquipped(ItemInstance item)
        {
            return inventory != null && item != null && inventory.Container.GetEquipped(item.Slot) == item;
        }

        private static Sprite ResolveItemSprite(ItemInstance item)
        {
            if (item == null)
                return null;
            if (item.CachedIcon != null)
                return item.CachedIcon;
            return ItemIconRegistry.GetIcon(item.BaseData != null ? item.BaseData.IconResourceKey : null);
        }

        private static string FormatStatsBody(ItemInstance item)
        {
            if (item == null)
                return string.Empty;

            var sb = new System.Text.StringBuilder();

            if (item.EnhancementLevel > 0)
                sb.AppendLine($"<color=#68FF9E><b>Enhancement: +{item.EnhancementLevel}/{ItemInstance.MaxEnhancementLevel} (+{item.EnhancementLevel * 8}% Base Stats)</b></color>");
            if (item.RolledBaseDamage > 0f)
                sb.AppendLine($"Base Damage: <b>{item.RolledBaseDamage * item.EnhancementMultiplier:0.#}</b>");
            if (item.RolledBaseArmor > 0f)
                sb.AppendLine($"Base Armor: <b>+{item.RolledBaseArmor * item.EnhancementMultiplier:0.#}</b>");
            if (item.RolledBaseHP > 0f)
                sb.AppendLine($"Base Max HP: <b>+{item.RolledBaseHP * item.EnhancementMultiplier:0.#}</b>");
            if (item.RolledBaseFireDamagePercent > 0f)
                sb.AppendLine($"Base Fire DMG: <b>+{item.RolledBaseFireDamagePercent * item.EnhancementMultiplier:0.#}%</b>");
            if (item.RolledBaseCritChancePercent > 0f)
                sb.AppendLine($"Base Crit Chance: <b>+{item.RolledBaseCritChancePercent * item.EnhancementMultiplier:0.#}%</b>");
            if (item.RolledBasePoiseBonusPercent > 0f)
                sb.AppendLine($"Base Poise DMG: <b>+{item.RolledBasePoiseBonusPercent * item.EnhancementMultiplier:0.#}%</b>");

            if (!item.IsIdentified)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine("<color=#E6B54C><b>Hidden Potential</b></color>");
                sb.AppendLine("<color=#AEB5C2>Click <b>Identify</b> below to reveal bonus stats.</color>");
                return sb.ToString().TrimEnd();
            }

            bool hasAffixes = item.Prefixes.Count > 0 || item.Suffixes.Count > 0 ||
                              (item.UniqueModifier != UniqueModifierId.None && !string.IsNullOrEmpty(item.UniqueDescription));
            if (hasAffixes)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine("<color=#E6B54C><b>BONUS STATS</b></color>");
                for (int i = 0; i < item.Prefixes.Count; i++)
                    sb.AppendLine($"<color=#7CC4FF>• </color>{FormatAffixLine(item.Prefixes[i])}");
                for (int i = 0; i < item.Suffixes.Count; i++)
                    sb.AppendLine($"<color=#9BE08A>• </color>{FormatAffixLine(item.Suffixes[i])}");

                if (item.UniqueModifier != UniqueModifierId.None && !string.IsNullOrEmpty(item.UniqueDescription))
                    sb.AppendLine($"<color=#FF7A2F><b>★ {item.UniqueDescription}</b></color>");
            }
            else if (sb.Length == 0)
            {
                sb.AppendLine("<color=#AEB5C2>Standard equipment with no bonus affixes.</color>");
            }

            return sb.ToString().TrimEnd();
        }

        private static string FormatAffixLine(RolledAffix affix)
        {
            string val = affix.IsPercentage ? $"+{affix.Value:0.#}%" : $"+{affix.Value:0.#}";
            string range = affix.IsPercentage ? $"{affix.MinRoll:0.#}–{affix.MaxRoll:0.#}%" : $"{affix.MinRoll:0.#}–{affix.MaxRoll:0.#}";
            return $"<b>{val}</b> {RolledAffix.StatLabel(affix.StatType)} <color=#8A919E>({affix.AffixName} · {range})</color>";
        }

        private static string FormatSlotShort(ItemSlotType slot) => slot switch
        {
            ItemSlotType.Accessory => "Ring",
            _ => slot.ToString()
        };

        private static void SetButtonState(Button btn, bool enabled)
        {
            if (btn == null)
                return;
            btn.interactable = enabled;
            Text lbl = btn.GetComponentInChildren<Text>(true);
            if (lbl != null)
                lbl.color = enabled ? TextLight : new Color(TextMuted.r, TextMuted.g, TextMuted.b, 0.45f);
        }

        private SlotView CreateSlotView(
            GameObject parent, string name, Vector2 pos, Vector2 size, float iconSize,
            UnityEngine.Events.UnityAction onClick, bool showFooter)
        {
            GameObject go = CreateBox(parent, name, SlotBg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            Outline outline = AddOutline(go, DimBorder, 1.1f);
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            btn.onClick.AddListener(onClick);

            GameObject swatchGo = CreateBox(go, "Swatch", new Color(1f, 1f, 1f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), showFooter ? new Vector2(0f, 8f) : Vector2.zero, new Vector2(iconSize * 0.72f, iconSize * 0.72f));
            Image swatch = swatchGo.GetComponent<Image>();
            swatch.raycastTarget = false;

            GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(go.transform, false);
            RectTransform iconRt = iconGo.GetComponent<RectTransform>();
            iconRt.anchoredPosition = showFooter ? new Vector2(0f, 8f) : Vector2.zero;
            iconRt.sizeDelta = new Vector2(iconSize, iconSize);
            Image icon = iconGo.GetComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.enabled = false;

            Text tag = CreateText(go, "Tag", "", 13, AccentGold, boldFont, new Vector2(size.x * 0.34f, size.y * 0.34f), new Vector2(20f, 20f));
            tag.raycastTarget = false;

            Text footer = null;
            if (showFooter)
            {
                footer = CreateText(go, "Footer", "", 12, TextMuted, boldFont, new Vector2(0f, -31f), new Vector2(size.x - 4f, 18f));
                footer.raycastTarget = false;
            }

            return new SlotView
            {
                Background = go.GetComponent<Image>(),
                Border = outline,
                Icon = icon,
                FallbackSwatch = swatch,
                TagText = tag,
                FooterText = footer
            };
        }

        private GameObject CreateBox(
            GameObject parent, string name, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent.transform, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            Image img = go.GetComponent<Image>();
            img.color = color;
            if (uiSprite != null)
            {
                img.sprite = uiSprite;
                img.type = Image.Type.Sliced;
            }
            return go;
        }

        private Text CreateText(
            GameObject parent, string name, string content, int size, Color color, Font font, Vector2 pos, Vector2 rectSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent.transform, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = rectSize;
            Text txt = go.GetComponent<Text>();
            txt.font = font;
            txt.text = content;
            txt.fontSize = size;
            txt.color = color;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            return txt;
        }

        private Button CreateButton(
            GameObject parent, string name, string label, Color bgColor, Font font,
            Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            GameObject go = CreateBox(parent, name, bgColor, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            if (onClick != null)
                btn.onClick.AddListener(onClick);
            Text txt = CreateText(go, "Label", label, 14, TextLight, font, Vector2.zero, new Vector2(size.x - 10f, size.y - 4f));
            txt.raycastTarget = false;
            return btn;
        }

        private Button CreateActionButton(
            GameObject parent, string name, string label, Color bgColor,
            Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            Button btn = CreateButton(parent, name, label, bgColor, boldFont, pos, size, onClick);
            AddOutline(btn.gameObject, BronzeTrim, 1.1f);
            Text txt = btn.GetComponentInChildren<Text>(true);
            if (txt != null)
                txt.fontSize = 14;
            return btn;
        }

        private void CreateDivider(GameObject parent, float y, float width, Color color)
        {
            var go = new GameObject("Divider", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent.transform, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = new Vector2(0f, y);
            rt.sizeDelta = new Vector2(width, 1.5f);
            Image img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        private static Outline AddOutline(GameObject go, Color color, float thickness)
        {
            Outline outline = go.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(thickness, -thickness);
            outline.useGraphicAlpha = true;
            return outline;
        }

        private static GameObject FindSceneObjectByName(string objectName)
        {
            foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
            {
                if (go.scene.IsValid() && go.name == objectName)
                    return go;
            }
            return null;
        }
    }
}
