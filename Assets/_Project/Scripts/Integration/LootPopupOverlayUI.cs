using System;
using System.Collections.Generic;
using Eldoria.AI.Dungeon;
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
    /// Dark Fantasy uGUI Loot Popup matching M3 Combat HUD &amp; InventoryBagOverlayUI styling:
    /// - Replaces legacy grey IMGUI DrawLootPopup for Boss Ember Chests and Host WorldLootDrop piles.
    /// - Supports Client-side NetworkLootProxy piles so Co-op players share the identical Loot Popup UI.
    /// - Custom dark-bronze ScrollRect scrollbar and roomy item rows so long item names never clip subtitles.
    /// </summary>
    public sealed class LootPopupOverlayUI : MonoBehaviour
    {
        private static readonly Color CardBg = new Color(0.07f, 0.08f, 0.12f, 0.98f);
        private static readonly Color WellBg = new Color(0.045f, 0.055f, 0.085f, 0.96f);
        private static readonly Color RowBg = new Color(0.10f, 0.12f, 0.17f, 1f);
        private static readonly Color RowHoverBg = new Color(0.16f, 0.19f, 0.26f, 1f);
        private static readonly Color BtnPrimary = new Color(0.70f, 0.26f, 0.12f, 1f);
        private static readonly Color BtnSecondary = new Color(0.14f, 0.16f, 0.22f, 1f);
        private static readonly Color TextLight = new Color(0.94f, 0.93f, 0.90f, 1f);
        private static readonly Color TextMuted = new Color(0.68f, 0.71f, 0.77f, 1f);
        private static readonly Color AccentGold = new Color(0.90f, 0.71f, 0.30f, 1f);
        private static readonly Color BronzeTrim = new Color(0.66f, 0.49f, 0.22f, 1f);
        private static readonly Color GoldTrim = new Color(0.86f, 0.67f, 0.30f, 1f);
        private static readonly Color DimBorder = new Color(0.24f, 0.27f, 0.36f, 0.9f);

        private sealed class RowView
        {
            public GameObject Root;
            public Button Button;
            public Image Background;
            public Outline Border;
            public Image Icon;
            public Image Swatch;
            public Text TitleText;
            public Text SubtitleText;
            public LootPopupEntry Entry;
            public NetworkLootProxy Proxy;
            public int EntryIndex;
        }

        private readonly List<RowView> rows = new List<RowView>(16);
        private readonly List<NetworkLootProxy> clientEntries = new List<NetworkLootProxy>(16);

        private ScreenFlowController screenFlow;
        private NetworkLootSyncController lootSync;
        private PlayerCombatant player;
        private PlayerInventory inventory;
        private PlayerWallet wallet;

        private GameObject overlayRoot;
        private Text titleText;
        private Text countText;
        private Text previewText;
        private ScrollRect listScrollRect;
        private RectTransform contentRect;

        private Font regularFont;
        private Font boldFont;
        private Sprite uiSprite;
        private Sprite solidSprite;
        private bool built;

        private bool clientPopupOpen;
        private string clientPopupTitle = "Nearby Loot";
        private Vector2 clientAnchorPos;
        private int hoveredIndex = -1;
        private int lastRenderedSignature;

        public bool IsClientLootOpen
        {
            get
            {
                if (!clientPopupOpen)
                    return false;
                PruneConsumedClientEntries();
                return clientPopupOpen && clientEntries.Count > 0;
            }
        }

        public Vector2 ClientAnchorPosition => clientAnchorPos;
        public bool IsAnyOpen => M2LootPopupState.IsOpen || IsClientLootOpen;
        public bool IsUiBuilt => built;

        public void Configure(ScreenFlowController flow, NetworkLootSyncController sync)
        {
            screenFlow = flow;
            if (lootSync != sync)
            {
                if (lootSync != null)
                    lootSync.LootStateChanged -= HandleNetworkLootChanged;
                lootSync = sync;
                if (lootSync != null)
                    lootSync.LootStateChanged += HandleNetworkLootChanged;
            }
            EnsureUiBuilt();
        }

        public void BindPlayer(PlayerCombatant combatant, PlayerInventory inv, PlayerWallet wlt)
        {
            player = combatant;
            inventory = inv;
            wallet = wlt;
        }

        private void OnDestroy()
        {
            if (lootSync != null)
                lootSync.LootStateChanged -= HandleNetworkLootChanged;
        }

        public bool OpenForNearbyClientProxies(Vector2 origin, float radius = 2.8f)
        {
            NetworkLootProxy[] all = FindObjectsByType<NetworkLootProxy>(FindObjectsInactive.Exclude);
            clientEntries.Clear();
            for (int i = 0; i < all.Length; i++)
            {
                NetworkLootProxy proxy = all[i];
                if (proxy == null || proxy.IsConsumed)
                    continue;
                if (Vector2.Distance(origin, proxy.transform.position) <= radius)
                    clientEntries.Add(proxy);
            }

            if (clientEntries.Count == 0)
            {
                clientPopupOpen = false;
                return false;
            }

            clientPopupTitle = clientEntries.Count > 1 ? "Nearby Loot" : "Loot";
            clientAnchorPos = origin;
            clientPopupOpen = true;
            hoveredIndex = 0;
            lastRenderedSignature = 0;
            SyncVisualState();
            return true;
        }

        public void CloseClientLoot()
        {
            clientPopupOpen = false;
            clientEntries.Clear();
            lastRenderedSignature = 0;
            SyncVisualState();
        }

        public void TakeAllCurrent()
        {
            if (M2LootPopupState.IsOpen)
            {
                PruneConsumedHostDrops();
                M2LootPopupState.TakeAll(inventory, wallet, player);
                lastRenderedSignature = 0;
                SyncVisualState();
                return;
            }

            if (IsClientLootOpen)
            {
                bool anyRequested = false;
                bool anyLocked = false;
                string firstLockedOwner = string.Empty;
                float firstLockedRem = 0f;

                for (int i = clientEntries.Count - 1; i >= 0; i--)
                {
                    NetworkLootProxy proxy = clientEntries[i];
                    if (proxy == null || proxy.IsConsumed)
                    {
                        clientEntries.RemoveAt(i);
                        continue;
                    }

                    if (proxy.IsLockedForLocalPlayer(out float rem))
                    {
                        anyLocked = true;
                        if (string.IsNullOrEmpty(firstLockedOwner))
                        {
                            firstLockedOwner = proxy.OwnerName;
                            firstLockedRem = rem;
                        }
                        continue;
                    }

                    if (proxy.RequestPickupFromUi(player))
                    {
                        anyRequested = true;
                        clientEntries.RemoveAt(i);
                    }
                }

                if (anyLocked && !anyRequested)
                    CombatEvents.RaiseStatusBanner(WorldLootDrop.FormatLockedMessage(firstLockedOwner, firstLockedRem));

                if (clientEntries.Count == 0)
                    CloseClientLoot();
                else
                {
                    lastRenderedSignature = 0;
                    SyncVisualState();
                }
            }
        }

        public void TickSync()
        {
            bool inCombat = screenFlow == null || screenFlow.CurrentScreen == GameScreenId.Combat;
            if (!inCombat)
            {
                if (clientPopupOpen)
                    CloseClientLoot();
                if (overlayRoot != null && overlayRoot.activeSelf)
                    overlayRoot.SetActive(false);
                return;
            }

            if (M2LootPopupState.IsOpen)
                PruneConsumedHostDrops();

            SyncVisualState();
        }

        private void HandleNetworkLootChanged()
        {
            if (M2LootPopupState.IsOpen)
                PruneConsumedHostDrops();
            if (clientPopupOpen)
                PruneConsumedClientEntries();
            lastRenderedSignature = 0;
            SyncVisualState();
        }

        private void PruneConsumedHostDrops()
        {
            List<LootPopupEntry> entries = M2LootPopupState.Entries;
            if (entries == null || entries.Count == 0)
                return;

            bool removed = false;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                LootPopupEntry e = entries[i];
                if (e == null || (e.SourceDrop != null && e.SourceDrop.IsConsumed))
                {
                    entries.RemoveAt(i);
                    removed = true;
                }
            }

            if (removed && entries.Count == 0)
                M2LootPopupState.Close();
        }

        private void PruneConsumedClientEntries()
        {
            for (int i = clientEntries.Count - 1; i >= 0; i--)
            {
                if (clientEntries[i] == null || clientEntries[i].IsConsumed)
                    clientEntries.RemoveAt(i);
            }

            if (clientEntries.Count == 0)
                clientPopupOpen = false;
        }

        private void SyncVisualState()
        {
            EnsureUiBuilt();
            if (!built || overlayRoot == null)
                return;

            bool shouldShow = M2LootPopupState.IsOpen || IsClientLootOpen;
            if (overlayRoot.activeSelf != shouldShow)
                overlayRoot.SetActive(shouldShow);

            if (!shouldShow)
                return;

            if (M2LootPopupState.IsOpen)
                RefreshFromHostState();
            else
                RefreshFromClientProxies();

            AnimateRainbowRows(Time.unscaledTime);
        }

        private void AnimateRainbowRows(float t)
        {
            for (int i = 0; i < rows.Count; i++)
            {
                RowView row = rows[i];
                if (row == null || !row.Root.activeSelf)
                    continue;

                bool isRainbow = (row.Entry != null && row.Entry.IsRainbow)
                    || (row.Proxy != null && row.Proxy.Item != null && ItemInstance.IsRainbowRarity(row.Proxy.Item.Rarity));
                if (!isRainbow)
                    continue;

                string label = row.Entry != null
                    ? row.Entry.DisplayLabel
                    : (row.Proxy != null && row.Proxy.Item != null ? row.Proxy.Item.DisplayName : "Prismatic Item");
                Color c = ItemInstance.GetAnimatedRarityColor(ItemRarity.Prismatic, t, i * 0.1f);
                if (row.TitleText != null)
                    row.TitleText.text = $"<b>{ItemInstance.FormatRainbowRichText(label, t)}</b>";
                if (row.Swatch != null)
                    row.Swatch.color = row.Icon != null && row.Icon.enabled ? new Color(c.r, c.g, c.b, 0.24f) : c;
                if (row.Border != null)
                    row.Border.effectColor = new Color(c.r, c.g, c.b, 0.72f);
            }
        }

        private void RefreshFromHostState()
        {
            List<LootPopupEntry> entries = M2LootPopupState.Entries;
            int sig = ComputeHostSignature(M2LootPopupState.Title, entries);
            if (sig == lastRenderedSignature)
                return;
            lastRenderedSignature = sig;

            if (titleText != null)
                titleText.text = M2LootPopupState.Title;
            if (countText != null)
                countText.text = $"{entries.Count} item(s)";

            EnsureRowPool(entries.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                RowView row = rows[i];
                if (i >= entries.Count || entries[i] == null)
                {
                    row.Root.SetActive(false);
                    continue;
                }

                LootPopupEntry entry = entries[i];
                row.Entry = entry;
                row.Proxy = null;
                row.EntryIndex = i;
                row.Root.SetActive(true);

                Sprite sp = entry.Item != null && entry.Item.CachedIcon != null
                    ? entry.Item.CachedIcon
                    : ItemIconRegistry.GetIcon(entry.IconKey);
                string subtitle = entry.Subtitle;
                if (entry.SourceDrop != null && !entry.SourceDrop.CanLocalPlayerLoot(out float rem))
                {
                    string lockText = WorldLootDrop.FormatLockedPrompt(entry.SourceDrop.OwnerName, rem);
                    subtitle = $"<color=#FF785A>{lockText}</color>";
                }
                ApplyRowVisuals(row, sp, entry.RarityColor, entry.DisplayLabel, subtitle, entry.QuickStats);
            }

            if (hoveredIndex < 0 || hoveredIndex >= entries.Count)
                hoveredIndex = 0;
            UpdatePreviewTextFromHost(entries);
            RebuildListLayout(resetScroll: true);
        }

        private void RefreshFromClientProxies()
        {
            int sig = ComputeClientSignature(clientPopupTitle, clientEntries);
            if (sig == lastRenderedSignature)
                return;
            lastRenderedSignature = sig;

            if (titleText != null)
                titleText.text = clientPopupTitle;
            if (countText != null)
                countText.text = $"{clientEntries.Count} item(s)";

            EnsureRowPool(clientEntries.Count);
            for (int i = 0; i < rows.Count; i++)
            {
                RowView row = rows[i];
                if (i >= clientEntries.Count || clientEntries[i] == null)
                {
                    row.Root.SetActive(false);
                    continue;
                }

                NetworkLootProxy proxy = clientEntries[i];
                row.Entry = null;
                row.Proxy = proxy;
                row.EntryIndex = i;
                row.Root.SetActive(true);

                DescribeProxy(proxy, out Sprite sp, out Color rarityColor, out string label, out string sub, out string quickStats);
                ApplyRowVisuals(row, sp, rarityColor, label, sub, quickStats);
            }

            if (hoveredIndex < 0 || hoveredIndex >= clientEntries.Count)
                hoveredIndex = 0;
            UpdatePreviewTextFromClient();
            RebuildListLayout(resetScroll: true);
        }

        private void ApplyRowVisuals(
            RowView row, Sprite icon, Color rarityColor, string label, string subtitle, string quickStats)
        {
            string hex = ColorUtility.ToHtmlStringRGB(rarityColor);
            if (row.TitleText != null)
                row.TitleText.text = $"<color=#{hex}><b>{label}</b></color>";
            if (row.SubtitleText != null)
                row.SubtitleText.text = string.IsNullOrEmpty(subtitle) ? "Loot" : subtitle;

            if (icon != null)
            {
                row.Icon.sprite = icon;
                row.Icon.enabled = true;
                row.Swatch.color = new Color(rarityColor.r, rarityColor.g, rarityColor.b, 0.18f);
            }
            else
            {
                row.Icon.enabled = false;
                row.Swatch.color = rarityColor;
            }

            if (row.Border != null)
                row.Border.effectColor = new Color(rarityColor.r, rarityColor.g, rarityColor.b, 0.45f);
        }

        private void OnRowClicked(RowView row)
        {
            if (row == null)
                return;

            hoveredIndex = row.EntryIndex;

            if (M2LootPopupState.IsOpen)
            {
                PruneConsumedHostDrops();
                if (row.EntryIndex >= 0 && row.EntryIndex < M2LootPopupState.Entries.Count)
                {
                    LootPopupEntry entry = M2LootPopupState.Entries[row.EntryIndex];
                    if (entry != null && entry.SourceDrop != null && entry.SourceDrop.IsConsumed)
                    {
                        M2LootPopupState.Entries.RemoveAt(row.EntryIndex);
                    }
                    else
                    {
                        M2LootPopupState.TakeEntry(row.EntryIndex, inventory, wallet, player);
                    }
                }
                lastRenderedSignature = 0;
                SyncVisualState();
                return;
            }

            if (IsClientLootOpen && row.Proxy != null)
            {
                if (row.Proxy.IsConsumed)
                {
                    clientEntries.Remove(row.Proxy);
                }
                else if (row.Proxy.RequestPickupFromUi(player))
                {
                    clientEntries.Remove(row.Proxy);
                }
                if (clientEntries.Count == 0)
                    clientPopupOpen = false;
                lastRenderedSignature = 0;
                SyncVisualState();
            }
        }

        public void OnRowHovered(int index)
        {
            hoveredIndex = index;
            if (M2LootPopupState.IsOpen)
                UpdatePreviewTextFromHost(M2LootPopupState.Entries);
            else if (IsClientLootOpen)
                UpdatePreviewTextFromClient();
        }

        private void UpdatePreviewTextFromHost(List<LootPopupEntry> entries)
        {
            if (previewText == null)
                return;

            int idx = (hoveredIndex >= 0 && hoveredIndex < entries.Count) ? hoveredIndex : 0;
            LootPopupEntry e = entries.Count > 0 ? entries[idx] : null;
            string preview = e != null ? e.QuickStats : string.Empty;
            if (string.IsNullOrEmpty(preview) && e != null && e.Kind == LootEntryKind.Gear && e.Item != null && !e.Item.IsIdentified)
                preview = "Unidentified gear — loot and press [I] to Identify.";
            previewText.text = string.IsNullOrEmpty(preview)
                ? "Click an item row to loot it, or press [E] / [Space] to Loot All."
                : preview;
        }

        private void UpdatePreviewTextFromClient()
        {
            if (previewText == null)
                return;

            int idx = (hoveredIndex >= 0 && hoveredIndex < clientEntries.Count) ? hoveredIndex : 0;
            NetworkLootProxy proxy = clientEntries.Count > 0 ? clientEntries[idx] : null;
            string preview = string.Empty;
            if (proxy != null)
                DescribeProxy(proxy, out _, out _, out _, out _, out preview);
            previewText.text = string.IsNullOrEmpty(preview)
                ? "Click an item row to loot it, or press [E] / [Space] to Loot All."
                : preview;
        }

        private static void DescribeProxy(
            NetworkLootProxy proxy,
            out Sprite icon,
            out Color rarityColor,
            out string label,
            out string subtitle,
            out string quickStats)
        {
            icon = null;
            rarityColor = TextLight;
            label = "Loot";
            subtitle = string.Empty;
            quickStats = string.Empty;

            if (proxy == null)
                return;

            switch (proxy.DropKind)
            {
                case WorldDropKind.GearItem:
                    if (proxy.Item != null)
                    {
                        LootPopupEntry e = LootPopupEntry.FromGear(proxy.Item);
                        icon = proxy.Item.CachedIcon != null ? proxy.Item.CachedIcon : ItemIconRegistry.GetIcon(e.IconKey);
                        rarityColor = e.RarityColor;
                        label = e.DisplayLabel;
                        subtitle = e.Subtitle;
                        quickStats = !string.IsNullOrEmpty(e.QuickStats)
                            ? e.QuickStats
                            : (!proxy.Item.IsIdentified ? "Unidentified gear — loot and press [I] to Identify." : string.Empty);
                    }
                    break;

                case WorldDropKind.AshShards:
                case WorldDropKind.UnstableEmber:
                    CurrencyType curr = proxy.DropKind == WorldDropKind.UnstableEmber ? CurrencyType.UnstableEmber : CurrencyType.AshShards;
                    LootPopupEntry cEntry = LootPopupEntry.FromCurrency(curr, proxy.CurrencyAmount);
                    icon = ItemIconRegistry.GetIcon(cEntry.IconKey);
                    rarityColor = cEntry.RarityColor;
                    label = cEntry.DisplayLabel;
                    subtitle = cEntry.Subtitle;
                    quickStats = cEntry.QuickStats;
                    break;

                case WorldDropKind.PotionOrb:
                    LootPopupEntry pEntry = LootPopupEntry.FromPotionOrb();
                    icon = ItemIconRegistry.GetIcon(pEntry.IconKey);
                    rarityColor = pEntry.RarityColor;
                    label = pEntry.DisplayLabel;
                    subtitle = pEntry.Subtitle;
                    quickStats = pEntry.QuickStats;
                    break;
            }

            if (proxy.IsLockedForLocalPlayer(out float rem))
            {
                string lockText = WorldLootDrop.FormatLockedPrompt(proxy.OwnerName, rem);
                subtitle = $"<color=#FF785A>{lockText}</color>";
            }
        }

        private void RebuildListLayout(bool resetScroll)
        {
            if (contentRect == null || listScrollRect == null)
                return;

            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(contentRect);
            if (resetScroll)
                listScrollRect.verticalNormalizedPosition = 1f;
        }

        private void EnsureUiBuilt()
        {
            if (built)
                return;

            GameObject combatScreen = FindSceneObjectByName("Screen_Combat");
            if (combatScreen == null)
                return;

            Transform canvasTr = combatScreen.transform.parent;
            if (canvasTr == null)
                return;

            ResolveThemeAssets(combatScreen);
            BuildOverlay(canvasTr, FindSceneObjectByName("Overlay_Settings"));
            built = true;
            if (overlayRoot != null)
                overlayRoot.SetActive(false);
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

            if (solidSprite == null)
            {
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
                var cols = new Color[16];
                for (int i = 0; i < cols.Length; i++)
                    cols[i] = Color.white;
                tex.SetPixels(cols);
                tex.Apply();
                solidSprite = Sprite.Create(tex, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f));
            }
        }

        private void BuildOverlay(Transform canvasTr, GameObject settingsOverlayGo)
        {
            Transform existing = canvasTr.Find("Overlay_LootPopup");
            if (existing != null)
                Destroy(existing.gameObject);

            overlayRoot = CreateBox(canvasTr.gameObject, "Overlay_LootPopup", CardBg, new Vector2(0.55f, 0.5f), new Vector2(0.55f, 0.5f), new Vector2(180f, 0f), new Vector2(436f, 420f));
            if (settingsOverlayGo != null)
                overlayRoot.transform.SetSiblingIndex(settingsOverlayGo.transform.GetSiblingIndex());
            AddOutline(overlayRoot, GoldTrim, 1.8f);

            // Header
            titleText = CreateText(overlayRoot, "Title", "Boss Ember Chest", 18, AccentGold, boldFont, new Vector2(-54f, 182f), new Vector2(286f, 28f));
            titleText.alignment = TextAnchor.MiddleLeft;
            countText = CreateText(overlayRoot, "Count", "0 item(s)", 14, TextMuted, boldFont, new Vector2(142f, 182f), new Vector2(110f, 26f));
            countText.alignment = TextAnchor.MiddleRight;
            CreateDivider(overlayRoot, 160f, 404f, BronzeTrim);

            // Scrollable Item List Well
            GameObject listWell = CreateBox(overlayRoot, "LootListWell", WellBg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 22f), new Vector2(404f, 250f));
            AddOutline(listWell, BronzeTrim, 1.1f);

            var vpGo = new GameObject("LootViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            vpGo.transform.SetParent(listWell.transform, false);
            RectTransform vpRt = vpGo.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(6f, 6f);
            vpRt.offsetMax = new Vector2(-18f, -6f);
            Image vpImg = vpGo.GetComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0.001f);
            vpImg.raycastTarget = true;

            var contentGo = new GameObject("LootContent", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(vpGo.transform, false);
            contentRect = contentGo.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = Vector2.zero;

            VerticalLayoutGroup vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.padding = new RectOffset(2, 2, 2, 2);
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            ContentSizeFitter fitter = contentGo.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Custom dark-bronze Scrollbar matching ChatScrollbar
            var sbGo = new GameObject("LootScrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(listWell.transform, false);
            RectTransform sbRt = sbGo.GetComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(1f, 0.5f);
            sbRt.anchoredPosition = new Vector2(-4f, 0f);
            sbRt.sizeDelta = new Vector2(10f, -10f);
            Image sbBg = sbGo.GetComponent<Image>();
            sbBg.sprite = solidSprite;
            sbBg.color = new Color(0.03f, 0.04f, 0.06f, 0.88f);

            var slidingArea = new GameObject("SlidingArea", typeof(RectTransform));
            slidingArea.transform.SetParent(sbGo.transform, false);
            RectTransform slideRt = slidingArea.GetComponent<RectTransform>();
            slideRt.anchorMin = Vector2.zero;
            slideRt.anchorMax = Vector2.one;
            slideRt.offsetMin = new Vector2(1f, 2f);
            slideRt.offsetMax = new Vector2(-1f, -2f);

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(slidingArea.transform, false);
            RectTransform handleRt = handleGo.GetComponent<RectTransform>();
            handleRt.sizeDelta = Vector2.zero;
            Image handleImg = handleGo.GetComponent<Image>();
            handleImg.sprite = solidSprite;
            handleImg.color = new Color(0.66f, 0.49f, 0.22f, 0.94f);

            Scrollbar scrollbar = sbGo.GetComponent<Scrollbar>();
            scrollbar.targetGraphic = handleImg;
            scrollbar.handleRect = handleRt;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;

            listScrollRect = listWell.AddComponent<ScrollRect>();
            listScrollRect.horizontal = false;
            listScrollRect.vertical = true;
            listScrollRect.movementType = ScrollRect.MovementType.Clamped;
            listScrollRect.scrollSensitivity = 24f;
            listScrollRect.viewport = vpRt;
            listScrollRect.content = contentRect;
            listScrollRect.verticalScrollbar = scrollbar;
            listScrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;

            // Preview box
            GameObject previewWell = CreateBox(overlayRoot, "PreviewWell", WellBg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -130f), new Vector2(404f, 44f));
            AddOutline(previewWell, DimBorder, 1f);
            previewText = CreateText(previewWell, "PreviewText", "", 13, TextLight, regularFont, Vector2.zero, new Vector2(384f, 36f));
            previewText.alignment = TextAnchor.MiddleCenter;

            // Footer buttons
            Button lootAllBtn = CreateActionButton(overlayRoot, "Btn_LootAll", "Loot All [E / Space]", BtnPrimary, new Vector2(-66f, -178f), new Vector2(272f, 34f), TakeAllCurrent);
            AddOutline(lootAllBtn.gameObject, GoldTrim, 1.2f);
            CreateActionButton(overlayRoot, "Btn_CloseLoot", "Close [Esc]", BtnSecondary, new Vector2(138f, -178f), new Vector2(124f, 34f), () =>
            {
                if (M2LootPopupState.IsOpen)
                    M2LootPopupState.Close();
                if (clientPopupOpen)
                    CloseClientLoot();
                SyncVisualState();
            });
        }

        private void EnsureRowPool(int needed)
        {
            while (rows.Count < needed)
            {
                int idx = rows.Count;
                GameObject rowGo = CreateBox(contentRect.gameObject, $"LootRow_{idx}", RowBg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(374f, 54f));
                LayoutElement le = rowGo.AddComponent<LayoutElement>();
                le.preferredHeight = 54f;
                le.minHeight = 54f;

                Outline border = AddOutline(rowGo, DimBorder, 1.1f);
                Button btn = rowGo.AddComponent<Button>();
                Image bg = rowGo.GetComponent<Image>();
                btn.targetGraphic = bg;
                ColorBlock cb = btn.colors;
                cb.normalColor = Color.white;
                cb.highlightedColor = new Color(1.18f, 1.15f, 1.1f, 1f);
                cb.pressedColor = new Color(0.88f, 0.85f, 0.8f, 1f);
                btn.colors = cb;

                GameObject swatchGo = CreateBox(rowGo, "Swatch", new Color(1f, 1f, 1f, 0.15f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(26f, 0f), new Vector2(34f, 34f));
                Image swatch = swatchGo.GetComponent<Image>();
                swatch.raycastTarget = false;

                var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
                iconGo.transform.SetParent(rowGo.transform, false);
                RectTransform iconRt = iconGo.GetComponent<RectTransform>();
                iconRt.anchorMin = new Vector2(0f, 0.5f);
                iconRt.anchorMax = new Vector2(0f, 0.5f);
                iconRt.anchoredPosition = new Vector2(26f, 0f);
                iconRt.sizeDelta = new Vector2(30f, 30f);
                Image icon = iconGo.GetComponent<Image>();
                icon.preserveAspect = true;
                icon.raycastTarget = false;

                Text title = CreateText(rowGo, "Title", "", 13, TextLight, boldFont, new Vector2(20f, 10f), new Vector2(308f, 28f));
                title.alignment = TextAnchor.MiddleLeft;
                title.supportRichText = true;
                title.horizontalOverflow = HorizontalWrapMode.Wrap;
                title.verticalOverflow = VerticalWrapMode.Truncate;

                Text sub = CreateText(rowGo, "Subtitle", "", 11, TextMuted, regularFont, new Vector2(20f, -14f), new Vector2(308f, 16f));
                sub.alignment = TextAnchor.MiddleLeft;

                var rowView = new RowView
                {
                    Root = rowGo,
                    Button = btn,
                    Background = bg,
                    Border = border,
                    Icon = icon,
                    Swatch = swatch,
                    TitleText = title,
                    SubtitleText = sub,
                    EntryIndex = idx
                };
                btn.onClick.AddListener(() => OnRowClicked(rowView));

                var hover = rowGo.AddComponent<LootRowHoverNotifier>();
                hover.Bind(this, idx);
                rows.Add(rowView);
            }
        }

        private static int ComputeHostSignature(string title, List<LootPopupEntry> entries)
        {
            int h = 17;
            h = unchecked(h * 31 + (title != null ? title.GetHashCode() : 0));
            h = unchecked(h * 31 + entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                LootPopupEntry e = entries[i];
                if (e == null) continue;
                h = unchecked(h * 31 + (int)e.Kind);
                h = unchecked(h * 31 + e.Amount);
                h = unchecked(h * 31 + (e.DisplayLabel != null ? e.DisplayLabel.GetHashCode() : 0));
                h = unchecked(h * 31 + (e.Item != null && e.Item.IsIdentified ? 1 : 0));
                int lockSecs = (e.SourceDrop != null && !e.SourceDrop.CanLocalPlayerLoot(out float rem))
                    ? Mathf.Max(1, Mathf.CeilToInt(rem))
                    : 0;
                h = unchecked(h * 31 + lockSecs);
            }
            return h;
        }

        private static int ComputeClientSignature(string title, List<NetworkLootProxy> proxies)
        {
            int h = 23;
            h = unchecked(h * 31 + (title != null ? title.GetHashCode() : 0));
            h = unchecked(h * 31 + proxies.Count);
            for (int i = 0; i < proxies.Count; i++)
            {
                NetworkLootProxy p = proxies[i];
                if (p == null) continue;
                h = unchecked(h * 31 + p.LootId);
                int lockSecs = p.IsLockedForLocalPlayer(out float rem) ? Mathf.Max(1, Mathf.CeilToInt(rem)) : 0;
                h = unchecked(h * 31 + lockSecs);
            }
            return h;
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

        private Button CreateActionButton(
            GameObject parent, string name, string label, Color bgColor,
            Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            GameObject go = CreateBox(parent, name, bgColor, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = go.GetComponent<Image>();
            if (onClick != null)
                btn.onClick.AddListener(onClick);
            AddOutline(go, BronzeTrim, 1.1f);
            Text txt = CreateText(go, "Label", label, 14, TextLight, boldFont, Vector2.zero, new Vector2(size.x - 10f, size.y - 4f));
            txt.raycastTarget = false;
            return btn;
        }

        private static void CreateDivider(GameObject parent, float y, float width, Color color)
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

    internal sealed class LootRowHoverNotifier : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler
    {
        private LootPopupOverlayUI owner;
        private int rowIndex;

        public void Bind(LootPopupOverlayUI ui, int index)
        {
            owner = ui;
            rowIndex = index;
        }

        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData)
        {
            owner?.OnRowHovered(rowIndex);
        }
    }
}
