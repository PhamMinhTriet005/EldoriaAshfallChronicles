using System;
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
    /// <summary>
    /// Coordinates the 5-Screen Flow (GDD Figure 6.2): Login -> CharacterSelect -> Hub -> Combat -> RewardSummary.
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

        [Header("Account Auth UI (Optional)")]
        [SerializeField] private GameObject accountAuthPanel;
        [SerializeField] private GameObject roomConnectPanel;
        [SerializeField] private GameObject modeChoiceSubPanel;
        [SerializeField] private GameObject selfHostedSubPanel;
        [SerializeField] private InputField usernameInput;
        [SerializeField] private InputField passwordInput;
        [SerializeField] private Text accountSummaryLabel;

        [Header("Selection Card Highlights (Optional)")]
        [SerializeField] private Outline[] classCardOutlines;
        [SerializeField] private Image[] classCardBackgrounds;
        [SerializeField] private int[] classCardIds;
        [SerializeField] private Outline[] factionCardOutlines;
        [SerializeField] private Image[] factionCardBackgrounds;
        [SerializeField] private int[] factionCardIds;

        [Header("Hub Action Restrictions (Optional)")]
        [SerializeField] private Button changeHeroButton;
        [SerializeField] private Button ashfallResetButton;
        [SerializeField] private Button contestedFrontierButton;
        [SerializeField] private Text hubTitleLabel;
        [SerializeField] private Text hubSubtitleLabel;
        [SerializeField] private GameObject hostIpBannerRoot;
        [SerializeField] private Text hostIpLabel;
        [SerializeField] private Text copyHostIpButtonLabel;

        private CharacterClassType pendingClass = CharacterClassType.AshWarden;
        private FactionType pendingFaction = FactionType.AshesOrder;
        private GameScreenId currentScreen = GameScreenId.Login;
        private bool pendingClientJoin;
        private bool isSessionRequestInFlight;
        private bool showingSelfHostedPanel;
        private float pendingJoinTimeout;
        private string pendingJoinAddress = string.Empty;
        private string cachedHostLanIp = string.Empty;
        private SettingsOverlayUI cachedSettingsOverlay;

        public Func<bool> ExternalModalBlockingCheck { get; set; }

        public GameScreenId CurrentScreen => currentScreen;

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

        public void ConfigureModeSplitUi(GameObject modeChoicePanel, GameObject selfHostedPanel)
        {
            modeChoiceSubPanel = modeChoicePanel;
            selfHostedSubPanel = selfHostedPanel;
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
            Button contestedFrontier = null)
        {
            changeHeroButton = changeHero;
            ashfallResetButton = ashfallReset;
            hubTitleLabel = titleLabel;
            hubSubtitleLabel = subtitleLabel;
            if (contestedFrontier != null)
                contestedFrontierButton = contestedFrontier;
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
            UpdateSelectionLabel();
            if (usernameInput != null && string.IsNullOrEmpty(usernameInput.text) && !string.IsNullOrEmpty(NetworkSessionController.SavedUsername))
                usernameInput.text = NetworkSessionController.SavedUsername;
            if (serverAddressInput != null && string.IsNullOrEmpty(serverAddressInput.text) && !string.IsNullOrEmpty(NetworkSessionController.SavedLastServerAddress))
                serverAddressInput.text = NetworkSessionController.SavedLastServerAddress;
            RefreshLoginPanels();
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
                if (currentScreen != GameScreenId.Login)
                {
                    pendingClientJoin = false;
                }
                else
                {
#if ELDORIA_NGO
                    NetworkManager nm = NetworkManager.Singleton;
                    if (nm != null && nm.IsConnectedClient)
                    {
                        pendingClientJoin = false;
                        if (AccountSaveRepository.HasSavedCharacter)
                        {
                            ApplySavedSelectionToAvatar();
                            ShowScreen(GameScreenId.Hub);
                        }
                        else
                        {
                            ShowScreen(GameScreenId.CharacterSelect);
                        }
                        return;
                    }

                    pendingJoinTimeout -= Time.unscaledDeltaTime;
                    if (nm == null || !nm.IsClient || pendingJoinTimeout <= 0f)
                    {
                        bool wasRelay = sessionController != null && sessionController.IsUsingRelay;
                        pendingClientJoin = false;
                        sessionController?.Shutdown();
                        HandleSessionStatus(wasRelay
                            ? $"Relay connection timed out ({pendingJoinAddress})"
                            : $"No server found at {pendingJoinAddress}");
                    }
#else
                    pendingClientJoin = false;
                    HandleSessionStatus("Unable to connect");
#endif
                }
            }

            HandleHubToggleHotkey();
        }

        private void HandleHubToggleHotkey()
        {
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

            if (screen == GameScreenId.Login)
                RefreshLoginPanels();
            else if (screen == GameScreenId.CharacterSelect)
                UpdateSelectionLabel();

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
            if (currentScreen == GameScreenId.Hub)
                ShowScreen(GameScreenId.Combat);
        }

        public void ToggleHubOverlay()
        {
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

            SetHubActionButtonState(changeHeroButton, inSanctuary, "Change Hero", "Change Hero (Hub Only)");
            SetHubActionButtonState(ashfallResetButton, inSanctuary, "The Great Ashfall", "Ashfall (Hub Only)");

            bool canOpenFrontier = sessionController == null || sessionController.CanEnterZone(ZoneId.ContestedFrontier);
            if (contestedFrontierButton != null)
            {
                contestedFrontierButton.interactable = canOpenFrontier;
                Transform tagTr = contestedFrontierButton.transform.Find("Tag");
                if (tagTr != null && tagTr.TryGetComponent(out Text tagTxt))
                {
                    tagTxt.text = canOpenFrontier ? "WORLD BOSS · FACTION PVP" : "SERVER ONLY · HOST OR JOIN";
                    tagTxt.color = canOpenFrontier
                        ? new Color(0.56f, 0.84f, 1f, 1f)
                        : new Color(0.85f, 0.52f, 0.45f, 0.9f);
                }
            }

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

            cachedHostLanIp = string.Empty;
            showingSelfHostedPanel = false;
            sessionController?.SignOutAccount();
            if (passwordInput != null)
                passwordInput.text = string.Empty;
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
            if (profile == null)
                return;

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
                UpdateSelectionLabel();
            }
        }

        private void RefreshLoginPanels()
        {
            if (accountAuthPanel == null || roomConnectPanel == null)
                return;

            bool signedIn = sessionController != null && sessionController.IsAccountSignedIn;
            SetActiveSafe(accountAuthPanel, !signedIn);
            SetActiveSafe(roomConnectPanel, signedIn);

            if (signedIn && modeChoiceSubPanel != null && selfHostedSubPanel != null)
            {
                SetActiveSafe(modeChoiceSubPanel, !showingSelfHostedPanel);
                SetActiveSafe(selfHostedSubPanel, showingSelfHostedPanel);
            }

            if (signedIn && accountSummaryLabel != null)
            {
                PlayerSaveProfile profile = AccountSaveRepository.ActiveProfile;
                string userLabel = !string.IsNullOrWhiteSpace(sessionController.AuthenticatedUsername)
                    ? sessionController.AuthenticatedUsername
                    : "Account";
                if (profile != null && profile.HasSavedCharacter)
                {
                    CharacterClassType cls = Enum.IsDefined(typeof(CharacterClassType), profile.ClassType)
                        ? (CharacterClassType)profile.ClassType
                        : CharacterClassType.AshWarden;
                    accountSummaryLabel.text = $"{userLabel}  ·  Lv.{Mathf.Max(1, profile.Level)} {FormatClassName(cls)}";
                }
                else
                {
                    accountSummaryLabel.text = $"{userLabel}  ·  New Hero";
                }
            }
        }

        public void OpenSelfHostedModeClicked()
        {
            CancelPendingClientJoin();
            showingSelfHostedPanel = true;
            HandleSessionStatus(string.Empty);
            RefreshLoginPanels();
        }

        public void BackToModeChoiceClicked()
        {
            CancelPendingClientJoin();
            showingSelfHostedPanel = false;
            HandleSessionStatus(string.Empty);
            RefreshLoginPanels();
        }

        public void JoinOfficialOnlineClicked()
        {
            if (isSessionRequestInFlight)
                return;

            CancelPendingClientJoin();
            if (!HasValidPlayerName())
                return;

            if (sessionController == null)
            {
                HandleSessionStatus("Unable to connect");
                return;
            }

            if (!sessionController.ConnectToOfficialDedicatedServer())
            {
                HandleSessionStatus($"Unable to connect to {sessionController.OfficialServerAddress}:{sessionController.OfficialServerPort}");
                return;
            }

            pendingClientJoin = true;
            pendingJoinAddress = $"{sessionController.OfficialServerAddress}:{sessionController.OfficialServerPort}";
            pendingJoinTimeout = 5.5f;
        }

        private void CancelPendingClientJoin()
        {
            if (!pendingClientJoin)
                return;

            pendingClientJoin = false;
            sessionController?.Shutdown();
        }

        public async void StartHostAndProceed()
        {
            if (isSessionRequestInFlight)
                return;

            isSessionRequestInFlight = true;
            CancelPendingClientJoin();
            try
            {
                if (!HasValidPlayerName())
                    return;

                string address = ReadAddress();
                if (sessionController != null)
                {
                    bool ok = await sessionController.StartRelayHostAsync(address, NetworkSessionController.DefaultPort);
                    if (this == null || !ok)
                        return;
                    cachedHostLanIp = sessionController.ActiveRoomCode;
                }

                if (this != null)
                {
                    if (AccountSaveRepository.HasSavedCharacter)
                    {
                        ApplySavedSelectionToAvatar();
                        ShowScreen(GameScreenId.Hub);
                    }
                    else
                    {
                        ShowScreen(GameScreenId.CharacterSelect);
                    }
                }
            }
            finally
            {
                isSessionRequestInFlight = false;
            }
        }

        public async void JoinClientAndProceed()
        {
            if (isSessionRequestInFlight)
                return;

            isSessionRequestInFlight = true;
            CancelPendingClientJoin();
            try
            {
                if (!HasValidPlayerName())
                    return;

                string rawInput = serverAddressInput != null ? serverAddressInput.text.Trim() : string.Empty;
                if (sessionController == null)
                {
                    HandleSessionStatus("Unable to connect");
                    return;
                }

                string target = string.IsNullOrWhiteSpace(rawInput)
                    ? $"{sessionController.OfficialServerAddress}:{sessionController.OfficialServerPort}"
                    : rawInput;

                bool started = await sessionController.JoinSmartAsync(target, NetworkSessionController.DefaultPort);
                if (this == null)
                    return;

                if (!started)
                {
                    if (sessionStatusLabel != null && string.IsNullOrEmpty(sessionStatusLabel.text))
                        HandleSessionStatus("Unable to connect");
                    return;
                }

                pendingClientJoin = true;
                pendingJoinAddress = NetworkSessionController.IsLikelyIpAddress(target)
                    ? target
                    : NetworkSessionController.NormalizeJoinCode(target);
                pendingJoinTimeout = sessionController.IsUsingRelay ? 10.0f : 4.5f;
            }
            finally
            {
                isSessionRequestInFlight = false;
            }
        }

        public void StartOfflineAndProceed()
        {
            if (isSessionRequestInFlight)
                return;

            CancelPendingClientJoin();
            if (!HasValidPlayerName())
                return;

            sessionController?.StartOfflineSandbox();
            if (AccountSaveRepository.HasSavedCharacter)
            {
                ApplySavedSelectionToAvatar();
                ShowScreen(GameScreenId.Hub);
            }
            else
            {
                ShowScreen(GameScreenId.CharacterSelect);
            }
        }

        public void SelectClass(int classIndex)
        {
            if (Enum.IsDefined(typeof(CharacterClassType), classIndex))
                pendingClass = (CharacterClassType)classIndex;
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
            string chosenName = playerNameInput != null && !string.IsNullOrWhiteSpace(playerNameInput.text)
                ? playerNameInput.text.Trim()
                : (sessionController != null && !string.IsNullOrWhiteSpace(sessionController.AuthenticatedUsername)
                    ? sessionController.AuthenticatedUsername
                    : "Ashborn");

            NetworkPlayerAvatar activeAvatar = ResolveAvatar();
            if (activeAvatar != null)
                activeAvatar.ApplyLocalSelection(chosenName, pendingClass, pendingFaction);

            if (AccountSaveRepository.ActiveProfile != null)
            {
                AccountSaveRepository.ActiveProfile.DisplayName = chosenName;
                AccountSaveRepository.ActiveProfile.ClassType = (int)pendingClass;
                AccountSaveRepository.ActiveProfile.Faction = (int)pendingFaction;
                if (pendingClass == CharacterClassType.Hellblade && AccountSaveRepository.ActiveProfile.Level < 15)
                {
                    AccountSaveRepository.ActiveProfile.Level = 15;
                    AccountSaveRepository.ActiveProfile.CurrentXp = 0;
                }
                AccountSaveRepository.ActiveProfile.HasSavedCharacter = true;
                _ = AccountSaveRepository.SaveProfileAsync(AccountSaveRepository.ActiveProfile);
            }

            ShowScreen(GameScreenId.Hub);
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
            if (zone == ZoneId.ForgottenCrypt && sessionController != null && sessionController.IsConnectedToOfficialDedicatedServer)
            {
                sessionController.StartOfflineSandbox();
            }

            if (sessionController != null && !sessionController.CanEnterZone(zone))
            {
                if (hubSubtitleLabel != null)
                    hubSubtitleLabel.text = "OPEN MAP REQUIRES AN ONLINE SERVER (HOST OR JOIN)";
                RefreshHubOverlayState();
                return;
            }

            zoneRouter?.TravelToZone(zone);
            pvpController?.SetCurrentZone(zone);
            NetworkPlayerAvatar activeAvatar = ResolveAvatar();
            if (activeAvatar != null)
                activeAvatar.SetZoneAndPvP(zone, pvpController != null && pvpController.IsPvPEnabled);

            if (zone == ZoneId.SanctuaryOfCinders)
                ShowScreen(GameScreenId.Hub);
            else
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
            cachedHostLanIp = string.Empty;
            pendingClientJoin = false;
            showingSelfHostedPanel = false;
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
