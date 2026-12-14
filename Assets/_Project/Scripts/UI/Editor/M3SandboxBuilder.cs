using Eldoria.Audio;
using Eldoria.Network;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ELDORIA_NGO
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
#endif

namespace Eldoria.UI.Editor
{
    /// <summary>
    /// One-click Editor builder constructing Sandbox_M3_NetUI.unity and M3_SandboxSystem.prefab.
    /// </summary>
    public static class M3SandboxBuilder
    {
        private const string ScenePath = "Assets/Scenes/Sandboxes/Sandbox_M3_NetUI.unity";
        private const string PrefabPath = "Assets/_Project/Prefabs/UI_Network/M3_SandboxSystem.prefab";
        private const string AvatarPrefabPath = "Assets/_Project/Prefabs/UI_Network/M3_PlayerAvatar.prefab";
        private const string ServerRelayPrefabPath = "Assets/_Project/Prefabs/UI_Network/M3_ServerWorldRelay.prefab";

        private static readonly Color BgDark = new Color(0.03f, 0.035f, 0.055f, 1f);
        private static readonly Color PanelCard = new Color(0.07f, 0.08f, 0.12f, 0.99f);
        private static readonly Color BtnPrimary = new Color(0.70f, 0.26f, 0.12f, 1f);
        private static readonly Color BtnSecondary = new Color(0.14f, 0.16f, 0.22f, 1f);
        private static readonly Color BtnPlaySolo = new Color(0.16f, 0.42f, 0.26f, 1f);
        private static readonly Color TextLight = new Color(0.94f, 0.93f, 0.90f, 1f);
        private static readonly Color TextMuted = new Color(0.68f, 0.71f, 0.77f, 1f);
        private static readonly Color AccentGold = new Color(0.90f, 0.71f, 0.30f, 1f);
        private static readonly Color BronzeTrim = new Color(0.66f, 0.49f, 0.22f, 1f);
        private static readonly Color GoldTrim = new Color(0.86f, 0.67f, 0.30f, 1f);

        [MenuItem("Eldoria/M3/Build Sandbox_M3_NetUI")]
        public static void BuildSandboxScene()
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            DestroyIfPresent("M3_SandboxRoot");
            DestroyIfPresent("M3_NetworkRoot");
            DestroyIfPresent("M3_NetworkManager");
            DestroyIfPresent("M3_ChatRelay");
            DestroyIfPresent("M3_PlayerAvatar");

            EnsureEventSystem();
            if (Camera.main != null)
                Camera.main.backgroundColor = new Color(0.08f, 0.07f, 0.10f, 1f);

            Font font = ResolveFont();
            Font boldFont = ResolveBoldFont(font);
            Sprite uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            if (uiSprite == null)
                uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");

            // Top-level NGO objects (NetworkManager and scene NetworkObjects must NOT be nested under another root)
            GameObject netManagerGo = new GameObject("M3_NetworkManager");
#if ELDORIA_NGO
            NetworkManager netMgr = netManagerGo.AddComponent<NetworkManager>();
            UnityTransport transport = netManagerGo.AddComponent<UnityTransport>();
            netMgr.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                EnableSceneManagement = false
            };

            GameObject playerAvatarPrefab = BuildAndRegisterPlayerAvatarPrefab(netMgr);
            if (playerAvatarPrefab != null)
                netMgr.NetworkConfig.PlayerPrefab = playerAvatarPrefab;
            GameObject serverRelayPrefab = BuildAndRegisterServerRelayPrefab(netMgr);
#endif

            GameObject chatRelayGo = new GameObject("M3_ChatRelay");
            var chat = chatRelayGo.AddComponent<MultiChannelChatManager>();

            // Scene fallback avatar (kept without NetworkObject so NGO only spawns PlayerPrefab per connected client)
            GameObject avatarGo = new GameObject("M3_PlayerAvatar");
            var avatar = avatarGo.AddComponent<NetworkPlayerAvatar>();
            var chatBubble = avatarGo.AddComponent<FloatingChatBubble>();

            GameObject root = new GameObject("M3_SandboxRoot");

            // 1. Network Services Root
            GameObject netRoot = CreateChild(root, "M3_NetworkRoot");
            var session = netRoot.AddComponent<NetworkSessionController>();
            var party = netRoot.AddComponent<OptionalPartyManager>();
            var pvp = netRoot.AddComponent<PvPFlagController>();
            var zoneRouter = netRoot.AddComponent<ZoneRouter>();
#if ELDORIA_NGO
            if (serverRelayPrefab != null)
                session.ConfigureServerRelayPrefab(serverRelayPrefab);
#endif

            // 2. Audio Root
            GameObject audioRoot = CreateChild(root, "M3_AudioRoot");
            var audioMix = audioRoot.AddComponent<AudioMixManager>();
            AudioSource bgmSrc = CreateChild(audioRoot, "BGM_Source").AddComponent<AudioSource>();
            bgmSrc.playOnAwake = false;
            bgmSrc.loop = true;
            AudioSource sfxSrc = CreateChild(audioRoot, "SFX_Source").AddComponent<AudioSource>();
            sfxSrc.playOnAwake = false;
            AudioSource bossSrc = CreateChild(audioRoot, "BossAlert_Source").AddComponent<AudioSource>();
            bossSrc.playOnAwake = false;
            audioMix.ConfigureSources(bgmSrc, sfxSrc, bossSrc);
            WireAudioClips(audioMix);

            // 3. Managers Root
            GameObject mgrRoot = CreateChild(root, "M3_ManagersRoot");
            var settingsMgr = mgrRoot.AddComponent<SettingsManager>();
            settingsMgr.Configure(audioMix, pvp);
            var seasonMgr = mgrRoot.AddComponent<SeasonalResetManager>();
            var screenFlow = mgrRoot.AddComponent<ScreenFlowController>();
            var hudCtrl = mgrRoot.AddComponent<CombatHudController>();
            var settingsOverlay = mgrRoot.AddComponent<SettingsOverlayUI>();
            var creditsOverlay = mgrRoot.AddComponent<CreditsOverlayUI>();
            var tutorialOverlay = mgrRoot.AddComponent<TutorialOverlayUI>();
            var welcomeNoticeOverlay = mgrRoot.AddComponent<WelcomeNoticeOverlayUI>();
            var seasonOverlay = mgrRoot.AddComponent<SeasonalResetPanelUI>();
            var demoDriver = mgrRoot.AddComponent<M3SandboxDemoDriver>();

            // 4. Canvas
            GameObject canvasGo = CreateChild(root, "M3_Canvas");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = false;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            // 5 Screens
            GameObject loginScreen = BuildLoginScreen(
                canvasGo, font, boldFont, screenFlow, settingsOverlay, creditsOverlay, tutorialOverlay, welcomeNoticeOverlay,
                out Text sessionStatus,
                out GameObject authPanel, out GameObject roomPanel,
                out GameObject mainPlaySubPanel, out GameObject selfHostSubPanel,
                out InputField userInput, out InputField passInput, out InputField selfHostAddressInput,
                out Text accountSummary);
            GameObject selectScreen = BuildSelectScreen(
                canvasGo, font, boldFont, screenFlow,
                out InputField createNameInput, out Text selectSummary);
            GameObject hubScreen = BuildHubScreen(canvasGo, font, boldFont, screenFlow, settingsOverlay, seasonOverlay);
            GameObject combatScreen = BuildCombatScreen(
                canvasGo, font, boldFont, uiSprite, screenFlow, hudCtrl, settingsOverlay, seasonOverlay,
                demoDriver, zoneRouter, pvp, chat, settingsMgr, avatar, party, chatBubble, audioMix);
            GameObject rewardScreen = BuildRewardScreen(canvasGo, font, boldFont, screenFlow, out Text rewardLabel);

            screenFlow.Configure(
                loginScreen, selectScreen, hubScreen, combatScreen, rewardScreen,
                session, avatar, zoneRouter, pvp, createNameInput, null, sessionStatus, selectSummary, rewardLabel);
            screenFlow.ConfigureAccountAuthUi(authPanel, roomPanel, userInput, passInput, accountSummary);
            screenFlow.ConfigureSelfHostLoginUi(mainPlaySubPanel, selfHostSubPanel, selfHostAddressInput);

            // Overlays (always on top, inactive at rest)
            hubScreen.transform.SetSiblingIndex(combatScreen.transform.GetSiblingIndex());
            BuildSettingsOverlay(canvasGo, font, boldFont, uiSprite, settingsOverlay, settingsMgr, screenFlow, tutorialOverlay);
            BuildSeasonalOverlay(canvasGo, font, boldFont, seasonOverlay, seasonMgr, avatar);
            BuildCreditsOverlay(canvasGo, font, boldFont, creditsOverlay);
            BuildTutorialOverlay(canvasGo, font, boldFont, ResolveSolidWhiteSprite(), tutorialOverlay, screenFlow);
            BuildWelcomeNoticeOverlay(canvasGo, font, boldFont, ResolveSolidWhiteSprite(), welcomeNoticeOverlay);
            screenFlow.ConfigureWelcomeNotice(welcomeNoticeOverlay);

            // Persistent Bottom-Right Game Version Watermark
            string ver = string.IsNullOrWhiteSpace(UnityEditor.PlayerSettings.bundleVersion) ? "0.0.0" : UnityEditor.PlayerSettings.bundleVersion;
            Text versionLabel = CreateLabel(canvasGo, "Lbl_GameVersion", $"Eldoria: Ashfall Chronicles · v{ver}", 12, new Color(0.84f, 0.86f, 0.90f, 0.88f), font, Vector2.zero, new Vector2(320f, 22f));
            RectTransform verRt = versionLabel.GetComponent<RectTransform>();
            verRt.anchorMin = new Vector2(1f, 0f);
            verRt.anchorMax = new Vector2(1f, 0f);
            verRt.pivot = new Vector2(1f, 0f);
            verRt.anchoredPosition = new Vector2(-14f, 10f);
            verRt.sizeDelta = new Vector2(320f, 22f);
            versionLabel.alignment = TextAnchor.MiddleRight;
            versionLabel.raycastTarget = false;
            Shadow verShadow = versionLabel.gameObject.AddComponent<Shadow>();
            verShadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
            verShadow.effectDistance = new Vector2(1f, -1f);
            screenFlow.ConfigureVersionLabel(versionLabel);

            selectScreen.SetActive(false);
            hubScreen.SetActive(false);
            combatScreen.SetActive(false);
            rewardScreen.SetActive(false);

