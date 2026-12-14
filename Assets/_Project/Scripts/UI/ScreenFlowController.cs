using System;
using System.Collections.Generic;
using Eldoria.Core;
using Eldoria.Network;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
#if ELDORIA_NGO
using Unity.Netcode;
#endif

namespace Eldoria.UI
{
    public enum SessionLaunchMode
    {
        OfficialServer = 0,
        OfflineSolo = 1,
        SelfHostP2PRelay = 2,
        JoinP2PRelay = 3
    }

    /// <summary>
    /// Coordinates the 5-Screen Flow (GDD Figure 6.2): Login -> CharacterSelect -> Hub/Sanctuary -> Combat -> RewardSummary.
    /// - Supports PLAY (Official Server), Offline & Self-Host (Solo / P2P / Unity Relay), and Tutorial on Login.
    /// - Forced CharacterSelect (3-slot account roster with Create & Delete) with no in-game character swapping.
    /// </summary>
    public sealed class ScreenFlowController : MonoBehaviour
    {
        [Header("Screen Roots")]
        [SerializeField] private GameObject loginScreen;
        [SerializeField] private GameObject characterSelectScreen;
        [SerializeField] private GameObject hubScreen;
        [SerializeField] private GameObject combatScreen;
        [SerializeField] private GameObject rewardSummaryScreen;

        [Header("Dependencies")]
        [SerializeField] private NetworkSessionController sessionController;
        [SerializeField] private NetworkPlayerAvatar playerAvatar;
        [SerializeField] private ZoneRouter zoneRouter;
        [SerializeField] private PvPFlagController pvpController;

        [Header("Login / Select Inputs")]
        [SerializeField] private InputField playerNameInput;
        [SerializeField] private InputField serverAddressInput;
        [SerializeField] private Text sessionStatusLabel;
        [SerializeField] private Text selectionSummaryLabel;
        [SerializeField] private Text rewardSummaryLabel;
        [SerializeField] private Text versionLabel;
        [SerializeField] private WelcomeNoticeOverlayUI welcomeNotice;

        [Header("Account Auth UI")]
        [SerializeField] private GameObject accountAuthPanel;
        [SerializeField] private GameObject roomConnectPanel;
        [SerializeField] private InputField usernameInput;
        [SerializeField] private InputField passwordInput;
        [SerializeField] private Text accountSummaryLabel;

        [Header("Login Self-Host & Mode Split UI")]
        [SerializeField] private GameObject mainPlaySubPanel;
        [SerializeField] private GameObject selfHostSubPanel;
        [SerializeField] private InputField selfHostAddressInput;

        [Header("3-Slot Character Select UI")]
        [SerializeField] private GameObject characterRosterSubPanel;
        [SerializeField] private GameObject characterCreateSubPanel;
        [SerializeField] private Text rosterCountLabel;
        [SerializeField] private Text characterSelectStatusLabel;
        [SerializeField] private Button enterSanctuaryButton;
        [SerializeField] private Button openCreateHeroButton;
        [SerializeField] private Button cancelCreateHeroButton;
        [SerializeField] private Text cancelCreateHeroLabel;
        [SerializeField] private GameObject[] slotCards;
        [SerializeField] private Outline[] slotCardOutlines;
        [SerializeField] private Image[] slotCardBackgrounds;
        [SerializeField] private Image[] slotPortraitImages;
        [SerializeField] private Text[] slotNameLabels;
        [SerializeField] private Text[] slotDetailsLabels;
        [SerializeField] private Button[] slotDeleteButtons;
        [SerializeField] private GameObject[] slotDeleteConfirmGroups;
        [SerializeField] private Sprite[] classPortraitSprites;

        [Header("Selection Card Highlights (Create Sub-Panel)")]
        [SerializeField] private Outline[] classCardOutlines;
        [SerializeField] private Image[] classCardBackgrounds;
        [SerializeField] private int[] classCardIds;
        [SerializeField] private Outline[] factionCardOutlines;
        [SerializeField] private Image[] factionCardBackgrounds;
        [SerializeField] private int[] factionCardIds;

        [Header("Hub Restrictions & Realm Connect")]
        [SerializeField] private Button changeHeroButton;
        [SerializeField] private Button ashfallResetButton;
        [SerializeField] private Button contestedFrontierButton;
        [SerializeField] private Button stormveilSanctumButton;
        [SerializeField] private Text hubTitleLabel;
        [SerializeField] private Text hubSubtitleLabel;
        [SerializeField] private GameObject hostIpBannerRoot;
        [SerializeField] private Text hostIpLabel;
        [SerializeField] private Text copyHostIpButtonLabel;
        [SerializeField] private GameObject dungeonConnectSubPanel;
        [SerializeField] private InputField dungeonJoinInput;
        [SerializeField] private Text dungeonConnectStatusLabel;
        [SerializeField] private Text dungeonConnectTitleLabel;

        [Header("Custom Server IP Fallback Modal")]
        [SerializeField] private GameObject customServerModalPanel;
        [SerializeField] private InputField customServerIpInput;
        [SerializeField] private InputField customServerPortInput;
        [SerializeField] private Text customServerStatusLabel;
        [SerializeField] private Text customServerTitleLabel;

        private CharacterClassType pendingClass = CharacterClassType.AshWarden;
        private FactionType pendingFaction = FactionType.AshesOrder;
        private GameScreenId currentScreen = GameScreenId.Login;
        private ZoneId pendingTargetZone = ZoneId.ForgottenCrypt;
        private ZoneId pendingModalRealmZone = ZoneId.ForgottenCrypt;
        private ZoneId pendingOfficialFallbackZone = ZoneId.ContestedFrontier;
        private SessionLaunchMode activeLaunchMode = SessionLaunchMode.OfficialServer;
        private bool pendingClientJoin;
        private bool pendingSyncZoneToHost;
        private bool awaitingOfficialServerFallback;
        private bool isSessionRequestInFlight;
        private bool showingSelfHostLoginPanel;
        private bool showingCreateHeroPanel;
        private bool isTutorialSimulationActive;
        private int pendingDeleteConfirmSlot = -1;
        private float pendingJoinTimeout;
        private string pendingJoinAddress = string.Empty;
        private string pendingSelfHostJoinTarget = string.Empty;
        private string cachedHostLanIp = string.Empty;
        private SettingsOverlayUI cachedSettingsOverlay;

