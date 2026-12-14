using System.Collections.Generic;
using System.Text;
using Eldoria.Core;
using Eldoria.Network;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Eldoria.UI
{
    /// <summary>
    /// GDD Figure 6.1 Combat HUD: HP with delayed-damage trail, Shield, Ember, 5 skill keybind slots,
    /// Party roster (N), PvP badge, Zone/Rift 15:00 timer, Boss HP+Poise bar, and 4-tab Chat Box.
    /// </summary>
    public sealed class CombatHudController : MonoBehaviour
    {
        [Header("Player Vitals")]
        [SerializeField] private Image hpFillImage;
        [SerializeField] private Image hpDelayedTrailImage;
        [SerializeField] private Image shieldFillImage;
        [SerializeField] private Image emberFillImage;
        [SerializeField] private Text hpBarValueText;
        [SerializeField] private Text emberBarValueText;
        [SerializeField] private Text vitalsText;
        [SerializeField] private Text potionText;
        [SerializeField] private Text[] skillKeyLabels;
        [SerializeField] private Image[] skillSlotBackgrounds;
        [SerializeField] private Image[] skillSlotIcons;
        [SerializeField] private Image[] skillCooldownFills;
        [SerializeField] private Text[] skillCooldownTexts;
        [SerializeField] private Text[] skillCostTexts;

        [Header("Dark Fantasy Portrait & Currencies (Optional)")]
        [SerializeField] private Image portraitImage;
        [SerializeField] private Image xpFillImage;
        [SerializeField] private Text levelBadgeText;
        [SerializeField] private Text portraitNameText;
        [SerializeField] private Text currencyText;
        [SerializeField] private Text potionKeyLabel;
        [SerializeField] private Text[] statValueTexts; // [0]=ATK, [1]=ARM, [2]=ASPD, [3]=POISE, [4]=CRIT, [5]=SPD
        [SerializeField] private Sprite[] classPortraits;       // [0]=AshWarden, [1]=FlameWeaver, [2]=Hellblade
        [SerializeField] private Sprite[] ashWardenSkillIcons;  // 5 slots
        [SerializeField] private Sprite[] flameWeaverSkillIcons;
        [SerializeField] private Sprite[] hellbladeSkillIcons;

        [Header("Dynamic 4/5-Skill Layout (Optional)")]
        [SerializeField] private RectTransform vitalsBoxRect;
        [SerializeField] private RectTransform potionSlotRect;
        [SerializeField] private RectTransform emberCurrencyIconRect;
        [SerializeField] private RectTransform currencyTextRect;
        [SerializeField] private RectTransform hpBgRect;
        [SerializeField] private RectTransform hpTrailRect;
        [SerializeField] private RectTransform hpFillRect;
        [SerializeField] private RectTransform shieldFillRect;
        [SerializeField] private RectTransform hpValueRect;
        [SerializeField] private RectTransform emberBgRect;
        [SerializeField] private RectTransform emberFillRect;
        [SerializeField] private RectTransform emberValueRect;
        [SerializeField] private RectTransform[] hpTickRects;

        [Header("Zone, PvP & Party")]
        [SerializeField] private Text zoneTimerText;
        [SerializeField] private Text pvpBadgeText;
        [SerializeField] private Text partyRosterText;
        [SerializeField] private Text sessionModeBadgeText;
        [SerializeField] private Image sessionModeBadgeBg;

        [Header("Boss Bar")]
        [SerializeField] private GameObject bossBarRoot;
        [SerializeField] private Image bossHpFillImage;
        [SerializeField] private Image bossPoiseFillImage;
        [SerializeField] private Text bossTitleText;

        [Header("Chat Box (All / Zone / Party / Whisper)")]
        [SerializeField] private Text chatLogText;
        [SerializeField] private ScrollRect chatScrollRect;
        [SerializeField] private InputField chatInputField;
        [SerializeField] private Text activeChannelLabel;

        [Header("Dependencies")]
        [SerializeField] private ZoneRouter zoneRouter;
        [SerializeField] private PvPFlagController pvpController;
        [SerializeField] private MultiChannelChatManager chatManager;
        [SerializeField] private SettingsManager settingsManager;
        [SerializeField] private NetworkPlayerAvatar playerAvatar;
        [SerializeField] private OptionalPartyManager partyManager;

        [SerializeField] private float trailLerpSpeed = 1.8f;

        private static Sprite fallbackSolidSprite;
        private readonly List<ChatMessageData> cachedMessages = new List<ChatMessageData>(64);
        private SkillSlotSnapshot[] lastSkillSlots;
        private CharacterClassType activeClassType = CharacterClassType.AshWarden;
        private int lastVisibleSkillCount = -1;
        private float targetHpNorm = 1f;
        private float trailHpNorm = 1f;
        private ChatChannel activeChannel = ChatChannel.All;
        private bool wasChatFocusedLastFrame;
        private int lastSubmitFrame = -1;
        private bool pendingScrollToBottom;
        private NetworkSessionController cachedSessionController;
        private ScreenFlowController cachedScreenFlow;
        private string lastSessionBadgeLabel;

        public ScrollRect ChatScrollRect => chatScrollRect;

        public void Configure(
            Image hpFill,
            Image hpTrail,
            Image shieldFill,
            Image emberFill,
            Text vitals,
            Text potions,
            Text[] skillKeys,
            Text zoneTimer,
            Text pvpBadge,
            Text partyRoster,
            GameObject bossRoot,
            Image bossHp,
            Image bossPoise,
            Text bossTitle,
            Text chatLog,
            InputField chatInput,
            Text channelLabel,
            ZoneRouter router,
            PvPFlagController pvp,
            MultiChannelChatManager chat,
            SettingsManager settings,
            NetworkPlayerAvatar avatar,
            OptionalPartyManager party)
        {
            hpFillImage = hpFill;
            hpDelayedTrailImage = hpTrail;
            shieldFillImage = shieldFill;
            emberFillImage = emberFill;
            vitalsText = vitals;
            potionText = potions;
            skillKeyLabels = skillKeys;
            zoneTimerText = zoneTimer;
            pvpBadgeText = pvpBadge;
            partyRosterText = partyRoster;
            bossBarRoot = bossRoot;
            bossHpFillImage = bossHp;
            bossPoiseFillImage = bossPoise;
            bossTitleText = bossTitle;
            chatLogText = chatLog;
            chatScrollRect = chatLog != null ? chatLog.GetComponentInParent<ScrollRect>(true) : null;
            if (chatInputField != null && chatInputField != chatInput)
                chatInputField.onSubmit.RemoveListener(HandleChatSubmit);

            chatInputField = chatInput;
            if (isActiveAndEnabled)
                BindChatSubmitListener();

            activeChannelLabel = channelLabel;
            zoneRouter = router;
            pvpController = pvp;
            chatManager = chat;
            settingsManager = settings;
            playerAvatar = avatar;
            partyManager = party;
        }

        public void ConfigureBarValueLabels(Text hpBarValue, Text emberBarValue)
        {
            hpBarValueText = hpBarValue;
            emberBarValueText = emberBarValue;
        }

        public void ConfigureSkillSlotVisuals(Image[] backgrounds, Image[] cooldownFills, Text[] cooldownTexts, Text[] costTexts = null)
        {
            skillSlotBackgrounds = backgrounds;
            skillCooldownFills = cooldownFills;
            skillCooldownTexts = cooldownTexts;
            skillCostTexts = costTexts;
        }

        public void ConfigureDarkFantasyVisuals(
            Image portrait,
            Text levelBadge,
            Text portraitName,
            Text currency,
            Text potionKey,
            Image[] slotIcons,
            Sprite[] portraits,
            Sprite[] ashWardenIcons,
            Sprite[] flameWeaverIcons,
            Sprite[] hellbladeIcons,
            Image xpFill = null,
            Text[] statValues = null)
        {
            portraitImage = portrait;
            xpFillImage = xpFill;
            statValueTexts = statValues;
            levelBadgeText = levelBadge;
            portraitNameText = portraitName;
            currencyText = currency;
            potionKeyLabel = potionKey;
            skillSlotIcons = slotIcons;
            classPortraits = portraits;
            ashWardenSkillIcons = ashWardenIcons;
            flameWeaverSkillIcons = flameWeaverIcons;
            hellbladeSkillIcons = hellbladeIcons;
        }

        public void ConfigureDynamicSkillBarLayout(
            RectTransform vitalsBox,
            RectTransform potionSlot,
            RectTransform emberIcon,
            RectTransform currencyRt,
            RectTransform hpBg,
            RectTransform hpTrail,
            RectTransform hpFill,
            RectTransform shieldFill,
            RectTransform hpValue,
            RectTransform emberBg,
            RectTransform emberFill,
            RectTransform emberValue,
            RectTransform[] hpTicks)
        {
            vitalsBoxRect = vitalsBox;
            potionSlotRect = potionSlot;
            emberCurrencyIconRect = emberIcon;
            currencyTextRect = currencyRt;
            hpBgRect = hpBg;
            hpTrailRect = hpTrail;
            hpFillRect = hpFill;
            shieldFillRect = shieldFill;
            hpValueRect = hpValue;
            emberBgRect = emberBg;
            emberFillRect = emberFill;
            emberValueRect = emberValue;
            hpTickRects = hpTicks;
        }

        private void Awake()
        {
            EnsureSolidBarSprites();
        }

        private void OnEnable()
        {
            M3EventBus.PlayerVitalsUpdated += HandlePlayerVitals;
            M3EventBus.BossStatusUpdated += HandleBossStatus;
            M3EventBus.ChatMessageReceived += HandleChatMessage;
            M3EventBus.PartyUpdated += HandlePartyUpdated;
            M3EventBus.PvPStateChanged += HandlePvPState;
            M3EventBus.ZoneChanged += HandleZoneChanged;
            M3EventBus.SkillSlotsUpdated += HandleSkillSlots;
            if (settingsManager != null)
                settingsManager.SettingsChanged += RefreshSkillKeyLabels;
            BindChatSubmitListener();
            if (partyManager != null)
                HandlePartyUpdated(partyManager.Members);
            EnsureChatScrollSetup();
            RefreshZoneAndPvP();
        }

        private void OnDisable()
        {
            M3EventBus.PlayerVitalsUpdated -= HandlePlayerVitals;
            M3EventBus.BossStatusUpdated -= HandleBossStatus;
            M3EventBus.ChatMessageReceived -= HandleChatMessage;
            M3EventBus.PartyUpdated -= HandlePartyUpdated;
            M3EventBus.PvPStateChanged -= HandlePvPState;
            M3EventBus.ZoneChanged -= HandleZoneChanged;
            M3EventBus.SkillSlotsUpdated -= HandleSkillSlots;
            if (settingsManager != null)
                settingsManager.SettingsChanged -= RefreshSkillKeyLabels;
            if (chatInputField != null)
                chatInputField.onSubmit.RemoveListener(HandleChatSubmit);
        }

        private void Start()
        {
            if (bossBarRoot != null)
                bossBarRoot.SetActive(false);

            EnsureChatScrollSetup();
            RefreshSkillKeyLabels();
            RefreshChannelLabel();
            RefreshZoneAndPvP();
            RebuildChatLog(forceScrollToBottom: true);
        }

        public void ConfigureChatScrollRect(ScrollRect scrollRect)
        {
            chatScrollRect = scrollRect;
        }

        public void ConfigureSessionBadge(Text badgeText, Image badgeBg)
        {
            sessionModeBadgeText = badgeText;
            sessionModeBadgeBg = badgeBg;
            lastSessionBadgeLabel = null;
        }

        private void LateUpdate()
        {
            if (pendingScrollToBottom && chatScrollRect != null)
            {
                pendingScrollToBottom = false;
                Canvas.ForceUpdateCanvases();
                if (chatLogText != null)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(chatLogText.rectTransform);
                if (chatScrollRect.viewport != null)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(chatScrollRect.viewport);
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)chatScrollRect.transform);
                Canvas.ForceUpdateCanvases();
                chatScrollRect.verticalNormalizedPosition = 0f;
            }
        }

        private void Update()
        {
            if (hpDelayedTrailImage != null)
            {
                if (trailHpNorm < targetHpNorm)
                    trailHpNorm = targetHpNorm;
                else
                    trailHpNorm = Mathf.MoveTowards(trailHpNorm, targetHpNorm, trailLerpSpeed * Time.deltaTime);

                hpDelayedTrailImage.fillAmount = trailHpNorm;
            }

            RefreshZoneAndPvP();
            HandleChatShortcuts();
        }

        private void BindChatSubmitListener()
        {
            if (chatInputField == null)
                return;

            chatInputField.onSubmit.RemoveListener(HandleChatSubmit);
            chatInputField.onSubmit.AddListener(HandleChatSubmit);
        }

        private void HandleChatSubmit(string _)
        {
            lastSubmitFrame = Time.frameCount;
            SendChatFromInput();

            if (EventSystem.current != null && chatInputField != null &&
                EventSystem.current.currentSelectedGameObject == chatInputField.gameObject)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        private void HandleChatShortcuts()
        {
            if (chatInputField == null || !chatInputField.gameObject.activeInHierarchy)
                return;

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.tabKey.wasPressedThisFrame && !IsAnotherInputFieldSelected())
            {
                int nextChannel = ((int)activeChannel + 1) % 4;
                SetChatChannel(nextChannel);
            }

            bool focusedNow = chatInputField.isFocused;
            if (!focusedNow &&
                !wasChatFocusedLastFrame &&
                Time.frameCount != lastSubmitFrame &&
                WasEnterPressedThisFrame() &&
                !IsAnotherInputFieldSelected())
            {
                chatInputField.ActivateInputField();
                focusedNow = true;
            }

            wasChatFocusedLastFrame = focusedNow;
        }

        private static bool WasEnterPressedThisFrame()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
                return false;

            return keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame;
        }

        private bool IsAnotherInputFieldSelected()
        {
            if (EventSystem.current == null)
                return false;

            GameObject selected = EventSystem.current.currentSelectedGameObject;
            if (selected == null || (chatInputField != null && selected == chatInputField.gameObject))
                return false;

            return selected.TryGetComponent<InputField>(out _);
        }

        public void SetChatChannel(int channelIndex)
        {
            if (System.Enum.IsDefined(typeof(ChatChannel), channelIndex))
                activeChannel = (ChatChannel)channelIndex;
            RefreshChannelLabel();
            RebuildChatLog(forceScrollToBottom: true);
        }

        public void SendChatFromInput()
        {
            if (chatInputField == null)
                return;

            if (chatManager == null)
                chatManager = FindFirstObjectByType<MultiChannelChatManager>(FindObjectsInactive.Include);
            if (chatManager == null)
                return;

            string text = chatInputField.text;
            if (string.IsNullOrWhiteSpace(text))
                return;

            NetworkPlayerAvatar activeAvatar = NetworkPlayerAvatar.LocalInstance != null ? NetworkPlayerAvatar.LocalInstance : playerAvatar;
            string sender = activeAvatar != null ? activeAvatar.DisplayName : "Ashborn";
            ulong clientId = CoreInterfaceBridge.GetLocalClientIdOrDefault();
            chatManager.SubmitRawInput(text, activeChannel, sender, clientId);
            chatInputField.text = string.Empty;
            pendingScrollToBottom = true;
        }

        private void HandlePlayerVitals(PlayerVitalsSnapshot snap)
        {
            activeClassType = snap.ClassType;
            ApplyClassPortraitAndIcons(snap.ClassType);

            targetHpNorm = snap.MaxHP > 0 ? Mathf.Clamp01((float)snap.CurrentHP / snap.MaxHP) : 0f;
            if (hpFillImage != null)
                hpFillImage.fillAmount = targetHpNorm;

            if (shieldFillImage != null)
            {
                bool hasShield = snap.Shield > 0.5f;
                if (shieldFillImage.gameObject.activeSelf != hasShield)
                    shieldFillImage.gameObject.SetActive(hasShield);
                shieldFillImage.fillAmount = hasShield && snap.MaxHP > 0 ? Mathf.Clamp01(snap.Shield / snap.MaxHP) : 0f;
            }

            if (emberFillImage != null)
                emberFillImage.fillAmount = snap.MaxEmber > 0f ? Mathf.Clamp01(snap.Ember / snap.MaxEmber) : 0f;

            if (hpBarValueText != null)
            {
                hpBarValueText.text = snap.Shield >= 1f
                    ? $"{snap.CurrentHP} / {snap.MaxHP}  (+{snap.Shield:0})"
                    : $"{snap.CurrentHP} / {snap.MaxHP}";
            }

            if (emberBarValueText != null)
                emberBarValueText.text = $"{snap.Ember:0} / {snap.MaxEmber:0}";

            float xpNorm = ComputeXpFillNormalized(snap.Level, snap.CurrentXP, snap.XpToNextLevel, out bool isMaxLevel);
            if (xpFillImage != null)
            {
                xpFillImage.fillAmount = xpNorm;
                xpFillImage.color = isMaxLevel
                    ? new Color(0.95f, 0.76f, 0.28f, 1f)
                    : new Color(0.64f, 0.30f, 0.90f, 1f);
            }

            if (levelBadgeText != null)
                levelBadgeText.text = $"{Mathf.Max(1, snap.Level)}";

            if (portraitNameText != null)
                portraitNameText.text = snap.DisplayName;

            if (currencyText != null)
                currencyText.text = $"{snap.UnbankedEmber} Ember  ·  {snap.EmberSparks} Sparks";

            if (statValueTexts != null && statValueTexts.Length >= 6)
            {
                float aspd = snap.AttackSpeedMultiplier > 0.01f ? snap.AttackSpeedMultiplier : 1f;
                if (statValueTexts[0] != null) statValueTexts[0].text = $"{Mathf.RoundToInt(snap.AttackPower)}";
                if (statValueTexts[1] != null) statValueTexts[1].text = $"{Mathf.RoundToInt(snap.Armor)}";
                if (statValueTexts[2] != null) statValueTexts[2].text = $"{aspd:0.00}x";
                if (statValueTexts[3] != null) statValueTexts[3].text = $"+{Mathf.RoundToInt(snap.PoiseDamageBonusPercent)}%";
                if (statValueTexts[4] != null) statValueTexts[4].text = $"{Mathf.RoundToInt(snap.CritChancePercent)}%";
                if (statValueTexts[5] != null) statValueTexts[5].text = $"{(snap.MoveSpeed > 0.01f ? snap.MoveSpeed : 4.2f):0.0}";
            }

            if (vitalsText != null)
            {
                if (portraitImage != null)
                {
                    string classFaction = $"{ScreenFlowController.FormatClassName(snap.ClassType)}  ·  {ScreenFlowController.FormatFactionName(snap.Faction)}";
                    if (isMaxLevel)
                        vitalsText.text = $"{classFaction}  ·  MAX LV";
                    else if (snap.XpToNextLevel > 0)
                        vitalsText.text = $"{classFaction}  ·  XP {Mathf.FloorToInt(xpNorm * 100f)}%";
                    else
                        vitalsText.text = classFaction;
                }
                else
                {
                    vitalsText.text = hpBarValueText != null && emberBarValueText != null
                        ? $"{snap.DisplayName} (Lv.{snap.Level})  [{snap.ClassType} | {snap.Faction}]\n" +
                          $"Unbanked Ember: {snap.UnbankedEmber}  |  Sparks: {snap.EmberSparks}"
                        : $"{snap.DisplayName} [{snap.ClassType} | {snap.Faction}]\n" +
                          $"HP {snap.CurrentHP}/{snap.MaxHP}  Shield {snap.Shield:0}  Ember {snap.Ember:0}/{snap.MaxEmber:0}  Unbanked Ember: {snap.UnbankedEmber}";
                }
            }

            if (potionText != null)
                potionText.text = potionKeyLabel != null ? $"{snap.PotionCharges}/3" : $"Potions: {snap.PotionCharges}/3";
        }

        private void HandleBossStatus(BossStatusSnapshot boss)
        {
            if (bossBarRoot != null)
                bossBarRoot.SetActive(boss.IsActive);

            if (!boss.IsActive)
                return;

            if (bossHpFillImage != null)
                bossHpFillImage.fillAmount = boss.MaxHP > 0 ? Mathf.Clamp01((float)boss.CurrentHP / boss.MaxHP) : 0f;

            if (bossPoiseFillImage != null)
                bossPoiseFillImage.fillAmount = boss.MaxPoise > 0f ? Mathf.Clamp01(boss.CurrentPoise / boss.MaxPoise) : 0f;

            if (bossTitleText != null)
            {
                string staggerTag = boss.IsStaggered ? "  [STAGGERED +30% DMG]" : string.Empty;
                bossTitleText.text = $"{boss.BossName} — HP {boss.CurrentHP}/{boss.MaxHP} | Poise {boss.CurrentPoise:0}/{boss.MaxPoise:0}{staggerTag}";
            }
        }

        private void HandleChatMessage(ChatMessageData msg)
        {
            cachedMessages.Add(msg);
            if (cachedMessages.Count > 100)
                cachedMessages.RemoveAt(0);
            RebuildChatLog(forceScrollToBottom: false);
        }

        private void HandlePartyUpdated(IReadOnlyList<PartyMemberInfo> members)
        {
            if (partyRosterText == null)
                return;

            if (members == null || members.Count == 0)
            {
                partyRosterText.text = "Party: Solo";
                return;
            }

            StringBuilder sb = new StringBuilder();
            sb.Append($"Party ({members.Count}/4): ");
            for (int i = 0; i < members.Count; i++)
            {
                if (i > 0) sb.Append(" | ");
                string lead = members[i].IsLeader ? "*" : string.Empty;
                sb.Append($"{lead}{members[i].DisplayName}");
            }
            partyRosterText.text = sb.ToString();
        }

        private void HandlePvPState(ulong clientId, bool enabled, float progress) => RefreshZoneAndPvP();
        private void HandleZoneChanged(ZoneId zone) => RefreshZoneAndPvP();

        private void RefreshZoneAndPvP()
        {
            if (zoneTimerText != null && zoneRouter != null)
            {
                string riftPart = zoneRouter.IsRiftActive ? $" | Rift: {zoneRouter.FormattedRiftTimer}" : string.Empty;
                zoneTimerText.text = $"{ZoneRouter.GetDisplayName(zoneRouter.CurrentZone)}{riftPart}";
            }

            if (pvpBadgeText != null && pvpController != null)
            {
                ZoneId zone = zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders;
                if (!PvPFlagController.CanFlagInZone(zone))
                    pvpBadgeText.text = "PvP: SAFE";
                else if (pvpController.IsAwaitingRespawn)
                    pvpBadgeText.text = $"RESPAWNING: {pvpController.OutpostRespawnRemaining:0.0}s";
                else if (pvpController.IsChanneling)
                    pvpBadgeText.text = $"PvP CHANNELING: {pvpController.ChannelSecondsRemaining:0.0}s";
                else
                    pvpBadgeText.text = pvpController.IsPvPEnabled ? "PvP: ON" : "PvP: OFF";
            }

            RefreshSessionBadge();
        }

        private void RefreshSessionBadge()
        {
            if (sessionModeBadgeText == null)
                return;

            if (cachedSessionController == null)
                cachedSessionController = FindFirstObjectByType<NetworkSessionController>(FindObjectsInactive.Include);
            if (cachedScreenFlow == null)
                cachedScreenFlow = FindFirstObjectByType<ScreenFlowController>(FindObjectsInactive.Include);

            string label;
            Color bgColor;
            Color textColor;

            if (cachedScreenFlow != null && cachedScreenFlow.IsTutorialSimulationActive)
            {
                label = "TUTORIAL";
                bgColor = new Color(0.24f, 0.17f, 0.06f, 0.96f);
                textColor = new Color(0.98f, 0.80f, 0.36f, 1f);
            }
            else if (cachedSessionController != null && cachedSessionController.IsConnectedToOfficialDedicatedServer)
            {
                label = "OFFICIAL SERVER";
                bgColor = new Color(0.08f, 0.16f, 0.24f, 0.96f);
                textColor = new Color(0.55f, 0.86f, 1f, 1f);
            }
            else if (cachedSessionController != null && cachedSessionController.IsConnectedToCustomDedicatedServer)
            {
                label = $"CUSTOM · {cachedSessionController.CurrentAddress}";
                bgColor = new Color(0.08f, 0.20f, 0.16f, 0.96f);
                textColor = new Color(0.45f, 0.94f, 0.72f, 1f);
            }
            else if (cachedSessionController != null && cachedSessionController.IsP2POrRelaySession)
            {
                if (cachedSessionController.IsServer)
                {
                    label = string.IsNullOrEmpty(cachedSessionController.ActiveJoinCode)
                        ? "P2P HOST"
                        : $"HOST · {cachedSessionController.ActiveJoinCode}";
                    bgColor = new Color(0.22f, 0.16f, 0.06f, 0.96f);
                    textColor = new Color(0.96f, 0.80f, 0.34f, 1f);
                }
                else
                {
                    label = "P2P CO-OP";
                    bgColor = new Color(0.10f, 0.14f, 0.24f, 0.96f);
                    textColor = new Color(0.64f, 0.82f, 1f, 1f);
                }
            }
            else
            {
                label = "SOLO OFFLINE";
                bgColor = new Color(0.11f, 0.12f, 0.16f, 0.94f);
                textColor = new Color(0.76f, 0.79f, 0.84f, 1f);
            }

            if (string.Equals(lastSessionBadgeLabel, label, System.StringComparison.Ordinal))
                return;

            lastSessionBadgeLabel = label;
            sessionModeBadgeText.text = label;
            sessionModeBadgeText.color = textColor;
            if (sessionModeBadgeBg != null)
                sessionModeBadgeBg.color = bgColor;
        }

        private void RefreshSkillKeyLabels()
        {
            if (potionKeyLabel != null)
            {
                Key pKey = settingsManager != null ? settingsManager.State.GetKey("Potion") : Key.Digit1;
                bool showDual = pKey == Key.Digit1 && (settingsManager == null || !settingsManager.State.IsKeyUsed(Key.F, "Potion"));
                potionKeyLabel.text = showDual ? "1/F" : pKey == Key.Digit1 ? "1" : pKey.ToString();
            }

            if (lastSkillSlots != null)
            {
                HandleSkillSlots(lastSkillSlots);
                return;
            }

            if (skillKeyLabels == null || skillKeyLabels.Length < 5)
                return;

            string q = settingsManager != null ? settingsManager.State.GetKey("Skill1").ToString() : "Q";
            string e = settingsManager != null ? settingsManager.State.GetKey("Skill2").ToString() : "E";
            string r = settingsManager != null ? settingsManager.State.GetKey("Hybrid").ToString() : "R";

            bool iconMode = skillSlotIcons != null && skillSlotIcons.Length >= 5 && skillSlotIcons[0] != null;
            if (iconMode)
            {
                if (skillKeyLabels[0] != null) skillKeyLabels[0].text = "LMB";
                if (skillKeyLabels[1] != null) skillKeyLabels[1].text = "RMB";
                if (skillKeyLabels[2] != null) skillKeyLabels[2].text = q;
                if (skillKeyLabels[3] != null) skillKeyLabels[3].text = e;
                if (skillKeyLabels[4] != null) skillKeyLabels[4].text = r;
                return;
            }

            if (skillKeyLabels[0] != null) skillKeyLabels[0].text = "LMB\nPrimary";
            if (skillKeyLabels[1] != null) skillKeyLabels[1].text = "RMB\nCore";
            if (skillKeyLabels[2] != null) skillKeyLabels[2].text = $"{q}\nSkill 1";
            if (skillKeyLabels[3] != null) skillKeyLabels[3].text = $"{e}\nSkill 2";
            if (skillKeyLabels[4] != null) skillKeyLabels[4].text = $"{r}\nUltimate";
        }

        private void HandleSkillSlots(SkillSlotSnapshot[] slots)
        {
            if (slots == null)
                return;

            lastSkillSlots = slots;
            if (skillKeyLabels == null)
                return;

            ApplyClassPortraitAndIcons(activeClassType);
            bool hasFifthSlot = slots.Length >= 5 && !string.IsNullOrEmpty(slots[4].SkillName);
            ApplyDynamicSkillSlotCount(hasFifthSlot ? 5 : 4);

            for (int i = 0; i < slots.Length && i < skillKeyLabels.Length; i++)
            {
                SkillSlotSnapshot slot = slots[i];
                int idx = slot.SlotIndex >= 0 && slot.SlotIndex < skillKeyLabels.Length ? slot.SlotIndex : i;
                string keyLabel = GetSlotKeyLabel(idx);

                bool empty = string.IsNullOrEmpty(slot.SkillName);
                bool onCooldown = !empty && slot.IsUnlocked && slot.CooldownRemaining > 0.05f;
                bool ready = !empty && slot.IsUnlocked && !onCooldown && slot.HasEnoughEmber;

                Image iconImg = skillSlotIcons != null && idx < skillSlotIcons.Length ? skillSlotIcons[idx] : null;
                bool iconHudMode = skillSlotIcons != null && skillSlotIcons.Length >= 5 && skillSlotIcons[0] != null;
                bool hasIconSprite = iconHudMode || (iconImg != null && iconImg.sprite != null);

                if (iconImg != null)
                {
                    iconImg.enabled = !empty;
                    if (empty)
                        iconImg.color = new Color(0.18f, 0.18f, 0.22f, 0.5f);
                    else if (!slot.IsUnlocked)
                        iconImg.color = new Color(0.32f, 0.32f, 0.36f, 0.85f);
                    else if (onCooldown)
                        iconImg.color = new Color(0.45f, 0.46f, 0.52f, 1f);
                    else if (!slot.HasEnoughEmber)
                        iconImg.color = new Color(0.50f, 0.54f, 0.72f, 1f);
                    else
                        iconImg.color = Color.white;
                }

                if (skillKeyLabels[idx] != null)
                {
                    if (hasIconSprite)
                    {
                        skillKeyLabels[idx].text = keyLabel;
                        skillKeyLabels[idx].color = empty || !slot.IsUnlocked
                            ? new Color(0.55f, 0.55f, 0.60f, 1f)
                            : new Color(0.96f, 0.94f, 0.86f, 1f);
                    }
                    else if (empty)
                    {
                        skillKeyLabels[idx].text = $"{keyLabel}\n—";
                        skillKeyLabels[idx].color = new Color(0.55f, 0.55f, 0.60f, 1f);
                    }
                    else if (!slot.IsUnlocked)
                    {
                        skillKeyLabels[idx].text = $"{keyLabel}\nLv.15";
                        skillKeyLabels[idx].color = new Color(0.55f, 0.55f, 0.60f, 1f);
                    }
                    else if (onCooldown)
                    {
                        skillKeyLabels[idx].text = $"{keyLabel}\n{slot.SkillName}";
                        skillKeyLabels[idx].color = new Color(0.62f, 0.64f, 0.70f, 0.75f);
                    }
                    else if (!slot.HasEnoughEmber)
                    {
                        skillKeyLabels[idx].text = $"{keyLabel}\n{slot.SkillName}";
                        skillKeyLabels[idx].color = new Color(0.95f, 0.56f, 0.30f, 1f);
                    }
                    else
                    {
                        skillKeyLabels[idx].text = $"{keyLabel}\n{slot.SkillName}";
                        skillKeyLabels[idx].color = new Color(0.95f, 0.95f, 0.96f, 1f);
                    }
                }

                if (skillCostTexts != null && idx < skillCostTexts.Length && skillCostTexts[idx] != null)
                {
                    bool showCost = !empty && slot.IsUnlocked && slot.EmberCost > 0f;
                    skillCostTexts[idx].text = showCost ? $"{slot.EmberCost:0}" : string.Empty;
                    skillCostTexts[idx].color = slot.HasEnoughEmber
                        ? new Color(0.98f, 0.78f, 0.32f, 1f)
                        : new Color(0.95f, 0.42f, 0.32f, 1f);
                }

                if (skillSlotBackgrounds != null && idx < skillSlotBackgrounds.Length && skillSlotBackgrounds[idx] != null)
                {
                    if (empty || !slot.IsUnlocked)
                        skillSlotBackgrounds[idx].color = new Color(0.08f, 0.08f, 0.11f, 0.92f);
                    else if (onCooldown)
                        skillSlotBackgrounds[idx].color = new Color(0.11f, 0.12f, 0.16f, 1f);
                    else if (!slot.HasEnoughEmber)
                        skillSlotBackgrounds[idx].color = new Color(0.14f, 0.13f, 0.20f, 1f);
                    else if (ready)
                        skillSlotBackgrounds[idx].color = new Color(0.18f, 0.16f, 0.14f, 1f);
                }

                if (skillCooldownFills != null && idx < skillCooldownFills.Length && skillCooldownFills[idx] != null)
                {
                    skillCooldownFills[idx].fillAmount = onCooldown && slot.CooldownDuration > 0.01f
                        ? Mathf.Clamp01(slot.CooldownRemaining / slot.CooldownDuration)
                        : 0f;
                }

                if (skillCooldownTexts != null && idx < skillCooldownTexts.Length && skillCooldownTexts[idx] != null)
                {
                    if (onCooldown)
                    {
                        skillCooldownTexts[idx].text = slot.CooldownRemaining >= 1f
                            ? $"{Mathf.CeilToInt(slot.CooldownRemaining)}"
                            : $"{slot.CooldownRemaining:0.0}";
                        skillCooldownTexts[idx].fontSize = 18;
                    }
                    else if (hasIconSprite && empty)
                    {
                        skillCooldownTexts[idx].text = "—";
                        skillCooldownTexts[idx].fontSize = 15;
                    }
                    else if (hasIconSprite && !slot.IsUnlocked)
                    {
                        skillCooldownTexts[idx].text = "Lv.15";
                        skillCooldownTexts[idx].fontSize = 13;
                    }
                    else
                    {
                        skillCooldownTexts[idx].text = string.Empty;
                    }
                }
            }
        }

        private void ApplyDynamicSkillSlotCount(int visibleCount)
        {
            if (vitalsBoxRect == null || lastVisibleSkillCount == visibleCount)
                return;

            lastVisibleSkillCount = visibleCount;
            bool showFifth = visibleCount >= 5;

            if (skillSlotBackgrounds != null && skillSlotBackgrounds.Length >= 5 && skillSlotBackgrounds[4] != null)
                skillSlotBackgrounds[4].gameObject.SetActive(showFifth);

            float barWidth = showFifth ? 434f : 362f;
            float barCenterX = 297f + barWidth * 0.5f;
            float boxWidth = showFifth ? 756f : 684f;

            vitalsBoxRect.sizeDelta = new Vector2(boxWidth, vitalsBoxRect.sizeDelta.y);

            if (potionSlotRect != null)
                potionSlotRect.anchoredPosition = new Vector2(showFifth ? 703f : 631f, potionSlotRect.anchoredPosition.y);

            if (emberCurrencyIconRect != null)
                emberCurrencyIconRect.anchoredPosition = new Vector2(showFifth ? 600f : 528f, emberCurrencyIconRect.anchoredPosition.y);

            if (currencyTextRect != null)
                currencyTextRect.anchoredPosition = new Vector2(showFifth ? 674f : 602f, currencyTextRect.anchoredPosition.y);

            ResizeBarGroup(hpBgRect, hpTrailRect, hpFillRect, shieldFillRect, hpValueRect, barCenterX, barWidth);
            ResizeBarGroup(emberBgRect, null, emberFillRect, null, emberValueRect, barCenterX, barWidth);

            if (hpTickRects != null)
            {
                float innerWidth = barWidth - 4f;
                for (int i = 0; i < hpTickRects.Length; i++)
                {
                    if (hpTickRects[i] == null) continue;
                    float x = barCenterX - innerWidth * 0.5f + innerWidth * ((i + 1) * 0.25f);
                    hpTickRects[i].anchoredPosition = new Vector2(x, hpTickRects[i].anchoredPosition.y);
                }
            }
        }

        public static float ComputeXpFillNormalized(int level, int currentXp, int xpToNextLevel, out bool isMaxLevel)
        {
            isMaxLevel = level >= 20 || (level > 1 && xpToNextLevel <= 0);
            if (isMaxLevel)
                return 1f;
            if (xpToNextLevel <= 0)
                return 0f;
            return Mathf.Clamp01((float)Mathf.Max(0, currentXp) / xpToNextLevel);
        }

        private static void ResizeBarGroup(
            RectTransform bg,
            RectTransform trail,
            RectTransform fill,
            RectTransform shield,
            RectTransform valueLabel,
            float centerX,
            float width)
        {
            if (bg != null)
            {
                bg.anchoredPosition = new Vector2(centerX, bg.anchoredPosition.y);
                bg.sizeDelta = new Vector2(width, bg.sizeDelta.y);
            }
            if (trail != null)
            {
                trail.anchoredPosition = new Vector2(centerX, trail.anchoredPosition.y);
                trail.sizeDelta = new Vector2(width - 4f, trail.sizeDelta.y);
            }
            if (fill != null)
            {
                fill.anchoredPosition = new Vector2(centerX, fill.anchoredPosition.y);
                fill.sizeDelta = new Vector2(width - 4f, fill.sizeDelta.y);
            }
            if (shield != null)
            {
                shield.anchoredPosition = new Vector2(centerX, shield.anchoredPosition.y);
                shield.sizeDelta = new Vector2(width - 4f, shield.sizeDelta.y);
            }
            if (valueLabel != null)
            {
                valueLabel.anchoredPosition = new Vector2(centerX, valueLabel.anchoredPosition.y);
                valueLabel.sizeDelta = new Vector2(width - 10f, valueLabel.sizeDelta.y);
            }
        }

        private void ApplyClassPortraitAndIcons(CharacterClassType classType)
        {
            int classIdx = classType switch
            {
                CharacterClassType.FlameWeaver => 1,
                CharacterClassType.Hellblade => 2,
                _ => 0
            };

            if (portraitImage != null && classPortraits != null && classIdx < classPortraits.Length && classPortraits[classIdx] != null)
                portraitImage.sprite = classPortraits[classIdx];

            Sprite[] icons = classIdx switch
            {
                1 => flameWeaverSkillIcons,
                2 => hellbladeSkillIcons,
                _ => ashWardenSkillIcons
            };

            if (skillSlotIcons != null && icons != null)
            {
                for (int i = 0; i < skillSlotIcons.Length && i < icons.Length; i++)
                {
                    if (skillSlotIcons[i] != null)
                        skillSlotIcons[i].sprite = icons[i];
                }
            }
        }

        private string GetSlotKeyLabel(int index)
        {
            return index switch
            {
                0 => "LMB",
                1 => "RMB",
                2 => settingsManager != null ? settingsManager.State.GetKey("Skill1").ToString() : "Q",
                3 => settingsManager != null ? settingsManager.State.GetKey("Skill2").ToString() : "E",
                4 => settingsManager != null ? settingsManager.State.GetKey("Hybrid").ToString() : "R",
                _ => $"S{index}"
            };
        }

        private void RefreshChannelLabel()
        {
            if (activeChannelLabel != null)
                activeChannelLabel.text = $"Channel: {activeChannel}";
        }

        public void EnsureChatScrollSetup()
        {
            if (chatLogText == null)
                return;

            if (chatScrollRect == null)
                chatScrollRect = chatLogText.GetComponentInParent<ScrollRect>(true);

            if (chatScrollRect != null)
            {
                ConfigureScrollableChatText(chatLogText);
                return;
            }

            Transform wellTransform = chatLogText.transform.parent;
            if (wellTransform == null)
                return;

            Sprite solid = GetFallbackSolidSprite();

            // Viewport inside ChatLogWell with space reserved on the right for the vertical scrollbar
            var vpGo = new GameObject("ChatViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            vpGo.transform.SetParent(wellTransform, false);
            var vpRt = vpGo.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(8f, 5f);
            vpRt.offsetMax = new Vector2(-18f, -5f);
            var vpImg = vpGo.GetComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0.001f); // catches mouse wheel scroll over empty space
            vpImg.raycastTarget = true;

            chatLogText.transform.SetParent(vpGo.transform, false);
            ConfigureScrollableChatText(chatLogText);

            // Vertical Scrollbar on right edge of ChatLogWell
            var sbGo = new GameObject("ChatScrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(wellTransform, false);
            var sbRt = sbGo.GetComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(1f, 0.5f);
            sbRt.anchoredPosition = new Vector2(-4f, 0f);
            sbRt.sizeDelta = new Vector2(10f, -10f);
            var sbBg = sbGo.GetComponent<Image>();
            sbBg.sprite = solid;
            sbBg.color = new Color(0.03f, 0.04f, 0.06f, 0.85f);

            var slidingArea = new GameObject("SlidingArea", typeof(RectTransform));
            slidingArea.transform.SetParent(sbGo.transform, false);
            var slideRt = slidingArea.GetComponent<RectTransform>();
            slideRt.anchorMin = Vector2.zero;
            slideRt.anchorMax = Vector2.one;
            slideRt.offsetMin = new Vector2(1f, 2f);
            slideRt.offsetMax = new Vector2(-1f, -2f);

            var handleGo = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGo.transform.SetParent(slidingArea.transform, false);
            var handleRt = handleGo.GetComponent<RectTransform>();
            handleRt.sizeDelta = Vector2.zero;
            var handleImg = handleGo.GetComponent<Image>();
            handleImg.sprite = solid;
            handleImg.color = new Color(0.66f, 0.49f, 0.22f, 0.92f);

            var scrollbar = sbGo.GetComponent<Scrollbar>();
            scrollbar.targetGraphic = handleImg;
            scrollbar.handleRect = handleRt;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;

            var scroll = wellTransform.gameObject.GetComponent<ScrollRect>();
            if (scroll == null)
                scroll = wellTransform.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 24f;
            scroll.viewport = vpRt;
            scroll.content = chatLogText.rectTransform;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

            chatScrollRect = scroll;
            chatScrollRect.verticalNormalizedPosition = 0f;
        }

        private static void ConfigureScrollableChatText(Text text)
        {
            if (text == null)
                return;

            RectTransform rt = text.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, 0f);

            text.alignment = TextAnchor.UpperLeft;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = true;
            text.fontSize = Mathf.Max(text.fontSize, 14);
            text.lineSpacing = Mathf.Max(text.lineSpacing, 1.08f);
            text.raycastTarget = false;

            ContentSizeFitter fitter = text.GetComponent<ContentSizeFitter>();
            if (fitter == null)
                fitter = text.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        private void RebuildChatLog(bool forceScrollToBottom = false)
        {
            if (chatLogText == null)
                return;

            EnsureChatScrollSetup();

            bool contentFitsViewport = chatScrollRect == null
                || chatScrollRect.viewport == null
                || chatLogText.rectTransform.rect.height <= chatScrollRect.viewport.rect.height + 2f;
            bool wasAtBottom = forceScrollToBottom
                || contentFitsViewport
                || chatScrollRect.verticalNormalizedPosition <= 0.15f;

            ulong localClientId = playerAvatar != null
                ? playerAvatar.NetworkOwnerClientId
                : CoreInterfaceBridge.GetLocalClientIdOrDefault();

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < cachedMessages.Count; i++)
            {
                ChatMessageData msg = cachedMessages[i];
                if (activeChannel != ChatChannel.All && msg.Channel != activeChannel && msg.SenderName != "System")
                    continue;

                string channelHex = msg.Channel switch
                {
                    ChatChannel.Zone => "#63C7FF",
                    ChatChannel.Party => "#72E894",
                    ChatChannel.Whisper => "#E892FF",
                    _ => "#AEB8C9"
                };

                bool isSystem = string.Equals(msg.SenderName, "System", System.StringComparison.Ordinal);
                bool isLocal = !isSystem && msg.SenderClientId == localClientId;
                string senderHex = isSystem ? "#F4C430" : (isLocal ? "#FFD166" : "#64DCFF");
                string bodyHex = isSystem ? "#DFD2AC" : (msg.Channel == ChatChannel.Whisper ? "#F4DCFF" : "#F3EFE6");

                string safeSender = SanitizeRichText(string.IsNullOrEmpty(msg.SenderName) ? "Ashborn" : msg.SenderName);
                string safeTarget = SanitizeRichText(msg.TargetName);
                string safeBody = SanitizeRichText(msg.Body);

                string targetPart = msg.Channel == ChatChannel.Whisper && !string.IsNullOrEmpty(safeTarget)
                    ? $" <color=#C9A8FF>-> {safeTarget}</color>"
                    : string.Empty;

                sb.AppendLine($"<color={channelHex}>[{msg.Channel}]</color> <color={senderHex}><b>{safeSender}</b></color>{targetPart}: <color={bodyHex}>{safeBody}</color>");
            }
            chatLogText.text = sb.ToString().TrimEnd('\r', '\n');

            if (chatScrollRect != null)
            {
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(chatLogText.rectTransform);
                if (chatScrollRect.viewport != null)
                    LayoutRebuilder.ForceRebuildLayoutImmediate(chatScrollRect.viewport);
                if (wasAtBottom)
                {
                    chatScrollRect.verticalNormalizedPosition = 0f;
                    pendingScrollToBottom = true;
                }
            }
        }

        private static string SanitizeRichText(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            return value.Replace('<', '‹').Replace('>', '›');
        }

        private void EnsureSolidBarSprites()
        {
            Sprite solid = GetFallbackSolidSprite();
            EnsureBarSprite(hpDelayedTrailImage, solid);
            EnsureBarSprite(hpFillImage, solid);
            EnsureBarSprite(shieldFillImage, solid);
            EnsureBarSprite(emberFillImage, solid);
            EnsureBarSprite(bossHpFillImage, solid);
            EnsureBarSprite(bossPoiseFillImage, solid);
            if (skillCooldownFills != null)
            {
                for (int i = 0; i < skillCooldownFills.Length; i++)
                    EnsureBarSprite(skillCooldownFills[i], solid);
            }
        }

        private static void EnsureBarSprite(Image img, Sprite solid)
        {
            if (img != null && img.sprite == null)
                img.sprite = solid;
        }

        private static Sprite GetFallbackSolidSprite()
        {
            if (fallbackSolidSprite != null)
                return fallbackSolidSprite;

            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = Color.white;
            tex.SetPixels(pixels);
            tex.Apply();
            fallbackSolidSprite = Sprite.Create(tex, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f));
            return fallbackSolidSprite;
        }
    }
}
