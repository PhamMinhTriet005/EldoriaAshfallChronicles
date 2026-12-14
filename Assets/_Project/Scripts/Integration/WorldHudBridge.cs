using System;
using System.Collections.Generic;
using System.Reflection;
using Eldoria.AI;
using Eldoria.AI.Dungeon;
using Eldoria.AI.Sandbox;
using Eldoria.Audio;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.Network;
using Eldoria.PhysicsSystems;
using Eldoria.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Eldoria.Integration
{
    /// <summary>
    /// Production 3-in-1 integration bridge connecting:
    /// - M3 (5-Screen Flow, Combat HUD 1.1x + XP bar, Chat, Settings, AudioMixManager, ZoneRouter, NGO)
    /// - M2 (M2DungeonBootstrap, M2MapModeController, 5-Zone Dungeon, Contested Frontier, Loot/Wallet/Progression)
    /// - M1 (PlayerCombatant, PlayerController, SkillCaster, class visuals & combat SFX)
    /// </summary>
    public sealed class WorldHudBridge : MonoBehaviour
    {
        [Header("M3 References")]
        [SerializeField] private ScreenFlowController screenFlow;
        [SerializeField] private ZoneRouter zoneRouter;
        [SerializeField] private PvPFlagController pvpController;
        [SerializeField] private SettingsOverlayUI settingsOverlay;
        [SerializeField] private NetworkPlayerAvatar m3Avatar;
        [SerializeField] private AudioMixManager audioMix;
        [SerializeField] private RectTransform floatingBubbleRect;
        [SerializeField] private GameObject quickTestDock;

        [Header("M2 & Integration References (auto-discovered if null)")]
        [SerializeField] private M2DungeonBootstrap m2Bootstrap;
        [SerializeField] private M2MapModeController mapModeController;
        [SerializeField] private WorldOverlayUI worldOverlay;
        [SerializeField] private RemoteAllyVisualController remoteAllies;
        [SerializeField] private FloatingDamageNumbersController floatingDamageNumbers;
        [SerializeField] private NetworkEnemySyncController enemySync;
        [SerializeField] private NetworkLootSyncController lootSync;
        [SerializeField] private MinimapController minimap;
        [SerializeField] private PlayerProgressSyncController progressSync;
        [SerializeField] private TutorialSimulationController tutorialSim;

        private PlayerCombatant combatant;
        private PlayerController controller;
        private SkillCaster caster;
        private PlayerWallet wallet;
        private PlayerProgression progression;
        private PlayerInventory inventory;
        private M2SandboxUI m2SandboxUi;
        private FloatingChatBubble floatingBubble;
        private NetworkSessionController sessionController;
        private static readonly FieldInfo CombatantFactionField =
            typeof(PlayerCombatant).GetField("faction", BindingFlags.Instance | BindingFlags.NonPublic);

        public const float BossHudEnterDistance = 18.0f;
        public const float BossHudExitDistance = 24.0f;

        private bool bound;
        private bool wasCombatScreen;
        private bool wasHubScreen;
        private bool wasInTutorial;
        private bool worldSuspendedForMenu;
        private bool needsWorldWakeSwitch;
        private bool wasBossActive;
        private bool wasBossStaggered;
        private string lastBossWarning = string.Empty;
        private IBossHudSource trackedBossSource;

        private ZoneId lastSyncedZone = ZoneId.SanctuaryOfCinders;
        private SandboxMapMode lastSyncedMapMode = SandboxMapMode.EntranceHub;
        private CharacterClassType? lastAppliedAvatarClass;

        private int lastHp = -1;
        private int lastMaxHp = -1;
        private float lastShield = -1f;
        private float lastEmber = -1f;
        private float lastMaxEmber = -1f;
        private int lastPotions = -1;
        private int lastLevel = -1;
        private int lastCurrentXp = -1;
        private int lastXpToNext = -1;
        private int lastUnstableEmber = -1;
        private int lastSparks = -1;
        private float lastAtk = -1f;
        private float lastArmor = -1f;
        private float lastAspd = -1f;
        private float lastPoiseBonus = -1f;
        private float lastCrit = -1f;
        private float lastMoveSpeed = -1f;
        private int lastSyncedAvatarUnbanked;
        private int lastSyncedAvatarSparks;
        private CharacterClassType lastClassType;
        private float nonDungeonRespawnTimer = -1f;
        private const float NonDungeonRespawnDelaySeconds = 2.5f;
        private bool serverDummyPlayerNeutralized;
        private bool wasConnectedToOfficialDedicated;

        private int lastBossHp = -1;
        private float lastBossPoise = -1f;
        private int lastBossPhase = -1;
        private string lastBossName = string.Empty;

        private readonly SkillSlotSnapshot[] skillSlots = new SkillSlotSnapshot[5];
        private readonly int[] lastSkillCdTenths = new int[5];
        private readonly bool[] lastSkillUnlocked = new bool[5];
        private readonly bool[] lastSkillEnoughEmber = new bool[5];
        private readonly string[] lastSkillNames = new string[5];

        public void Configure(
            M2DungeonBootstrap bootstrap,
            M2MapModeController mapMode,
            ScreenFlowController flow,
            ZoneRouter router,
            PvPFlagController pvp,
            SettingsOverlayUI settings,
            NetworkPlayerAvatar avatar,
            AudioMixManager audio,
            RectTransform bubbleRect,
            GameObject dock,
            WorldOverlayUI overlay,
            RemoteAllyVisualController allies = null,
            FloatingDamageNumbersController floatingNumbers = null,
            NetworkEnemySyncController enemySyncCtrl = null,
            MinimapController minimapCtrl = null,
            NetworkLootSyncController lootSyncCtrl = null,
            PlayerProgressSyncController progressSyncCtrl = null,
            TutorialSimulationController tutorialSimCtrl = null)
        {
            m2Bootstrap = bootstrap;
            mapModeController = mapMode;
            screenFlow = flow;
            zoneRouter = router;
            pvpController = pvp;
            settingsOverlay = settings;
            m3Avatar = avatar;
            audioMix = audio;
            floatingBubbleRect = bubbleRect;
            quickTestDock = dock;
            worldOverlay = overlay;
            remoteAllies = allies;
            floatingDamageNumbers = floatingNumbers;
            enemySync = enemySyncCtrl;
            lootSync = lootSyncCtrl;
            minimap = minimapCtrl;
            progressSync = progressSyncCtrl;
            tutorialSim = tutorialSimCtrl;
            if (enemySync != null)
                enemySync.Configure(zoneRouter);
            if (lootSync != null)
                lootSync.Configure(zoneRouter);
            if (minimap != null)
                minimap.Configure(screenFlow, zoneRouter, settingsOverlay, worldOverlay, m2Bootstrap, mapModeController, remoteAllies, enemySync);
            if (screenFlow != null)
                screenFlow.ExternalModalBlockingCheck = () => worldOverlay != null && worldOverlay.IsBlockingCombatInput;
        }

        private void OnEnable()
        {
            NetworkPlayerAvatar.NetworkPlayerDamageReceived += HandleIncomingNetworkPlayerDamage;
            M2EntranceHubBuilder.OnForgottenCryptPortalActivated = HandlePortalForgottenCrypt;
            M2EntranceHubBuilder.OnContestedFrontierPortalActivated = HandlePortalContestedFrontier;
            M2EntranceHubBuilder.OnStormveilSanctumPortalActivated = HandlePortalStormveilSanctum;
            OpenWorldZonePopulator.OnReturnToSanctuaryPortalActivated = HandleReturnToSanctuaryFromFrontier;
            if (screenFlow != null)
            {
                screenFlow.BeforeDisconnectOrLogout -= HandleBeforeDisconnectOrLogout;
                screenFlow.BeforeDisconnectOrLogout += HandleBeforeDisconnectOrLogout;
            }
        }

        private void OnDisable()
        {
            NetworkPlayerAvatar.NetworkPlayerDamageReceived -= HandleIncomingNetworkPlayerDamage;
            M2EntranceHubBuilder.OnForgottenCryptPortalActivated = null;
            M2EntranceHubBuilder.OnContestedFrontierPortalActivated = null;
            M2EntranceHubBuilder.OnStormveilSanctumPortalActivated = null;
            if (OpenWorldZonePopulator.OnReturnToSanctuaryPortalActivated == HandleReturnToSanctuaryFromFrontier)
                OpenWorldZonePopulator.OnReturnToSanctuaryPortalActivated = null;
            if (screenFlow != null)
                screenFlow.BeforeDisconnectOrLogout -= HandleBeforeDisconnectOrLogout;
        }

        private void HandlePortalForgottenCrypt()
        {
            screenFlow?.RequestEnterForgottenCryptFromHub();
        }

        private void HandlePortalContestedFrontier()
        {
            screenFlow?.RequestEnterContestedFrontierFromHub();
        }

        private void HandlePortalStormveilSanctum()
        {
            screenFlow?.RequestEnterStormveilSanctumFromHub();
        }

        private void HandleReturnToSanctuaryFromFrontier()
        {
            if (IsDedicatedHeadlessServer())
                return;

            progressSync?.SaveNow(immediate: true);
            if (sessionController == null)
                sessionController = FindFirstObjectByType<NetworkSessionController>(FindObjectsInactive.Include);

            wasConnectedToOfficialDedicated = false;
            if (sessionController != null && sessionController.IsConnectedToOfficialDedicatedServer)
                sessionController.StartOfflineSandbox();

            if (screenFlow != null)
                screenFlow.EnterZone(ZoneId.SanctuaryOfCinders);
            else
                mapModeController?.SwitchToHub();
        }

        private void HandleBeforeDisconnectOrLogout()
        {
            if (wasInTutorial || (tutorialSim != null && tutorialSim.IsRunning) || (screenFlow != null && screenFlow.IsTutorialSimulationActive))
            {
                tutorialSim?.EndSimulation();
                wasInTutorial = false;
            }

            if (progressSync != null)
            {
                if (!progressSync.SuppressPersistence)
                    progressSync.SaveNow(immediate: true);
                progressSync.SuppressPersistence = false;
                progressSync.ResetRestoreState();
            }

            lastAppliedAvatarClass = null;
            wasCombatScreen = false;
            wasHubScreen = false;
        }

        private void OnDestroy()
        {
            UnhookCombatEvents();
        }

        private void Update()
        {
            if (!bound)
                TryBindM2Entities();

            SuppressDuplicateM2Hud();

            NetworkPlayerAvatar activeAvatar = ResolveActiveAvatar();
            if (activeAvatar != null)
            {
                activeAvatar.SetAllowKeyboardMovement(false);
                activeAvatar.SetSuppressLocalHudPublish(true);
            }

            if (!bound || combatant == null || controller == null)
                return;

            if (IsDedicatedHeadlessServer())
            {
                NeutralizeLocalServerPlayer();
                controller.ReadLocalInput = false;
                combatant.SetInvulnerable(10f);
                if (remoteAllies != null)
                    remoteAllies.UpdateContext(null, Vector3.zero, true);
                if (floatingDamageNumbers != null)
                    floatingDamageNumbers.SetWorldVisible(false);

                SyncDungeonDeathRuleForActiveZone();
                UpdateDedicatedServerDynamicZone();
                if (zoneRouter != null && mapModeController != null && ZoneToMapMode(zoneRouter.CurrentZone) != mapModeController.CurrentMode)
                    SyncZoneToMapMode(forceDungeonReset: false);
                else
                    SyncZoneAndMapModeTwoWay(null);
                return;
            }

            GameScreenId currentScreen = screenFlow != null ? screenFlow.CurrentScreen : GameScreenId.Combat;
            bool inCombat = currentScreen == GameScreenId.Combat;
            bool inHubMenu = currentScreen == GameScreenId.Hub;
            bool inTutorial = screenFlow != null && screenFlow.IsTutorialSimulationActive && inCombat;
            bool worldVisible = inCombat || inHubMenu;

            if (!worldVisible)
            {
                controller.ReadLocalInput = false;
                if (!worldSuspendedForMenu)
                    SuspendWorldForMenu();
                return;
            }

            if (worldSuspendedForMenu)
            {
                worldSuspendedForMenu = false;
                if (combatant != null && !combatant.gameObject.activeSelf)
                    combatant.gameObject.SetActive(true);
                wasCombatScreen = false;
                wasHubScreen = false;
            }

            bool typingInUi = IsTypingInInputField();
            bool settingsOpen = settingsOverlay != null && settingsOverlay.IsOpen;
            bool overlayBlocking = (worldOverlay != null && worldOverlay.IsBlockingCombatInput)
                || (tutorialSim != null && tutorialSim.IsBlockingInput);

            controller.ReadLocalInput = inCombat && !typingInUi && !settingsOpen && !overlayBlocking;
            combatant.PvPEnabled = !inTutorial && pvpController != null && pvpController.IsPvPEnabled;
            if (activeAvatar != null)
            {
                combatant.ClientId = activeAvatar.NetworkOwnerClientId;
                if (CombatantFactionField != null && combatant.Faction != activeAvatar.Faction)
                    CombatantFactionField.SetValue(combatant, activeAvatar.Faction);
            }

            if (inTutorial)
            {
                if (!wasInTutorial)
                {
                    if (progressSync != null)
                    {
                        if (!progressSync.SuppressPersistence)
                            progressSync.SaveNow(immediate: true);
                        progressSync.SuppressPersistence = true;
                    }

                    ClearDungeonEncounterResidue();
                    floatingDamageNumbers?.ClearAll();
                    minimap?.InvalidateTerrainCache();
                    mapModeController?.SwitchToTutorialArena();
                    if (tutorialSim == null)
                        tutorialSim = GetComponent<TutorialSimulationController>();
                    tutorialSim?.BeginSimulation();
                    wasInTutorial = true;
                    wasCombatScreen = false;
                    wasHubScreen = false;
                    PushCombatantVitals(activeAvatar, force: true);
                    PushSkillSlots(force: true);
                }

                if (remoteAllies != null)
                    remoteAllies.UpdateContext(null, Vector3.zero, false);
                if (floatingDamageNumbers != null)
                    floatingDamageNumbers.SetWorldVisible(true);

                HandleIntegrationHotkeys(activeAvatar, typingInUi, settingsOpen, allowDungeonReset: false);
                PushCombatantVitals(activeAvatar, force: false);
                PushSkillSlots(force: false);
                PushActiveBossStatus();
                UpdateFloatingBubblePosition();
                return;
            }

            if (wasInTutorial)
            {
                tutorialSim?.EndSimulation();
                wasInTutorial = false;
                lastAppliedAvatarClass = null;
                wasCombatScreen = false;
                wasHubScreen = false;
                if (progressSync != null)
                {
                    progressSync.SuppressPersistence = false;
                    progressSync.ResetRestoreState();
                    if (!IsDedicatedHeadlessServer() && (sessionController == null || !sessionController.IsDedicatedServerMode))
                        progressSync.TryRestoreActiveProfileIfNeeded(activeAvatar);
                }
            }

            SyncDungeonDeathRuleForActiveZone();
            TickNonDungeonRespawn(activeAvatar);

            if (inHubMenu && !wasHubScreen)
            {
                ApplySelectedClassOnEnterCombat(activeAvatar);
                SyncZoneToMapMode(forceDungeonReset: false);
                PushCombatantVitals(activeAvatar, force: true);
                PushSkillSlots(force: true);
            }
            wasHubScreen = inHubMenu;

            if (inCombat && !wasCombatScreen)
            {
                ApplySelectedClassOnEnterCombat(activeAvatar);
                SyncZoneToMapMode(forceDungeonReset: true);
                PushCombatantVitals(activeAvatar, force: true);
                PushSkillSlots(force: true);
            }
            wasCombatScreen = inCombat;

            if (remoteAllies != null)
            {
                remoteAllies.UpdateContext(controller.BodySprite, combatant.transform.position, true);
            }

            if (floatingDamageNumbers != null)
                floatingDamageNumbers.SetWorldVisible(true);

            SyncZoneAndMapModeTwoWay(activeAvatar);
            if (inCombat)
                HandleIntegrationHotkeys(activeAvatar, typingInUi, settingsOpen);
            PushCombatantVitals(activeAvatar, force: false);
            PushSkillSlots(force: false);
            PushActiveBossStatus();
            UpdateFloatingBubblePosition();

            if (activeAvatar != null)
            {
                bool facingLeft = controller.BodySprite != null && controller.BodySprite.flipX;
                int curXp = progression != null ? progression.CurrentXP : 0;
                int nextXp = progression != null ? progression.XpToNextLevel : 0;
                activeAvatar.SyncRuntimeStateToNetwork(
                    combatant.transform.position,
                    facingLeft,
                    combatant.Level,
                    combatant.CurrentHP,
                    combatant.MaxHP,
                    combatant.Ember,
                    combatant.MaxEmber,
                    combatant.Shield,
                    combatant.PotionCharges,
                    curXp,
                    nextXp);
            }
        }

        private NetworkPlayerAvatar ResolveActiveAvatar()
        {
            if (NetworkPlayerAvatar.LocalInstance != null && NetworkPlayerAvatar.LocalInstance.IsNetworkSpawned)
                return NetworkPlayerAvatar.LocalInstance;
            return m3Avatar;
        }

        private void TryBindM2Entities()
        {
            if (m2Bootstrap == null)
                m2Bootstrap = FindAnyObjectByType<M2DungeonBootstrap>();

            if (m2Bootstrap == null || m2Bootstrap.PlayerCombatant == null)
                return;

            if (mapModeController == null)
                mapModeController = m2Bootstrap.GetComponent<M2MapModeController>();
            if (mapModeController != null)
                mapModeController.AllowF9Shortcut = false;

            if (screenFlow != null)
            {
                screenFlow.BeforeDisconnectOrLogout -= HandleBeforeDisconnectOrLogout;
                screenFlow.BeforeDisconnectOrLogout += HandleBeforeDisconnectOrLogout;
            }
            M2EntranceHubBuilder.OnForgottenCryptPortalActivated = HandlePortalForgottenCrypt;
            M2EntranceHubBuilder.OnContestedFrontierPortalActivated = HandlePortalContestedFrontier;
            M2EntranceHubBuilder.OnStormveilSanctumPortalActivated = HandlePortalStormveilSanctum;
            OpenWorldZonePopulator.OnReturnToSanctuaryPortalActivated = HandleReturnToSanctuaryFromFrontier;

            if (worldOverlay == null)
                worldOverlay = GetComponent<WorldOverlayUI>();

            if (remoteAllies == null)
                remoteAllies = GetComponent<RemoteAllyVisualController>();

            if (floatingDamageNumbers == null)
                floatingDamageNumbers = GetComponent<FloatingDamageNumbersController>();
            if (floatingDamageNumbers == null)
                floatingDamageNumbers = gameObject.AddComponent<FloatingDamageNumbersController>();

            if (enemySync == null)
                enemySync = GetComponent<NetworkEnemySyncController>();
            if (enemySync == null)
                enemySync = gameObject.AddComponent<NetworkEnemySyncController>();
            enemySync.Configure(zoneRouter);

            if (lootSync == null)
                lootSync = GetComponent<NetworkLootSyncController>();
            if (lootSync == null)
                lootSync = gameObject.AddComponent<NetworkLootSyncController>();
            lootSync.Configure(zoneRouter);

            if (minimap == null)
                minimap = GetComponent<MinimapController>();
            if (minimap == null)
                minimap = gameObject.AddComponent<MinimapController>();
            minimap.Configure(screenFlow, zoneRouter, settingsOverlay, worldOverlay, m2Bootstrap, mapModeController, remoteAllies, enemySync);

            if (screenFlow != null && screenFlow.ExternalModalBlockingCheck == null)
                screenFlow.ExternalModalBlockingCheck = () => worldOverlay != null && worldOverlay.IsBlockingCombatInput;

            combatant = m2Bootstrap.PlayerCombatant;
            controller = combatant.GetComponent<PlayerController>();
            caster = combatant.GetComponent<SkillCaster>();
            wallet = combatant.GetComponent<PlayerWallet>();
            progression = combatant.GetComponent<PlayerProgression>();
            inventory = combatant.GetComponent<PlayerInventory>();

            if (caster != null)
            {
                caster.SkillStarted += HandleSkillStarted;
                caster.SkillReleased += HandleSkillReleased;
                caster.SkillHit += HandleSkillHit;
            }
            if (controller != null)
            {
                controller.Dodged += HandlePlayerDodged;
            }
            if (combatant != null)
            {
                combatant.Damaged += HandlePlayerDamaged;
                combatant.Healed += HandlePlayerHealed;
                combatant.Died += HandleLocalPlayerDied;
            }

            if (progressSync == null)
                progressSync = GetComponent<PlayerProgressSyncController>();
            if (progressSync == null)
                progressSync = gameObject.AddComponent<PlayerProgressSyncController>();

            if (zoneRouter != null)
                lastSyncedZone = zoneRouter.CurrentZone;
            if (mapModeController != null)
                lastSyncedMapMode = mapModeController.CurrentMode;

            if (sessionController == null)
                sessionController = FindFirstObjectByType<NetworkSessionController>(FindObjectsInactive.Include);

            NetworkPlayerAvatar activeAvatar = ResolveActiveAvatar();
            bool restoredFromAccount = false;
            bool skipProfileSync = IsDedicatedHeadlessServer() || (sessionController != null && sessionController.IsDedicatedServerMode);
            if (!skipProfileSync)
            {
                progressSync.Bind(combatant, progression, wallet, inventory, activeAvatar);
                restoredFromAccount = progressSync.TryRestoreActiveProfileIfNeeded(activeAvatar);
                if (restoredFromAccount)
                    lastAppliedAvatarClass = combatant.ClassType;
            }

            if (wallet != null)
            {
                if (activeAvatar != null)
                {
                    if (!restoredFromAccount)
                    {
                        if (activeAvatar.UnbankedEmber > 0 && wallet.UnstableEmber == 0)
                            wallet.Add(CurrencyType.UnstableEmber, activeAvatar.UnbankedEmber);
                        if (activeAvatar.EmberSparks > 0 && wallet.EmberSparks == 0)
                            wallet.Add(CurrencyType.EmberSparks, activeAvatar.EmberSparks);
                    }

                    activeAvatar.UnbankedEmber = wallet.UnstableEmber;
                    activeAvatar.EmberSparks = wallet.EmberSparks;
                }
                lastSyncedAvatarUnbanked = wallet.UnstableEmber;
                lastSyncedAvatarSparks = wallet.EmberSparks;
            }

            bound = true;
            wasCombatScreen = false;
            wasHubScreen = false;
        }

        private void SuppressDuplicateM2Hud()
        {
            if (m2SandboxUi == null)
                m2SandboxUi = FindAnyObjectByType<M2SandboxUI>(FindObjectsInactive.Include);

            if (m2SandboxUi != null && m2SandboxUi.enabled)
                m2SandboxUi.enabled = false;
        }

        private void UnhookCombatEvents()
        {
            if (caster != null)
            {
                caster.SkillStarted -= HandleSkillStarted;
                caster.SkillReleased -= HandleSkillReleased;
                caster.SkillHit -= HandleSkillHit;
            }
            if (controller != null)
            {
                controller.Dodged -= HandlePlayerDodged;
            }
            if (combatant != null)
            {
                combatant.Damaged -= HandlePlayerDamaged;
                combatant.Healed -= HandlePlayerHealed;
                combatant.Died -= HandleLocalPlayerDied;
            }
        }

        private void SyncDungeonDeathRuleForActiveZone()
        {
            if (DungeonRunManager.Active == null || combatant == null)
                return;

            // Integration manages non-dungeon (Contested Frontier / Hub) respawn in WorldHudBridge
            // and party-wipe dungeon reset in NetworkEnemySyncController, so keep M2's 15-min
            // DungeonRunManager timer from halting or double-triggering checkpoint respawn.
            DungeonRunManager.Active.BindPlayer(null);
        }

        private void TickNonDungeonRespawn(NetworkPlayerAvatar activeAvatar)
        {
            if (combatant == null)
                return;

            bool inForgottenCrypt = zoneRouter != null && zoneRouter.CurrentZone == ZoneId.ForgottenCrypt;
            if (inForgottenCrypt || !combatant.IsDead)
            {
                nonDungeonRespawnTimer = -1f;
                return;
            }

            if (nonDungeonRespawnTimer < 0f)
            {
                nonDungeonRespawnTimer = NonDungeonRespawnDelaySeconds;
                CombatEvents.RaiseStatusBanner("You fell! Respawning at Entrance in 2.5s...");
                return;
            }

            nonDungeonRespawnTimer -= Time.deltaTime;
            if (nonDungeonRespawnTimer <= 0f)
            {
                nonDungeonRespawnTimer = -1f;
                Vector3 respawnPos = Vector3.zero;
                if (zoneRouter != null && zoneRouter.CurrentZone == ZoneId.StormveilSanctum)
                {
                    M2StormveilSanctumBuilder stormveil = FindAnyObjectByType<M2StormveilSanctumBuilder>(FindObjectsInactive.Exclude);
                    respawnPos = stormveil != null
                        ? (Vector3)stormveil.GetNearestShrineRespawnPosition(combatant.transform.position)
                        : new Vector3(0f, -45.5f, 0f);
                }
                combatant.transform.position = respawnPos;
                combatant.Revive(1f);
                PushCombatantVitals(activeAvatar, force: true);
                CombatEvents.RaiseStatusBanner("Respawned at nearest Shrine.");
            }
        }

        private void HandleLocalPlayerDied()
        {
            NetworkPlayerAvatar activeAvatar = ResolveActiveAvatar();
            if (activeAvatar != null && combatant != null)
            {
                bool facingLeft = controller != null && controller.BodySprite != null && controller.BodySprite.flipX;
                int curXp = progression != null ? progression.CurrentXP : 0;
                int nextXp = progression != null ? progression.XpToNextLevel : 0;
                activeAvatar.SyncRuntimeStateToNetwork(
                    combatant.transform.position,
                    facingLeft,
                    combatant.Level,
                    0,
                    combatant.MaxHP,
                    combatant.Ember,
                    combatant.MaxEmber,
                    0f,
                    combatant.PotionCharges,
                    curXp,
                    nextXp);
            }
        }

        private void ApplySelectedClassOnEnterCombat(NetworkPlayerAvatar activeAvatar)
        {
            if (combatant == null || activeAvatar == null)
                return;

            if (progressSync != null && progressSync.TryRestoreActiveProfileIfNeeded(activeAvatar, ignoreMenuScreenCheck: true))
            {
                lastAppliedAvatarClass = combatant.ClassType;
                lastHp = -1;
                return;
            }

            if (lastAppliedAvatarClass == activeAvatar.ClassType)
                return;

            int targetLevel = activeAvatar.ClassType == CharacterClassType.Hellblade
                ? Mathf.Max(15, combatant.Level)
                : Mathf.Max(1, combatant.Level);

            combatant.ApplyClass(activeAvatar.ClassType, targetLevel);
            lastAppliedAvatarClass = activeAvatar.ClassType;
            lastHp = -1;
        }

        private void SuspendWorldForMenu()
        {
            worldSuspendedForMenu = true;
            needsWorldWakeSwitch = true;
            wasCombatScreen = false;
            wasHubScreen = false;
            nonDungeonRespawnTimer = -1f;

            if (wasInTutorial || (tutorialSim != null && tutorialSim.IsRunning))
            {
                tutorialSim?.EndSimulation();
                wasInTutorial = false;
                lastAppliedAvatarClass = null;
                if (progressSync != null)
                {
                    progressSync.SuppressPersistence = false;
                    progressSync.ResetRestoreState();
                }
            }

            worldOverlay?.CloseAllModalsForMenu();
            ClearDungeonEncounterResidue();
            mapModeController?.SuspendAllWorldsForTitleScreen();

            NetworkEnemyProxy[] eProxies = FindObjectsByType<NetworkEnemyProxy>(FindObjectsInactive.Include);
            for (int i = 0; i < eProxies.Length; i++)
            {
                if (eProxies[i] != null) Destroy(eProxies[i].gameObject);
            }
            NetworkLootProxy[] lProxies = FindObjectsByType<NetworkLootProxy>(FindObjectsInactive.Include);
            for (int i = 0; i < lProxies.Length; i++)
            {
                if (lProxies[i] != null) Destroy(lProxies[i].gameObject);
            }
            NetworkPillarProxy[] pProxies = FindObjectsByType<NetworkPillarProxy>(FindObjectsInactive.Include);
            for (int i = 0; i < pProxies.Length; i++)
            {
                if (pProxies[i] != null) Destroy(pProxies[i].gameObject);
            }

            remoteAllies?.UpdateContext(null, Vector3.zero, false);
            if (floatingDamageNumbers != null)
            {
                floatingDamageNumbers.ClearAll();
                floatingDamageNumbers.SetWorldVisible(false);
            }
            minimap?.InvalidateTerrainCache();

            if (wasBossActive)
            {
                wasBossActive = false;
                wasBossStaggered = false;
                lastBossWarning = string.Empty;
                M3EventBus.RaiseBossStatus(new BossStatusSnapshot { IsActive = false });
            }

            lastSyncedZone = ZoneId.SanctuaryOfCinders;
            lastSyncedMapMode = SandboxMapMode.EntranceHub;
        }

        private void SyncZoneAndMapModeTwoWay(NetworkPlayerAvatar activeAvatar)
        {
            if (zoneRouter == null || mapModeController == null)
                return;

            if (sessionController == null)
                sessionController = FindFirstObjectByType<NetworkSessionController>(FindObjectsInactive.Include);
            if (sessionController != null && sessionController.IsConnectedToOfficialDedicatedServer)
                wasConnectedToOfficialDedicated = true;
            else if (sessionController != null && !sessionController.IsOfflineSandbox && sessionController.IsConnected)
                wasConnectedToOfficialDedicated = false;

            if (zoneRouter.CurrentZone != lastSyncedZone)
            {
                SyncZoneToMapMode(forceDungeonReset: false);
                return;
            }

            if (mapModeController.CurrentMode != lastSyncedMapMode)
            {
                if (mapModeController.CurrentMode == SandboxMapMode.ForgottenCryptDungeon && HandleOfficialServerDungeonSwitch())
                {
                    ClearDungeonEncounterResidue();
                    m2Bootstrap?.ResetFullDungeon();
                }

                if ((mapModeController.CurrentMode == SandboxMapMode.ContestedFrontierOpenMap && !IsOpenMapAllowed(ZoneId.ContestedFrontier))
                    || (mapModeController.CurrentMode == SandboxMapMode.StormveilSanctum && !IsOpenMapAllowed(ZoneId.StormveilSanctum)))
                {
                    ZoneId blockedZone = MapModeToZone(mapModeController.CurrentMode);
                    mapModeController.SwitchToHub();
                    lastSyncedMapMode = mapModeController.CurrentMode;
                    lastSyncedZone = ZoneId.SanctuaryOfCinders;
                    zoneRouter.TravelToZone(ZoneId.SanctuaryOfCinders);
                    pvpController?.SetCurrentZone(ZoneId.SanctuaryOfCinders);
                    activeAvatar?.SetZoneAndPvP(ZoneId.SanctuaryOfCinders, false);
                    screenFlow?.ShowScreen(GameScreenId.Hub);
                    CombatEvents.RaiseStatusBanner($"{ZoneRouter.GetDisplayName(blockedZone)} requires an Online Server (Host or Join).");
                    return;
                }

                lastSyncedMapMode = mapModeController.CurrentMode;
                if (lastSyncedMapMode == SandboxMapMode.EntranceHub)
                    ClearDungeonEncounterResidue();

                ZoneId mappedZone = MapModeToZone(mapModeController.CurrentMode);
                if (zoneRouter.CurrentZone != mappedZone)
                {
                    zoneRouter.TravelToZone(mappedZone);
                    pvpController?.SetCurrentZone(mappedZone);
                    activeAvatar?.SetZoneAndPvP(mappedZone, pvpController != null && pvpController.IsPvPEnabled);
                }
                lastSyncedZone = mappedZone;
            }
        }

        private bool HandleOfficialServerDungeonSwitch()
        {
            if (IsDedicatedHeadlessServer())
                return false;

            if (sessionController == null)
                sessionController = FindFirstObjectByType<NetworkSessionController>(FindObjectsInactive.Include);

            bool switchedFromOfficial = wasConnectedToOfficialDedicated
                || (sessionController != null && sessionController.IsConnectedToOfficialDedicatedServer);
            if (!switchedFromOfficial)
                return false;

            wasConnectedToOfficialDedicated = false;
            if (sessionController != null && sessionController.IsConnectedToOfficialDedicatedServer)
                sessionController.StartOfflineSandbox();

            CombatEvents.RaiseStatusBanner("Entered Forgotten Crypt (Solo Instance). Disconnect to rejoin Official Frontier Server.");
            return true;
        }

        private bool IsOpenMapAllowed(ZoneId zone = ZoneId.ContestedFrontier)
        {
            if (sessionController == null)
                sessionController = FindFirstObjectByType<NetworkSessionController>(FindObjectsInactive.Include);
            return sessionController == null || sessionController.CanEnterZone(zone);
        }

        private void ClearDungeonEncounterResidue()
        {
            ZoneEncounterController[] zones = FindObjectsByType<ZoneEncounterController>(FindObjectsInactive.Include);
            for (int i = 0; i < zones.Length; i++)
                zones[i]?.ResetZone();

            EnemyBase[] lingeringEnemies = FindObjectsByType<EnemyBase>(FindObjectsInactive.Include);
            for (int i = 0; i < lingeringEnemies.Length; i++)
            {
                if (lingeringEnemies[i] != null)
                    Destroy(lingeringEnemies[i].gameObject);
            }

            M2DungeonBootstrap.ClearTransientWorldObjects();
            DungeonRunManager.Active?.ResetRun();
        }

        private void SyncZoneToMapMode(bool forceDungeonReset)
        {
            if (zoneRouter == null || mapModeController == null)
                return;

            ZoneId targetZone = zoneRouter.CurrentZone;
            if (NetworkSessionController.IsOnlineOpenWorldZone(targetZone) && !IsOpenMapAllowed(targetZone))
            {
                string blockedName = ZoneRouter.GetDisplayName(targetZone);
                targetZone = ZoneId.SanctuaryOfCinders;
                zoneRouter.TravelToZone(targetZone);
                pvpController?.SetCurrentZone(targetZone);
                CombatEvents.RaiseStatusBanner($"{blockedName} requires an Online Server (Host or Join).");
            }
            SandboxMapMode targetMode = ZoneToMapMode(targetZone);
            lastSyncedZone = targetZone;

            if (needsWorldWakeSwitch || mapModeController.CurrentMode != targetMode)
            {
                needsWorldWakeSwitch = false;
                floatingDamageNumbers?.ClearAll();
                minimap?.InvalidateTerrainCache();
                switch (targetMode)
                {
                    case SandboxMapMode.ForgottenCryptDungeon:
                        bool officialSwitched = HandleOfficialServerDungeonSwitch();
                        if (IsServerListening())
                        {
                            bool hasLingeringEnemies = FindFirstObjectByType<EnemyBase>(FindObjectsInactive.Exclude) != null;
                            bool runFinished = DungeonRunManager.Active != null && DungeonRunManager.Active.RunState != DungeonRunState.Active;
                            if (forceDungeonReset || officialSwitched || hasLingeringEnemies || runFinished)
                            {
                                ClearDungeonEncounterResidue();
                                m2Bootstrap?.ResetFullDungeon();
                            }
                        }
                        else
                        {
                            ClearDungeonEncounterResidue();
                        }
                        mapModeController.SwitchToDungeon();
                        break;
                    case SandboxMapMode.ContestedFrontierOpenMap:
                        ClearDungeonEncounterResidue();
                        mapModeController.SwitchToOpenMap();
                        break;
                    case SandboxMapMode.StormveilSanctum:
                        ClearDungeonEncounterResidue();
                        mapModeController.SwitchToStormveilSanctum();
                        break;
                    default:
                        ClearDungeonEncounterResidue();
                        mapModeController.SwitchToHub();
                        break;
                }
            }

            lastSyncedMapMode = mapModeController.CurrentMode;
        }

        private static SandboxMapMode ZoneToMapMode(ZoneId zone)
        {
            return zone switch
            {
                ZoneId.ForgottenCrypt => SandboxMapMode.ForgottenCryptDungeon,
                ZoneId.ContestedFrontier => SandboxMapMode.ContestedFrontierOpenMap,
                ZoneId.StormveilSanctum => SandboxMapMode.StormveilSanctum,
                _ => SandboxMapMode.EntranceHub
            };
        }

        private static ZoneId MapModeToZone(SandboxMapMode mode)
        {
            return mode switch
            {
                SandboxMapMode.ForgottenCryptDungeon => ZoneId.ForgottenCrypt,
                SandboxMapMode.ContestedFrontierOpenMap => ZoneId.ContestedFrontier,
                SandboxMapMode.StormveilSanctum => ZoneId.StormveilSanctum,
                _ => ZoneId.SanctuaryOfCinders
            };
        }

        private void HandleIntegrationHotkeys(NetworkPlayerAvatar activeAvatar, bool typingInUi, bool settingsOpen, bool allowDungeonReset = true)
        {
            if (typingInUi || settingsOpen)
                return;

            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            // In-game class swapping [F1/F2/F3] disabled; switch heroes via Disconnect / Return to Title.
            if (kb.f4Key.wasPressedThisFrame && quickTestDock != null)
            {
                if (worldOverlay != null)
                    worldOverlay.ToggleDockPreference();
                else
                    quickTestDock.SetActive(!quickTestDock.activeSelf);
            }

            if (allowDungeonReset && kb.f5Key.wasPressedThisFrame)
            {
                bool isClientOnly = activeAvatar != null && activeAvatar.IsNetworkSpawned && !IsServerListening();
                if (!isClientOnly)
                {
                    m2Bootstrap?.ResetFullDungeon();
                    activeAvatar?.BroadcastDungeonReset();
                }
            }
        }

        private static bool IsDedicatedHeadlessServer()
        {
#if ELDORIA_NGO
            Unity.Netcode.NetworkManager nm = Unity.Netcode.NetworkManager.Singleton;
            return nm != null && nm.IsListening && nm.IsServer && !nm.IsClient;
#else
            return false;
#endif
        }

        private void UpdateDedicatedServerDynamicZone()
        {
            if (zoneRouter == null)
                return;

            if (sessionController == null)
                sessionController = FindFirstObjectByType<NetworkSessionController>(FindObjectsInactive.Include);
            if (sessionController != null && sessionController.HasExplicitDedicatedZoneArg)
                return;

            if (remoteAllies == null)
                remoteAllies = FindFirstObjectByType<RemoteAllyVisualController>(FindObjectsInactive.Include);

            var playerZones = new System.Collections.Generic.List<ZoneId>(8);
            if (remoteAllies != null && remoteAllies.SpawnedAvatars != null)
            {
                for (int i = 0; i < remoteAllies.SpawnedAvatars.Count; i++)
                {
                    NetworkPlayerAvatar av = remoteAllies.SpawnedAvatars[i];
                    if (av != null)
                        playerZones.Add(av.CurrentZone);
                }
            }

            ZoneId desired = ResolveDedicatedServerDesiredZone(playerZones, zoneRouter.CurrentZone);
            if (desired != zoneRouter.CurrentZone)
            {
                zoneRouter.TravelToZone(desired);
                pvpController?.SetCurrentZone(desired);
            }
        }

        public static ZoneId ResolveDedicatedServerDesiredZone(System.Collections.Generic.IReadOnlyList<ZoneId> playerZones, ZoneId currentZone)
        {
            if (playerZones == null || playerZones.Count == 0)
                return ZoneId.SanctuaryOfCinders;

            int stormveilCount = 0;
            int frontierCount = 0;
            int cryptCount = 0;
            for (int i = 0; i < playerZones.Count; i++)
            {
                switch (playerZones[i])
                {
                    case ZoneId.StormveilSanctum: stormveilCount++; break;
                    case ZoneId.ContestedFrontier: frontierCount++; break;
                    case ZoneId.ForgottenCrypt: cryptCount++; break;
                }
            }

            int maxCombat = Mathf.Max(stormveilCount, Mathf.Max(frontierCount, cryptCount));
            if (maxCombat == 0)
                return ZoneId.SanctuaryOfCinders;

            if (currentZone == ZoneId.StormveilSanctum && stormveilCount == maxCombat) return ZoneId.StormveilSanctum;
            if (currentZone == ZoneId.ContestedFrontier && frontierCount == maxCombat) return ZoneId.ContestedFrontier;
            if (currentZone == ZoneId.ForgottenCrypt && cryptCount == maxCombat) return ZoneId.ForgottenCrypt;

            if (stormveilCount == maxCombat) return ZoneId.StormveilSanctum;
            if (frontierCount == maxCombat) return ZoneId.ContestedFrontier;
            return ZoneId.ForgottenCrypt;
        }

        private void NeutralizeLocalServerPlayer()
        {
            if (combatant == null)
                return;

            if (combatant.gameObject.layer != 2)
                combatant.gameObject.layer = 2; // Keep M2_Player off PlayerLayer so AI & DifficultyScaler only target Clients

            Collider2D[] cols = combatant.GetComponentsInChildren<Collider2D>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] != null && cols[i].enabled)
                    cols[i].enabled = false;
            }

            if (!serverDummyPlayerNeutralized)
            {
                SpriteRenderer[] renderers = combatant.GetComponentsInChildren<SpriteRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null)
                        renderers[i].enabled = false;
                }
                serverDummyPlayerNeutralized = true;
            }
        }

        private static bool IsServerListening()
        {
#if ELDORIA_NGO
            Unity.Netcode.NetworkManager nm = Unity.Netcode.NetworkManager.Singleton;
            return nm == null || !nm.IsListening || nm.IsServer;
#else
            return true;
#endif
        }

        private void PushSkillSlots(bool force)
        {
            if (combatant == null || caster == null || combatant.Class == null)
                return;

            bool changed = force;
            for (int i = 0; i < 5; i++)
            {
                SkillSlot slot = (SkillSlot)i;
                SkillDefinition def = combatant.Class.GetSkill(slot);
                string skillName = def != null ? def.DisplayName : string.Empty;
                float cdRem = def != null ? caster.CooldownRemaining(slot) : 0f;
                float cdDur = def != null ? def.Cooldown : 0f;
                float emberCost = def != null ? def.EmberCost : 0f;
                bool unlocked = def != null && caster.IsSlotUnlocked(slot);
                bool hasEmber = def != null && combatant.Ember + 1e-4f >= emberCost;
                int tenths = cdRem > 0.01f ? Mathf.CeilToInt(cdRem * 10f) : 0;

                if (tenths != lastSkillCdTenths[i]
                    || unlocked != lastSkillUnlocked[i]
                    || hasEmber != lastSkillEnoughEmber[i]
                    || !string.Equals(skillName, lastSkillNames[i], StringComparison.Ordinal))
                {
                    changed = true;
                }

                lastSkillCdTenths[i] = tenths;
                lastSkillUnlocked[i] = unlocked;
                lastSkillEnoughEmber[i] = hasEmber;
                lastSkillNames[i] = skillName;

                skillSlots[i] = new SkillSlotSnapshot
                {
                    SlotIndex = i,
                    SkillName = skillName,
                    CooldownRemaining = cdRem,
                    CooldownDuration = cdDur,
                    EmberCost = emberCost,
                    IsUnlocked = unlocked,
                    HasEnoughEmber = hasEmber
                };
            }

            if (changed)
                M3EventBus.RaiseSkillSlots(skillSlots);
        }

        private void SyncCurrencyTwoWay(NetworkPlayerAvatar activeAvatar)
        {
            if (activeAvatar == null || wallet == null)
                return;

            if (activeAvatar.UnbankedEmber != lastSyncedAvatarUnbanked)
            {
                int delta = activeAvatar.UnbankedEmber - lastSyncedAvatarUnbanked;
                if (delta > 0)
                    wallet.Add(CurrencyType.UnstableEmber, delta);
                else if (delta < 0)
                    wallet.TrySpend(CurrencyType.UnstableEmber, Mathf.Min(-delta, wallet.UnstableEmber));

                activeAvatar.UnbankedEmber = wallet.UnstableEmber;
                lastSyncedAvatarUnbanked = wallet.UnstableEmber;
            }
            else if (wallet.UnstableEmber != lastSyncedAvatarUnbanked)
            {
                activeAvatar.UnbankedEmber = wallet.UnstableEmber;
                lastSyncedAvatarUnbanked = wallet.UnstableEmber;
            }

            if (activeAvatar.EmberSparks != lastSyncedAvatarSparks)
            {
                int delta = activeAvatar.EmberSparks - lastSyncedAvatarSparks;
                if (delta > 0)
                    wallet.Add(CurrencyType.EmberSparks, delta);
                else if (delta < 0)
                    wallet.TrySpend(CurrencyType.EmberSparks, Mathf.Min(-delta, wallet.EmberSparks));

                activeAvatar.EmberSparks = wallet.EmberSparks;
                lastSyncedAvatarSparks = wallet.EmberSparks;
            }
            else if (wallet.EmberSparks != lastSyncedAvatarSparks)
            {
                activeAvatar.EmberSparks = wallet.EmberSparks;
                lastSyncedAvatarSparks = wallet.EmberSparks;
            }
        }

        private void PushCombatantVitals(NetworkPlayerAvatar activeAvatar, bool force)
        {
            if (combatant == null)
                return;

            SyncCurrencyTwoWay(activeAvatar);

            int unstable = wallet != null ? wallet.UnstableEmber : (activeAvatar != null ? activeAvatar.UnbankedEmber : 0);
            int sparks = wallet != null ? wallet.EmberSparks : (activeAvatar != null ? activeAvatar.EmberSparks : 0);
            int curXp = progression != null ? progression.CurrentXP : 0;
            int nextXp = progression != null ? progression.XpToNextLevel : 0;
            float atk = combatant.Attack;
            float arm = combatant.Armor;
            float aspd = inventory != null ? 1f + Mathf.Max(0f, inventory.Totals.AttackSpeedPercent) * 0.01f : 1f;
            float poiseBonus = inventory != null ? inventory.Totals.PoiseDamagePercent : 0f;
            float critPct = combatant.Class != null ? combatant.Class.CritChance * 100f : 5f;
            float moveSpd = combatant.Class != null ? combatant.Class.MoveSpeed : 4.2f;

            bool changed = force
                || combatant.CurrentHP != lastHp
                || combatant.MaxHP != lastMaxHp
                || !Mathf.Approximately(combatant.Shield, lastShield)
                || !Mathf.Approximately(combatant.Ember, lastEmber)
                || !Mathf.Approximately(combatant.MaxEmber, lastMaxEmber)
                || combatant.PotionCharges != lastPotions
                || combatant.Level != lastLevel
                || curXp != lastCurrentXp
                || nextXp != lastXpToNext
                || combatant.ClassType != lastClassType
                || unstable != lastUnstableEmber
                || sparks != lastSparks
                || !Mathf.Approximately(atk, lastAtk)
                || !Mathf.Approximately(arm, lastArmor)
                || !Mathf.Approximately(aspd, lastAspd)
                || !Mathf.Approximately(poiseBonus, lastPoiseBonus)
                || !Mathf.Approximately(critPct, lastCrit)
                || !Mathf.Approximately(moveSpd, lastMoveSpeed);

            if (!changed)
                return;

            lastHp = combatant.CurrentHP;
            lastMaxHp = combatant.MaxHP;
            lastShield = combatant.Shield;
            lastEmber = combatant.Ember;
            lastMaxEmber = combatant.MaxEmber;
            lastPotions = combatant.PotionCharges;
            lastLevel = combatant.Level;
            lastCurrentXp = curXp;
            lastXpToNext = nextXp;
            lastClassType = combatant.ClassType;
            lastUnstableEmber = unstable;
            lastSparks = sparks;
            lastAtk = atk;
            lastArmor = arm;
            lastAspd = aspd;
            lastPoiseBonus = poiseBonus;
            lastCrit = critPct;
            lastMoveSpeed = moveSpd;

            PlayerVitalsSnapshot snap = activeAvatar != null ? activeAvatar.ToSnapshot() : new PlayerVitalsSnapshot();
            snap.ClassType = combatant.ClassType;
            snap.Level = combatant.Level;
            snap.CurrentXP = curXp;
            snap.XpToNextLevel = nextXp;
            snap.CurrentHP = combatant.CurrentHP;
            snap.MaxHP = combatant.MaxHP;
            snap.Shield = combatant.Shield;
            snap.Ember = combatant.Ember;
            snap.MaxEmber = combatant.MaxEmber;
            snap.PotionCharges = combatant.PotionCharges;
            snap.IsDead = combatant.IsDead;
            snap.UnbankedEmber = unstable;
            snap.EmberSparks = sparks;
            snap.AttackPower = atk;
            snap.Armor = arm;
            snap.AttackSpeedMultiplier = aspd;
            snap.PoiseDamageBonusPercent = poiseBonus;
            snap.CritChancePercent = critPct;
            snap.MoveSpeed = moveSpd;

            M3EventBus.RaisePlayerVitals(snap);
        }

        public static bool IsWithinBossHudRange(float distance, bool isCurrentlyTracked)
        {
            float threshold = isCurrentlyTracked ? BossHudExitDistance : BossHudEnterDistance;
            return distance <= threshold;
        }

        private void PushActiveBossStatus()
        {
            IBossHudSource activeBoss = FindBestActiveBoss();
            if (activeBoss == null || activeBoss.IsDead)
            {
                trackedBossSource = null;
                if (wasBossActive)
                {
                    wasBossActive = false;
                    wasBossStaggered = false;
                    lastBossWarning = string.Empty;
                    M3EventBus.RaiseBossStatus(new BossStatusSnapshot { IsActive = false });
                }
                return;
            }

            trackedBossSource = activeBoss;
            string warning = activeBoss.ActiveWarningText ?? string.Empty;
            if (!string.IsNullOrEmpty(warning) && !string.Equals(warning, lastBossWarning, StringComparison.Ordinal))
                M3EventBus.RaiseBossAlert(warning);
            else if (activeBoss.IsStaggered && !wasBossStaggered)
                M3EventBus.RaiseBossAlert($"{activeBoss.BossName} Staggered! (+30% DMG)");

            lastBossWarning = warning;
            wasBossStaggered = activeBoss.IsStaggered;

            string displayTitle = $"{activeBoss.BossName} (Phase {activeBoss.Phase})";
            if (!string.IsNullOrEmpty(activeBoss.StatusSubtitle))
                displayTitle += $" · {activeBoss.StatusSubtitle}";

            bool changed = !wasBossActive
                || activeBoss.CurrentHP != lastBossHp
                || !Mathf.Approximately(activeBoss.CurrentPoise, lastBossPoise)
                || activeBoss.Phase != lastBossPhase
                || !string.Equals(displayTitle, lastBossName, StringComparison.Ordinal);

            wasBossActive = true;
            if (!changed)
                return;

            lastBossHp = activeBoss.CurrentHP;
            lastBossPoise = activeBoss.CurrentPoise;
            lastBossPhase = activeBoss.Phase;
            lastBossName = displayTitle;

            M3EventBus.RaiseBossStatus(new BossStatusSnapshot
            {
                BossName = displayTitle,
                CurrentHP = activeBoss.CurrentHP,
                MaxHP = activeBoss.MaxHP,
                CurrentPoise = activeBoss.CurrentPoise,
                MaxPoise = activeBoss.MaxPoise,
                IsStaggered = activeBoss.IsStaggered,
                IsActive = true
            });
        }

        private IBossHudSource FindBestActiveBoss()
        {
            if (combatant == null)
                return null;

            EnemyBase[] enemies = FindObjectsByType<EnemyBase>(FindObjectsInactive.Exclude);
            IBossHudSource best = null;
            float bestDist = float.MaxValue;
            Vector2 playerPos = combatant.transform.position;

            for (int i = 0; i < enemies.Length; i++)
            {
                if (!(enemies[i] is IBossHudSource hudBoss) || hudBoss.IsDead)
                    continue;

                float dist = Vector2.Distance(playerPos, hudBoss.Transform.position);
                bool isTracked = ReferenceEquals(hudBoss, trackedBossSource);
                if (!IsWithinBossHudRange(dist, isTracked))
                    continue;

                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = hudBoss;
                }
            }

            if (best == null && enemySync != null)
                best = enemySync.FindBestBossProxy(playerPos, trackedBossSource);

            return best;
        }

        private void UpdateFloatingBubblePosition()
        {
            if (floatingBubbleRect == null || combatant == null || Camera.main == null)
                return;

            if (floatingBubble == null)
                floatingBubble = floatingBubbleRect.GetComponent<FloatingChatBubble>();

            Vector3 targetWorldPos = combatant.transform.position + Vector3.up * 1.4f;
            if (floatingBubble != null && floatingBubble.IsVisible)
            {
                NetworkPlayerAvatar localAvatar = ResolveActiveAvatar();
                ulong localId = localAvatar != null ? localAvatar.NetworkOwnerClientId : CoreInterfaceBridge.GetLocalClientIdOrDefault();
                if (floatingBubble.LastSenderClientId != localId && remoteAllies != null)
                {
                    ZoneId activeZone = zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders;
                    IReadOnlyList<NetworkPlayerAvatar> avatars = remoteAllies.SpawnedAvatars;
                    for (int i = 0; i < avatars.Count; i++)
                    {
                        NetworkPlayerAvatar av = avatars[i];
                        if (av == null || av.NetworkOwnerClientId != floatingBubble.LastSenderClientId)
                            continue;

                        if (av.CurrentZone != activeZone)
                        {
                            floatingBubbleRect.position = new Vector3(-9999f, -9999f, 0f);
                            return;
                        }

                        targetWorldPos = av.transform.position + Vector3.up * 1.4f;
                        break;
                    }
                }
            }

            Vector3 screenPos = Camera.main.WorldToScreenPoint(targetWorldPos);
            if (screenPos.z >= 0f)
                floatingBubbleRect.position = screenPos;
        }

        private void HandleSkillStarted(SkillDefinition skill)
        {
            if (audioMix == null || skill == null)
                return;

            AudioCueId cue = skill.DamageType == DamageType.Fire || skill.DamageType == DamageType.Arcane
                ? AudioCueId.SfxFireCast
                : AudioCueId.SfxMeleeSwing;
            audioMix.PlaySfx(cue);
        }

        private void HandleSkillReleased(SkillDefinition skill)
        {
            if (skill == null || combatant == null || controller == null)
                return;

            NetworkPlayerAvatar activeAvatar = ResolveActiveAvatar();
            if (activeAvatar == null || !activeAvatar.IsNetworkSpawned)
                return;

            byte zoneByte = (byte)(zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders);
            activeAvatar.BroadcastSkillCast(
                zoneByte,
                (byte)combatant.ClassType,
                (byte)skill.Slot,
                combatant.transform.position,
                controller.AimDirection);
        }

        private void HandlePlayerDodged()
        {
            if (combatant == null || controller == null)
                return;

            NetworkPlayerAvatar activeAvatar = ResolveActiveAvatar();
            if (activeAvatar == null || !activeAvatar.IsNetworkSpawned)
                return;

            byte zoneByte = (byte)(zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders);
            activeAvatar.BroadcastSkillCast(
                zoneByte,
                (byte)combatant.ClassType,
                RemoteAllyVisualController.DodgeSlotSentinel,
                combatant.transform.position,
                controller.AimDirection);
        }

        private void HandleIncomingNetworkPlayerDamage(NetworkIncomingDamagePacket packet)
        {
            if (combatant == null || combatant.IsDead)
                return;

            NetworkPlayerAvatar activeAvatar = ResolveActiveAvatar();
            if (activeAvatar == null || !activeAvatar.IsNetworkSpawned || packet.TargetClientId != activeAvatar.NetworkOwnerClientId)
                return;

            var payload = new DamagePayload
            {
                AttackerClientId = packet.AttackerClientId,
                AttackerFaction = (FactionType)packet.AttackerFactionByte,
                AttackerLevel = packet.AttackerLevel,
                WeaponDamage = packet.WeaponDamage,
                PrimaryAttribute = packet.PrimaryAttribute,
                SkillMultiplier = packet.SkillMultiplier,
                CritChance = packet.CritChance,
                CritDamageBonus = packet.CritDamageBonus,
                PoiseDamage = packet.PoiseDamage,
                Type = (DamageType)packet.DamageTypeByte,
                IsPvP = packet.IsPvP,
                HitOrigin = packet.HitOrigin
            };

            combatant.ReceiveDamageServer(payload, out _, out _);
        }

        private void HandleSkillHit(SkillDefinition skill, HitResult hit)
        {
            if (floatingDamageNumbers != null)
                floatingDamageNumbers.ShowSkillHit(hit);

            if (audioMix == null)
                return;

            audioMix.PlaySfx(AudioCueId.SfxHitImpact);
        }

        private void HandlePlayerDamaged(int finalDamage, bool isCrit)
        {
            if (floatingDamageNumbers != null && combatant != null)
                floatingDamageNumbers.ShowPlayerDamaged(combatant.transform.position, finalDamage, isCrit);

            if (audioMix == null)
                return;

            audioMix.PlaySfx(isCrit ? AudioCueId.SfxCritHit : AudioCueId.SfxHitImpact);
        }

        private void HandlePlayerHealed(float amount)
        {
            if (floatingDamageNumbers != null && combatant != null)
                floatingDamageNumbers.ShowPlayerHealed(combatant.transform.position, amount);
        }

        private static bool IsTypingInInputField()
        {
            if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null)
                return false;

            return EventSystem.current.currentSelectedGameObject.TryGetComponent<InputField>(out var field) && field.isFocused;
        }
    }
}