        public static Action QuitApplicationOverrideForTests { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticTestHooks()
        {
            QuitApplicationOverrideForTests = null;
        }

        public Func<bool> ExternalModalBlockingCheck { get; set; }
        public event Action BeforeDisconnectOrLogout;
        public event Action TutorialSimulationStarted;
        public event Action TutorialSimulationExited;

        public GameScreenId CurrentScreen => currentScreen;
        public SessionLaunchMode ActiveLaunchMode => activeLaunchMode;
        public bool IsShowingSelfHostLoginPanel => showingSelfHostLoginPanel;
        public bool IsTutorialSimulationActive => isTutorialSimulationActive;
        public bool IsCustomServerModalOpen => customServerModalPanel != null && customServerModalPanel.activeSelf;
        public bool IsAnySubModalOpen => (dungeonConnectSubPanel != null && dungeonConnectSubPanel.activeSelf) || IsCustomServerModalOpen;
        public int LastSubModalClosedFrame { get; private set; } = -1;

        public void Configure(
            GameObject login,
            GameObject charSelect,
            GameObject hub,
            GameObject combat,
            GameObject reward,
            NetworkSessionController session,
            NetworkPlayerAvatar avatar,
            ZoneRouter router,
            PvPFlagController pvp,
            InputField nameField,
            InputField addressField,
            Text statusLabel,
            Text selectSummary,
            Text rewardLabel)
        {
            loginScreen = login;
            characterSelectScreen = charSelect;
            hubScreen = hub;
            combatScreen = combat;
            rewardSummaryScreen = reward;
            sessionController = session;
            playerAvatar = avatar;
            zoneRouter = router;
            pvpController = pvp;
            playerNameInput = nameField;
            serverAddressInput = addressField;
            sessionStatusLabel = statusLabel;
            selectionSummaryLabel = selectSummary;
            rewardSummaryLabel = rewardLabel;
        }

        public void ConfigureVersionLabel(Text label)
        {
            versionLabel = label;
            RefreshVersionLabel();
        }

        public void ConfigureWelcomeNotice(WelcomeNoticeOverlayUI notice)
        {
            welcomeNotice = notice;
        }

        private void RefreshVersionLabel()
        {
            if (versionLabel != null)
            {
                string ver = string.IsNullOrWhiteSpace(Application.version) ? "0.0.0" : Application.version.Trim();
                versionLabel.text = $"Eldoria: Ashfall Chronicles · v{ver}";
            }
        }

        public void ConfigureAccountAuthUi(
            GameObject authPanel,
            GameObject roomPanel,
            InputField userField,
            InputField passField,
            Text summaryLabel)
        {
            accountAuthPanel = authPanel;
            roomConnectPanel = roomPanel;
            usernameInput = userField;
            passwordInput = passField;
            accountSummaryLabel = summaryLabel;
        }

        public void ConfigureSelfHostLoginUi(
            GameObject mainSubPanel,
            GameObject selfHostPanel,
            InputField selfHostAddress)
        {
            mainPlaySubPanel = mainSubPanel;
            selfHostSubPanel = selfHostPanel;
            selfHostAddressInput = selfHostAddress;
        }

        public void ConfigureCharacterRosterUi(
            GameObject rosterSubPanel,
            GameObject createSubPanel,
            Text countLabel,
            Text statusLabel,
            Button playSelectedBtn,
            Button openCreateBtn,
            Button cancelCreateBtn,
            Text cancelCreateLbl,
            GameObject[] cards,
            Outline[] outlines,
            Image[] backgrounds,
            Image[] portraits,
            Text[] nameLabels,
            Text[] detailsLabels,
            Button[] deleteButtons,
            GameObject[] deleteConfirmGroups,
            Sprite[] classPortraits)
        {
            characterRosterSubPanel = rosterSubPanel;
            characterCreateSubPanel = createSubPanel;
            rosterCountLabel = countLabel;
            characterSelectStatusLabel = statusLabel;
            enterSanctuaryButton = playSelectedBtn;
            openCreateHeroButton = openCreateBtn;
            cancelCreateHeroButton = cancelCreateBtn;
            cancelCreateHeroLabel = cancelCreateLbl;
            slotCards = cards;
            slotCardOutlines = outlines;
            slotCardBackgrounds = backgrounds;
            slotPortraitImages = portraits;
            slotNameLabels = nameLabels;
            slotDetailsLabels = detailsLabels;
            slotDeleteButtons = deleteButtons;
            slotDeleteConfirmGroups = deleteConfirmGroups;
            classPortraitSprites = classPortraits;
        }

        public void ConfigureHubDungeonUi(GameObject dungeonModalRoot, InputField joinInput, Text statusLabel, Text titleLabel = null)
        {
            dungeonConnectSubPanel = dungeonModalRoot;
            dungeonJoinInput = joinInput;
            dungeonConnectStatusLabel = statusLabel;
            if (titleLabel != null)
                dungeonConnectTitleLabel = titleLabel;
        }

        public void ConfigureCustomServerFallbackUi(
            GameObject modalRoot,
            InputField ipInput,
            InputField portInput,
            Text statusLabel,
            Text titleLabel = null)
        {
            customServerModalPanel = modalRoot;
            customServerIpInput = ipInput;
            customServerPortInput = portInput;
            customServerStatusLabel = statusLabel;
            if (titleLabel != null)
                customServerTitleLabel = titleLabel;
        }

        public bool CloseTopSubModal()
        {
            if (IsCustomServerModalOpen)
            {
                CloseCustomServerFallbackClicked();
                LastSubModalClosedFrame = Time.frameCount;
                return true;
            }

            if (dungeonConnectSubPanel != null && dungeonConnectSubPanel.activeSelf)
            {
                CancelDungeonConnectClicked();
                LastSubModalClosedFrame = Time.frameCount;
                return true;
            }

            return false;
        }

        public void ConfigureSelectionVisuals(
            Outline[] classOutlines,
            Image[] classBgs,
            int[] classIds,
            Outline[] factionOutlines,
            Image[] factionBgs,
            int[] factionIds)
        {
            classCardOutlines = classOutlines;
            classCardBackgrounds = classBgs;
            classCardIds = classIds;
            factionCardOutlines = factionOutlines;
            factionCardBackgrounds = factionBgs;
            factionCardIds = factionIds;
        }

        public void ConfigureHubRestrictions(
            Button changeHero,
            Button ashfallReset,
            Text titleLabel,
            Text subtitleLabel,
            Button contestedFrontier = null,
            Button stormveilSanctum = null)
        {
            changeHeroButton = changeHero;
            ashfallResetButton = ashfallReset;
            hubTitleLabel = titleLabel;
            hubSubtitleLabel = subtitleLabel;
            if (contestedFrontier != null)
                contestedFrontierButton = contestedFrontier;
            if (stormveilSanctum != null)
                stormveilSanctumButton = stormveilSanctum;
        }

        public void ConfigureHostIpBanner(GameObject bannerRoot, Text ipLabel, Text copyLabel)
        {
            hostIpBannerRoot = bannerRoot;
            hostIpLabel = ipLabel;
            copyHostIpButtonLabel = copyLabel;
        }

        private void Awake()
        {
            EnsureLiveUiInputModule();
        }

        private void OnEnable()
        {
            M3EventBus.ScreenRequested += ShowScreen;
            M3EventBus.ZoneChanged += HandleZoneChanged;
            if (sessionController != null)
                sessionController.SessionStateChanged += HandleSessionStatus;
        }

        private void OnDisable()
        {
            M3EventBus.ScreenRequested -= ShowScreen;
            M3EventBus.ZoneChanged -= HandleZoneChanged;
            if (sessionController != null)
                sessionController.SessionStateChanged -= HandleSessionStatus;
        }

        private void HandleZoneChanged(ZoneId _)
        {
            if (currentScreen == GameScreenId.Hub)
                RefreshHubOverlayState();
        }

        private void Start()
        {
            if (sessionController != null && sessionController.IsDedicatedServerMode)
            {
                BootDedicatedServerFlow();
                return;
            }

            ShowScreen(GameScreenId.Login);
            RefreshVersionLabel();
            UpdateSelectionLabel();
            if (usernameInput != null && string.IsNullOrEmpty(usernameInput.text) && !string.IsNullOrEmpty(NetworkSessionController.SavedUsername))
                usernameInput.text = NetworkSessionController.SavedUsername;
            if (serverAddressInput != null && string.IsNullOrEmpty(serverAddressInput.text) && !string.IsNullOrEmpty(NetworkSessionController.SavedLastServerAddress))
                serverAddressInput.text = NetworkSessionController.SavedLastServerAddress;
            RefreshLoginPanels();
            welcomeNotice?.TryAutoShowOnStartup(isDedicatedServer: false);
            if (NetworkSessionController.HasRememberedLogin)
                _ = TryRestoreRememberedAccountAndLoadAsync();
        }

        private void BootDedicatedServerFlow()
        {
            pendingClientJoin = false;
            SetActiveSafe(loginScreen, false);
            SetActiveSafe(characterSelectScreen, false);
            SetActiveSafe(hubScreen, false);
            SetActiveSafe(combatScreen, false);
            SetActiveSafe(rewardSummaryScreen, false);
            currentScreen = GameScreenId.Combat;

            ZoneId serverZone = sessionController.DedicatedServerZone;
            sessionController.StartDedicatedServer(sessionController.DedicatedServerPort);
            zoneRouter?.TravelToZone(serverZone);
            pvpController?.SetCurrentZone(serverZone);
        }

        private async System.Threading.Tasks.Task TryRestoreRememberedAccountAndLoadAsync()
        {
            if (sessionController == null || isSessionRequestInFlight)
                return;

            isSessionRequestInFlight = true;
            try
            {
                bool ok = await sessionController.TryAutoSignInRememberedAccountAsync();
                if (this == null || !ok)
                    return;

                await LoadAndApplyAccountProfileAsync();
            }
            finally
            {
                isSessionRequestInFlight = false;
            }
        }

        private async System.Threading.Tasks.Task LoadAndApplyAccountProfileAsync()
        {
            if (sessionController == null)
                return;

            HandleSessionStatus("Loading saved character progress...");
            PlayerSaveProfile profile = await AccountSaveRepository.LoadForAccountAsync(
                sessionController.AuthenticatedPlayerId,
                sessionController.AuthenticatedUsername);

            if (this == null)
                return;

            ApplyLoadedProfilePreview(profile);
            HandleSessionStatus(AccountSaveRepository.LastSaveStatus);
            RefreshLoginPanels();
        }

        private void Update()
        {
            if (pendingClientJoin)
            {
#if ELDORIA_NGO
                NetworkManager nm = NetworkManager.Singleton;
                if (nm != null && nm.IsConnectedClient &&
                    NetworkPlayerAvatar.LocalInstance != null &&
                    NetworkPlayerAvatar.LocalInstance.IsNetworkSpawned)
                {
                    pendingClientJoin = false;
                    ZoneId targetZone = pendingTargetZone;
                    if (pendingSyncZoneToHost)
                    {
                        pendingSyncZoneToHost = false;
                        NetworkPlayerAvatar[] avatars = FindObjectsByType<NetworkPlayerAvatar>(FindObjectsInactive.Exclude);
                        for (int i = 0; i < avatars.Length; i++)
                        {
                            NetworkPlayerAvatar av = avatars[i];
                            if (av != null && av.IsNetworkSpawned && av != NetworkPlayerAvatar.LocalInstance &&
                                av.NetworkOwnerClientId == NetworkManager.ServerClientId)
                            {
                                targetZone = av.CurrentZone;
                                break;
                            }
                        }
                    }

                    ApplySavedSelectionToAvatar();
                    awaitingOfficialServerFallback = false;
                    SetActiveSafe(dungeonConnectSubPanel, false);
                    SetActiveSafe(customServerModalPanel, false);
                    EnterZoneDirect(targetZone);
                    return;
                }

                pendingJoinTimeout -= Time.unscaledDeltaTime;
                if (nm == null || !nm.IsClient || pendingJoinTimeout <= 0f)
                {
                    bool wasRelay = sessionController != null && sessionController.IsUsingRelay;
                    bool shouldOfferCustomServerFallback = awaitingOfficialServerFallback;
                    awaitingOfficialServerFallback = false;
                    pendingClientJoin = false;
                    pendingSyncZoneToHost = false;
                    sessionController?.Shutdown();
                    if (currentScreen == GameScreenId.Hub || currentScreen == GameScreenId.Combat)
                        sessionController?.StartOfflineSandbox();

                    string failMsg = wasRelay
                        ? $"Relay connection timed out ({pendingJoinAddress})"
                        : $"Unable to reach server at {pendingJoinAddress}";
                    HandleSessionStatus(failMsg);
                    SetCharacterSelectStatus(failMsg);
                    SetDungeonConnectStatus(failMsg);
                    if (hubSubtitleLabel != null)
                        hubSubtitleLabel.text = failMsg.ToUpperInvariant();
                    NetworkPlayerAvatar.DispatchStatusBannerReceived(failMsg);

                    if (shouldOfferCustomServerFallback)
                    {
                        OpenCustomServerFallbackModal(
                            pendingOfficialFallbackZone,
                            $"Could not reach server at {pendingJoinAddress}. Enter your self-hosted IP & Port below, retry Official, or switch to Solo / P2P.");
                    }
                }
#else
                bool offerFallback = awaitingOfficialServerFallback;
                awaitingOfficialServerFallback = false;
                pendingClientJoin = false;
                HandleSessionStatus("Unable to connect");
                SetDungeonConnectStatus("Unable to connect");
                if (offerFallback)
                {
                    OpenCustomServerFallbackModal(
                        pendingOfficialFallbackZone,
                        "Unable to reach the default Official Server. Enter your self-hosted IP & Port below, or switch to Solo / P2P.");
                }
#endif
            }

            HandleHubToggleHotkey();
        }

        private void HandleHubToggleHotkey()
        {
            if (isTutorialSimulationActive)
                return;
            if (currentScreen != GameScreenId.Hub && currentScreen != GameScreenId.Combat)
                return;

            UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb == null || !kb.mKey.wasPressedThisFrame)
                return;

            if (IsTypingInInputField())
                return;

            if (cachedSettingsOverlay == null)
                cachedSettingsOverlay = FindFirstObjectByType<SettingsOverlayUI>(FindObjectsInactive.Include);
            if (cachedSettingsOverlay != null && cachedSettingsOverlay.IsOpen)
                return;

            if (ExternalModalBlockingCheck != null && ExternalModalBlockingCheck())
                return;

            ToggleHubOverlay();
        }

