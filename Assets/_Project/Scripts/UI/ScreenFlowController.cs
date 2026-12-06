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

        [Header("Selection Card Highlights (Optional)")]
        [SerializeField] private Outline[] classCardOutlines;
        [SerializeField] private Image[] classCardBackgrounds;
        [SerializeField] private int[] classCardIds;
        [SerializeField] private Outline[] factionCardOutlines;
        [SerializeField] private Image[] factionCardBackgrounds;
        [SerializeField] private int[] factionCardIds;

        private CharacterClassType pendingClass = CharacterClassType.AshWarden;
        private FactionType pendingFaction = FactionType.AshesOrder;
        private GameScreenId currentScreen = GameScreenId.Login;
        private bool pendingClientJoin;
        private float pendingJoinTimeout;
        private string pendingJoinAddress = string.Empty;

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

        private void Awake()
        {
            EnsureLiveUiInputModule();
        }

        private void OnEnable()
        {
            M3EventBus.ScreenRequested += ShowScreen;
            if (sessionController != null)
                sessionController.SessionStateChanged += HandleSessionStatus;
        }

        private void OnDisable()
        {
            M3EventBus.ScreenRequested -= ShowScreen;
            if (sessionController != null)
                sessionController.SessionStateChanged -= HandleSessionStatus;
        }

        private void Start()
        {
            ShowScreen(GameScreenId.Login);
            UpdateSelectionLabel();
        }

        private void Update()
        {
            if (!pendingClientJoin)
                return;

            if (currentScreen != GameScreenId.Login)
            {
                pendingClientJoin = false;
                return;
            }

#if ELDORIA_NGO
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null && nm.IsConnectedClient)
            {
                pendingClientJoin = false;
                ShowScreen(GameScreenId.CharacterSelect);
                return;
            }

            pendingJoinTimeout -= Time.unscaledDeltaTime;
            if (nm == null || !nm.IsClient || pendingJoinTimeout <= 0f)
            {
                pendingClientJoin = false;
                sessionController?.Shutdown();
                HandleSessionStatus($"No server found at {pendingJoinAddress}");
            }
#else
            pendingClientJoin = false;
            HandleSessionStatus("Unable to connect");
#endif
        }

        public void ShowScreen(GameScreenId screen)
        {
            pendingClientJoin = false;
            currentScreen = screen;
            SetActiveSafe(loginScreen, screen == GameScreenId.Login);
            SetActiveSafe(characterSelectScreen, screen == GameScreenId.CharacterSelect);
            SetActiveSafe(hubScreen, screen == GameScreenId.Hub);
            SetActiveSafe(combatScreen, screen == GameScreenId.Combat);
            SetActiveSafe(rewardSummaryScreen, screen == GameScreenId.RewardSummary);

            if (screen == GameScreenId.Hub && zoneRouter != null)
            {
                zoneRouter.TravelToZone(ZoneId.SanctuaryOfCinders);
                pvpController?.SetCurrentZone(ZoneId.SanctuaryOfCinders);
                playerAvatar?.SetZoneAndPvP(ZoneId.SanctuaryOfCinders, false);
            }
            else if (screen == GameScreenId.Combat && zoneRouter != null)
            {
                if (zoneRouter.CurrentZone == ZoneId.SanctuaryOfCinders)
                    EnterZone(ZoneId.ForgottenCrypt);
            }
            else if (screen == GameScreenId.RewardSummary && rewardSummaryLabel != null && playerAvatar != null)
            {
                rewardSummaryLabel.text =
                    $"{playerAvatar.DisplayName}  ·  {FormatClassName(playerAvatar.ClassType)}\n" +
                    $"Unbanked Ember: {playerAvatar.UnbankedEmber}  ·  Ember Sparks: {playerAvatar.EmberSparks}";
            }
        }

        public void StartHostAndProceed()
        {
            pendingClientJoin = false;
            string address = ReadAddress();
            if (sessionController != null)
                sessionController.StartHost(address, NetworkSessionController.DefaultPort);
            ShowScreen(GameScreenId.CharacterSelect);
        }

        public void JoinClientAndProceed()
        {
            string address = ReadAddress();
            bool started = sessionController != null && sessionController.StartClient(address, NetworkSessionController.DefaultPort);
            if (!started)
            {
                pendingClientJoin = false;
                HandleSessionStatus("Unable to connect");
                return;
            }

            pendingClientJoin = true;
            pendingJoinAddress = address;
            pendingJoinTimeout = 4.5f;
        }

        public void StartOfflineAndProceed()
        {
            pendingClientJoin = false;
            sessionController?.StartOfflineSandbox();
            ShowScreen(GameScreenId.CharacterSelect);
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
                : "Ashborn";

            if (playerAvatar != null)
                playerAvatar.ApplyLocalSelection(chosenName, pendingClass, pendingFaction);

            ShowScreen(GameScreenId.Hub);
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
            zoneRouter?.TravelToZone(zone);
            pvpController?.SetCurrentZone(zone);
            if (playerAvatar != null)
                playerAvatar.SetZoneAndPvP(zone, pvpController != null && pvpController.IsPvPEnabled);

            if (zone == ZoneId.SanctuaryOfCinders)
                ShowScreen(GameScreenId.Hub);
            else
                ShowScreen(GameScreenId.Combat);
        }

        public void ReturnToLoginDisconnected()
        {
            sessionController?.Shutdown();
            ShowScreen(GameScreenId.Login);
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