            // Save Prefab & Scene
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            Debug.Log("[M3SandboxBuilder] Built Sandbox_M3_NetUI.unity and M3_SandboxSystem.prefab cleanly.");
        }

        private static GameObject BuildLoginScreen(
            GameObject canvas, Font font, Font boldFont, ScreenFlowController flow,
            SettingsOverlayUI settings, CreditsOverlayUI credits, TutorialOverlayUI tutorial,
            WelcomeNoticeOverlayUI welcomeNotice,
            out Text statusLabel,
            out GameObject authPanel, out GameObject roomPanel,
            out GameObject mainPlaySubPanel, out GameObject selfHostSubPanel,
            out InputField userInput, out InputField passInput, out InputField selfHostAddressInput,
            out Text accountSummaryLabel)
        {
            Sprite logoSprite = EnsureAndLoadUiSprite("Assets/_Project/Art/UI/Eldoria_Logo.png", pointFilter: true);
            Sprite backdropSprite = EnsureAndLoadUiSprite("Assets/_Project/Art/UI/Eldoria_Login_Backdrop.png", pointFilter: true);
            bool hasLogo = logoSprite != null;

            GameObject panel = CreatePanel(canvas, "Screen_Login", BgDark, null);

            // Animated Ashfall Twilight Pixel-Art Backdrop behind LoginCard
            GameObject backdropGo = new GameObject("LoginBackdrop", typeof(RectTransform), typeof(Image), typeof(LoginBackdropAnimator));
            backdropGo.transform.SetParent(panel.transform, false);
            RectTransform bdRt = backdropGo.GetComponent<RectTransform>();
            bdRt.anchorMin = Vector2.zero;
            bdRt.anchorMax = Vector2.one;
            bdRt.offsetMin = Vector2.zero;
            bdRt.offsetMax = Vector2.zero;
            Image bdImg = backdropGo.GetComponent<Image>();
            bdImg.sprite = backdropSprite;
            bdImg.color = backdropSprite != null ? new Color(0.92f, 0.90f, 0.94f, 1f) : new Color(0.06f, 0.05f, 0.08f, 1f);
            bdImg.type = Image.Type.Simple;
            bdImg.preserveAspect = false;
            bdImg.raycastTarget = false;

            GameObject card = CreateAnchoredBox(panel, "LoginCard", new Vector2(680f, hasLogo ? 710f : 620f), new Color(0.08f, 0.09f, 0.13f, 0.94f), null);
            AddFrameOutline(card, GoldTrim, 1.8f);

            Button noticeBtn = CreateButton(card, "Btn_Notice", "Notice", BtnSecondary, boldFont, null, new Vector2(282f, hasLogo ? 324f : 278f), new Vector2(88f, 26f));
            Text noticeBtnTxt = noticeBtn.GetComponentInChildren<Text>();
            if (noticeBtnTxt != null) noticeBtnTxt.fontSize = 11;
            AddFrameOutline(noticeBtn.gameObject, BronzeTrim, 1f);
            UnityEventTools.AddVoidPersistentListener(noticeBtn.onClick, welcomeNotice.Open);

            float panelsCenterY;
            float statusY;
            if (hasLogo)
            {
                GameObject logoFrame = CreateRectPanel(card, "LogoBanner", new Color(0.06f, 0.07f, 0.09f, 1f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 222f), new Vector2(400f, 224f));
                AddFrameOutline(logoFrame, GoldTrim, 1.5f);
                GameObject logoImgGo = CreateRectPanel(logoFrame, "LogoImage", Color.white, logoSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(394f, 218f));
                Image logoImg = logoImgGo.GetComponent<Image>();
                logoImg.type = Image.Type.Simple;
                logoImg.preserveAspect = true;
                logoImg.raycastTarget = false;

                CreateDividerLine(card, 96f, 560f, BronzeTrim);
                panelsCenterY = -98f;
                statusY = -318f;
            }
            else
            {
                CreateLabel(card, "Title", "ELDORIA", 36, AccentGold, boldFont, new Vector2(0f, 256f), new Vector2(600f, 46f));
                CreateLabel(card, "Sub", "ASHFALL CHRONICLES", 13, TextMuted, boldFont, new Vector2(0f, 216f), new Vector2(600f, 24f));
                CreateDividerLine(card, 190f, 560f, BronzeTrim);
                panelsCenterY = -14f;
                statusY = -242f;
            }

            // Step 1: Account Sign In / Register (Unity Authentication)
            authPanel = CreateRectPanel(card, "Panel_AccountAuth", new Color(0f, 0f, 0f, 0f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, panelsCenterY), new Vector2(560f, 360f));
            Text userHdr = CreateLabel(authPanel, "Lbl_Username", "ACCOUNT USERNAME", 11, AccentGold, boldFont, new Vector2(0f, 152f), new Vector2(540f, 18f));
            userHdr.alignment = TextAnchor.MiddleLeft;
            userInput = CreateInputField(authPanel, "Input_Username", "", "Enter username (3-20 chars)...", font, null, new Vector2(0f, 118f), new Vector2(540f, 44f));
            AddFrameOutline(userInput.gameObject, BronzeTrim, 1.2f);

            Text passHdr = CreateLabel(authPanel, "Lbl_Password", "PASSWORD", 11, AccentGold, boldFont, new Vector2(0f, 64f), new Vector2(540f, 18f));
            passHdr.alignment = TextAnchor.MiddleLeft;
            passInput = CreateInputField(authPanel, "Input_Password", "", "8-30 chars (Aa1! required)...", font, null, new Vector2(0f, 30f), new Vector2(540f, 44f));
            passInput.contentType = InputField.ContentType.Password;
            AddFrameOutline(passInput.gameObject, BronzeTrim, 1.2f);

            Text passHint = CreateLabel(authPanel, "Lbl_PassHint", "Unity Account rule: 8-30 chars with uppercase, lowercase, digit & symbol.", 11, TextMuted, font, new Vector2(0f, -6f), new Vector2(540f, 20f));
            passHint.alignment = TextAnchor.MiddleLeft;

            CreateDividerLine(authPanel, -26f, 560f, new Color(0.35f, 0.28f, 0.16f, 0.7f));

            Button signInBtn = CreateButton(authPanel, "Btn_SignIn", "Sign In", BtnPrimary, boldFont, null, new Vector2(-138f, -68f), new Vector2(262f, 50f));
            AddFrameOutline(signInBtn.gameObject, GoldTrim, 1.5f);
            UnityEventTools.AddVoidPersistentListener(signInBtn.onClick, flow.SignInAccountClicked);

            Button registerBtn = CreateButton(authPanel, "Btn_Register", "Register", BtnSecondary, boldFont, null, new Vector2(138f, -68f), new Vector2(262f, 50f));
            AddFrameOutline(registerBtn.gameObject, BronzeTrim, 1.3f);
            UnityEventTools.AddVoidPersistentListener(registerBtn.onClick, flow.RegisterAccountClicked);

            Button authTutorialBtn = CreateButton(authPanel, "Btn_AuthTutorial", "Tutorial", BtnSecondary, boldFont, null, new Vector2(-205.5f, -132f), new Vector2(128f, 44f));
            AddFrameOutline(authTutorialBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(authTutorialBtn.onClick, flow.StartTutorialSimulationClicked);

            Button authOptionsBtn = CreateButton(authPanel, "Btn_AuthOptions", "Settings", BtnSecondary, boldFont, null, new Vector2(-68.5f, -132f), new Vector2(128f, 44f));
            AddFrameOutline(authOptionsBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(authOptionsBtn.onClick, settings.Toggle);

            Button authCreditsBtn = CreateButton(authPanel, "Btn_AuthCredits", "Credits", BtnSecondary, boldFont, null, new Vector2(68.5f, -132f), new Vector2(128f, 44f));
            AddFrameOutline(authCreditsBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(authCreditsBtn.onClick, credits.Open);

            Button authExitBtn = CreateButton(authPanel, "Btn_AuthExit", "Exit Game", new Color(0.28f, 0.11f, 0.12f, 1f), boldFont, null, new Vector2(205.5f, -132f), new Vector2(128f, 44f));
            AddFrameOutline(authExitBtn.gameObject, new Color(0.68f, 0.28f, 0.28f, 0.9f), 1.2f);
            UnityEventTools.AddVoidPersistentListener(authExitBtn.onClick, flow.ExitGameClicked);

            // Step 2: Post-Login Menu (1. PLAY · 2. OFFLINE & SELF-HOST · 3. TUTORIAL + Settings/Credits/Exit)
            roomPanel = CreateRectPanel(card, "Panel_RoomConnect", new Color(0f, 0f, 0f, 0f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, panelsCenterY), new Vector2(560f, 360f));
            GameObject accountBanner = CreateRectPanel(roomPanel, "AccountBanner", new Color(0.05f, 0.06f, 0.09f, 0.95f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 148f), new Vector2(540f, 38f));
            AddFrameOutline(accountBanner, BronzeTrim, 1f);
            accountSummaryLabel = CreateLabel(accountBanner, "AccountSummary", "Account", 13, AccentGold, boldFont, new Vector2(-58f, 0f), new Vector2(404f, 30f));
            accountSummaryLabel.alignment = TextAnchor.MiddleLeft;
            Button logoutBtn = CreateButton(accountBanner, "Btn_Logout", "Logout", BtnSecondary, boldFont, null, new Vector2(210f, 0f), new Vector2(106f, 28f));
            Text logoutTxt = logoutBtn.GetComponentInChildren<Text>();
            if (logoutTxt != null) logoutTxt.fontSize = 12;
            AddFrameOutline(logoutBtn.gameObject, BronzeTrim, 1f);
            UnityEventTools.AddVoidPersistentListener(logoutBtn.onClick, flow.SignOutAccountClicked);

            mainPlaySubPanel = CreateRectPanel(roomPanel, "SubPanel_MainPlayMenu", new Color(0f, 0f, 0f, 0f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -24f), new Vector2(560f, 300f));
            CreateLabel(mainPlaySubPanel, "Lbl_PlayDesc", "Choose Official Server, Offline & Self-Host (P2P / Relay), or read the Tutorial.", 12, TextMuted, font, new Vector2(0f, 126f), new Vector2(520f, 32f));

            Button playBtn = CreateButton(mainPlaySubPanel, "Btn_PlayGame", "PLAY", BtnPrimary, boldFont, null, new Vector2(0f, 70f), new Vector2(480f, 54f));
            Text playLbl = playBtn.GetComponentInChildren<Text>();
            if (playLbl != null) playLbl.fontSize = 22;
            AddFrameOutline(playBtn.gameObject, GoldTrim, 2.0f);
            UnityEventTools.AddVoidPersistentListener(playBtn.onClick, flow.OnPlayFromLoginClicked);

            Button offlineSelfHostBtn = CreateButton(mainPlaySubPanel, "Btn_OfflineSelfHost", "OFFLINE & SELF-HOST (P2P / RELAY)", BtnPlaySolo, boldFont, null, new Vector2(0f, 8f), new Vector2(480f, 50f));
            Text selfHostLbl = offlineSelfHostBtn.GetComponentInChildren<Text>();
            if (selfHostLbl != null) selfHostLbl.fontSize = 15;
            AddFrameOutline(offlineSelfHostBtn.gameObject, GoldTrim, 1.6f);
            UnityEventTools.AddVoidPersistentListener(offlineSelfHostBtn.onClick, flow.OnOpenSelfHostMenuClicked);

            Button tutorialBtn = CreateButton(mainPlaySubPanel, "Btn_Tutorial", "TUTORIAL (HOW TO PLAY)", BtnSecondary, boldFont, null, new Vector2(0f, -48f), new Vector2(480f, 44f));
            Text tutLbl = tutorialBtn.GetComponentInChildren<Text>();
            if (tutLbl != null) tutLbl.fontSize = 15;
            AddFrameOutline(tutorialBtn.gameObject, BronzeTrim, 1.4f);
            UnityEventTools.AddVoidPersistentListener(tutorialBtn.onClick, flow.StartTutorialSimulationClicked);

            Button optionsBtn = CreateButton(mainPlaySubPanel, "Btn_Options", "Settings", BtnSecondary, boldFont, null, new Vector2(-163f, -104f), new Vector2(154f, 40f));
            AddFrameOutline(optionsBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(optionsBtn.onClick, settings.Toggle);

            Button creditsBtn = CreateButton(mainPlaySubPanel, "Btn_Credits", "Credits", BtnSecondary, boldFont, null, new Vector2(0f, -104f), new Vector2(154f, 40f));
            AddFrameOutline(creditsBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(creditsBtn.onClick, credits.Open);

            Button exitBtn = CreateButton(mainPlaySubPanel, "Btn_ExitGame", "Exit Game", new Color(0.28f, 0.11f, 0.12f, 1f), boldFont, null, new Vector2(163f, -104f), new Vector2(154f, 40f));
            AddFrameOutline(exitBtn.gameObject, new Color(0.68f, 0.28f, 0.28f, 0.9f), 1.2f);
            UnityEventTools.AddVoidPersistentListener(exitBtn.onClick, flow.ExitGameClicked);

            selfHostSubPanel = CreateRectPanel(roomPanel, "SubPanel_SelfHosted", new Color(0f, 0f, 0f, 0f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -24f), new Vector2(560f, 300f));
            CreateLabel(selfHostSubPanel, "Lbl_SelfHostHdr", "OFFLINE & SELF-HOST (P2P / UNITY RELAY)", 13, AccentGold, boldFont, new Vector2(0f, 126f), new Vector2(520f, 22f));
            CreateLabel(selfHostSubPanel, "Lbl_SelfHostDesc", "Play Solo or Co-op across Forgotten Crypt, Contested Frontier & Stormveil Sanctum.", 11, TextMuted, font, new Vector2(0f, 102f), new Vector2(520f, 20f));

            Text selfHostAddrHdr = CreateLabel(selfHostSubPanel, "Lbl_SelfHostAddr", "ROOM CODE / HOST IP (FOR JOINING)", 11, AccentGold, boldFont, new Vector2(0f, 74f), new Vector2(500f, 18f));
            selfHostAddrHdr.alignment = TextAnchor.MiddleLeft;
            selfHostAddressInput = CreateInputField(selfHostSubPanel, "Input_SelfHostAddress", "", "Enter 6-char Relay Code or Host IP:7777...", font, null, new Vector2(0f, 42f), new Vector2(500f, 40f));
            AddFrameOutline(selfHostAddressInput.gameObject, BronzeTrim, 1.2f);

            Button selfHostHostBtn = CreateButton(selfHostSubPanel, "Btn_SelfHostHost", "Host Co-op (Relay / LAN)", BtnPrimary, boldFont, null, new Vector2(-126f, -16f), new Vector2(242f, 48f));
            AddFrameOutline(selfHostHostBtn.gameObject, GoldTrim, 1.5f);
            UnityEventTools.AddVoidPersistentListener(selfHostHostBtn.onClick, flow.OnSelfHostHostP2PClicked);

            Button selfHostJoinBtn = CreateButton(selfHostSubPanel, "Btn_SelfHostJoin", "Join Room (Code / IP)", BtnSecondary, boldFont, null, new Vector2(126f, -16f), new Vector2(242f, 48f));
            AddFrameOutline(selfHostJoinBtn.gameObject, BronzeTrim, 1.3f);
            UnityEventTools.AddVoidPersistentListener(selfHostJoinBtn.onClick, flow.OnSelfHostJoinP2PClicked);

            Button selfHostSoloBtn = CreateButton(selfHostSubPanel, "Btn_SelfHostSolo", "Play Solo (Offline)", BtnPlaySolo, boldFont, null, new Vector2(-126f, -78f), new Vector2(242f, 46f));
            AddFrameOutline(selfHostSoloBtn.gameObject, GoldTrim, 1.3f);
            UnityEventTools.AddVoidPersistentListener(selfHostSoloBtn.onClick, flow.OnSelfHostPlaySoloClicked);

            Button selfHostBackBtn = CreateButton(selfHostSubPanel, "Btn_SelfHostBack", "Back", BtnSecondary, boldFont, null, new Vector2(126f, -78f), new Vector2(242f, 46f));
            AddFrameOutline(selfHostBackBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(selfHostBackBtn.onClick, flow.OnBackFromSelfHostMenuClicked);

            selfHostSubPanel.SetActive(false);
            roomPanel.SetActive(false);

            statusLabel = CreateLabel(card, "SessionStatus", "", 13, AccentGold, font, new Vector2(0f, statusY), new Vector2(580f, 36f));
            return panel;
        }

        private static GameObject BuildSelectScreen(
            GameObject canvas, Font font, Font boldFont, ScreenFlowController flow,
            out InputField createHeroNameInput, out Text summaryLabel)
        {
            GameObject panel = CreatePanel(canvas, "Screen_CharacterSelect", BgDark, null);
            GameObject card = CreateAnchoredBox(panel, "SelectCard", new Vector2(960f, 680f), PanelCard, null);
            AddFrameOutline(card, GoldTrim, 1.8f);

            Sprite[] portraits = ResolveClassPortraits();

            // Sub-Panel A: 3-Slot Account Character Roster
            GameObject rosterPanel = CreateRectPanel(card, "SubPanel_CharacterRoster", new Color(0f, 0f, 0f, 0f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(940f, 660f));
            CreateLabel(rosterPanel, "RosterTitle", "SELECT YOUR HERO", 25, AccentGold, boldFont, new Vector2(0f, 282f), new Vector2(640f, 36f));
            Text rosterCountLbl = CreateLabel(rosterPanel, "Txt_RosterCount", "0 / 3 Characters", 13, TextMuted, boldFont, new Vector2(0f, 250f), new Vector2(400f, 22f));
            CreateDividerLine(rosterPanel, 228f, 880f, BronzeTrim);

            var slotCards = new GameObject[AccountSaveRepository.MaxCharacterSlots];
            var slotOutlines = new Outline[AccountSaveRepository.MaxCharacterSlots];
            var slotBgs = new Image[AccountSaveRepository.MaxCharacterSlots];
            var slotPortraits = new Image[AccountSaveRepository.MaxCharacterSlots];
            var slotNames = new Text[AccountSaveRepository.MaxCharacterSlots];
            var slotDetails = new Text[AccountSaveRepository.MaxCharacterSlots];
            var slotDeletes = new Button[AccountSaveRepository.MaxCharacterSlots];
            var slotDeleteConfirms = new GameObject[AccountSaveRepository.MaxCharacterSlots];

            for (int i = 0; i < AccountSaveRepository.MaxCharacterSlots; i++)
            {
                float sx = -292f + i * 292f;
                GameObject sGo = CreateRectPanel(rosterPanel, $"SlotCard_{i}", new Color(0.08f, 0.09f, 0.13f, 0.96f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(sx, 20f), new Vector2(272f, 360f));
                Button sBtn = sGo.AddComponent<Button>();
                ConfigureButtonColors(sBtn, new Color(0.08f, 0.09f, 0.13f, 0.96f));
                UnityEventTools.AddIntPersistentListener(sBtn.onClick, flow.SelectCharacterSlotClicked, i);

                slotCards[i] = sGo;
                slotOutlines[i] = AddFrameOutline(sGo, BronzeTrim, 1.4f);
                slotBgs[i] = sGo.GetComponent<Image>();

                GameObject portBox = CreateRectPanel(sGo, "PortraitWell", new Color(0.05f, 0.06f, 0.09f, 1f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 102f), new Vector2(96f, 96f));
                AddFrameOutline(portBox, GoldTrim, 1.3f);
                GameObject pImgGo = CreateRectPanel(portBox, "Portrait", Color.white, portraits[0], new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(86f, 86f));
                Image pImg = pImgGo.GetComponent<Image>();
                pImg.type = Image.Type.Simple;
                pImg.preserveAspect = true;
                pImg.raycastTarget = false;
                slotPortraits[i] = pImg;

                slotNames[i] = CreateLabel(sGo, $"Txt_SlotName_{i}", $"+ EMPTY SLOT {i + 1}", 17, AccentGold, boldFont, new Vector2(0f, 26f), new Vector2(246f, 26f));
                slotNames[i].raycastTarget = false;

                slotDetails[i] = CreateLabel(sGo, $"Txt_SlotDetails_{i}", "Click to create a new hero", 13, TextMuted, font, new Vector2(0f, -44f), new Vector2(244f, 92f));
                slotDetails[i].raycastTarget = false;

                Button delBtn = CreateButton(sGo, $"Btn_DeleteSlot_{i}", "Delete Character", new Color(0.26f, 0.11f, 0.12f, 1f), boldFont, null, new Vector2(0f, -142f), new Vector2(180f, 34f));
                AddFrameOutline(delBtn.gameObject, new Color(0.68f, 0.28f, 0.28f, 0.9f), 1.1f);
                Text delLbl = delBtn.GetComponentInChildren<Text>();
                if (delLbl != null) delLbl.fontSize = 12;
                UnityEventTools.AddIntPersistentListener(delBtn.onClick, flow.RequestDeleteCharacterSlotClicked, i);
                slotDeletes[i] = delBtn;

                GameObject confirmGrp = CreateRectPanel(sGo, $"Group_DeleteConfirm_{i}", new Color(0.14f, 0.06f, 0.07f, 0.98f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -142f), new Vector2(242f, 40f));
                AddFrameOutline(confirmGrp, new Color(0.95f, 0.32f, 0.30f, 1f), 1.3f);
                Button yesDel = CreateButton(confirmGrp, $"Btn_ConfirmDelete_{i}", "Confirm Delete", new Color(0.58f, 0.15f, 0.15f, 1f), boldFont, null, new Vector2(-58f, 0f), new Vector2(114f, 30f));
                Text yesTxt = yesDel.GetComponentInChildren<Text>();
                if (yesTxt != null) yesTxt.fontSize = 11;
                UnityEventTools.AddIntPersistentListener(yesDel.onClick, flow.ConfirmDeleteCharacterSlotClicked, i);

                Button noDel = CreateButton(confirmGrp, $"Btn_CancelDelete_{i}", "Cancel", BtnSecondary, boldFont, null, new Vector2(62f, 0f), new Vector2(104f, 30f));
                Text noTxt = noDel.GetComponentInChildren<Text>();
                if (noTxt != null) noTxt.fontSize = 11;
                UnityEventTools.AddVoidPersistentListener(noDel.onClick, flow.CancelDeleteCharacterSlotClicked);
                confirmGrp.SetActive(false);
                slotDeleteConfirms[i] = confirmGrp;
            }

            Text selectStatusLbl = CreateLabel(rosterPanel, "Txt_SelectStatus", "", 13, AccentGold, font, new Vector2(0f, -184f), new Vector2(820f, 26f));

            Button backLoginBtn = CreateButton(rosterPanel, "Btn_BackLogin", "Back to Title", BtnSecondary, boldFont, null, new Vector2(-330f, -242f), new Vector2(160f, 48f));
            AddFrameOutline(backLoginBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(backLoginBtn.onClick, flow.ReturnToLoginDisconnected);

            Button rosterLogoutBtn = CreateButton(rosterPanel, "Btn_SelectLogout", "Logout", BtnSecondary, boldFont, null, new Vector2(-154f, -242f), new Vector2(140f, 48f));
            AddFrameOutline(rosterLogoutBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(rosterLogoutBtn.onClick, flow.SignOutAccountClicked);

            Button openCreateBtn = CreateButton(rosterPanel, "Btn_OpenCreateHero", "+ Create New Hero", BtnPlaySolo, boldFont, null, new Vector2(36f, -242f), new Vector2(210f, 48f));
            AddFrameOutline(openCreateBtn.gameObject, GoldTrim, 1.3f);
            UnityEventTools.AddVoidPersistentListener(openCreateBtn.onClick, flow.OpenCreateHeroPanelClicked);

            Button enterSanctuaryBtn = CreateButton(rosterPanel, "Btn_EnterSanctuary", "Play Selected Hero", BtnPrimary, boldFont, null, new Vector2(292f, -242f), new Vector2(258f, 50f));
            AddFrameOutline(enterSanctuaryBtn.gameObject, GoldTrim, 1.6f);
            UnityEventTools.AddVoidPersistentListener(enterSanctuaryBtn.onClick, flow.EnterSanctuaryWithSelectedHeroClicked);

            // Sub-Panel B: Create New Character (Class + Faction + Hero Name)
            GameObject createPanel = CreateRectPanel(card, "SubPanel_CharacterCreate", new Color(0f, 0f, 0f, 0f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(940f, 660f));
            CreateLabel(createPanel, "Title", "CREATE NEW CHARACTER", 24, AccentGold, boldFont, new Vector2(0f, 286f), new Vector2(840f, 34f));

            Text cNameLbl = CreateLabel(createPanel, "Lbl_HeroName", "HERO NAME:", 12, AccentGold, boldFont, new Vector2(-248f, 246f), new Vector2(120f, 28f));
            cNameLbl.alignment = TextAnchor.MiddleRight;
            createHeroNameInput = CreateInputField(createPanel, "Input_CreateHeroName", "", "Enter your character name...", font, null, new Vector2(40f, 246f), new Vector2(420f, 36f));
            AddFrameOutline(createHeroNameInput.gameObject, BronzeTrim, 1.2f);

            CreateDividerLine(createPanel, 218f, 880f, BronzeTrim);

            Sprite[][] classSkillSets =
            {
                LoadClassSkillIcons("ashwarden"),
                LoadClassSkillIcons("flameweaver"),
                LoadClassSkillIcons("hellblade")
            };
            (int id, string btnName, string title, string role, string desc, Color roleCol, int iconCount)[] classSpecs =
            {
                (0, "Btn_AshWarden", "ASH-WARDEN", "TANK · SHIELD & STUN",
                    "Frontline guardian forged in ash.\nShields allies with Cinder Slam & stuns foes.",
                    new Color(0.55f, 0.78f, 0.98f, 1f), 4),
                (1, "Btn_FlameWeaver", "FLAME-WEAVER", "MAGE · RANGED & IGNITE",
                    "Master of ember sorcery.\nCasts bouncing cinders, Flame Lance & Fireballs.",
                    new Color(1.00f, 0.62f, 0.28f, 1f), 4),
                (3, "Btn_Hellblade", "HELLBLADE", "LOCKED · LV.15+ FUSION",
                    "Evolve at Lv.15+ via Archon Soryu in Sanctuary.\nAll Base & Fusion classes cap at Lv.20 MAX.",
                    new Color(0.96f, 0.42f, 0.36f, 1f), 5)
            };

            var classOutlines = new Outline[3];
            var classBgs = new Image[3];
            var classIds = new int[3];

            for (int i = 0; i < classSpecs.Length; i++)
            {
                var spec = classSpecs[i];
                float cx = -286f + i * 286f;
                bool isLockedFusion = spec.id == (int)Eldoria.Core.CharacterClassType.Hellblade;
                Color cardColor = isLockedFusion ? new Color(0.06f, 0.06f, 0.08f, 0.88f) : new Color(0.08f, 0.09f, 0.13f, 0.96f);
                GameObject cGo = CreateRectPanel(createPanel, spec.btnName, cardColor, null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(cx, 66f), new Vector2(268f, 268f));
                Button cBtn = cGo.AddComponent<Button>();
                ConfigureButtonColors(cBtn, cardColor);
                cBtn.interactable = !isLockedFusion;
                UnityEventTools.AddIntPersistentListener(cBtn.onClick, flow.SelectClass, spec.id);

                classOutlines[i] = AddFrameOutline(cGo, BronzeTrim, 1.4f);
                classBgs[i] = cGo.GetComponent<Image>();
                classIds[i] = spec.id;

                GameObject portBox = CreateRectPanel(cGo, "PortraitWell", new Color(0.05f, 0.06f, 0.09f, 1f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 74f), new Vector2(82f, 82f));
                AddFrameOutline(portBox, GoldTrim, 1.3f);
                if (portraits[i] != null)
                {
                    GameObject pImgGo = CreateRectPanel(portBox, "Portrait", Color.white, portraits[i], new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(74f, 74f));
                    Image pImg = pImgGo.GetComponent<Image>();
                    pImg.type = Image.Type.Simple;
                    pImg.preserveAspect = true;
                    pImg.raycastTarget = false;
                }

                Text tLbl = CreateLabel(cGo, "Name", spec.title, 16, AccentGold, boldFont, new Vector2(0f, 14f), new Vector2(246f, 24f));
                tLbl.raycastTarget = false;
                Text rLbl = CreateLabel(cGo, "Role", spec.role, 11, spec.roleCol, boldFont, new Vector2(0f, -8f), new Vector2(246f, 18f));
                rLbl.raycastTarget = false;
                Text dLbl = CreateLabel(cGo, "Desc", spec.desc, 12, TextMuted, font, new Vector2(0f, -44f), new Vector2(242f, 48f));
                dLbl.raycastTarget = false;

                float startX = -((spec.iconCount - 1) * 36f) * 0.5f;
                for (int s = 0; s < spec.iconCount; s++)
                {
                    GameObject icoBox = CreateRectPanel(cGo, $"MiniSkill_{s}", new Color(0.05f, 0.06f, 0.08f, 1f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(startX + s * 36f, -96f), new Vector2(32f, 32f));
                    AddFrameOutline(icoBox, new Color(0.52f, 0.40f, 0.18f, 0.9f), 1f);
                    Sprite sp = classSkillSets[i][s];
                    if (sp != null)
                    {
                        GameObject icoImgGo = CreateRectPanel(icoBox, "Img", Color.white, sp, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(28f, 28f));
                        Image icoImg = icoImgGo.GetComponent<Image>();
                        icoImg.type = Image.Type.Simple;
                        icoImg.preserveAspect = true;
                        icoImg.raycastTarget = false;
                    }
                }
            }

            CreateDividerLine(createPanel, -84f, 840f, new Color(0.45f, 0.36f, 0.18f, 0.7f));
            CreateLabel(createPanel, "FactionHdr", "FACTION ALLEGIANCE", 11, AccentGold, boldFont, new Vector2(0f, -104f), new Vector2(800f, 20f));

            var factionOutlines = new Outline[2];
            var factionBgs = new Image[2];
            var factionIds = new[] { 1, 2 };

            (int id, string btnName, string title, string sub, Color bg, float x)[] factions =
            {
                (1, "Btn_AshesOrder", "ASHES ORDER", "Sworn defenders of the Sanctuary · Azure banner", new Color(0.10f, 0.16f, 0.25f, 0.96f), -218f),
                (2, "Btn_EmberVanguard", "EMBER VANGUARD", "Relentless seekers of Ember · Crimson banner", new Color(0.24f, 0.10f, 0.11f, 0.96f), 218f)
            };

            for (int f = 0; f < factions.Length; f++)
            {
                var fac = factions[f];
                GameObject fGo = CreateRectPanel(createPanel, fac.btnName, fac.bg, null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(fac.x, -150f), new Vector2(416f, 58f));
                Button fBtn = fGo.AddComponent<Button>();
                ConfigureButtonColors(fBtn, fac.bg);
                UnityEventTools.AddIntPersistentListener(fBtn.onClick, flow.SelectFaction, fac.id);

                factionOutlines[f] = AddFrameOutline(fGo, BronzeTrim, 1.3f);
                factionBgs[f] = fGo.GetComponent<Image>();

                Text ft = CreateLabel(fGo, "Title", fac.title, 14, AccentGold, boldFont, new Vector2(0f, 10f), new Vector2(390f, 22f));
                ft.raycastTarget = false;
                Text fs = CreateLabel(fGo, "Sub", fac.sub, 12, TextMuted, font, new Vector2(0f, -12f), new Vector2(390f, 20f));
                fs.raycastTarget = false;
            }

            summaryLabel = CreateLabel(createPanel, "Summary", "Ash-Warden  ·  Ashes Order", 14, TextLight, boldFont, new Vector2(0f, -206f), new Vector2(780f, 26f));

            Button cancelCreateBtn = CreateButton(createPanel, "Btn_CancelCreateHero", "Back to Roster", BtnSecondary, boldFont, null, new Vector2(-190f, -260f), new Vector2(180f, 46f));
            Text cancelCreateLbl = cancelCreateBtn.GetComponentInChildren<Text>();
            AddFrameOutline(cancelCreateBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(cancelCreateBtn.onClick, flow.CancelCreateHeroClicked);

            Button confirmCreateBtn = CreateButton(createPanel, "Btn_ConfirmCreateHero", "Create & Enter Sanctuary", BtnPrimary, boldFont, null, new Vector2(96f, -260f), new Vector2(360f, 48f));
            AddFrameOutline(confirmCreateBtn.gameObject, GoldTrim, 1.5f);
            UnityEventTools.AddVoidPersistentListener(confirmCreateBtn.onClick, flow.ConfirmCreateCharacterAndEnterSanctuaryClicked);

            createPanel.SetActive(false);

            flow.ConfigureSelectionVisuals(classOutlines, classBgs, classIds, factionOutlines, factionBgs, factionIds);
            flow.ConfigureCharacterRosterUi(
                rosterPanel, createPanel, rosterCountLbl, selectStatusLbl,
                enterSanctuaryBtn, openCreateBtn, cancelCreateBtn, cancelCreateLbl,
                slotCards, slotOutlines, slotBgs, slotPortraits, slotNames, slotDetails, slotDeletes, slotDeleteConfirms, portraits);
            return panel;
        }

        private static GameObject BuildHubScreen(
            GameObject canvas, Font font, Font boldFont, ScreenFlowController flow,
            SettingsOverlayUI settings, SeasonalResetPanelUI season)
        {
            GameObject panel = CreatePanel(canvas, "Screen_Hub", new Color(0.02f, 0.03f, 0.05f, 0.72f), null);
            GameObject card = CreateAnchoredBox(panel, "HubCard", new Vector2(980f, 592f), PanelCard, null);
            AddFrameOutline(card, GoldTrim, 1.8f);

            Button closeHubX = CreateButton(card, "Btn_CloseHubX", "X", BtnSecondary, boldFont, null, new Vector2(452f, 258f), new Vector2(34f, 30f));
            AddFrameOutline(closeHubX.gameObject, BronzeTrim, 1.1f);
            UnityEventTools.AddVoidPersistentListener(closeHubX.onClick, flow.CloseHubToWorld);

            Text hubTitle = CreateLabel(card, "Title", "SANCTUARY OF CINDERS", 26, AccentGold, boldFont, new Vector2(0f, 250f), new Vector2(680f, 36f));
            Text hubSub = CreateLabel(card, "Desc", "SELECT REALM", 12, TextMuted, boldFont, new Vector2(0f, 220f), new Vector2(760f, 22f));

            GameObject hostIpBar = CreateRectPanel(card, "HostIpBar", new Color(0.05f, 0.06f, 0.09f, 0.95f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 186f), new Vector2(380f, 32f));
            AddFrameOutline(hostIpBar, BronzeTrim, 1.1f);
            Text hostIpText = CreateLabel(hostIpBar, "HostIpText", "ROOM CODE:  ------", 12, AccentGold, boldFont, new Vector2(-42f, 0f), new Vector2(272f, 24f));
            hostIpText.alignment = TextAnchor.MiddleLeft;
            Button copyIpBtn = CreateButton(hostIpBar, "Btn_CopyHostIp", "Copy", BtnSecondary, boldFont, null, new Vector2(140f, 0f), new Vector2(80f, 24f));
            AddFrameOutline(copyIpBtn.gameObject, GoldTrim, 1f);
            Text copyIpLabel = copyIpBtn.GetComponentInChildren<Text>();
            if (copyIpLabel != null) copyIpLabel.fontSize = 11;
            UnityEventTools.AddVoidPersistentListener(copyIpBtn.onClick, flow.CopyHostIpToClipboard);

            CreateDividerLine(card, 160f, 900f, BronzeTrim);

            Sprite chestSprite = LoadFirstSprite("Assets/_Project/Art/Items/World/EmberChest.png");
            Sprite emberSprite = LoadFirstSprite("Assets/_Project/Art/Items/World/UnstableEmber.png");
            Sprite katanaSprite = LoadFirstSprite("Assets/_Project/Art/Items/Equipment/Katana.png");

            // Realm Hero Card 1: Forgotten Crypt (opens Offline / Self-Hosted P2P mode selector)
            GameObject cryptCard = CreateRectPanel(card, "Btn_Crypt", new Color(0.14f, 0.09f, 0.09f, 0.98f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-302f, 52f), new Vector2(286f, 186f));
            Button cryptBtn = cryptCard.AddComponent<Button>();
            ConfigureButtonColors(cryptBtn, new Color(0.14f, 0.09f, 0.09f, 0.98f));
            AddFrameOutline(cryptCard, GoldTrim, 1.5f);
            UnityEventTools.AddVoidPersistentListener(cryptBtn.onClick, flow.RequestEnterForgottenCryptFromHub);

            if (chestSprite != null)
            {
                GameObject cIco = CreateRectPanel(cryptCard, "Icon", Color.white, chestSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 54f), new Vector2(46f, 46f));
                Image ci = cIco.GetComponent<Image>();
                ci.type = Image.Type.Simple;
                ci.preserveAspect = true;
                ci.raycastTarget = false;
            }
            CreateLabel(cryptCard, "Title", "FORGOTTEN CRYPT", 15, AccentGold, boldFont, new Vector2(0f, 12f), new Vector2(262f, 24f)).raycastTarget = false;
            CreateLabel(cryptCard, "Tag", "SOLO OR P2P CO-OP · 15:00 RIFT", 10, new Color(1f, 0.58f, 0.38f, 1f), boldFont, new Vector2(0f, -12f), new Vector2(262f, 18f)).raycastTarget = false;
            CreateLabel(cryptCard, "Body", "Storm the sunken vaults and defeat\nWarden Malakor.", 11, TextMuted, font, new Vector2(0f, -50f), new Vector2(262f, 44f)).raycastTarget = false;

            // Realm Hero Card 2: Contested Frontier (auto-joins Official Dedicated Server or opens Custom IP Fallback)
            GameObject frontCard = CreateRectPanel(card, "Btn_Frontier", new Color(0.16f, 0.08f, 0.12f, 0.98f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 52f), new Vector2(286f, 186f));
            Button frontierBtn = frontCard.AddComponent<Button>();
            ConfigureButtonColors(frontierBtn, new Color(0.16f, 0.08f, 0.12f, 0.98f));
            AddFrameOutline(frontCard, GoldTrim, 1.5f);
            UnityEventTools.AddVoidPersistentListener(frontierBtn.onClick, flow.RequestEnterContestedFrontierFromHub);

            if (emberSprite != null)
            {
                GameObject fIco = CreateRectPanel(frontCard, "Icon", Color.white, emberSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 54f), new Vector2(46f, 46f));
                Image fi = fIco.GetComponent<Image>();
                fi.type = Image.Type.Simple;
                fi.preserveAspect = true;
                fi.raycastTarget = false;
            }
            CreateLabel(frontCard, "Title", "CONTESTED FRONTIER", 15, AccentGold, boldFont, new Vector2(0f, 12f), new Vector2(262f, 24f)).raycastTarget = false;
            CreateLabel(frontCard, "Tag", $"DEDICATED · {NetworkSessionController.OfficialDedicatedAddress}:{NetworkSessionController.OfficialDedicatedPort}", 10, new Color(0.56f, 0.84f, 1f, 1f), boldFont, new Vector2(0f, -12f), new Vector2(262f, 18f)).raycastTarget = false;
            CreateLabel(frontCard, "Body", "Open-world PvPvE against World Boss\nIgnis-Vahl & elites.", 11, TextMuted, font, new Vector2(0f, -50f), new Vector2(262f, 44f)).raycastTarget = false;

            Button customServerQuickBtn = CreateButton(card, "Btn_HubCustomServerIp", "Self-Host / Custom Server IP...", new Color(0.09f, 0.12f, 0.18f, 0.98f), boldFont, null, new Vector2(0f, -61f), new Vector2(286f, 28f));
            Text csQuickTxt = customServerQuickBtn.GetComponentInChildren<Text>();
            if (csQuickTxt != null) { csQuickTxt.fontSize = 11; csQuickTxt.color = new Color(0.62f, 0.86f, 1f, 1f); }
            AddFrameOutline(customServerQuickBtn.gameObject, BronzeTrim, 1.1f);
            UnityEventTools.AddVoidPersistentListener(customServerQuickBtn.onClick, flow.OpenCustomServerFromHubClicked);

            // Realm Hero Card 3: Stormveil Sanctum (Ninja Adventure Biome, 3 New Monsters & Boss Kurokaze — Online & Offline/P2P)
            GameObject stormCard = CreateRectPanel(card, "Btn_Stormveil", new Color(0.07f, 0.14f, 0.12f, 0.98f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(302f, 52f), new Vector2(286f, 186f));
            Button stormBtn = stormCard.AddComponent<Button>();
            ConfigureButtonColors(stormBtn, new Color(0.07f, 0.14f, 0.12f, 0.98f));
            AddFrameOutline(stormCard, new Color(0.24f, 0.82f, 0.56f, 1f), 1.5f);
            UnityEventTools.AddVoidPersistentListener(stormBtn.onClick, flow.RequestEnterStormveilSanctumFromHub);

            if (katanaSprite != null)
            {
                GameObject sIco = CreateRectPanel(stormCard, "Icon", Color.white, katanaSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 54f), new Vector2(46f, 46f));
                Image si = sIco.GetComponent<Image>();
                si.type = Image.Type.Simple;
                si.preserveAspect = true;
                si.raycastTarget = false;
            }
            CreateLabel(stormCard, "Title", "STORMVEIL SANCTUM", 15, new Color(0.45f, 0.96f, 0.68f, 1f), boldFont, new Vector2(0f, 12f), new Vector2(262f, 24f)).raycastTarget = false;
            CreateLabel(stormCard, "Tag", $"DEDICATED · {NetworkSessionController.OfficialDedicatedAddress}:{NetworkSessionController.OfficialDedicatedPort}", 10, new Color(0.56f, 0.94f, 0.78f, 1f), boldFont, new Vector2(0f, -12f), new Vector2(262f, 18f)).raycastTarget = false;
            CreateLabel(stormCard, "Body", "Ninja open-world with Kurokaze,\nTakekage & Convergence Dragons.", 11, TextMuted, font, new Vector2(0f, -50f), new Vector2(262f, 44f)).raycastTarget = false;

            CreateDividerLine(card, -85f, 900f, new Color(0.45f, 0.36f, 0.18f, 0.7f));

            Button ashfallBtn = CreateButton(card, "Btn_Ashfall", "The Great Ashfall", new Color(0.45f, 0.30f, 0.08f, 1f), boldFont, null, new Vector2(-190f, -132f), new Vector2(340f, 46f));
            AddFrameOutline(ashfallBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(ashfallBtn.onClick, season.Open);

            Button settingsBtn = CreateButton(card, "Btn_Settings", "Settings", BtnSecondary, boldFont, null, new Vector2(190f, -132f), new Vector2(340f, 46f));
            AddFrameOutline(settingsBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(settingsBtn.onClick, settings.Toggle);

            Button disconnectBtn = CreateButton(card, "Btn_Disconnect", "Return to Title (Switch Hero)", new Color(0.22f, 0.12f, 0.14f, 1f), boldFont, null, new Vector2(-248f, -198f), new Vector2(236f, 44f));
            Text discTxt = disconnectBtn.GetComponentInChildren<Text>();
            if (discTxt != null) discTxt.fontSize = 12;
            AddFrameOutline(disconnectBtn.gameObject, BronzeTrim, 1.1f);
            UnityEventTools.AddVoidPersistentListener(disconnectBtn.onClick, flow.ReturnToLoginDisconnected);

            Button hubLogoutBtn = CreateButton(card, "Btn_HubLogout", "Logout", new Color(0.20f, 0.10f, 0.10f, 1f), boldFont, null, new Vector2(0f, -198f), new Vector2(204f, 44f));
            AddFrameOutline(hubLogoutBtn.gameObject, BronzeTrim, 1.1f);
            UnityEventTools.AddVoidPersistentListener(hubLogoutBtn.onClick, flow.SignOutAccountClicked);

            Button exploreBtn = CreateButton(card, "Btn_ExploreSanctuary", "Close [M]", BtnPrimary, boldFont, null, new Vector2(248f, -198f), new Vector2(236f, 44f));
            AddFrameOutline(exploreBtn.gameObject, GoldTrim, 1.3f);
            UnityEventTools.AddVoidPersistentListener(exploreBtn.onClick, flow.CloseHubToWorld);

            // Modal Sub-Panel for Realm Select Mode (Host P2P / Relay / Join P2P / Play Solo Offline)
            GameObject dungeonModal = CreatePanel(panel, "SubPanel_DungeonConnect", new Color(0f, 0f, 0f, 0.82f), null);
            GameObject dungeonCard = CreateAnchoredBox(dungeonModal, "DungeonConnectCard", new Vector2(580f, 380f), PanelCard, null);
            AddFrameOutline(dungeonCard, GoldTrim, 1.8f);

            Text dungeonModalTitle = CreateLabel(dungeonCard, "Title", "FORGOTTEN CRYPT — SELECT MODE", 20, AccentGold, boldFont, new Vector2(0f, 146f), new Vector2(520f, 30f));
            CreateDividerLine(dungeonCard, 120f, 520f, BronzeTrim);

            Text dungeonStatus = CreateLabel(dungeonCard, "Txt_DungeonConnectStatus", "Choose Play Solo (Offline) or Host / Join a P2P Co-op Realm.", 12, TextMuted, font, new Vector2(0f, 92f), new Vector2(520f, 26f));

            Text codeHdr = CreateLabel(dungeonCard, "Lbl_DungeonCode", "ROOM CODE / HOST IP (FOR JOINING)", 11, AccentGold, boldFont, new Vector2(0f, 58f), new Vector2(500f, 18f));
            codeHdr.alignment = TextAnchor.MiddleLeft;
            InputField dungeonJoinInput = CreateInputField(dungeonCard, "Input_DungeonJoinCode", "", "Enter 6-char Relay Code or Host IP:7777...", font, null, new Vector2(0f, 24f), new Vector2(500f, 40f));
            AddFrameOutline(dungeonJoinInput.gameObject, BronzeTrim, 1.2f);

            Button dHostBtn = CreateButton(dungeonCard, "Btn_DungeonHostP2P", "Host P2P / Relay", BtnPrimary, boldFont, null, new Vector2(-126f, -38f), new Vector2(242f, 48f));
            AddFrameOutline(dHostBtn.gameObject, GoldTrim, 1.5f);
            UnityEventTools.AddVoidPersistentListener(dHostBtn.onClick, flow.StartDungeonHostP2PClicked);

            Button dJoinBtn = CreateButton(dungeonCard, "Btn_DungeonJoinP2P", "Join P2P Room / IP", BtnSecondary, boldFont, null, new Vector2(126f, -38f), new Vector2(242f, 48f));
            AddFrameOutline(dJoinBtn.gameObject, BronzeTrim, 1.3f);
            UnityEventTools.AddVoidPersistentListener(dJoinBtn.onClick, flow.JoinDungeonP2PClicked);

            Button dSoloBtn = CreateButton(dungeonCard, "Btn_DungeonPlaySolo", "Play Solo (Offline)", BtnPlaySolo, boldFont, null, new Vector2(-126f, -104f), new Vector2(242f, 46f));
            AddFrameOutline(dSoloBtn.gameObject, GoldTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(dSoloBtn.onClick, flow.PlayDungeonSoloClicked);

            Button dCancelBtn = CreateButton(dungeonCard, "Btn_DungeonCancel", "Cancel", BtnSecondary, boldFont, null, new Vector2(126f, -104f), new Vector2(242f, 46f));
            AddFrameOutline(dCancelBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(dCancelBtn.onClick, flow.CancelDungeonConnectClicked);

            dungeonModal.SetActive(false);

            // Modal Sub-Panel for Custom / Self-Hosted Server IP Fallback (opens when Official Server is unreachable)
            GameObject customModal = CreatePanel(panel, "SubPanel_CustomServerFallback", new Color(0f, 0f, 0f, 0.84f), null);
            GameObject customCard = CreateAnchoredBox(customModal, "CustomServerCard", new Vector2(620f, 430f), PanelCard, null);
            AddFrameOutline(customCard, GoldTrim, 1.8f);

            Text customTitle = CreateLabel(customCard, "Title", "CONTESTED FRONTIER — CUSTOM SERVER IP", 19, AccentGold, boldFont, new Vector2(0f, 174f), new Vector2(560f, 30f));
            CreateDividerLine(customCard, 150f, 560f, BronzeTrim);

            GameObject customStatusWell = CreateRectPanel(customCard, "CustomServerStatusWell", new Color(0.05f, 0.06f, 0.09f, 0.96f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 108f), new Vector2(556f, 58f));
            AddFrameOutline(customStatusWell, BronzeTrim, 1.1f);
            Text customStatus = CreateLabel(customStatusWell, "Txt_CustomServerStatus", "Default server unreachable. Enter your self-hosted Server IP & Port below.", 12, TextLight, font, Vector2.zero, new Vector2(532f, 48f));
            customStatus.horizontalOverflow = HorizontalWrapMode.Wrap;

            Text ipHdr = CreateLabel(customCard, "Lbl_CustomServerIp", "SELF-HOST SERVER IP / HOSTNAME", 11, AccentGold, boldFont, new Vector2(-104f, 58f), new Vector2(340f, 18f));
            ipHdr.alignment = TextAnchor.MiddleLeft;
            Text portHdr = CreateLabel(customCard, "Lbl_CustomServerPort", "PORT", 11, AccentGold, boldFont, new Vector2(126f, 58f), new Vector2(108f, 18f));
            portHdr.alignment = TextAnchor.MiddleLeft;

            InputField customIpInput = CreateInputField(customCard, "Input_CustomServerIp", "", "e.g. 127.0.0.1 or 192.168.1.50...", font, null, new Vector2(-104f, 26f), new Vector2(340f, 40f));
            AddFrameOutline(customIpInput.gameObject, BronzeTrim, 1.2f);
            InputField customPortInput = CreateInputField(customCard, "Input_CustomServerPort", "", "7777", font, null, new Vector2(126f, 26f), new Vector2(108f, 40f));
            AddFrameOutline(customPortInput.gameObject, BronzeTrim, 1.2f);
            Button localhostBtn = CreateButton(customCard, "Btn_FillLocalhost", "127.0.0.1", BtnSecondary, boldFont, null, new Vector2(232f, 26f), new Vector2(92f, 40f));
            Text lhTxt = localhostBtn.GetComponentInChildren<Text>();
            if (lhTxt != null) lhTxt.fontSize = 12;
            AddFrameOutline(localhostBtn.gameObject, BronzeTrim, 1.1f);
            UnityEventTools.AddVoidPersistentListener(localhostBtn.onClick, flow.FillLocalhostCustomServerClicked);

            Button csConnectBtn = CreateButton(customCard, "Btn_CustomServerConnect", "Connect to Server", BtnPrimary, boldFont, null, new Vector2(-140f, -38f), new Vector2(270f, 46f));
            AddFrameOutline(csConnectBtn.gameObject, GoldTrim, 1.5f);
            UnityEventTools.AddVoidPersistentListener(csConnectBtn.onClick, flow.ConnectCustomServerClicked);

            Button csRetryBtn = CreateButton(customCard, "Btn_CustomServerRetry", "Retry Official Server", BtnSecondary, boldFont, null, new Vector2(140f, -38f), new Vector2(270f, 46f));
            AddFrameOutline(csRetryBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(csRetryBtn.onClick, flow.RetryOfficialServerClicked);

            Button csSoloBtn = CreateButton(customCard, "Btn_CustomServerSoloP2P", "Play Solo / P2P Instead", BtnPlaySolo, boldFont, null, new Vector2(-140f, -98f), new Vector2(270f, 44f));
            AddFrameOutline(csSoloBtn.gameObject, GoldTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(csSoloBtn.onClick, flow.SwitchToSoloOrP2PFromFallbackClicked);

            Button csCancelBtn = CreateButton(customCard, "Btn_CustomServerCancel", "Cancel", BtnSecondary, boldFont, null, new Vector2(140f, -98f), new Vector2(270f, 44f));
            AddFrameOutline(csCancelBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(csCancelBtn.onClick, flow.CloseCustomServerFallbackClicked);

            CreateLabel(customCard, "Txt_CustomServerHint", "Tip: Launch a self-hosted Eldoria server or switch to Play Solo / P2P without an external server.", 11, TextMuted, font, new Vector2(0f, -156f), new Vector2(560f, 34f)).horizontalOverflow = HorizontalWrapMode.Wrap;

            customModal.SetActive(false);

            flow.ConfigureHubRestrictions(null, ashfallBtn, hubTitle, hubSub, frontierBtn, stormBtn);
            flow.ConfigureHostIpBanner(hostIpBar, hostIpText, copyIpLabel);
            flow.ConfigureHubDungeonUi(dungeonModal, dungeonJoinInput, dungeonStatus, dungeonModalTitle);
            flow.ConfigureCustomServerFallbackUi(customModal, customIpInput, customPortInput, customStatus, customTitle);
            return panel;
        }

        private static GameObject BuildCombatScreen(
            GameObject canvas, Font font, Font boldFont, Sprite sprite, ScreenFlowController flow,
            CombatHudController hud, SettingsOverlayUI settings, SeasonalResetPanelUI season,
            M3SandboxDemoDriver demo, ZoneRouter router, PvPFlagController pvp,
            MultiChannelChatManager chat, SettingsManager settingsMgr, NetworkPlayerAvatar avatar,
            OptionalPartyManager party, FloatingChatBubble chatBubble, AudioMixManager audioMix)
        {
            GameObject panel = CreatePanel(canvas, "Screen_Combat", new Color(0.05f, 0.05f, 0.07f, 0.35f), null);
            Sprite barSprite = ResolveSolidWhiteSprite();

            // Top Zone + Session Mode + PvP + Party Bar (aligned horizontally with Sanctuary / Settings buttons at y = -45)
            GameObject topBar = CreateRectPanel(panel, "TopBar", new Color(0.06f, 0.07f, 0.10f, 0.94f), null, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(45f, -45f), new Vector2(1010f, 42f));
            AddFrameOutline(topBar, BronzeTrim, 1.3f);

            GameObject sessionBadgeBgGo = CreateRectPanel(topBar, "SessionModeBadge", new Color(0.11f, 0.12f, 0.16f, 0.95f), barSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-418f, 0f), new Vector2(152f, 26f));
            AddFrameOutline(sessionBadgeBgGo, BronzeTrim, 1f);
            Image sessionBadgeBg = sessionBadgeBgGo.GetComponent<Image>();
            sessionBadgeBg.raycastTarget = false;
            Text sessionBadgeText = CreateLabel(sessionBadgeBgGo, "SessionModeText", "SOLO OFFLINE", 11, TextLight, boldFont, Vector2.zero, new Vector2(144f, 22f));
            sessionBadgeText.raycastTarget = false;

            Text zoneTimer = CreateLabel(topBar, "ZoneTimer", "Forgotten Crypt | Rift: 15:00", 14, AccentGold, boldFont, new Vector2(-178f, 0f), new Vector2(300f, 28f));
            Text pvpBadge = CreateLabel(topBar, "PvPBadge", "PvP: OFF", 13, new Color(1f, 0.55f, 0.45f, 1f), boldFont, new Vector2(45f, 0f), new Vector2(126f, 28f));
            Text partyRoster = CreateLabel(topBar, "PartyRoster", "Party: Solo", 13, TextLight, font, new Vector2(304f, 0f), new Vector2(370f, 34f));

            // Boss Bar (Top-Center below header)
            GameObject bossRoot = CreateRectPanel(panel, "BossBarRoot", new Color(0.06f, 0.07f, 0.10f, 0.95f), null, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -108f), new Vector2(760f, 64f));
            AddFrameOutline(bossRoot, GoldTrim, 1.4f);
            Text bossTitle = CreateLabel(bossRoot, "BossTitle", "Warden Malakor", 15, AccentGold, boldFont, new Vector2(0f, 18f), new Vector2(720f, 24f));
            Image bossHpFill = CreateFilledBar(bossRoot, "BossHpFill", new Color(0.82f, 0.18f, 0.18f, 1f), barSprite, new Vector2(0f, -4f), new Vector2(720f, 14f));
            Image bossPoiseFill = CreateFilledBar(bossRoot, "BossPoiseFill", AccentGold, barSprite, new Vector2(0f, -21f), new Vector2(720f, 10f));

            // Floating Chat Bubble Preview (center-top)
            GameObject bubbleBox = CreateRectPanel(panel, "FloatingChatBubbleBox", new Color(0.05f, 0.06f, 0.09f, 0.88f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 150f), new Vector2(540f, 44f));
            AddFrameOutline(bubbleBox, BronzeTrim, 1.1f);
            CanvasGroup bubbleGroup = bubbleBox.AddComponent<CanvasGroup>();
            Text bubbleText = CreateLabel(bubbleBox, "BubbleText", "", 14, AccentGold, font, Vector2.zero, new Vector2(510f, 36f));
            chatBubble.Configure(bubbleText, bubbleGroup, 0UL, true);

            // Bottom-Left LoL-Style Dark Fantasy Player Vitals (Portrait + Skill Bar + HP/Ember Bars)
            Color frameBg = new Color(0.06f, 0.07f, 0.10f, 0.96f);
            Color slotWell = new Color(0.09f, 0.10f, 0.14f, 1f);
            Color bronzeTrim = new Color(0.66f, 0.49f, 0.22f, 1f);
            Color goldTrim = new Color(0.84f, 0.65f, 0.30f, 1f);

            Sprite[] classPortraits = ResolveClassPortraits();
            Sprite[] ashWardenIcons = LoadClassSkillIcons("ashwarden");
            Sprite[] flameWeaverIcons = LoadClassSkillIcons("flameweaver");
            Sprite[] hellbladeIcons = LoadClassSkillIcons("hellblade");
            Sprite potionOrbSprite = LoadFirstSprite("Assets/_Project/Art/Items/World/PotionOrb.png");
            Sprite unstableEmberSprite = LoadFirstSprite("Assets/_Project/Art/Items/World/UnstableEmber.png");

            GameObject vitalsBox = CreateRectPanel(panel, "VitalsBox", frameBg, null, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 14f), new Vector2(756f, 168f));
            RectTransform vitalsBoxRt = vitalsBox.GetComponent<RectTransform>();
            vitalsBoxRt.pivot = new Vector2(0f, 0f);
            vitalsBoxRt.anchoredPosition = new Vector2(16f, 14f);
            vitalsBoxRt.localScale = new Vector3(1.1f, 1.1f, 1f);
            AddFrameOutline(vitalsBox, bronzeTrim, 1.5f);

            // Compact 2x3 Combat Stats Panel (Far Left beside Portrait)
            GameObject statsWell = CreateRectPanel(vitalsBox, "StatsWell", new Color(0.045f, 0.052f, 0.082f, 0.96f), null, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(84f, 0f), new Vector2(144f, 140f));
            AddFrameOutline(statsWell, new Color(0.45f, 0.34f, 0.16f, 0.9f), 1.1f);
            (string tag, string iconPath, string defVal)[] statSpecs =
            {
                ("ATK", "Assets/_Project/Art/Items/Equipment/Sword.png", "18"),
                ("ARM", "Assets/_Project/Art/Items/Equipment/ArmorIron.png", "60"),
                ("ASPD", "Assets/_Project/Art/Items/Equipment/Sai.png", "1.00x"),
                ("POISE", "Assets/_Project/Art/Items/Equipment/Hammer.png", "+0%"),
                ("CRIT", "Assets/_Project/Art/Items/Equipment/RingJewelGold.png", "5%"),
                ("SPD", "Assets/_Project/Art/Items/Equipment/BootsWinged.png", "4.2")
            };
            Text[] statValueTexts = new Text[statSpecs.Length];
            for (int s = 0; s < statSpecs.Length; s++)
            {
                int row = s / 2;
                int col = s % 2;
                float cx = col == 0 ? -35f : 35f;
                float cy = 44f - row * 44f;
                GameObject cell = CreateRectPanel(statsWell, $"StatCell_{statSpecs[s].tag}", new Color(0.08f, 0.09f, 0.13f, 0.92f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(cx, cy), new Vector2(66f, 38f));
                AddFrameOutline(cell, new Color(0.28f, 0.22f, 0.12f, 0.75f), 0.9f);

                Sprite statSp = LoadFirstSprite(statSpecs[s].iconPath);
                GameObject iconGo = CreateRectPanel(cell, "Icon", Color.white, statSp, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-21f, 0f), new Vector2(18f, 18f));
                Image iconImg = iconGo.GetComponent<Image>();
                iconImg.type = Image.Type.Simple;
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;

                Text tagLbl = CreateLabel(cell, "Tag", statSpecs[s].tag, 8, TextMuted, boldFont, new Vector2(12f, 9f), new Vector2(42f, 13f));
                tagLbl.alignment = TextAnchor.MiddleLeft;
                tagLbl.raycastTarget = false;

                statValueTexts[s] = CreateLabel(cell, "Val", statSpecs[s].defVal, 11, new Color(0.96f, 0.94f, 0.88f, 1f), boldFont, new Vector2(12f, -6f), new Vector2(42f, 17f));
                statValueTexts[s].alignment = TextAnchor.MiddleLeft;
                statValueTexts[s].raycastTarget = false;
            }

            // Portrait + Vertical XP Bar + Level Badge + Name
            GameObject portraitFrame = CreateRectPanel(vitalsBox, "PortraitFrame", slotWell, null, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(216f, 12f), new Vector2(104f, 104f));
            AddFrameOutline(portraitFrame, goldTrim, 1.6f);
            GameObject portraitImgGo = CreateRectPanel(portraitFrame, "PortraitImage", Color.white, classPortraits[0], new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(96f, 96f));
            Image portraitImg = portraitImgGo.GetComponent<Image>();
            portraitImg.type = Image.Type.Simple;
            portraitImg.preserveAspect = true;
            portraitImg.raycastTarget = false;

            GameObject xpBgGo = CreateRectPanel(vitalsBox, "XpBar_Bg", new Color(0.05f, 0.05f, 0.07f, 0.96f), barSprite, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(278f, 12f), new Vector2(12f, 104f));
            AddFrameOutline(xpBgGo, new Color(0.56f, 0.42f, 0.18f, 0.95f), 1.1f);
            GameObject xpFillGo = CreateRectPanel(vitalsBox, "XpFill", new Color(0.64f, 0.30f, 0.90f, 1f), barSprite, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(278f, 12f), new Vector2(8f, 100f));
            Image xpFill = xpFillGo.GetComponent<Image>();
            xpFill.type = Image.Type.Filled;
            xpFill.fillMethod = Image.FillMethod.Vertical;
            xpFill.fillOrigin = (int)Image.OriginVertical.Bottom;
            xpFill.fillAmount = 0f;
            xpFill.raycastTarget = false;
            for (int t = 1; t <= 3; t++)
            {
                float ty = -38f + t * 25f;
                GameObject tick = CreateRectPanel(vitalsBox, $"XpTick_{t}", new Color(0.04f, 0.04f, 0.06f, 0.65f), barSprite, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(278f, ty), new Vector2(8f, 1f));
                tick.GetComponent<Image>().raycastTarget = false;
            }

            GameObject lvlBadgeGo = CreateRectPanel(vitalsBox, "LevelBadge", new Color(0.07f, 0.08f, 0.11f, 0.98f), null, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(252f, -30f), new Vector2(32f, 20f));
            AddFrameOutline(lvlBadgeGo, goldTrim, 1.2f);
            Text levelBadgeText = CreateLabel(lvlBadgeGo, "LevelText", "1", 11, goldTrim, boldFont, Vector2.zero, new Vector2(28f, 18f));
            levelBadgeText.fontStyle = FontStyle.Bold;
            levelBadgeText.raycastTarget = false;

            Text portraitNameText = CreateLabel(vitalsBox, "PortraitName", "Ashborn", 12, new Color(0.92f, 0.80f, 0.52f, 1f), boldFont, new Vector2(216f, -58f), new Vector2(108f, 20f));
            AnchorLeftCenter(portraitNameText.rectTransform);
            portraitNameText.raycastTarget = false;

            // Header Info + Currencies (Top-Right inside VitalsBox)
            Text vitalsText = CreateLabel(vitalsBox, "VitalsText", "Ash-Warden  ·  Ashes Order", 11, new Color(0.78f, 0.80f, 0.86f, 1f), boldFont, new Vector2(405f, 64f), new Vector2(216f, 20f));
            AnchorLeftCenter(vitalsText.rectTransform);
            vitalsText.alignment = TextAnchor.MiddleLeft;

            RectTransform emberBadgeRt = null;
            if (unstableEmberSprite != null)
            {
                GameObject emberBadgeGo = CreateRectPanel(vitalsBox, "EmberCurrencyIcon", Color.white, unstableEmberSprite, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(600f, 64f), new Vector2(16f, 16f));
                emberBadgeRt = emberBadgeGo.GetComponent<RectTransform>();
                Image emberBadgeImg = emberBadgeGo.GetComponent<Image>();
                emberBadgeImg.type = Image.Type.Simple;
                emberBadgeImg.preserveAspect = true;
                emberBadgeImg.raycastTarget = false;
            }
            Text currencyText = CreateLabel(vitalsBox, "CurrencyText", "0 Ember  ·  0 Sparks", 11, AccentGold, boldFont, new Vector2(674f, 64f), new Vector2(124f, 20f));
            AnchorLeftCenter(currencyText.rectTransform);
            currencyText.alignment = TextAnchor.MiddleLeft;

            // 5 Square Skill Slots (Top Row; Slot 4 [R] auto-hides for 4-skill classes)
            Text[] skillLabels = new Text[5];
            Image[] skillBgs = new Image[5];
            Image[] skillIcons = new Image[5];
            Image[] skillCdFills = new Image[5];
            Text[] skillCdTexts = new Text[5];
            Text[] skillCostTexts = new Text[5];
            for (int i = 0; i < 5; i++)
            {
                GameObject slot = CreateRectPanel(vitalsBox, $"SkillSlot_{i}", slotWell, null, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(329f + i * 72f, 20f), new Vector2(64f, 64f));
                AddFrameOutline(slot, bronzeTrim, 1.3f);
                skillBgs[i] = slot.GetComponent<Image>();

                GameObject iconGo = CreateRectPanel(slot, "Icon", Color.white, ashWardenIcons[i], new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(58f, 58f));
                Image iconImg = iconGo.GetComponent<Image>();
                iconImg.type = Image.Type.Simple;
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
                skillIcons[i] = iconImg;

                GameObject cdGo = CreateRectPanel(slot, "CooldownOverlay", new Color(0.03f, 0.03f, 0.06f, 0.78f), barSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(58f, 58f));
                Image cdImg = cdGo.GetComponent<Image>();
                cdImg.type = Image.Type.Filled;
                cdImg.fillMethod = Image.FillMethod.Vertical;
                cdImg.fillOrigin = (int)Image.OriginVertical.Bottom;
                cdImg.fillAmount = 0f;
                cdImg.raycastTarget = false;
                skillCdFills[i] = cdImg;

                skillCdTexts[i] = CreateBarOverlayLabel(slot, "CooldownText", string.Empty, 18, boldFont, Vector2.zero, new Vector2(54f, 40f));

                GameObject keyPill = CreateRectPanel(slot, "KeyBadge", new Color(0.05f, 0.06f, 0.08f, 0.92f), null, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 9f), new Vector2(28f, 15f));
                AddFrameOutline(keyPill, new Color(0.45f, 0.36f, 0.18f, 0.85f), 1f);
                skillLabels[i] = CreateLabel(keyPill, "Label", $"S{i}", 10, new Color(0.95f, 0.93f, 0.86f, 1f), boldFont, Vector2.zero, new Vector2(26f, 14f));
                skillLabels[i].raycastTarget = false;

                skillCostTexts[i] = CreateBarOverlayLabel(slot, "CostText", string.Empty, 11, boldFont, Vector2.zero, new Vector2(28f, 16f));
                RectTransform costRt = skillCostTexts[i].rectTransform;
                costRt.anchorMin = new Vector2(1f, 1f);
                costRt.anchorMax = new Vector2(1f, 1f);
                costRt.pivot = new Vector2(1f, 1f);
                costRt.anchoredPosition = new Vector2(-3f, -2f);
                skillCostTexts[i].alignment = TextAnchor.UpperRight;
            }

            // Potion Slot (Spell-style slot right of Skills)
            GameObject potionSlot = CreateRectPanel(vitalsBox, "PotionSlot", slotWell, null, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(703f, 20f), new Vector2(56f, 56f));
            AddFrameOutline(potionSlot, bronzeTrim, 1.3f);
            if (potionOrbSprite != null)
            {
                GameObject potIconGo = CreateRectPanel(potionSlot, "PotionIcon", Color.white, potionOrbSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(44f, 44f));
                Image potImg = potIconGo.GetComponent<Image>();
                potImg.type = Image.Type.Simple;
                potImg.preserveAspect = true;
                potImg.raycastTarget = false;
            }
            GameObject potKeyPill = CreateRectPanel(potionSlot, "PotionKeyPill", new Color(0.05f, 0.06f, 0.08f, 0.92f), null, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(13f, 8f), new Vector2(24f, 14f));
            AddFrameOutline(potKeyPill, new Color(0.45f, 0.36f, 0.18f, 0.85f), 1f);
            Text potionKeyLabel = CreateLabel(potKeyPill, "Key", "1/F", 9, new Color(0.95f, 0.93f, 0.86f, 1f), boldFont, Vector2.zero, new Vector2(22f, 13f));
            potionKeyLabel.raycastTarget = false;

            Text potionText = CreateBarOverlayLabel(potionSlot, "PotionText", "3/3", 12, boldFont, Vector2.zero, new Vector2(28f, 16f));
            RectTransform potCountRt = potionText.rectTransform;
            potCountRt.anchorMin = new Vector2(1f, 0f);
            potCountRt.anchorMax = new Vector2(1f, 0f);
            potCountRt.pivot = new Vector2(1f, 0f);
            potCountRt.anchoredPosition = new Vector2(-3f, 2f);
            potionText.alignment = TextAnchor.LowerRight;

            // HP + Shield + Ember Bars (Bottom Rows spanning exact width under Skills + Potion)
            Image hpTrail = CreateFilledBar(vitalsBox, "HpDelayedTrail", new Color(0.95f, 0.85f, 0.45f, 0.9f), barSprite, new Vector2(514f, -28f), new Vector2(434f, 22f), true);
            Transform hpBgTr = vitalsBox.transform.Find("HpDelayedTrail_Bg");
            RectTransform hpBgRt = hpBgTr != null ? hpBgTr.GetComponent<RectTransform>() : null;
            if (hpBgRt != null)
            {
                AnchorLeftCenter(hpBgRt);
                AddFrameOutline(hpBgRt.gameObject, new Color(0.45f, 0.34f, 0.16f, 0.95f), 1.1f);
            }
            AnchorLeftCenter(hpTrail.rectTransform);

            Image hpFill = CreateFilledBar(vitalsBox, "HpFill", new Color(0.76f, 0.15f, 0.17f, 1f), barSprite, new Vector2(514f, -28f), new Vector2(434f, 22f), false);
            AnchorLeftCenter(hpFill.rectTransform);
            RectTransform[] hpTicks = AddBarSegmentTicks(vitalsBox, 514f, -28f, 430f, 18f, barSprite);

            Image shieldFill = CreateFilledBar(vitalsBox, "ShieldFill", new Color(0.35f, 0.82f, 1f, 0.95f), barSprite, new Vector2(514f, -35f), new Vector2(434f, 8f), false);
            AnchorLeftCenter(shieldFill.rectTransform);
            shieldFill.rectTransform.sizeDelta = new Vector2(430f, 4f);
            shieldFill.fillAmount = 0f;
            shieldFill.gameObject.SetActive(false);
            Text hpBarValue = CreateBarOverlayLabel(vitalsBox, "HpBarValue", "220 / 220", 13, boldFont, new Vector2(514f, -28f), new Vector2(424f, 22f));
            AnchorLeftCenter(hpBarValue.rectTransform);

            Image emberFill = CreateFilledBar(vitalsBox, "EmberFill", new Color(0.94f, 0.50f, 0.10f, 1f), barSprite, new Vector2(514f, -54f), new Vector2(434f, 18f));
            Transform emberBgTr = vitalsBox.transform.Find("EmberFill_Bg");
            RectTransform emberBgRt = emberBgTr != null ? emberBgTr.GetComponent<RectTransform>() : null;
            if (emberBgRt != null)
            {
                AnchorLeftCenter(emberBgRt);
                AddFrameOutline(emberBgRt.gameObject, new Color(0.45f, 0.34f, 0.16f, 0.95f), 1.1f);
            }
            AnchorLeftCenter(emberFill.rectTransform);
            emberFill.fillAmount = 0f;
            Text emberBarValue = CreateBarOverlayLabel(vitalsBox, "EmberBarValue", "0 / 100", 12, boldFont, new Vector2(514f, -54f), new Vector2(424f, 18f));
            AnchorLeftCenter(emberBarValue.rectTransform);

            // Bottom-Right 4-Tab Chat Box
            GameObject chatBox = CreateRectPanel(panel, "ChatBox", new Color(0.06f, 0.07f, 0.10f, 0.94f), null, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-280f, 128f), new Vector2(524f, 224f));
            AddFrameOutline(chatBox, BronzeTrim, 1.3f);
            Text channelLabel = CreateLabel(chatBox, "ActiveChannel", "Channel: All", 12, AccentGold, boldFont, new Vector2(-182f, 92f), new Vector2(138f, 24f));
            string[] tabNames = { "All", "Zone", "Party", "Whisper" };
            for (int c = 0; c < tabNames.Length; c++)
            {
                Button tabBtn = CreateButton(chatBox, $"Tab_{tabNames[c]}", tabNames[c], BtnSecondary, boldFont, null, new Vector2(-46f + c * 78f, 92f), new Vector2(74f, 24f));
                Text tabTxt = tabBtn.GetComponentInChildren<Text>();
                if (tabTxt != null)
                    tabTxt.fontSize = 12;
                AddFrameOutline(tabBtn.gameObject, BronzeTrim, 1f);
                UnityEventTools.AddIntPersistentListener(tabBtn.onClick, hud.SetChatChannel, c);
            }

            GameObject logWell = CreateRectPanel(chatBox, "ChatLogWell", new Color(0.04f, 0.05f, 0.07f, 0.92f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 6f), new Vector2(496f, 132f));
            AddFrameOutline(logWell, new Color(0.28f, 0.22f, 0.12f, 0.8f), 1f);
            Text chatLog = CreateScrollableChatLog(logWell, font, barSprite, out ScrollRect chatScroll);

            InputField chatInput = CreateInputField(chatBox, "ChatInput", "", "Message...", font, null, new Vector2(-46f, -84f), new Vector2(398f, 34f));
            Button sendBtn = CreateButton(chatBox, "Btn_SendChat", "Send", BtnPrimary, boldFont, null, new Vector2(204f, -84f), new Vector2(86f, 34f));
            AddFrameOutline(sendBtn.gameObject, GoldTrim, 1.1f);
            UnityEventTools.AddVoidPersistentListener(sendBtn.onClick, hud.SendChatFromInput);

            Button hubBackBtn = CreateButton(panel, "Btn_ReturnHub", "Sanctuary", BtnSecondary, boldFont, null, new Vector2(-790f, 495f), new Vector2(138f, 38f));
            AddFrameOutline(hubBackBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(hubBackBtn.onClick, flow.OnSanctuaryButtonClicked);

            Button settingsTopBtn = CreateButton(panel, "Btn_EscSettings", "Settings", BtnSecondary, boldFont, null, new Vector2(-636f, 495f), new Vector2(148f, 38f));
            AddFrameOutline(settingsTopBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(settingsTopBtn.onClick, settings.Toggle);

            hud.Configure(
                hpFill, hpTrail, shieldFill, emberFill, vitalsText, potionText, skillLabels,
                zoneTimer, pvpBadge, partyRoster, bossRoot, bossHpFill, bossPoiseFill, bossTitle,
                chatLog, chatInput, channelLabel, router, pvp, chat, settingsMgr, avatar, party);
            hud.ConfigureSessionBadge(sessionBadgeText, sessionBadgeBg);
            hud.ConfigureChatScrollRect(chatScroll);
            hud.ConfigureBarValueLabels(hpBarValue, emberBarValue);
            hud.ConfigureSkillSlotVisuals(skillBgs, skillCdFills, skillCdTexts, skillCostTexts);
            hud.ConfigureDarkFantasyVisuals(
                portraitImg, levelBadgeText, portraitNameText, currencyText, potionKeyLabel,
                skillIcons, classPortraits, ashWardenIcons, flameWeaverIcons, hellbladeIcons, xpFill, statValueTexts);
            hud.ConfigureDynamicSkillBarLayout(
                vitalsBoxRt,
                potionSlot.GetComponent<RectTransform>(),
                emberBadgeRt,
                currencyText.rectTransform,
                hpBgRt,
                hpTrail.rectTransform,
                hpFill.rectTransform,
                shieldFill.rectTransform,
                hpBarValue.rectTransform,
                emberBgRt,
                emberFill.rectTransform,
                emberBarValue.rectTransform,
                hpTicks);

            demo.Configure(avatar, party, pvp, router, audioMix, flow, null);

            return panel;
        }

        private static GameObject BuildRewardScreen(
            GameObject canvas, Font font, Font boldFont, ScreenFlowController flow, out Text rewardLabel)
        {
            GameObject panel = CreatePanel(canvas, "Screen_RewardSummary", BgDark, null);
            GameObject card = CreateAnchoredBox(panel, "RewardCard", new Vector2(640f, 380f), PanelCard, null);
            AddFrameOutline(card, GoldTrim, 1.8f);

            CreateLabel(card, "Title", "EXPEDITION SUMMARY", 23, AccentGold, boldFont, new Vector2(0f, 136f), new Vector2(560f, 36f));
            CreateDividerLine(card, 108f, 520f, BronzeTrim);

            GameObject summaryWell = CreateRectPanel(card, "RewardSummaryWell", new Color(0.05f, 0.06f, 0.09f, 0.96f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 16f), new Vector2(540f, 128f));
            AddFrameOutline(summaryWell, BronzeTrim, 1.1f);
            rewardLabel = CreateLabel(summaryWell, "RewardBody", "", 16, TextLight, font, Vector2.zero, new Vector2(500f, 108f));

            Button backHubBtn = CreateButton(card, "Btn_BackHub", "Return to Sanctuary", BtnPrimary, boldFont, null, new Vector2(0f, -112f), new Vector2(300f, 48f));
            AddFrameOutline(backHubBtn.gameObject, GoldTrim, 1.4f);
            UnityEventTools.AddIntPersistentListener(backHubBtn.onClick, flow.ShowScreenByIndex, (int)GameScreenId.Hub);
            return panel;
        }

        private static void BuildSettingsOverlay(
            GameObject canvas, Font font, Font boldFont, Sprite sprite, SettingsOverlayUI overlay,
            SettingsManager manager, ScreenFlowController flow, TutorialOverlayUI tutorial)
        {
            GameObject panel = CreatePanel(canvas, "Overlay_Settings", new Color(0.02f, 0.03f, 0.05f, 0.88f), null);
            GameObject card = CreateAnchoredBox(panel, "SettingsCard", new Vector2(820f, 700f), PanelCard, null);
            AddFrameOutline(card, GoldTrim, 1.8f);

            CreateLabel(card, "Title", "SETTINGS", 22, AccentGold, boldFont, new Vector2(0f, 314f), new Vector2(740f, 34f));
            CreateDividerLine(card, 288f, 740f, BronzeTrim);

            Text ctrlHdr = CreateLabel(card, "Hdr_Controls", "CONTROLS", 11, AccentGold, boldFont, new Vector2(0f, 266f), new Vector2(720f, 20f));
            ctrlHdr.alignment = TextAnchor.MiddleLeft;
            Slider aimSlider = CreateSliderRow(card, "Aim Sensitivity", 236f, font, sprite);
            Slider deadzoneSlider = CreateSliderRow(card, "Controller Deadzone", 198f, font, sprite);
            Slider allySlider = CreateSliderRow(card, "Ally Effects Opacity", 160f, font, sprite);

            CreateDividerLine(card, 130f, 720f, new Color(0.35f, 0.28f, 0.16f, 0.7f));
            Text audHdr = CreateLabel(card, "Hdr_Audio", "AUDIO", 11, AccentGold, boldFont, new Vector2(0f, 108f), new Vector2(720f, 20f));
            audHdr.alignment = TextAnchor.MiddleLeft;
            Slider masterSlider = CreateSliderRow(card, "Master Volume", 78f, font, sprite);
            Slider bgmSlider = CreateSliderRow(card, "Music Volume", 40f, font, sprite);
            Slider sfxSlider = CreateSliderRow(card, "Sound Effects", 2f, font, sprite);
            Slider bossSlider = CreateSliderRow(card, "Boss Alerts", -36f, font, sprite);

            CreateDividerLine(card, -66f, 720f, new Color(0.35f, 0.28f, 0.16f, 0.7f));
            Text kbHdr = CreateLabel(card, "Hdr_Keybinds", "KEYBINDS", 11, AccentGold, boldFont, new Vector2(0f, -86f), new Vector2(720f, 20f));
            kbHdr.alignment = TextAnchor.MiddleLeft;

            Text[] keyLabels = new Text[SettingsState.OrderedActions.Length];
            for (int i = 0; i < SettingsState.OrderedActions.Length; i++)
            {
                int row = i / 2;
                int col = i % 2;
                Button kbBtn = CreateButton(card, $"Btn_Key_{i}", SettingsState.OrderedActions[i], BtnSecondary, font, null, new Vector2(-180f + col * 360f, -118f - row * 42f), new Vector2(336f, 34f));
                AddFrameOutline(kbBtn.gameObject, BronzeTrim, 1.1f);
                UnityEventTools.AddIntPersistentListener(kbBtn.onClick, overlay.BeginRebind, i);
                keyLabels[i] = kbBtn.GetComponentInChildren<Text>();
            }

            Text statusText = CreateLabel(card, "SettingsStatus", "", 13, AccentGold, font, new Vector2(0f, -246f), new Vector2(720f, 24f));

            Button resetBtn = CreateButton(card, "Btn_ResetDefaults", "Reset Defaults", new Color(0.56f, 0.20f, 0.15f, 1f), boldFont, null, new Vector2(-276f, -298f), new Vector2(172f, 42f));
            AddFrameOutline(resetBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(resetBtn.onClick, overlay.RequestResetDefaults);

            Button dcBtn = CreateButton(card, "Btn_Logout", "Return to Title", BtnSecondary, boldFont, null, new Vector2(-92f, -298f), new Vector2(172f, 42f));
            AddFrameOutline(dcBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(dcBtn.onClick, overlay.RequestDisconnectToLogin);

            Button exitGameBtn = CreateButton(card, "Btn_ExitGame", "Exit Game", new Color(0.32f, 0.11f, 0.12f, 1f), boldFont, null, new Vector2(92f, -298f), new Vector2(172f, 42f));
            AddFrameOutline(exitGameBtn.gameObject, new Color(0.72f, 0.28f, 0.28f, 0.95f), 1.2f);
            UnityEventTools.AddVoidPersistentListener(exitGameBtn.onClick, overlay.RequestExitGame);

            Button closeBtn = CreateButton(card, "Btn_CloseSettings", "Close", BtnPrimary, boldFont, null, new Vector2(276f, -298f), new Vector2(172f, 42f));
            AddFrameOutline(closeBtn.gameObject, GoldTrim, 1.4f);
            UnityEventTools.AddVoidPersistentListener(closeBtn.onClick, overlay.Toggle);

            // Confirmation Modal
            GameObject confirmRoot = CreatePanel(panel, "ConfirmDialog", new Color(0f, 0f, 0f, 0.78f), null);
            GameObject confirmCard = CreateAnchoredBox(confirmRoot, "ConfirmCard", new Vector2(500f, 224f), PanelCard, null);
            AddFrameOutline(confirmCard, GoldTrim, 1.6f);
            Text confirmText = CreateLabel(confirmCard, "ConfirmPrompt", "Confirm action?", 16, TextLight, font, new Vector2(0f, 38f), new Vector2(440f, 76f));
            Button yesBtn = CreateButton(confirmCard, "Btn_Yes", "Confirm", BtnPrimary, boldFont, null, new Vector2(-104f, -56f), new Vector2(170f, 42f));
            AddFrameOutline(yesBtn.gameObject, GoldTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(yesBtn.onClick, overlay.ConfirmPendingAction);
            Button noBtn = CreateButton(confirmCard, "Btn_No", "Cancel", BtnSecondary, boldFont, null, new Vector2(104f, -56f), new Vector2(170f, 42f));
            AddFrameOutline(noBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(noBtn.onClick, overlay.CancelPendingAction);

            overlay.Configure(
                panel, aimSlider, deadzoneSlider, masterSlider, bgmSlider, sfxSlider, bossSlider, allySlider,
                statusText, keyLabels, confirmRoot, confirmText, manager, flow);
            overlay.SetTutorialOverlay(tutorial);
            confirmRoot.SetActive(false);
            panel.SetActive(false);
        }

        private static void BuildSeasonalOverlay(
            GameObject canvas, Font font, Font boldFont, SeasonalResetPanelUI seasonUI,
            SeasonalResetManager seasonMgr, NetworkPlayerAvatar avatar)
        {
            GameObject panel = CreatePanel(canvas, "Overlay_SeasonalReset", new Color(0.02f, 0.03f, 0.05f, 0.88f), null);
            GameObject card = CreateAnchoredBox(panel, "SeasonalCard", new Vector2(660f, 410f), PanelCard, null);
            AddFrameOutline(card, GoldTrim, 1.8f);

            CreateLabel(card, "Banner", "THE GREAT ASHFALL", 22, AccentGold, boldFont, new Vector2(0f, 154f), new Vector2(580f, 36f));
            CreateDividerLine(card, 126f, 560f, BronzeTrim);

            GameObject infoWell = CreateRectPanel(card, "SeasonInfoWell", new Color(0.05f, 0.06f, 0.09f, 0.96f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 38f), new Vector2(560f, 120f));
            AddFrameOutline(infoWell, BronzeTrim, 1.1f);
            Text summary = CreateLabel(infoWell, "Summary", "Season 1", 15, TextLight, font, Vector2.zero, new Vector2(520f, 100f));
            Text result = CreateLabel(card, "Result", "", 15, new Color(0.45f, 0.95f, 0.55f, 1f), boldFont, new Vector2(0f, -46f), new Vector2(580f, 36f));

            Button triggerBtn = CreateButton(card, "Btn_TriggerAshfall", "Begin The Great Ashfall", BtnPrimary, boldFont, null, new Vector2(-124f, -124f), new Vector2(236f, 48f));
            AddFrameOutline(triggerBtn.gameObject, GoldTrim, 1.4f);
            UnityEventTools.AddVoidPersistentListener(triggerBtn.onClick, seasonUI.RequestTriggerReset);

            Button closeBtn = CreateButton(card, "Btn_CloseSeason", "Close", BtnSecondary, boldFont, null, new Vector2(142f, -124f), new Vector2(170f, 48f));
            AddFrameOutline(closeBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(closeBtn.onClick, seasonUI.Close);

            GameObject confirmRoot = CreatePanel(panel, "SeasonConfirmDialog", new Color(0f, 0f, 0f, 0.78f), null);
            GameObject confirmCard = CreateAnchoredBox(confirmRoot, "SeasonConfirmCard", new Vector2(500f, 224f), PanelCard, null);
            AddFrameOutline(confirmCard, GoldTrim, 1.6f);
            CreateLabel(confirmCard, "ConfirmPrompt", "Ascend to the next Season and forge your Unstable Ember into Ember Sparks?", 15, TextLight, font, new Vector2(0f, 38f), new Vector2(440f, 76f));
            Button yesBtn = CreateButton(confirmCard, "Btn_SeasonYes", "Ascend Season", BtnPrimary, boldFont, null, new Vector2(-104f, -56f), new Vector2(170f, 42f));
            AddFrameOutline(yesBtn.gameObject, GoldTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(yesBtn.onClick, seasonUI.ConfirmTriggerReset);
            Button noBtn = CreateButton(confirmCard, "Btn_SeasonNo", "Cancel", BtnSecondary, boldFont, null, new Vector2(104f, -56f), new Vector2(170f, 42f));
            AddFrameOutline(noBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(noBtn.onClick, seasonUI.CancelTriggerReset);

            seasonUI.Configure(panel, confirmRoot, summary, result, seasonMgr, avatar);
            confirmRoot.SetActive(false);
            panel.SetActive(false);
        }

        private static void BuildCreditsOverlay(GameObject canvas, Font font, Font boldFont, CreditsOverlayUI credits)
        {
            Sprite logoSprite = EnsureAndLoadUiSprite("Assets/_Project/Art/UI/Eldoria_Logo.png", pointFilter: true);
            bool hasLogo = logoSprite != null;

            GameObject panel = CreatePanel(canvas, "Overlay_Credits", new Color(0.02f, 0.03f, 0.05f, 0.88f), null);
            GameObject card = CreateAnchoredBox(panel, "CreditsCard", new Vector2(720f, hasLogo ? 600f : 520f), PanelCard, null);
            AddFrameOutline(card, GoldTrim, 1.8f);

            if (hasLogo)
            {
                GameObject logoFrame = CreateRectPanel(card, "LogoBanner", new Color(0.06f, 0.07f, 0.09f, 1f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 214f), new Vector2(240f, 134f));
                AddFrameOutline(logoFrame, GoldTrim, 1.3f);
                GameObject logoImgGo = CreateRectPanel(logoFrame, "LogoImage", Color.white, logoSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(236f, 130f));
                Image logoImg = logoImgGo.GetComponent<Image>();
                logoImg.type = Image.Type.Simple;
                logoImg.preserveAspect = true;
                logoImg.raycastTarget = false;
                CreateDividerLine(card, 134f, 640f, BronzeTrim);
            }
            else
            {
                CreateLabel(card, "Title", "CREDITS", 22, AccentGold, boldFont, new Vector2(0f, 214f), new Vector2(640f, 32f));
                CreateDividerLine(card, 186f, 640f, BronzeTrim);
            }

            GameObject bodyWell = CreateRectPanel(card, "CreditsWell", new Color(0.05f, 0.06f, 0.09f, 0.96f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, hasLogo ? -28f : 4f), new Vector2(640f, hasLogo ? 304f : 320f));
            AddFrameOutline(bodyWell, BronzeTrim, 1.1f);
            Text body = CreateLabel(bodyWell, "CreditsBody", "", 13, TextLight, font, Vector2.zero, new Vector2(604f, hasLogo ? 284f : 300f));

            Button closeBtn = CreateButton(card, "Btn_CloseCredits", "Close", BtnPrimary, boldFont, null, new Vector2(0f, hasLogo ? -238f : -204f), new Vector2(190f, 44f));
            AddFrameOutline(closeBtn.gameObject, GoldTrim, 1.4f);
            UnityEventTools.AddVoidPersistentListener(closeBtn.onClick, credits.Close);
            credits.Configure(panel, body);
            panel.SetActive(false);
        }

        private static void BuildWelcomeNoticeOverlay(
            GameObject canvas, Font font, Font boldFont, Sprite solidSprite, WelcomeNoticeOverlayUI notice)
        {
            Sprite logoSprite = EnsureAndLoadUiSprite("Assets/_Project/Art/UI/Eldoria_Logo.png", pointFilter: true);
            GameObject panel = CreatePanel(canvas, "Overlay_WelcomeNotice", new Color(0.02f, 0.03f, 0.05f, 0.88f), null);
            GameObject card = CreateAnchoredBox(panel, "WelcomeNoticeCard", new Vector2(780f, 650f), PanelCard, null);
            AddFrameOutline(card, GoldTrim, 1.8f);

            if (logoSprite != null)
            {
                GameObject logoFrame = CreateRectPanel(card, "LogoBanner", new Color(0.06f, 0.07f, 0.09f, 1f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 250f), new Vector2(210f, 118f));
                AddFrameOutline(logoFrame, GoldTrim, 1.2f);
                GameObject logoImgGo = CreateRectPanel(logoFrame, "LogoImage", Color.white, logoSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(204f, 112f));
                Image logoImg = logoImgGo.GetComponent<Image>();
                logoImg.type = Image.Type.Simple;
                logoImg.preserveAspect = true;
                logoImg.raycastTarget = false;
            }
            else
            {
                CreateLabel(card, "Title", "ELDORIA: ASHFALL CHRONICLES — NOTICE", 20, AccentGold, boldFont, new Vector2(0f, 266f), new Vector2(700f, 32f));
            }

            CreateDividerLine(card, 180f, 710f, BronzeTrim);

            GameObject bodyWell = CreateRectPanel(card, "NoticeWell", new Color(0.045f, 0.055f, 0.085f, 0.96f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 34f), new Vector2(710f, 276f));
            AddFrameOutline(bodyWell, BronzeTrim, 1.2f);
            Text body = CreateLabel(bodyWell, "NoticeBody", "", 13, TextLight, font, Vector2.zero, new Vector2(676f, 256f));
            body.alignment = TextAnchor.UpperLeft;
            body.supportRichText = true;

            // Dedicated prominent gold-bordered Contact & Feedback banner (never clipped)
            GameObject contactWell = CreateRectPanel(card, "ContactBanner", new Color(0.08f, 0.07f, 0.05f, 0.98f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -146f), new Vector2(710f, 68f));
            AddFrameOutline(contactWell, GoldTrim, 1.4f);
            Text contactLbl = CreateLabel(contactWell, "ContactBannerText", "", 13, TextLight, font, Vector2.zero, new Vector2(680f, 56f));
            contactLbl.alignment = TextAnchor.MiddleCenter;
            contactLbl.supportRichText = true;

            // Checkbox Toggle: Don't show again for this version
            GameObject toggleGo = new GameObject("Toggle_DontShowAgain", typeof(RectTransform), typeof(Toggle));
            toggleGo.transform.SetParent(card.transform, false);
            var tRt = toggleGo.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0.5f, 0.5f);
            tRt.anchorMax = new Vector2(0.5f, 0.5f);
            tRt.anchoredPosition = new Vector2(-200f, -206f);
            tRt.sizeDelta = new Vector2(300f, 28f);

            GameObject cbBg = CreateRectPanel(toggleGo, "Background", new Color(0.06f, 0.07f, 0.11f, 1f), solidSprite, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(20f, 20f));
            AddFrameOutline(cbBg, BronzeTrim, 1f);
            GameObject cbCheck = CreateRectPanel(cbBg, "Checkmark", AccentGold, solidSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12f, 12f));
            Text cbLbl = CreateLabel(toggleGo, "Label", "Don't show again for this version", 12, TextMuted, font, new Vector2(16f, 0f), new Vector2(260f, 24f));
            cbLbl.alignment = TextAnchor.MiddleLeft;

            Toggle tComp = toggleGo.GetComponent<Toggle>();
            tComp.targetGraphic = cbBg.GetComponent<Image>();
            tComp.graphic = cbCheck.GetComponent<Image>();
            tComp.isOn = false;

            Button copyBtn = CreateButton(card, "Btn_CopyEmail", "Copy Email", BtnSecondary, boldFont, null, new Vector2(72f, -264f), new Vector2(180f, 44f));
            AddFrameOutline(copyBtn.gameObject, BronzeTrim, 1.3f);
            Text copyLbl = copyBtn.GetComponentInChildren<Text>();
            UnityEventTools.AddVoidPersistentListener(copyBtn.onClick, notice.CopyContactEmailClicked);

            Button continueBtn = CreateButton(card, "Btn_ContinueNotice", "Continue", BtnPrimary, boldFont, null, new Vector2(266f, -264f), new Vector2(174f, 44f));
            AddFrameOutline(continueBtn.gameObject, GoldTrim, 1.5f);
            UnityEventTools.AddVoidPersistentListener(continueBtn.onClick, notice.Close);

            notice.Configure(panel, body, tComp, copyLbl, contactLbl);
            panel.SetActive(false);
        }

        private static void BuildTutorialOverlay(
            GameObject canvas, Font font, Font boldFont, Sprite solidSprite, TutorialOverlayUI tutorial, ScreenFlowController flow)
        {
            GameObject panel = CreatePanel(canvas, "Overlay_Tutorial", new Color(0.02f, 0.03f, 0.05f, 0.88f), null);
            GameObject card = CreateAnchoredBox(panel, "TutorialCard", new Vector2(880f, 620f), PanelCard, null);
            AddFrameOutline(card, GoldTrim, 1.8f);

            CreateLabel(card, "Title", "HOW TO PLAY — ELDORIA GUIDE", 22, AccentGold, boldFont, new Vector2(0f, 272f), new Vector2(780f, 34f));
            CreateDividerLine(card, 246f, 816f, BronzeTrim);

            string[] tabDefaults = { "1. Controls", "2. Combat & Classes", "3. Realms & Co-op", "4. Loot & Seasons" };
            var tabBtns = new Button[4];
            var tabBgs = new Image[4];
            var tabBorders = new Outline[4];
            for (int i = 0; i < 4; i++)
            {
                float tx = -309f + i * 206f;
                Button tabBtn = CreateButton(card, $"Btn_TutorialTab_{i}", tabDefaults[i], new Color(0.09f, 0.10f, 0.14f, 0.96f), boldFont, null, new Vector2(tx, 212f), new Vector2(196f, 38f));
                Text tLbl = tabBtn.GetComponentInChildren<Text>();
                if (tLbl != null) tLbl.fontSize = 13;
                tabBorders[i] = AddFrameOutline(tabBtn.gameObject, BronzeTrim, 1.1f);
                tabBgs[i] = tabBtn.GetComponent<Image>();
                tabBtns[i] = tabBtn;
                UnityEventTools.AddIntPersistentListener(tabBtn.onClick, tutorial.SelectPage, i);
            }

            Text sectionTitle = CreateLabel(card, "TutorialSectionTitle", "CONTROLS & NAVIGATION", 15, AccentGold, boldFont, new Vector2(0f, 172f), new Vector2(810f, 26f));
            sectionTitle.alignment = TextAnchor.MiddleLeft;

            GameObject bodyWell = CreateRectPanel(card, "TutorialBodyWell", new Color(0.045f, 0.055f, 0.085f, 0.96f), null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -24f), new Vector2(816f, 356f));
            AddFrameOutline(bodyWell, BronzeTrim, 1.2f);

            var vpGo = new GameObject("TutorialViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            vpGo.transform.SetParent(bodyWell.transform, false);
            var vpRt = vpGo.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(16f, 12f);
            vpRt.offsetMax = new Vector2(-24f, -12f);
            var vpImg = vpGo.GetComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0.001f);
            vpImg.raycastTarget = true;

            Text bodyText = CreateLabel(vpGo, "TutorialBody", "", 14, TextLight, font, Vector2.zero, Vector2.zero);
            RectTransform textRt = bodyText.rectTransform;
            textRt.anchorMin = new Vector2(0f, 1f);
            textRt.anchorMax = new Vector2(1f, 1f);
            textRt.pivot = new Vector2(0.5f, 1f);
            textRt.anchoredPosition = Vector2.zero;
            textRt.sizeDelta = Vector2.zero;
            bodyText.alignment = TextAnchor.UpperLeft;
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            bodyText.supportRichText = true;
            bodyText.lineSpacing = 1.18f;
            bodyText.raycastTarget = false;

            var fitter = bodyText.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sbGo = new GameObject("TutorialScrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(bodyWell.transform, false);
            var sbRt = sbGo.GetComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(1f, 0.5f);
            sbRt.anchoredPosition = new Vector2(-6f, 0f);
            sbRt.sizeDelta = new Vector2(10f, -14f);
            var sbBg = sbGo.GetComponent<Image>();
            sbBg.sprite = solidSprite;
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
            handleImg.sprite = solidSprite;
            handleImg.color = new Color(0.66f, 0.49f, 0.22f, 0.92f);

            var scrollbar = sbGo.GetComponent<Scrollbar>();
            scrollbar.targetGraphic = handleImg;
            scrollbar.handleRect = handleRt;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;

            var scroll = bodyWell.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 28f;
            scroll.viewport = vpRt;
            scroll.content = textRt;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

            Button prevBtn = CreateButton(card, "Btn_TutorialPrev", "< Previous", BtnSecondary, boldFont, null, new Vector2(-328f, -252f), new Vector2(136f, 42f));
            AddFrameOutline(prevBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(prevBtn.onClick, tutorial.PreviousPage);

            Text pageCounter = CreateLabel(card, "Txt_TutorialPage", "Page 1 / 4", 13, TextMuted, boldFont, new Vector2(-192f, -252f), new Vector2(120f, 32f));

            Button nextBtn = CreateButton(card, "Btn_TutorialNext", "Next >", BtnSecondary, boldFont, null, new Vector2(-56f, -252f), new Vector2(136f, 42f));
            AddFrameOutline(nextBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(nextBtn.onClick, tutorial.NextPage);

            Button startSimBtn = CreateButton(card, "Btn_TutorialStartSim", "Start Training", BtnPrimary, boldFont, null, new Vector2(124f, -252f), new Vector2(192f, 42f));
            AddFrameOutline(startSimBtn.gameObject, GoldTrim, 1.4f);
            UnityEventTools.AddVoidPersistentListener(startSimBtn.onClick, tutorial.Close);
            UnityEventTools.AddVoidPersistentListener(startSimBtn.onClick, flow.StartTutorialSimulationClicked);

            Button closeTutBtn = CreateButton(card, "Btn_TutorialClose", "Close", BtnSecondary, boldFont, null, new Vector2(316f, -252f), new Vector2(160f, 42f));
            AddFrameOutline(closeTutBtn.gameObject, BronzeTrim, 1.2f);
            UnityEventTools.AddVoidPersistentListener(closeTutBtn.onClick, tutorial.Close);

            tutorial.Configure(panel, sectionTitle, bodyText, pageCounter, tabBtns, tabBgs, tabBorders, prevBtn, nextBtn, scroll);
            panel.SetActive(false);
        }

        private static void WireAudioClips(AudioMixManager audio)
        {
            AudioClip LoadClip(string relPath) => AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/_Project/Audio/" + relPath);

            audio.ConfigureClips(
                LoadClip("BGM/bgm_sanctuary_hub.wav"),
                LoadClip("BGM/bgm_crypt_combat.wav"),
                LoadClip("BGM/bgm_boss_malakor.wav"),
                LoadClip("SFX/sfx_boss_telegraph.wav"),
                LoadClip("SFX/sfx_cleave_hit.wav"),
                LoadClip("SFX/sfx_crit_hit.wav"),
                LoadClip("SFX/sfx_dash_whoosh.wav"),
                LoadClip("SFX/sfx_drop_ash.wav"),
                LoadClip("SFX/sfx_drop_legendary.wav"),
                LoadClip("SFX/sfx_ember_cast.wav"),
                LoadClip("SFX/sfx_husk_burst.wav"),
                LoadClip("SFX/sfx_potion.wav"),
                LoadClip("SFX/sfx_shield_block.wav"),
                LoadClip("SFX/sfx_ui_forge.wav"));
        }

        private static void EnsureEventSystem()
        {
            EventSystem es = Object.FindFirstObjectByType<EventSystem>();
            if (es == null)
            {
                var esGo = new GameObject("EventSystem");
                es = esGo.AddComponent<EventSystem>();
            }

            if (es.GetComponent<InputSystemUIInputModule>() == null)
                es.gameObject.AddComponent<InputSystemUIInputModule>();
        }

        private static Font ResolveFont()
        {
            Font font = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/Art/UI/Fonts/Inter-Regular.ttf");
            if (font != null)
                return font;

            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
                font = Font.CreateDynamicFontFromOSFont("Arial", 16);
            return font;
        }

        private static Font ResolveBoldFont(Font fallback)
        {
            Font bold = AssetDatabase.LoadAssetAtPath<Font>("Assets/_Project/Art/UI/Fonts/Inter-SemiBold.ttf");
            return bold != null ? bold : fallback;
        }

        private static Outline AddFrameOutline(GameObject go, Color color, float thickness)
        {
            if (go == null) return null;
            Outline outline = go.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(thickness, -thickness);
            return outline;
        }

        private static GameObject CreateDividerLine(GameObject parent, float yPos, float width, Color color)
        {
            return CreateRectPanel(parent, "Divider", color, null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, yPos), new Vector2(width, 1.5f));
        }

        private static void ConfigureButtonColors(Button btn, Color baseColor)
        {
            if (btn == null) return;
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.16f, 1.12f, 1.06f, 1f);
            cb.pressedColor = new Color(0.80f, 0.78f, 0.75f, 1f);
            cb.selectedColor = Color.white;
            cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.6f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.08f;
            btn.colors = cb;
        }

        private static void AnchorLeftCenter(RectTransform rt)
        {
            if (rt == null) return;
            Vector2 pos = rt.anchoredPosition;
            Vector2 size = rt.sizeDelta;
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        private static RectTransform[] AddBarSegmentTicks(GameObject parent, float centerX, float centerY, float barWidth, float barHeight, Sprite barSprite)
        {
            Color tickColor = new Color(0.02f, 0.02f, 0.04f, 0.45f);
            var ticks = new RectTransform[3];
            for (int i = 1; i <= 3; i++)
            {
                float x = centerX - barWidth * 0.5f + barWidth * (i * 0.25f);
                GameObject tick = CreateRectPanel(parent, $"HpTick_{i}", tickColor, barSprite, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x, centerY), new Vector2(1.5f, barHeight));
                tick.GetComponent<Image>().raycastTarget = false;
                ticks[i - 1] = tick.GetComponent<RectTransform>();
            }
            return ticks;
        }

        private static Sprite[] ResolveClassPortraits()
        {
            return new[]
            {
                FirstAnimationFrame("Assets/_Project/Art/Animations/AshWarden/IdleDown.anim"),
                FirstAnimationFrame("Assets/_Project/Art/Animations/FlameWeaver/IdleDown.anim"),
                FirstAnimationFrame("Assets/_Project/Art/Animations/HellBlade/IdleDown.anim")
            };
        }

        private static Sprite FirstAnimationFrame(string clipPath)
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (clip == null) return null;
            foreach (EditorCurveBinding binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
            {
                ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
                if (keys != null && keys.Length > 0 && keys[0].value is Sprite sp)
                    return sp;
            }
            return null;
        }

        private static Sprite[] LoadClassSkillIcons(string classKey)
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var sprites = new Sprite[5];
            for (int i = 0; i < 5; i++)
            {
                string path = $"Assets/_Project/Art/UI/Skills_Pixel/icon_{classKey}_{i}.png";
                sprites[i] = EnsureAndLoadUiSprite(path, pointFilter: true);
            }
            return sprites;
        }

        private static Sprite EnsureAndLoadUiSprite(string assetPath, bool pointFilter = false)
        {
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath) == null)
                return null;

            FilterMode desiredFilter = pointFilter ? FilterMode.Point : FilterMode.Bilinear;
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer &&
                (importer.textureType != TextureImporterType.Sprite
                 || importer.mipmapEnabled
                 || importer.filterMode != desiredFilter
                 || (pointFilter && importer.textureCompression != TextureImporterCompression.Uncompressed)))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.filterMode = desiredFilter;
                importer.mipmapEnabled = false;
                if (pointFilter)
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static Sprite LoadFirstSprite(string assetPath)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(assetPath))
            {
                if (asset is Sprite sp)
                    return sp;
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static GameObject CreateChild(GameObject parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            return go;
        }

        private static GameObject CreatePanel(GameObject parent, string name, Color color, Sprite sprite)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent.transform, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            Image img = go.GetComponent<Image>();
            img.color = color;
            img.sprite = sprite;
            img.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
            return go;
        }

        private static GameObject CreateAnchoredBox(GameObject parent, string name, Vector2 size, Color color, Sprite sprite)
        {
            return CreateRectPanel(parent, name, color, sprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size);
        }

        private static GameObject CreateRectPanel(
            GameObject parent, string name, Color color, Sprite sprite,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent.transform, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            Image img = go.GetComponent<Image>();
            img.color = color;
            img.sprite = sprite;
            img.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
            return go;
        }

        private static Text CreateLabel(GameObject parent, string name, string content, int size, Color color, Font font, Vector2 pos, Vector2 boxSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent.transform, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = boxSize;
            Text t = go.GetComponent<Text>();
            t.text = content;
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        private static Text CreateBarOverlayLabel(GameObject parent, string name, string content, int size, Font font, Vector2 pos, Vector2 boxSize)
        {
            Text t = CreateLabel(parent, name, content, size, Color.white, font, pos, boxSize);
            t.fontStyle = FontStyle.Bold;
            t.raycastTarget = false;
            Outline outline = t.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.92f);
            outline.effectDistance = new Vector2(1.2f, -1.2f);
            return t;
        }

        private static Button CreateButton(GameObject parent, string name, string label, Color bgColor, Font font, Sprite sprite, Vector2 pos, Vector2 size)
        {
            GameObject go = CreateRectPanel(parent, name, bgColor, sprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            Button btn = go.AddComponent<Button>();
            ConfigureButtonColors(btn, bgColor);
            CreateLabel(go, "Text", label, 14, TextLight, font, Vector2.zero, size - new Vector2(12f, 6f));
            return btn;
        }

        private static InputField CreateInputField(GameObject parent, string name, string initialText, string placeholderText, Font font, Sprite sprite, Vector2 pos, Vector2 size)
        {
            GameObject go = CreateRectPanel(parent, name, new Color(0.05f, 0.06f, 0.09f, 1f), sprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            InputField field = go.AddComponent<InputField>();

            Text textComp = CreateLabel(go, "Text", initialText, 14, TextLight, font, Vector2.zero, size - new Vector2(18f, 8f));
            textComp.alignment = TextAnchor.MiddleLeft;
            textComp.supportRichText = false;

            Text placeholderComp = CreateLabel(go, "Placeholder", placeholderText, 14, new Color(0.52f, 0.55f, 0.62f, 0.85f), font, Vector2.zero, size - new Vector2(18f, 8f));
            placeholderComp.alignment = TextAnchor.MiddleLeft;

            field.textComponent = textComp;
            field.placeholder = placeholderComp;
            field.text = initialText;
            return field;
        }

        private static Image CreateFilledBar(GameObject parent, string name, Color fillColor, Sprite sprite, Vector2 pos, Vector2 size, bool createBg = true)
        {
            if (createBg)
                CreateRectPanel(parent, name + "_Bg", new Color(0.05f, 0.05f, 0.07f, 0.96f), sprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);

            Vector2 fillSize = new Vector2(Mathf.Max(4f, size.x - 4f), Mathf.Max(2f, size.y - (size.y >= 12f ? 4f : 2f)));
            GameObject fillGo = CreateRectPanel(parent, name, fillColor, sprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, fillSize);
            Image fillImg = fillGo.GetComponent<Image>();
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            fillImg.fillAmount = 1f;
            return fillImg;
        }

        private static Sprite ResolveSolidWhiteSprite()
        {
            const string solidPath = "Assets/_Project/Prefabs/UI_Network/UI_SolidWhite.png";
            Sprite existing = AssetDatabase.LoadAssetAtPath<Sprite>(solidPath);
            if (existing != null)
                return existing;

            string fullPath = System.IO.Path.GetFullPath(solidPath);
            string dir = System.IO.Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir) && !System.IO.Directory.Exists(dir))
                System.IO.Directory.CreateDirectory(dir);

            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            var pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = Color.white;
            tex.SetPixels(pixels);
            tex.Apply();
            System.IO.File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(solidPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(solidPath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(solidPath);
        }

        private static Slider CreateSliderRow(GameObject parent, string label, float yPos, Font font, Sprite sprite)
        {
            Text lbl = CreateLabel(parent, $"Lbl_{label}", label, 13, TextLight, font, new Vector2(-180f, yPos), new Vector2(320f, 26f));
            lbl.alignment = TextAnchor.MiddleLeft;

            GameObject sliderGo = new GameObject($"Slider_{label}", typeof(RectTransform));
            sliderGo.transform.SetParent(parent.transform, false);
            RectTransform rt = sliderGo.GetComponent<RectTransform>();
            rt.anchoredPosition = new Vector2(160f, yPos);
            rt.sizeDelta = new Vector2(360f, 22f);

            GameObject bg = CreatePanel(sliderGo, "Background", new Color(0.05f, 0.06f, 0.09f, 1f), null);
            AddFrameOutline(bg, BronzeTrim, 1f);
            GameObject fillArea = CreatePanel(sliderGo, "FillArea", Color.clear, null);
            GameObject fill = CreatePanel(fillArea, "Fill", BtnPrimary, null);
            GameObject handleArea = CreatePanel(sliderGo, "HandleArea", Color.clear, null);
            GameObject handle = CreateRectPanel(handleArea, "Handle", AccentGold, null, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16f, 24f));
            AddFrameOutline(handle, new Color(0.12f, 0.08f, 0.03f, 1f), 1f);

            Slider slider = sliderGo.AddComponent<Slider>();
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.handleRect = handle.GetComponent<RectTransform>();
            slider.targetGraphic = handle.GetComponent<Image>();
            return slider;
        }

        private static Text CreateScrollableChatLog(GameObject logWell, Font font, Sprite solidSprite, out ScrollRect scroll)
        {
            var vpGo = new GameObject("ChatViewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
            vpGo.transform.SetParent(logWell.transform, false);
            var vpRt = vpGo.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = new Vector2(8f, 6f);
            vpRt.offsetMax = new Vector2(-18f, -5f);
            var vpImg = vpGo.GetComponent<Image>();
            vpImg.color = new Color(0f, 0f, 0f, 0.001f);
            vpImg.raycastTarget = true;

            Text chatLog = CreateLabel(vpGo, "ChatLog", "[System] Entered the realm.", 14, TextLight, font, Vector2.zero, Vector2.zero);
            RectTransform textRt = chatLog.rectTransform;
            textRt.anchorMin = new Vector2(0f, 1f);
            textRt.anchorMax = new Vector2(1f, 1f);
            textRt.pivot = new Vector2(0.5f, 1f);
            textRt.anchoredPosition = Vector2.zero;
            textRt.sizeDelta = Vector2.zero;
            chatLog.alignment = TextAnchor.UpperLeft;
            chatLog.horizontalOverflow = HorizontalWrapMode.Wrap;
            chatLog.verticalOverflow = VerticalWrapMode.Overflow;
            chatLog.supportRichText = true;
            chatLog.lineSpacing = 1.08f;
            chatLog.raycastTarget = false;

            var fitter = chatLog.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sbGo = new GameObject("ChatScrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            sbGo.transform.SetParent(logWell.transform, false);
            var sbRt = sbGo.GetComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(1f, 0.5f);
            sbRt.anchoredPosition = new Vector2(-4f, 0f);
            sbRt.sizeDelta = new Vector2(10f, -10f);
            var sbBg = sbGo.GetComponent<Image>();
            sbBg.sprite = solidSprite;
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
            handleImg.sprite = solidSprite;
            handleImg.color = new Color(0.66f, 0.49f, 0.22f, 0.92f);

            var scrollbar = sbGo.GetComponent<Scrollbar>();
            scrollbar.targetGraphic = handleImg;
            scrollbar.handleRect = handleRt;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;

            scroll = logWell.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 24f;
            scroll.viewport = vpRt;
            scroll.content = textRt;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;

            return chatLog;
        }

        private static void DestroyIfPresent(string objectName)
        {
            GameObject existing = GameObject.Find(objectName);
            if (existing != null)
                Object.DestroyImmediate(existing);
        }

#if ELDORIA_NGO
        private static GameObject BuildAndRegisterServerRelayPrefab(NetworkManager netMgr)
        {
            GameObject temp = new GameObject("M3_ServerWorldRelay");
            temp.AddComponent<NetworkObject>();
            temp.AddComponent<ServerWorldRelay>();
            PrefabUtility.SaveAsPrefabAsset(temp, ServerRelayPrefabPath);
            Object.DestroyImmediate(temp);

            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ServerRelayPrefabPath);
            NetworkPrefabsList defaultList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
            if (defaultList != null && prefabAsset != null)
            {
                if (!defaultList.Contains(prefabAsset))
                {
                    defaultList.Add(new NetworkPrefab { Prefab = prefabAsset });
                    EditorUtility.SetDirty(defaultList);
                    AssetDatabase.SaveAssets();
                }

                if (netMgr != null && !netMgr.NetworkConfig.Prefabs.NetworkPrefabsLists.Contains(defaultList))
                    netMgr.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(defaultList);
            }

            return prefabAsset;
        }

        private static GameObject BuildAndRegisterPlayerAvatarPrefab(NetworkManager netMgr)
        {
            GameObject temp = new GameObject("M3_PlayerAvatar");
            temp.AddComponent<NetworkObject>();
            temp.AddComponent<NetworkPlayerAvatar>();
            PrefabUtility.SaveAsPrefabAsset(temp, AvatarPrefabPath);
            Object.DestroyImmediate(temp);

            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(AvatarPrefabPath);
            NetworkPrefabsList defaultList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/DefaultNetworkPrefabs.asset");
            if (defaultList != null && prefabAsset != null)
            {
                if (!defaultList.Contains(prefabAsset))
                {
                    defaultList.Add(new NetworkPrefab { Prefab = prefabAsset });
                    EditorUtility.SetDirty(defaultList);
                    AssetDatabase.SaveAssets();
                }

                if (netMgr != null && !netMgr.NetworkConfig.Prefabs.NetworkPrefabsLists.Contains(defaultList))
                    netMgr.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(defaultList);
            }

            return prefabAsset;
        }
#endif
    }
}