        private static bool IsTypingInInputField()
        {
            if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null)
                return false;

            return EventSystem.current.currentSelectedGameObject.TryGetComponent<InputField>(out var field) && field.isFocused;
        }

        public void ShowScreen(GameScreenId screen)
        {
            pendingClientJoin = false;
            currentScreen = screen;
            SetActiveSafe(loginScreen, screen == GameScreenId.Login);
            SetActiveSafe(characterSelectScreen, screen == GameScreenId.CharacterSelect);
            SetActiveSafe(hubScreen, screen == GameScreenId.Hub);
            SetActiveSafe(combatScreen, screen == GameScreenId.Combat || screen == GameScreenId.Hub);
            SetActiveSafe(rewardSummaryScreen, screen == GameScreenId.RewardSummary);

            if (screen != GameScreenId.Hub)
            {
                SetActiveSafe(dungeonConnectSubPanel, false);
                SetActiveSafe(customServerModalPanel, false);
            }

            if (screen == GameScreenId.Login)
            {
                RefreshLoginPanels();
            }
            else if (screen == GameScreenId.CharacterSelect)
            {
                pendingDeleteConfirmSlot = -1;
                showingCreateHeroPanel = AccountSaveRepository.Characters.Count == 0;
                SetCharacterSelectStatus(activeLaunchMode switch
                {
                    SessionLaunchMode.SelfHostP2PRelay => "Mode: Host Co-op (P2P / Unity Relay) — Select or create a hero.",
                    SessionLaunchMode.JoinP2PRelay => $"Mode: Join Room ({pendingSelfHostJoinTarget}) — Select or create a hero.",
                    SessionLaunchMode.OfflineSolo => "Mode: Play Solo (Offline) — Both Realms Unlocked.",
                    _ => string.Empty
                });
                RefreshCharacterSelectUI();
                UpdateSelectionLabel();
            }

            EnsureHubOverlaySiblingOrder();

            if (screen == GameScreenId.Hub)
            {
                if (zoneRouter != null && zoneRouter.CurrentZone != ZoneId.SanctuaryOfCinders)
                {
                    zoneRouter.TravelToZone(ZoneId.SanctuaryOfCinders);
                    pvpController?.SetCurrentZone(ZoneId.SanctuaryOfCinders);
                    ResolveAvatar()?.SetZoneAndPvP(ZoneId.SanctuaryOfCinders, false);
                }
                RefreshHubOverlayState();
            }
            else if (screen == GameScreenId.RewardSummary && rewardSummaryLabel != null)
            {
                NetworkPlayerAvatar activeAvatar = ResolveAvatar();
                if (activeAvatar != null)
                {
                    rewardSummaryLabel.text =
                        $"{activeAvatar.DisplayName}  ·  {FormatClassName(activeAvatar.ClassType)}\n" +
                        $"Unbanked Ember: {activeAvatar.UnbankedEmber}  ·  Ember Sparks: {activeAvatar.EmberSparks}";
                }
            }
        }

        public void CloseHubToWorld()
        {
            SetActiveSafe(dungeonConnectSubPanel, false);
            SetActiveSafe(customServerModalPanel, false);
            if (currentScreen == GameScreenId.Hub)
                ShowScreen(GameScreenId.Combat);
        }

        public void ToggleHubOverlay()
        {
            if (isTutorialSimulationActive)
                return;

            if (currentScreen == GameScreenId.Hub)
            {
                CloseHubToWorld();
                return;
            }

            if (currentScreen == GameScreenId.Combat)
            {
                pendingClientJoin = false;
                currentScreen = GameScreenId.Hub;
                SetActiveSafe(hubScreen, true);
                SetActiveSafe(combatScreen, true);
                SetActiveSafe(dungeonConnectSubPanel, false);
                SetActiveSafe(customServerModalPanel, false);
                EnsureHubOverlaySiblingOrder();
                RefreshHubOverlayState();
            }
        }

        private void EnsureHubOverlaySiblingOrder()
        {
            if (currentScreen == GameScreenId.Hub && hubScreen != null && combatScreen != null &&
                hubScreen.transform.parent == combatScreen.transform.parent &&
                hubScreen.transform.GetSiblingIndex() < combatScreen.transform.GetSiblingIndex())
            {
                hubScreen.transform.SetSiblingIndex(combatScreen.transform.GetSiblingIndex());
            }
        }

        private void RefreshHubOverlayState()
        {
            bool inSanctuary = zoneRouter == null || zoneRouter.CurrentZone == ZoneId.SanctuaryOfCinders;
            if (hubTitleLabel != null)
                hubTitleLabel.text = inSanctuary ? "SANCTUARY OF CINDERS" : "REALM MAP";
            if (hubSubtitleLabel != null)
            {
                hubSubtitleLabel.text = inSanctuary
                    ? "SELECT REALM"
                    : $"CURRENTLY IN {ZoneRouter.GetDisplayName(zoneRouter.CurrentZone).ToUpperInvariant()}";
            }

            if (changeHeroButton != null && changeHeroButton.gameObject.activeSelf)
                changeHeroButton.gameObject.SetActive(false);

            SetHubActionButtonState(ashfallResetButton, inSanctuary, "The Great Ashfall", "Ashfall (Hub Only)");

            UpdateOpenWorldCardTag(contestedFrontierButton, "OPEN MAP");
            UpdateOpenWorldCardTag(stormveilSanctumButton, "NINJA WORLD");

            bool isHosting = sessionController != null && sessionController.IsConnected &&
                             sessionController.IsServer && !sessionController.IsOfflineSandbox;
            if (hostIpBannerRoot != null)
                hostIpBannerRoot.SetActive(isHosting);
            if (isHosting)
            {
                cachedHostLanIp = sessionController.ActiveRoomCode;
                if (hostIpLabel != null)
                    hostIpLabel.text = $"ROOM CODE:  {cachedHostLanIp}";
                if (copyHostIpButtonLabel != null)
                    copyHostIpButtonLabel.text = "Copy";
            }
        }

        private void UpdateOpenWorldCardTag(Button cardButton, string suffix)
        {
            if (cardButton == null)
                return;

            cardButton.interactable = true;
            Transform tagTr = cardButton.transform.Find("Tag");
            if (tagTr == null || !tagTr.TryGetComponent(out Text tagTxt))
                return;

            if (sessionController != null && sessionController.IsP2POrRelaySession)
            {
                tagTxt.text = $"P2P / RELAY CO-OP · {suffix}";
                tagTxt.color = new Color(0.45f, 0.95f, 0.72f, 1f);
            }
            else if (sessionController != null && sessionController.AllowOfflineOpenMap)
            {
                tagTxt.text = $"SOLO OFFLINE OR P2P CO-OP · {suffix}";
                tagTxt.color = new Color(0.56f, 0.84f, 1f, 1f);
            }
            else
            {
                string ep = sessionController != null
                    ? $"{sessionController.OfficialServerAddress}:{sessionController.OfficialServerPort}"
                    : $"{NetworkSessionController.OfficialDedicatedAddress}:{NetworkSessionController.OfficialDedicatedPort}";
                tagTxt.text = $"DEDICATED SERVER · {ep}";
                tagTxt.color = new Color(0.56f, 0.84f, 1f, 1f);
            }
        }

        public void CopyHostIpToClipboard()
        {
            if (sessionController != null && sessionController.IsConnected && !sessionController.IsOfflineSandbox)
                cachedHostLanIp = sessionController.ActiveRoomCode;
            else if (string.IsNullOrEmpty(cachedHostLanIp))
                cachedHostLanIp = NetworkSessionController.GetLocalLanIPv4();
            GUIUtility.systemCopyBuffer = cachedHostLanIp;
            if (copyHostIpButtonLabel != null)
                copyHostIpButtonLabel.text = "Copied!";
        }

        private static void SetHubActionButtonState(Button btn, bool enabled, string enabledLabel, string disabledLabel)
        {
            if (btn == null)
                return;

            btn.interactable = enabled;
            Text lbl = btn.GetComponentInChildren<Text>(true);
            if (lbl != null)
            {
                lbl.text = enabled ? enabledLabel : disabledLabel;
                lbl.color = enabled
                    ? new Color(0.94f, 0.93f, 0.90f, 1f)
                    : new Color(0.68f, 0.71f, 0.77f, 0.45f);
            }
        }

        public void OnSanctuaryButtonClicked()
        {
            if (isTutorialSimulationActive)
            {
                ExitTutorialSimulationClicked();
                return;
            }

            if (currentScreen == GameScreenId.Hub)
            {
                CloseHubToWorld();
                return;
            }

            EnterZone(ZoneId.SanctuaryOfCinders);
        }

        public async void SignInAccountClicked()
        {
            await ExecuteAccountAuthAsync(isRegister: false);
        }

        public async void RegisterAccountClicked()
        {
            await ExecuteAccountAuthAsync(isRegister: true);
        }

        public void SignOutAccountClicked()
        {
            if (isSessionRequestInFlight)
                return;

            if (isTutorialSimulationActive)
            {
                isTutorialSimulationActive = false;
                TutorialSimulationExited?.Invoke();
            }
            else
            {
                BeforeDisconnectOrLogout?.Invoke();
            }

            CancelPendingClientJoin();
            cachedHostLanIp = string.Empty;
            showingSelfHostLoginPanel = false;
            showingCreateHeroPanel = false;
            pendingDeleteConfirmSlot = -1;
            SetActiveSafe(dungeonConnectSubPanel, false);
            SetActiveSafe(customServerModalPanel, false);
            sessionController?.SignOutAccount();
            if (passwordInput != null)
                passwordInput.text = string.Empty;
            ShowScreen(GameScreenId.Login);
            RefreshLoginPanels();
        }

        public void ExitGameClicked()
        {
            if (isTutorialSimulationActive)
            {
                isTutorialSimulationActive = false;
                TutorialSimulationExited?.Invoke();
            }
            else
            {
                BeforeDisconnectOrLogout?.Invoke();
            }

            CancelPendingClientJoin();
            cachedHostLanIp = string.Empty;
            showingSelfHostLoginPanel = false;
            showingCreateHeroPanel = false;
            pendingDeleteConfirmSlot = -1;
            SetActiveSafe(dungeonConnectSubPanel, false);
            SetActiveSafe(customServerModalPanel, false);
            sessionController?.Shutdown();

            if (QuitApplicationOverrideForTests != null)
            {
                QuitApplicationOverrideForTests.Invoke();
                return;
            }
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void StartTutorialSimulationClicked()
        {
            if (isSessionRequestInFlight)
                return;

            CancelPendingClientJoin();
            FindFirstObjectByType<TutorialOverlayUI>(FindObjectsInactive.Include)?.Close();
            SetActiveSafe(dungeonConnectSubPanel, false);
            SetActiveSafe(customServerModalPanel, false);
            showingSelfHostLoginPanel = false;
            isTutorialSimulationActive = true;
            activeLaunchMode = SessionLaunchMode.OfflineSolo;

            sessionController?.StartOfflineSandbox();
            zoneRouter?.TravelToZone(ZoneId.SanctuaryOfCinders);
            pvpController?.SetCurrentZone(ZoneId.SanctuaryOfCinders);
            ShowScreen(GameScreenId.Combat);
            TutorialSimulationStarted?.Invoke();
        }

        public void ExitTutorialSimulationClicked()
        {
            if (!isTutorialSimulationActive)
            {
                ReturnToLoginDisconnected();
                return;
            }

            isTutorialSimulationActive = false;
            TutorialSimulationExited?.Invoke();
            CancelPendingClientJoin();
            cachedHostLanIp = string.Empty;
            pendingSyncZoneToHost = false;
            showingSelfHostLoginPanel = false;
            showingCreateHeroPanel = false;
            pendingDeleteConfirmSlot = -1;
            SetActiveSafe(dungeonConnectSubPanel, false);
            SetActiveSafe(customServerModalPanel, false);
            sessionController?.Shutdown();
            ShowScreen(GameScreenId.Login);
            RefreshLoginPanels();
        }

        private async System.Threading.Tasks.Task ExecuteAccountAuthAsync(bool isRegister)
        {
            if (isSessionRequestInFlight)
                return;

            if (sessionController == null)
            {
                HandleSessionStatus("Session controller unavailable.");
                return;
            }

            string user = usernameInput != null ? usernameInput.text : string.Empty;
            string pass = passwordInput != null ? passwordInput.text : string.Empty;

            isSessionRequestInFlight = true;
            try
            {
                var result = isRegister
                    ? await sessionController.RegisterWithAccountAsync(user, pass)
                    : await sessionController.SignInWithAccountAsync(user, pass);

                if (this == null || !result.success)
                    return;

                await LoadAndApplyAccountProfileAsync();
            }
            finally
            {
                isSessionRequestInFlight = false;
            }
        }

        private void ApplyLoadedProfilePreview(PlayerSaveProfile profile)
        {
            if (profile != null)
            {
                string resolvedName = !string.IsNullOrWhiteSpace(profile.DisplayName)
                    ? profile.DisplayName
                    : profile.Username;

                if (playerNameInput != null && !string.IsNullOrWhiteSpace(resolvedName))
                    playerNameInput.text = resolvedName;

                if (profile.HasSavedCharacter)
                {
                    if (Enum.IsDefined(typeof(CharacterClassType), profile.ClassType))
                        pendingClass = (CharacterClassType)profile.ClassType;
                    if (Enum.IsDefined(typeof(FactionType), profile.Faction))
                        pendingFaction = (FactionType)profile.Faction;
                }
            }
            else if (playerNameInput != null && sessionController != null && !string.IsNullOrWhiteSpace(sessionController.AuthenticatedUsername))
            {
                playerNameInput.text = sessionController.AuthenticatedUsername;
            }

            if (currentScreen == GameScreenId.CharacterSelect)
                RefreshCharacterSelectUI();
            UpdateSelectionLabel();
        }

        private void RefreshLoginPanels()
        {
            if (accountAuthPanel == null || roomConnectPanel == null)
                return;

            bool signedIn = sessionController != null && sessionController.IsAccountSignedIn;
            if (!signedIn)
                showingSelfHostLoginPanel = false;

            SetActiveSafe(accountAuthPanel, !signedIn);
            SetActiveSafe(roomConnectPanel, signedIn);
            SetActiveSafe(mainPlaySubPanel, signedIn && !showingSelfHostLoginPanel);
            SetActiveSafe(selfHostSubPanel, signedIn && showingSelfHostLoginPanel);

            if (signedIn && accountSummaryLabel != null)
            {
                int count = AccountSaveRepository.Characters.Count;
                string userLabel = !string.IsNullOrWhiteSpace(sessionController.AuthenticatedUsername)
                    ? sessionController.AuthenticatedUsername
                    : "Account";
                accountSummaryLabel.text = $"{userLabel}  ·  {count}/{AccountSaveRepository.MaxCharacterSlots} Heroes Saved";
            }
        }

        public void OnPlayFromLoginClicked()
        {
            if (isSessionRequestInFlight)
                return;

            CancelPendingClientJoin();
            if (sessionController == null || !sessionController.IsAccountSignedIn)
            {
                HandleSessionStatus("Please sign in first.");
                return;
            }

            showingSelfHostLoginPanel = false;
            activeLaunchMode = SessionLaunchMode.OfficialServer;
            sessionController.SetAllowOfflineOpenMap(false);
            ShowScreen(GameScreenId.CharacterSelect);
        }

        public void OnOpenSelfHostMenuClicked()
        {
            if (isSessionRequestInFlight)
                return;

            if (sessionController == null || !sessionController.IsAccountSignedIn)
            {
                HandleSessionStatus("Please sign in first.");
                return;
            }

            showingSelfHostLoginPanel = true;
            if (selfHostAddressInput != null && string.IsNullOrWhiteSpace(selfHostAddressInput.text) &&
                !string.IsNullOrEmpty(NetworkSessionController.SavedLastServerAddress))
            {
                selfHostAddressInput.text = NetworkSessionController.SavedLastServerAddress;
            }
            RefreshLoginPanels();
            HandleSessionStatus("Choose Solo Offline, Host Co-op (Unity Relay / LAN), or Join a Room.");
        }

        public void OnBackFromSelfHostMenuClicked()
        {
            if (isSessionRequestInFlight)
                return;

            showingSelfHostLoginPanel = false;
            RefreshLoginPanels();
            HandleSessionStatus(string.Empty);
        }

        public void OnSelfHostPlaySoloClicked()
        {
            if (isSessionRequestInFlight)
                return;

            CancelPendingClientJoin();
            if (sessionController == null || !sessionController.IsAccountSignedIn)
            {
                HandleSessionStatus("Please sign in first.");
                return;
            }

            showingSelfHostLoginPanel = false;
            activeLaunchMode = SessionLaunchMode.OfflineSolo;
            sessionController.SetAllowOfflineOpenMap(true);
            ShowScreen(GameScreenId.CharacterSelect);
        }

        public void OnSelfHostHostP2PClicked()
        {
            if (isSessionRequestInFlight)
                return;

            CancelPendingClientJoin();
            if (sessionController == null || !sessionController.IsAccountSignedIn)
            {
                HandleSessionStatus("Please sign in first.");
                return;
            }

            showingSelfHostLoginPanel = false;
            activeLaunchMode = SessionLaunchMode.SelfHostP2PRelay;
            sessionController.SetAllowOfflineOpenMap(true);
            ShowScreen(GameScreenId.CharacterSelect);
        }

        public void OnSelfHostJoinP2PClicked()
        {
            if (isSessionRequestInFlight)
                return;

            if (sessionController == null || !sessionController.IsAccountSignedIn)
            {
                HandleSessionStatus("Please sign in first.");
                return;
            }

            string raw = selfHostAddressInput != null ? selfHostAddressInput.text.Trim() : string.Empty;
            if (string.IsNullOrWhiteSpace(raw))
            {
                HandleSessionStatus("Enter a 6-char Relay Code or Host IP first.");
                if (selfHostAddressInput != null)
                    selfHostAddressInput.ActivateInputField();
                return;
            }

            CancelPendingClientJoin();
            pendingSelfHostJoinTarget = raw;
            showingSelfHostLoginPanel = false;
            activeLaunchMode = SessionLaunchMode.JoinP2PRelay;
            sessionController.SetAllowOfflineOpenMap(true);
            ShowScreen(GameScreenId.CharacterSelect);
        }

        public void SelectCharacterSlotClicked(int slotIndex)
        {
            if (isSessionRequestInFlight)
                return;

            pendingDeleteConfirmSlot = -1;
            IReadOnlyList<PlayerSaveProfile> list = AccountSaveRepository.Characters;
            if (slotIndex < list.Count)
            {
                AccountSaveRepository.SelectCharacter(slotIndex);
                ApplyLoadedProfilePreview(AccountSaveRepository.ActiveProfile);
                RefreshCharacterSelectUI();
            }
            else if (list.Count < AccountSaveRepository.MaxCharacterSlots)
            {
                OpenCreateHeroPanelClicked();
            }
        }

        public void OpenCreateHeroPanelClicked()
        {
            if (AccountSaveRepository.Characters.Count >= AccountSaveRepository.MaxCharacterSlots)
            {
                SetCharacterSelectStatus($"Maximum {AccountSaveRepository.MaxCharacterSlots} characters reached. Delete a hero first.");
                return;
            }

            pendingDeleteConfirmSlot = -1;
            showingCreateHeroPanel = true;
            if (playerNameInput != null && sessionController != null && !string.IsNullOrWhiteSpace(sessionController.AuthenticatedUsername))
            {
                int nextNum = AccountSaveRepository.Characters.Count + 1;
                playerNameInput.text = nextNum == 1
                    ? sessionController.AuthenticatedUsername
                    : $"{sessionController.AuthenticatedUsername}_{nextNum}";
            }
            RefreshCharacterSelectUI();
            UpdateSelectionLabel();
        }

        public void CancelCreateHeroClicked()
        {
            if (AccountSaveRepository.Characters.Count == 0)
            {
                ReturnToLoginDisconnected();
                return;
            }

            showingCreateHeroPanel = false;
            pendingDeleteConfirmSlot = -1;
            RefreshCharacterSelectUI();
        }

        public void RequestDeleteCharacterSlotClicked(int slotIndex)
        {
            if (isSessionRequestInFlight)
                return;

            if (slotIndex < 0 || slotIndex >= AccountSaveRepository.Characters.Count)
                return;

            pendingDeleteConfirmSlot = slotIndex;
            RefreshCharacterSelectUI();
        }

        public void CancelDeleteCharacterSlotClicked()
        {
            pendingDeleteConfirmSlot = -1;
            RefreshCharacterSelectUI();
        }

        public async void ConfirmDeleteCharacterSlotClicked(int slotIndex)
        {
            if (isSessionRequestInFlight)
                return;

            if (slotIndex < 0 || slotIndex >= AccountSaveRepository.Characters.Count)
                return;

            isSessionRequestInFlight = true;
            try
            {
                string removedName = AccountSaveRepository.Characters[slotIndex].DisplayName;
                bool ok = await AccountSaveRepository.DeleteCharacterAsync(slotIndex);
                if (this == null)
                    return;

                pendingDeleteConfirmSlot = -1;
                if (ok)
                {
                    SetCharacterSelectStatus($"Deleted {removedName}.");
                    showingCreateHeroPanel = AccountSaveRepository.Characters.Count == 0;
                    ApplyLoadedProfilePreview(AccountSaveRepository.ActiveProfile);
                }
                RefreshCharacterSelectUI();
            }
            finally
            {
                isSessionRequestInFlight = false;
            }
        }

        public async void ConfirmCreateCharacterAndEnterSanctuaryClicked()
        {
            if (isSessionRequestInFlight)
                return;

            if (!HasValidPlayerName())
            {
                SetCharacterSelectStatus("Please enter a character name.");
                return;
            }

            if (AccountSaveRepository.Characters.Count >= AccountSaveRepository.MaxCharacterSlots)
            {
                SetCharacterSelectStatus($"Maximum {AccountSaveRepository.MaxCharacterSlots} characters reached.");
                showingCreateHeroPanel = false;
                RefreshCharacterSelectUI();
                return;
            }

            string chosenName = playerNameInput != null && !string.IsNullOrWhiteSpace(playerNameInput.text)
                ? playerNameInput.text.Trim()
                : (sessionController != null && !string.IsNullOrWhiteSpace(sessionController.AuthenticatedUsername)
                    ? sessionController.AuthenticatedUsername
                    : "Ashborn");

            isSessionRequestInFlight = true;
            try
            {
                PlayerSaveProfile created = await AccountSaveRepository.CreateCharacterAsync(chosenName, pendingClass, pendingFaction);
                if (this == null)
                    return;

                if (created == null)
                {
                    SetCharacterSelectStatus(AccountSaveRepository.LastSaveStatus);
                    return;
                }

                showingCreateHeroPanel = false;
                await ExecuteLaunchAfterHeroSelectedAsync();
            }
            finally
            {
                isSessionRequestInFlight = false;
            }
        }

        public async void EnterSanctuaryWithSelectedHeroClicked()
        {
            if (isSessionRequestInFlight)
                return;

            if (AccountSaveRepository.ActiveProfile == null || !AccountSaveRepository.ActiveProfile.HasSavedCharacter)
            {
                SetCharacterSelectStatus("Select or create a hero first.");
                return;
            }

            isSessionRequestInFlight = true;
            try
            {
                await ExecuteLaunchAfterHeroSelectedAsync();
            }
            finally
            {
                isSessionRequestInFlight = false;
            }
        }

        private async System.Threading.Tasks.Task ExecuteLaunchAfterHeroSelectedAsync()
        {
            CancelPendingClientJoin();

            switch (activeLaunchMode)
            {
                case SessionLaunchMode.OfflineSolo:
                    sessionController?.SetAllowOfflineOpenMap(true);
                    ApplySavedSelectionToAvatar();
                    sessionController?.StartOfflineSandbox();
                    EnterZoneDirect(ZoneId.SanctuaryOfCinders);
                    break;

                case SessionLaunchMode.SelfHostP2PRelay:
                    sessionController?.SetAllowOfflineOpenMap(true);
                    SetCharacterSelectStatus("Starting Unity Relay Co-op host...");
                    if (sessionController != null)
                    {
                        bool ok = await sessionController.StartRelayHostAsync(
                            NetworkSessionController.DefaultAddress,
                            NetworkSessionController.DefaultPort);
                        if (this == null)
                            return;
                        if (!ok)
                        {
                            SetCharacterSelectStatus("Failed to start P2P / Relay host.");
                            return;
                        }
                        cachedHostLanIp = sessionController.ActiveRoomCode;
                    }
                    ApplySavedSelectionToAvatar();
                    EnterZoneDirect(ZoneId.SanctuaryOfCinders);
                    if (!string.IsNullOrEmpty(cachedHostLanIp))
                        NetworkPlayerAvatar.DispatchStatusBannerReceived($"Hosting Co-op · Room Code: {cachedHostLanIp} (Press [M] to Copy)");
                    break;

                case SessionLaunchMode.JoinP2PRelay:
                    if (sessionController == null)
                    {
                        SetCharacterSelectStatus("Session controller unavailable.");
                        return;
                    }
                    sessionController.SetAllowOfflineOpenMap(true);
                    SetCharacterSelectStatus($"Joining room ({pendingSelfHostJoinTarget})...");
                    bool started = await sessionController.JoinSmartAsync(
                        pendingSelfHostJoinTarget,
                        NetworkSessionController.DefaultPort);
                    if (this == null)
                        return;
                    if (!started)
                    {
                        SetCharacterSelectStatus("Unable to connect to room. Check Code / Host IP.");
                        return;
                    }
                    pendingTargetZone = ZoneId.SanctuaryOfCinders;
                    pendingSyncZoneToHost = true;
                    pendingClientJoin = true;
                    pendingJoinAddress = NetworkSessionController.IsLikelyIpAddress(pendingSelfHostJoinTarget)
                        ? pendingSelfHostJoinTarget
                        : NetworkSessionController.NormalizeJoinCode(pendingSelfHostJoinTarget);
                    pendingJoinTimeout = sessionController.IsUsingRelay ? 10.0f : 5.0f;
                    break;

                default:
                    sessionController?.SetAllowOfflineOpenMap(false);
                    ApplySavedSelectionToAvatar();
                    sessionController?.StartOfflineSandbox();
                    EnterZoneDirect(ZoneId.SanctuaryOfCinders);
                    break;
            }
        }

        private void RefreshCharacterSelectUI()
        {
            IReadOnlyList<PlayerSaveProfile> chars = AccountSaveRepository.Characters;
            int selectedIdx = AccountSaveRepository.SelectedCharacterIndex;

            bool showCreate = showingCreateHeroPanel || chars.Count == 0;
            SetActiveSafe(characterRosterSubPanel, !showCreate);
            SetActiveSafe(characterCreateSubPanel, showCreate);

            if (rosterCountLabel != null)
                rosterCountLabel.text = $"{chars.Count} / {AccountSaveRepository.MaxCharacterSlots} Characters";

            if (openCreateHeroButton != null)
                openCreateHeroButton.interactable = chars.Count < AccountSaveRepository.MaxCharacterSlots;

            if (enterSanctuaryButton != null)
                enterSanctuaryButton.interactable = selectedIdx >= 0 && selectedIdx < chars.Count;

            if (cancelCreateHeroLabel != null)
                cancelCreateHeroLabel.text = chars.Count > 0 ? "Back to Roster" : "Back to Title";
            if (cancelCreateHeroButton != null)
                cancelCreateHeroButton.interactable = true;

            int slotCount = slotCards != null ? slotCards.Length : 0;
            for (int i = 0; i < slotCount; i++)
            {
                bool occupied = i < chars.Count;
                bool isSelected = occupied && i == selectedIdx;
                bool confirmingDelete = occupied && pendingDeleteConfirmSlot == i;

                if (slotCardOutlines != null && i < slotCardOutlines.Length && slotCardOutlines[i] != null)
                {
                    slotCardOutlines[i].effectColor = isSelected
                        ? new Color(0.92f, 0.72f, 0.28f, 1f)
                        : (occupied ? new Color(0.55f, 0.43f, 0.22f, 0.9f) : new Color(0.28f, 0.30f, 0.36f, 0.65f));
                    slotCardOutlines[i].effectDistance = isSelected ? new Vector2(2.4f, -2.4f) : new Vector2(1.2f, -1.2f);
                }

                if (slotCardBackgrounds != null && i < slotCardBackgrounds.Length && slotCardBackgrounds[i] != null)
                {
                    slotCardBackgrounds[i].color = isSelected
                        ? new Color(0.15f, 0.12f, 0.09f, 0.98f)
                        : (occupied ? new Color(0.08f, 0.09f, 0.13f, 0.96f) : new Color(0.05f, 0.06f, 0.08f, 0.78f));
                }

                if (occupied)
                {
                    PlayerSaveProfile p = chars[i];
                    CharacterClassType cls = Enum.IsDefined(typeof(CharacterClassType), p.ClassType)
                        ? (CharacterClassType)p.ClassType
                        : CharacterClassType.AshWarden;
                    FactionType fac = Enum.IsDefined(typeof(FactionType), p.Faction)
                        ? (FactionType)p.Faction
                        : FactionType.AshesOrder;

                    if (slotNameLabels != null && i < slotNameLabels.Length && slotNameLabels[i] != null)
                        slotNameLabels[i].text = string.IsNullOrWhiteSpace(p.DisplayName) ? "Ashborn" : p.DisplayName;

                    if (slotDetailsLabels != null && i < slotDetailsLabels.Length && slotDetailsLabels[i] != null)
                    {
                        slotDetailsLabels[i].text =
                            $"Lv.{Mathf.Max(1, p.Level)} {FormatClassName(cls)}\n" +
                            $"{FormatFactionName(fac)}\n" +
                            $"Shards: {p.AshShards}  |  Ember: {p.UnstableEmber}\n" +
                            $"Sparks: {p.EmberSparks}";
                    }

                    if (slotPortraitImages != null && i < slotPortraitImages.Length && slotPortraitImages[i] != null)
                    {
                        Sprite portrait = ResolvePortraitForClass(cls);
                        slotPortraitImages[i].sprite = portrait;
                        slotPortraitImages[i].enabled = portrait != null;
                    }
                }
                else
                {
                    if (slotNameLabels != null && i < slotNameLabels.Length && slotNameLabels[i] != null)
                        slotNameLabels[i].text = $"+ EMPTY SLOT {i + 1}";

                    if (slotDetailsLabels != null && i < slotDetailsLabels.Length && slotDetailsLabels[i] != null)
                        slotDetailsLabels[i].text = "Click to create a new hero\nfor this account.";

                    if (slotPortraitImages != null && i < slotPortraitImages.Length && slotPortraitImages[i] != null)
                        slotPortraitImages[i].enabled = false;
                }

                if (slotDeleteButtons != null && i < slotDeleteButtons.Length && slotDeleteButtons[i] != null)
                    slotDeleteButtons[i].gameObject.SetActive(occupied && !confirmingDelete);

                if (slotDeleteConfirmGroups != null && i < slotDeleteConfirmGroups.Length && slotDeleteConfirmGroups[i] != null)
                    slotDeleteConfirmGroups[i].SetActive(occupied && confirmingDelete);
            }
        }

        private Sprite ResolvePortraitForClass(CharacterClassType cls)
        {
            if (classPortraitSprites == null || classPortraitSprites.Length < 3)
                return null;
            switch (cls)
            {
                case CharacterClassType.FlameWeaver: return classPortraitSprites[1];
                case CharacterClassType.Hellblade:
                case CharacterClassType.DuskReaver:
                case CharacterClassType.PyrePhantom: return classPortraitSprites[2];
                default: return classPortraitSprites[0];
            }
        }

        private void SetCharacterSelectStatus(string msg)
        {
            if (characterSelectStatusLabel != null)
                characterSelectStatusLabel.text = msg ?? string.Empty;
        }

        private void SetDungeonConnectStatus(string msg)
        {
            if (dungeonConnectStatusLabel != null)
                dungeonConnectStatusLabel.text = msg ?? string.Empty;
        }

        public void RequestEnterForgottenCryptFromHub()
        {
            if (isSessionRequestInFlight)
                return;

            CancelPendingClientJoin();
            if (sessionController != null && (sessionController.IsP2POrRelaySession || sessionController.IsConnectedToCustomDedicatedServer))
            {
                ApplySavedSelectionToAvatar();
                SetActiveSafe(dungeonConnectSubPanel, false);
                SetActiveSafe(customServerModalPanel, false);
                EnterZoneDirect(ZoneId.ForgottenCrypt);
                return;
            }

            OpenRealmConnectModal(
                ZoneId.ForgottenCrypt,
                "FORGOTTEN CRYPT — SELECT MODE",
                "Choose Play Solo (Offline) or Host / Join a P2P / Relay Co-op Dungeon.");
        }

        public void RequestEnterStormveilSanctumFromHub()
        {
            RequestEnterOnlineOpenWorldRealmFromHub(ZoneId.StormveilSanctum);
        }

        private void OpenRealmConnectModal(ZoneId realmZone, string titleText, string promptText)
        {
            pendingModalRealmZone = realmZone;
            if (currentScreen != GameScreenId.Hub)
            {
                currentScreen = GameScreenId.Hub;
                SetActiveSafe(hubScreen, true);
                SetActiveSafe(combatScreen, true);
                EnsureHubOverlaySiblingOrder();
                RefreshHubOverlayState();
            }

            if (dungeonConnectTitleLabel != null)
                dungeonConnectTitleLabel.text = titleText;
            SetDungeonConnectStatus(promptText);
            SetActiveSafe(dungeonConnectSubPanel, true);
        }

        public void CancelDungeonConnectClicked()
        {
            CancelPendingClientJoin();
            SetActiveSafe(dungeonConnectSubPanel, false);
            ShowScreen(GameScreenId.Combat);
        }

        public async void StartDungeonHostP2PClicked()
        {
            if (isSessionRequestInFlight)
                return;

            isSessionRequestInFlight = true;
            CancelPendingClientJoin();
            ZoneId targetZone = pendingModalRealmZone;
            SetDungeonConnectStatus("Starting Unity Relay Co-op host...");
            try
            {
                if (sessionController != null)
                {
                    if (NetworkSessionController.IsOnlineOpenWorldZone(targetZone))
                        sessionController.SetAllowOfflineOpenMap(true);

                    bool ok = await sessionController.StartRelayHostAsync(NetworkSessionController.DefaultAddress, NetworkSessionController.DefaultPort);
                    if (this == null || !ok)
                    {
                        SetDungeonConnectStatus("Failed to start P2P host.");
                        return;
                    }
                    cachedHostLanIp = sessionController.ActiveRoomCode;
                }

                ApplySavedSelectionToAvatar();
                SetActiveSafe(dungeonConnectSubPanel, false);
                EnterZoneDirect(targetZone);
            }
            finally
            {
                isSessionRequestInFlight = false;
            }
        }

        public async void JoinDungeonP2PClicked()
        {
            if (isSessionRequestInFlight)
                return;

            string rawInput = dungeonJoinInput != null ? dungeonJoinInput.text.Trim() : string.Empty;
            if (string.IsNullOrWhiteSpace(rawInput))
            {
                SetDungeonConnectStatus("Enter a 6-char Room Code or Host IP first.");
                return;
            }

            isSessionRequestInFlight = true;
            CancelPendingClientJoin();
            ZoneId targetZone = pendingModalRealmZone;
            SetDungeonConnectStatus($"Joining P2P Realm ({rawInput})...");
            try
            {
                if (sessionController == null)
                {
                    SetDungeonConnectStatus("Session controller unavailable.");
                    return;
                }

                if (NetworkSessionController.IsOnlineOpenWorldZone(targetZone))
                    sessionController.SetAllowOfflineOpenMap(true);

                bool started = await sessionController.JoinSmartAsync(rawInput, NetworkSessionController.DefaultPort);
                if (this == null)
                    return;

                if (!started)
                {
                    SetDungeonConnectStatus("Unable to start P2P join.");
                    return;
                }

                pendingTargetZone = targetZone;
                pendingSyncZoneToHost = false;
                pendingClientJoin = true;
                pendingJoinAddress = NetworkSessionController.IsLikelyIpAddress(rawInput)
                    ? rawInput
                    : NetworkSessionController.NormalizeJoinCode(rawInput);
                pendingJoinTimeout = sessionController.IsUsingRelay ? 10.0f : 5.0f;
            }
            finally
            {
                isSessionRequestInFlight = false;
            }
        }

        public void PlayDungeonSoloClicked()
        {
            if (isSessionRequestInFlight)
                return;

            CancelPendingClientJoin();
            ZoneId targetZone = pendingModalRealmZone;
            if (NetworkSessionController.IsOnlineOpenWorldZone(targetZone))
                sessionController?.SetAllowOfflineOpenMap(true);
            sessionController?.StartOfflineSandbox();
            ApplySavedSelectionToAvatar();
            SetActiveSafe(dungeonConnectSubPanel, false);
            EnterZoneDirect(targetZone);
        }

        public void RequestEnterContestedFrontierFromHub()
        {
            RequestEnterOnlineOpenWorldRealmFromHub(ZoneId.ContestedFrontier);
        }

        private void RequestEnterOnlineOpenWorldRealmFromHub(ZoneId targetZone)
        {
            if (isSessionRequestInFlight)
                return;

            CancelPendingClientJoin();

            if (sessionController != null && (sessionController.IsP2POrRelaySession || sessionController.IsConnectedToCustomDedicatedServer))
            {
                ApplySavedSelectionToAvatar();
                SetActiveSafe(dungeonConnectSubPanel, false);
                SetActiveSafe(customServerModalPanel, false);
                EnterZoneDirect(targetZone);
                return;
            }

            if (sessionController != null && sessionController.AllowOfflineOpenMap)
            {
                SetActiveSafe(customServerModalPanel, false);
                string realmTitle = ZoneRouter.GetDisplayName(targetZone).ToUpperInvariant();
                OpenRealmConnectModal(
                    targetZone,
                    $"{realmTitle} — SELECT MODE",
                    $"Choose Play Solo (Offline) or Host / Join a P2P / Relay {ZoneRouter.GetDisplayName(targetZone)} realm.");
                return;
            }

            SetActiveSafe(dungeonConnectSubPanel, false);
            SetActiveSafe(customServerModalPanel, false);

            if (sessionController == null)
            {
                if (hubSubtitleLabel != null)
                    hubSubtitleLabel.text = "SESSION CONTROLLER UNAVAILABLE";
                return;
            }

            // Already connected to Official Dedicated Server -> enter realm immediately
            if (sessionController.IsConnectedToOfficialDedicatedServer)
            {
                ApplySavedSelectionToAvatar();
                EnterZoneDirect(targetZone);
                return;
            }

            string zoneLabel = ZoneRouter.GetDisplayName(targetZone);
            if (hubSubtitleLabel != null)
                hubSubtitleLabel.text = $"CONNECTING TO DEDICATED SERVER ({sessionController.OfficialServerAddress}:{sessionController.OfficialServerPort})...";
            NetworkPlayerAvatar.DispatchStatusBannerReceived(
                $"Connecting to {zoneLabel} Server ({sessionController.OfficialServerAddress}:{sessionController.OfficialServerPort})...");

            pendingOfficialFallbackZone = targetZone;
            awaitingOfficialServerFallback = true;

            if (!sessionController.ConnectToOfficialDedicatedServer())
            {
                awaitingOfficialServerFallback = false;
                sessionController.StartOfflineSandbox();
                string err = $"Default server ({sessionController.OfficialServerAddress}:{sessionController.OfficialServerPort}) is offline. Enter your self-hosted Server IP & Port below, or switch to Solo / P2P.";
                if (hubSubtitleLabel != null)
                    hubSubtitleLabel.text = "DEFAULT SERVER OFFLINE — ENTER CUSTOM SERVER IP";
                NetworkPlayerAvatar.DispatchStatusBannerReceived(err);
                OpenCustomServerFallbackModal(targetZone, err);
                return;
            }

            pendingTargetZone = targetZone;
            pendingSyncZoneToHost = false;
            pendingClientJoin = true;
            pendingJoinAddress = $"{sessionController.OfficialServerAddress}:{sessionController.OfficialServerPort}";
            pendingJoinTimeout = 6.0f;
        }

        public void OpenCustomServerFromHubClicked()
        {
            CancelPendingClientJoin();
            OpenCustomServerFallbackModal(
                ZoneId.ContestedFrontier,
                "Enter your self-hosted dedicated Server IP & Port below, or switch to Solo / P2P.");
        }

        public void OpenCustomServerFallbackModal(ZoneId targetZone, string statusMessage)
        {
            pendingOfficialFallbackZone = targetZone;
            if (currentScreen != GameScreenId.Hub)
            {
                currentScreen = GameScreenId.Hub;
                SetActiveSafe(hubScreen, true);
                SetActiveSafe(combatScreen, true);
                EnsureHubOverlaySiblingOrder();
                RefreshHubOverlayState();
            }

            SetActiveSafe(dungeonConnectSubPanel, false);

            if (customServerTitleLabel != null)
                customServerTitleLabel.text = $"{ZoneRouter.GetDisplayName(targetZone).ToUpperInvariant()} — CUSTOM SERVER IP";
            if (customServerIpInput != null && string.IsNullOrWhiteSpace(customServerIpInput.text))
                customServerIpInput.text = NetworkSessionController.SavedCustomServerIp;
            if (customServerPortInput != null && string.IsNullOrWhiteSpace(customServerPortInput.text))
                customServerPortInput.text = NetworkSessionController.SavedCustomServerPort.ToString();
            SetCustomServerStatus(statusMessage);
            SetActiveSafe(customServerModalPanel, true);
        }

        public void FillLocalhostCustomServerClicked()
        {
            if (customServerIpInput != null)
                customServerIpInput.text = NetworkSessionController.DefaultAddress;
            if (customServerPortInput != null)
                customServerPortInput.text = NetworkSessionController.DefaultPort.ToString();
            SetCustomServerStatus($"Filled localhost ({NetworkSessionController.DefaultAddress}:{NetworkSessionController.DefaultPort}). Click Connect to join.");
        }

        public void ConnectCustomServerClicked()
        {
            if (isSessionRequestInFlight)
                return;

            CancelPendingClientJoin();

            string rawIp = customServerIpInput != null ? customServerIpInput.text.Trim() : string.Empty;
            if (string.IsNullOrWhiteSpace(rawIp))
            {
                SetCustomServerStatus("Please enter a valid Server IP or hostname (e.g. 127.0.0.1).");
                return;
            }

            ushort port = NetworkSessionController.DefaultPort;
            if (customServerPortInput != null && !string.IsNullOrWhiteSpace(customServerPortInput.text))
            {
                if (!ushort.TryParse(customServerPortInput.text.Trim(), out ushort parsedPort) || parsedPort == 0)
                {
                    SetCustomServerStatus("Invalid port. Enter a number between 1 and 65535 (default: 7777).");
                    return;
                }
                port = parsedPort;
            }

            if (sessionController == null)
            {
                SetCustomServerStatus("Session controller unavailable.");
                return;
            }

            if (!NetworkSessionController.IsOnlineOpenWorldZone(pendingOfficialFallbackZone))
                pendingOfficialFallbackZone = ZoneId.ContestedFrontier;
            awaitingOfficialServerFallback = true;

            if (!sessionController.ConnectToCustomDedicatedServer(rawIp, port))
            {
                awaitingOfficialServerFallback = false;
                SetCustomServerStatus($"Unable to initiate connection to {rawIp}:{port}. Verify the server is running and check the address.");
                return;
            }

            pendingTargetZone = pendingOfficialFallbackZone;
            pendingSyncZoneToHost = false;
            pendingClientJoin = true;
            pendingJoinAddress = $"{sessionController.CurrentAddress}:{sessionController.CurrentPort}";
            pendingJoinTimeout = 6.0f;
            SetCustomServerStatus($"Connecting to {pendingJoinAddress}...");
        }

        public void RetryOfficialServerClicked()
        {
            SetActiveSafe(customServerModalPanel, false);
            ZoneId target = NetworkSessionController.IsOnlineOpenWorldZone(pendingOfficialFallbackZone)
                ? pendingOfficialFallbackZone
                : ZoneId.ContestedFrontier;
            RequestEnterOnlineOpenWorldRealmFromHub(target);
        }

        public void SwitchToSoloOrP2PFromFallbackClicked()
        {
            CancelPendingClientJoin();
            awaitingOfficialServerFallback = false;
            SetActiveSafe(customServerModalPanel, false);
            sessionController?.SetAllowOfflineOpenMap(true);
            OpenRealmConnectModal(
                pendingOfficialFallbackZone,
                $"{ZoneRouter.GetDisplayName(pendingOfficialFallbackZone).ToUpperInvariant()} — SELECT MODE",
                "Choose Play Solo (Offline) or Host / Join a P2P / Relay Open Map.");
        }

        public void CloseCustomServerFallbackClicked()
        {
            CancelPendingClientJoin();
            awaitingOfficialServerFallback = false;
            SetActiveSafe(customServerModalPanel, false);
        }

        private void SetCustomServerStatus(string msg)
        {
            if (customServerStatusLabel != null)
                customServerStatusLabel.text = msg ?? string.Empty;
        }

        private void CancelPendingClientJoin()
        {
            pendingSyncZoneToHost = false;
            awaitingOfficialServerFallback = false;
            if (!pendingClientJoin)
                return;

            pendingClientJoin = false;
            sessionController?.Shutdown();
        }

        public void SelectClass(int classIndex)
        {
            if (Enum.IsDefined(typeof(CharacterClassType), classIndex))
            {
                CharacterClassType chosen = (CharacterClassType)classIndex;
                if (chosen == CharacterClassType.Hellblade)
                {
                    SetCharacterSelectStatus("Hellblade is a Fusion Class — reach Lv.15+ on Ash-Warden or Flame-Weaver and visit Archon Soryu in Sanctuary!");
                    return;
                }
                pendingClass = chosen;
            }
            UpdateSelectionLabel();
        }

        public void SelectFaction(int factionIndex)
        {
            if (Enum.IsDefined(typeof(FactionType), factionIndex))
                pendingFaction = (FactionType)factionIndex;
            UpdateSelectionLabel();
        }

        public void ConfirmCharacterAndEnterHub()
        {
            ConfirmCreateCharacterAndEnterSanctuaryClicked();
        }

        private void ApplySavedSelectionToAvatar()
        {
            PlayerSaveProfile profile = AccountSaveRepository.ActiveProfile;
            if (profile == null || !profile.HasSavedCharacter)
                return;

            string chosenName = !string.IsNullOrWhiteSpace(profile.DisplayName)
                ? profile.DisplayName
                : (!string.IsNullOrWhiteSpace(profile.Username) ? profile.Username : "Ashborn");
            CharacterClassType cls = Enum.IsDefined(typeof(CharacterClassType), profile.ClassType)
                ? (CharacterClassType)profile.ClassType
                : pendingClass;
            FactionType fac = Enum.IsDefined(typeof(FactionType), profile.Faction)
                ? (FactionType)profile.Faction
                : pendingFaction;

            pendingClass = cls;
            pendingFaction = fac;

            NetworkPlayerAvatar activeAvatar = ResolveAvatar();
            if (activeAvatar != null)
                activeAvatar.ApplyLocalSelection(chosenName, cls, fac);
        }

        public void EnterZoneByIndex(int zoneIndex)
        {
            if (Enum.IsDefined(typeof(ZoneId), zoneIndex))
                EnterZone((ZoneId)zoneIndex);
        }

        public void ShowScreenByIndex(int screenIndex)
        {
            if (Enum.IsDefined(typeof(GameScreenId), screenIndex))
                ShowScreen((GameScreenId)screenIndex);
        }

        public void EnterZone(ZoneId zone)
        {
            if (zone == ZoneId.ForgottenCrypt)
            {
                RequestEnterForgottenCryptFromHub();
                return;
            }

            if (NetworkSessionController.IsOnlineOpenWorldZone(zone))
            {
                RequestEnterOnlineOpenWorldRealmFromHub(zone);
                return;
            }

            EnterZoneDirect(zone);
        }

        private void EnterZoneDirect(ZoneId zone)
        {
            zoneRouter?.TravelToZone(zone);
            pvpController?.SetCurrentZone(zone);
            NetworkPlayerAvatar activeAvatar = ResolveAvatar();
            if (activeAvatar != null)
                activeAvatar.SetZoneAndPvP(zone, pvpController != null && pvpController.IsPvPEnabled);

            ShowScreen(GameScreenId.Combat);
        }

        private NetworkPlayerAvatar ResolveAvatar()
        {
            if (NetworkPlayerAvatar.LocalInstance != null && NetworkPlayerAvatar.LocalInstance.IsNetworkSpawned)
                return NetworkPlayerAvatar.LocalInstance;
            return playerAvatar;
        }

        public void ReturnToLoginDisconnected()
        {
            if (isTutorialSimulationActive)
            {
                ExitTutorialSimulationClicked();
                return;
            }

            BeforeDisconnectOrLogout?.Invoke();
            cachedHostLanIp = string.Empty;
            pendingClientJoin = false;
            pendingSyncZoneToHost = false;
            showingSelfHostLoginPanel = false;
            showingCreateHeroPanel = false;
            pendingDeleteConfirmSlot = -1;
            SetActiveSafe(dungeonConnectSubPanel, false);
            SetActiveSafe(customServerModalPanel, false);
            sessionController?.Shutdown();
            ShowScreen(GameScreenId.Login);
            RefreshLoginPanels();
        }

        private bool HasValidPlayerName()
        {
            if (playerNameInput == null)
                return true;

            if (!string.IsNullOrWhiteSpace(playerNameInput.text))
                return true;

            if (sessionController != null && !string.IsNullOrWhiteSpace(sessionController.AuthenticatedUsername))
            {
                playerNameInput.text = sessionController.AuthenticatedUsername;
                return true;
            }

            HandleSessionStatus("Please enter your character name");
            playerNameInput.ActivateInputField();
            return false;
        }

        private string ReadAddress()
        {
            return serverAddressInput != null && !string.IsNullOrWhiteSpace(serverAddressInput.text)
                ? serverAddressInput.text.Trim()
                : NetworkSessionController.DefaultAddress;
        }

        private void HandleSessionStatus(string status)
        {
            if (sessionStatusLabel != null)
                sessionStatusLabel.text = status;
        }

        private void UpdateSelectionLabel()
        {
            if (selectionSummaryLabel != null)
                selectionSummaryLabel.text = $"{FormatClassName(pendingClass)}  ·  {FormatFactionName(pendingFaction)}";

            RefreshCardGroup(
                classCardOutlines, classCardBackgrounds, classCardIds, (int)pendingClass,
                new Color(0.92f, 0.72f, 0.28f, 1f), new Color(0.45f, 0.35f, 0.18f, 0.85f),
                new Color(0.14f, 0.12f, 0.10f, 0.98f), new Color(0.08f, 0.09f, 0.13f, 0.96f));

            RefreshCardGroup(
                factionCardOutlines, factionCardBackgrounds, factionCardIds, (int)pendingFaction,
                new Color(0.92f, 0.72f, 0.28f, 1f), new Color(0.45f, 0.35f, 0.18f, 0.85f),
                new Color(0.13f, 0.12f, 0.13f, 0.98f), new Color(0.08f, 0.09f, 0.13f, 0.96f));
        }

        private static void RefreshCardGroup(
            Outline[] outlines,
            Image[] backgrounds,
            int[] ids,
            int activeId,
            Color activeBorder,
            Color idleBorder,
            Color activeBg,
            Color idleBg)
        {
            if (ids == null)
                return;

            for (int i = 0; i < ids.Length; i++)
            {
                bool selected = ids[i] == activeId;
                if (outlines != null && i < outlines.Length && outlines[i] != null)
                {
                    outlines[i].effectColor = selected ? activeBorder : idleBorder;
                    outlines[i].effectDistance = selected ? new Vector2(2.2f, -2.2f) : new Vector2(1.2f, -1.2f);
                }
                if (backgrounds != null && i < backgrounds.Length && backgrounds[i] != null)
                {
                    backgrounds[i].color = selected ? activeBg : idleBg;
                }
            }
        }

        internal static string FormatClassName(CharacterClassType classType) => classType switch
        {
            CharacterClassType.AshWarden => "Ash-Warden",
            CharacterClassType.FlameWeaver => "Flame-Weaver",
            CharacterClassType.ShadowStalker => "Shadow-Stalker",
            CharacterClassType.Hellblade => "Hellblade",
            CharacterClassType.DuskReaver => "Dusk-Reaver",
            CharacterClassType.PyrePhantom => "Pyre-Phantom",
            _ => classType.ToString()
        };

        internal static string FormatFactionName(FactionType faction) => faction switch
        {
            FactionType.AshesOrder => "Ashes Order",
            FactionType.EmberVanguard => "Ember Vanguard",
            _ => faction.ToString()
        };

        private static void SetActiveSafe(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active)
                go.SetActive(active);
        }

        private static void EnsureLiveUiInputModule()
        {
            EventSystem es = EventSystem.current != null ? EventSystem.current : FindFirstObjectByType<EventSystem>();
            if (es == null)
            {
                var esGo = new GameObject("EventSystem");
                es = esGo.AddComponent<EventSystem>();
            }

            if (!es.TryGetComponent(out InputSystemUIInputModule uiModule))
                uiModule = es.gameObject.AddComponent<InputSystemUIInputModule>();

            // Rebind fresh runtime DefaultInputActions so serialized PackageCache fileIDs never block clicks.
            uiModule.enabled = false;
            uiModule.UnassignActions();
            uiModule.AssignDefaultActions();
            uiModule.enabled = true;
        }
    }
}
