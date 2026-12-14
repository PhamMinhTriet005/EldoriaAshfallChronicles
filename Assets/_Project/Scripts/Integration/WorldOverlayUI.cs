using System.Collections.Generic;
using System.Linq;
using Eldoria.AI;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.Network;
using Eldoria.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Eldoria.Integration
{
    /// <summary>
    /// Local-only world & M2 gameplay overlay paired with M3 HUD:
    /// draws Hub portal labels, Elite affix tags, [G] interact prompts, Loot popup,
    /// [I] Bag/Forge window, Extraction summary, and manages [F4] M3 Test Dock visibility.
    /// </summary>
    public sealed class WorldOverlayUI : MonoBehaviour
    {
        [SerializeField] private ScreenFlowController screenFlow;
        [SerializeField] private SettingsOverlayUI settingsOverlay;
        [SerializeField] private GameObject quickTestDock;
        [SerializeField] private M2DungeonBootstrap m2Bootstrap;
        [SerializeField] private M2MapModeController mapModeController;
        [SerializeField] private InventoryBagOverlayUI bagOverlay;
        [SerializeField] private LootPopupOverlayUI lootPopupOverlay;
        [SerializeField] private SanctuaryNpcOverlayUI npcOverlay;
        [SerializeField] private NetworkLootSyncController lootSync;

        private static LootPopupOverlayUI activeLootPopup;

        private bool userPrefersDockVisible = true;
        private string bannerText = string.Empty;
        private float bannerTimer;
        private string pendingInviteName = string.Empty;
        private float pendingInviteTimer;
        private OptionalPartyManager cachedPartyManager;
        private RemoteAllyVisualController cachedRemoteAllies;
        private StormveilAtmosphereController atmosphereController;
        private Vector2 lootScroll;
        private int hoveredLootIndex = -1;
        private static Texture2D darkPanelTex;
        private static Texture2D slotDarkTex;
        private static Texture2D slotHoverTex;
        private static Texture2D bronzeBorderTex;
        private static Texture2D goldBorderTex;
        private static Texture2D emeraldAccentTex;

        private PlayerCombatant player;
        private PlayerProgression progression;
        private PlayerInventory inventory;
        private PlayerWallet wallet;
        private EquipmentStatBridge statBridge;
        private NetworkSessionController cachedSessionController;

        private RectTransform dockRect;

        private GUIStyle headerStyle;
        private GUIStyle smallStyle;
        private GUIStyle centeredLabelStyle;
        private GUIStyle eliteTagStyle;
        private GUIStyle darkWindowStyle;
        private GUIStyle darkBoxStyle;
        private GUIStyle darkButtonStyle;

        public bool IsBlockingCombatInput =>
            (bagOverlay != null && bagOverlay.IsOpen) ||
            (npcOverlay != null && npcOverlay.IsOpen) ||
            M2LootPopupState.IsOpen ||
            (lootPopupOverlay != null && lootPopupOverlay.IsClientLootOpen) ||
            (DungeonRunManager.Active != null && DungeonRunManager.Active.ExtractionModalOpen);

        public void Configure(
            ScreenFlowController flow,
            SettingsOverlayUI settings,
            GameObject dock,
            M2DungeonBootstrap bootstrap,
            M2MapModeController mapMode,
            InventoryBagOverlayUI bag = null,
            LootPopupOverlayUI lootPopup = null,
            NetworkLootSyncController sync = null)
        {
            screenFlow = flow;
            settingsOverlay = settings;
            quickTestDock = dock;
            m2Bootstrap = bootstrap;
            mapModeController = mapMode;
            if (sync != null)
                lootSync = sync;
            bagOverlay = bag != null ? bag : EnsureBagOverlay();
            if (bagOverlay != null)
                bagOverlay.Configure(screenFlow);
            lootPopupOverlay = lootPopup != null ? lootPopup : EnsureLootPopupOverlay();
            if (lootPopupOverlay != null)
            {
                lootPopupOverlay.Configure(screenFlow, ResolveLootSync());
                activeLootPopup = lootPopupOverlay;
            }
        }

        public void ToggleDockPreference()
        {
            userPrefersDockVisible = !userPrefersDockVisible;
            SyncDockVisibility();
        }

        public void CloseAllModalsForMenu()
        {
            M2LootPopupState.Close();
            if (bagOverlay != null && bagOverlay.IsOpen)
                bagOverlay.SetOpen(false);
            if (npcOverlay != null && npcOverlay.IsOpen)
                npcOverlay.Close();
            if (lootPopupOverlay != null && lootPopupOverlay.IsClientLootOpen)
                lootPopupOverlay.CloseClientLoot();
            bannerText = string.Empty;
            bannerTimer = 0f;
        }

        private void OnEnable()
        {
            CombatEvents.StatusBanner += OnStatusBanner;
            NetworkPlayerAvatar.PartyInviteReceived += OnPartyInviteReceived;
            NetworkPlayerAvatar.PartyNoticeReceived += OnPartyNoticeReceived;
            SanctuaryNpcInteractable.NpcInteracted += OnSanctuaryNpcInteracted;
            WorldLootDrop.OnInteractIntercept = OnWorldLootInteract;
            NetworkLootProxy.OnInteractIntercept = OnNetworkLootInteract;
            EnsureBagOverlay();
            if (bagOverlay != null)
            {
                bagOverlay.VisibilityChanged += OnBagVisibilityChanged;
                bagOverlay.Configure(screenFlow);
            }
            EnsureNpcOverlay();
            EnsureLootPopupOverlay();
            if (lootPopupOverlay != null)
            {
                lootPopupOverlay.Configure(screenFlow, ResolveLootSync());
                activeLootPopup = lootPopupOverlay;
            }
            EnsureAtmosphereController();
        }

        private void OnDisable()
        {
            CombatEvents.StatusBanner -= OnStatusBanner;
            NetworkPlayerAvatar.PartyInviteReceived -= OnPartyInviteReceived;
            NetworkPlayerAvatar.PartyNoticeReceived -= OnPartyNoticeReceived;
            SanctuaryNpcInteractable.NpcInteracted -= OnSanctuaryNpcInteracted;
            if (WorldLootDrop.OnInteractIntercept == OnWorldLootInteract)
                WorldLootDrop.OnInteractIntercept = null;
            if (NetworkLootProxy.OnInteractIntercept == OnNetworkLootInteract)
                NetworkLootProxy.OnInteractIntercept = null;
            if (activeLootPopup == lootPopupOverlay)
                activeLootPopup = null;
            if (bagOverlay != null)
                bagOverlay.VisibilityChanged -= OnBagVisibilityChanged;
        }

        private void OnSanctuaryNpcInteracted(SanctuaryNpcKind kind)
        {
            RefreshPlayerRefs();
            if (bagOverlay != null && bagOverlay.IsOpen)
                bagOverlay.SetOpen(false);
            EnsureNpcOverlay()?.Open(kind);
            SyncDockVisibility();
        }

        public void OpenSkillTreeFromBag()
        {
            RefreshPlayerRefs();
            if (bagOverlay != null && bagOverlay.IsOpen)
                bagOverlay.SetOpen(false);
            EnsureNpcOverlay()?.Open(SanctuaryNpcKind.SkillMentor);
            SyncDockVisibility();
        }

        private SanctuaryNpcOverlayUI EnsureNpcOverlay()
        {
            if (npcOverlay != null)
                return npcOverlay;
            npcOverlay = GetComponent<SanctuaryNpcOverlayUI>();
            if (npcOverlay == null)
                npcOverlay = gameObject.AddComponent<SanctuaryNpcOverlayUI>();
            return npcOverlay;
        }

        private void OnBagVisibilityChanged(bool open) => SyncDockVisibility();

        private InventoryBagOverlayUI EnsureBagOverlay()
        {
            if (bagOverlay != null)
                return bagOverlay;
            bagOverlay = GetComponent<InventoryBagOverlayUI>();
            if (bagOverlay == null)
                bagOverlay = gameObject.AddComponent<InventoryBagOverlayUI>();
            return bagOverlay;
        }

        private LootPopupOverlayUI EnsureLootPopupOverlay()
        {
            if (lootPopupOverlay != null)
                return lootPopupOverlay;
            lootPopupOverlay = GetComponent<LootPopupOverlayUI>();
            if (lootPopupOverlay == null)
                lootPopupOverlay = gameObject.AddComponent<LootPopupOverlayUI>();
            return lootPopupOverlay;
        }

        private StormveilAtmosphereController EnsureAtmosphereController()
        {
            if (atmosphereController == null)
            {
                atmosphereController = GetComponent<StormveilAtmosphereController>();
                if (atmosphereController == null)
                    atmosphereController = gameObject.AddComponent<StormveilAtmosphereController>();
            }
            atmosphereController.Configure(screenFlow, FindFirstObjectByType<ZoneRouter>(FindObjectsInactive.Exclude));
            return atmosphereController;
        }

        private NetworkLootSyncController ResolveLootSync()
        {
            if (lootSync == null)
                lootSync = GetComponent<NetworkLootSyncController>();
            return lootSync;
        }

        private static bool OnWorldLootInteract(WorldLootDrop drop)
        {
            if (drop == null) return false;
            return M2LootPopupState.OpenForNearbyDrops(drop.transform.position, 2.8f);
        }

        private static bool OnNetworkLootInteract(NetworkLootProxy proxy)
        {
            if (proxy == null || activeLootPopup == null) return false;
            return activeLootPopup.OpenForNearbyClientProxies(proxy.transform.position, 2.8f);
        }

        private void OnStatusBanner(string msg)
        {
            bannerText = msg;
            bannerTimer = 4.0f;
        }

        private void OnPartyInviteReceived(ulong _, string inviterName)
        {
            pendingInviteName = string.IsNullOrWhiteSpace(inviterName) ? "Player" : inviterName;
            pendingInviteTimer = 25.0f;
            OnStatusBanner($"{pendingInviteName} invited you to a Party!");
        }

        private void OnPartyNoticeReceived(string msg)
        {
            if (!string.IsNullOrWhiteSpace(msg))
                OnStatusBanner(msg);
        }

        private void Update()
        {
            if (bannerTimer > 0f) bannerTimer -= Time.deltaTime;
            if (pendingInviteTimer > 0f)
            {
                pendingInviteTimer -= Time.deltaTime;
                if (pendingInviteTimer <= 0f)
                    pendingInviteName = string.Empty;
            }

            bool inCombat = screenFlow == null || screenFlow.CurrentScreen == GameScreenId.Combat;
            if (!inCombat)
            {
                bagOverlay?.SetOpen(false);
                npcOverlay?.Close();
                M2LootPopupState.Close();
                lootPopupOverlay?.TickSync();
                return;
            }

            RefreshPlayerRefs();
            SyncDockVisibility();
            EnsureLootPopupOverlay()?.TickSync();

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            bool typingInUi = IsTypingInInputField();
            bool settingsOpen = settingsOverlay != null && settingsOverlay.IsOpen;
            if (typingInUi || settingsOpen) return;

            if (M2LootPopupState.IsOpen)
            {
                if (kb.escapeKey.wasPressedThisFrame ||
                    (player != null && Vector2.Distance(player.transform.position, M2LootPopupState.AnchorPosition) > 4.5f))
                {
                    M2LootPopupState.Close();
                    lootPopupOverlay?.TickSync();
                }
                else if (kb.eKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
                {
                    if (lootPopupOverlay != null)
                        lootPopupOverlay.TakeAllCurrent();
                    else
                        M2LootPopupState.TakeAll(inventory, wallet, player);
                }
            }
            else if (lootPopupOverlay != null && lootPopupOverlay.IsClientLootOpen)
            {
                if (kb.escapeKey.wasPressedThisFrame ||
                    (player != null && Vector2.Distance(player.transform.position, lootPopupOverlay.ClientAnchorPosition) > 4.5f))
                {
                    lootPopupOverlay.CloseClientLoot();
                }
                else if (kb.eKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)
                {
                    lootPopupOverlay.TakeAllCurrent();
                }
            }

            if (kb.iKey.wasPressedThisFrame)
            {
                npcOverlay?.Close();
                EnsureBagOverlay()?.Toggle();
                SyncDockVisibility();
            }
            else if (kb.kKey.wasPressedThisFrame)
            {
                if (bagOverlay != null && bagOverlay.IsOpen)
                    bagOverlay.SetOpen(false);
                EnsureNpcOverlay()?.ToggleSkillTree();
                SyncDockVisibility();
            }
            else if (kb.escapeKey.wasPressedThisFrame && npcOverlay != null && npcOverlay.IsOpen)
            {
                npcOverlay.Close();
                SyncDockVisibility();
            }
        }

        private void SyncDockVisibility()
        {
            if (quickTestDock == null) return;
            bool modalOpen = (bagOverlay != null && bagOverlay.IsOpen) || (npcOverlay != null && npcOverlay.IsOpen);
            bool shouldShow = userPrefersDockVisible && !modalOpen;
            if (quickTestDock.activeSelf != shouldShow)
                quickTestDock.SetActive(shouldShow);
        }

        private void RefreshPlayerRefs()
        {
            if (m2Bootstrap == null) m2Bootstrap = FindAnyObjectByType<M2DungeonBootstrap>();
            if (mapModeController == null && m2Bootstrap != null)
                mapModeController = m2Bootstrap.GetComponent<M2MapModeController>();

            if (player == null && m2Bootstrap != null && m2Bootstrap.PlayerCombatant != null)
            {
                player = m2Bootstrap.PlayerCombatant;
                progression = player.GetComponent<PlayerProgression>();
                inventory = player.GetComponent<PlayerInventory>();
                wallet = player.GetComponent<PlayerWallet>();
                statBridge = player.GetComponent<EquipmentStatBridge>();
                EnsureBagOverlay()?.BindPlayer(player, inventory, wallet, progression, statBridge);
                EnsureNpcOverlay()?.BindPlayer(player, inventory, wallet, progression, statBridge);
                EnsureLootPopupOverlay()?.BindPlayer(player, inventory, wallet);
                EnsureAtmosphereController()?.BindPlayer(player);
            }
        }

        private void OnGUI()
        {
            bool inCombat = screenFlow == null || screenFlow.CurrentScreen == GameScreenId.Combat;
            if (!inCombat || (settingsOverlay != null && settingsOverlay.IsOpen))
                return;

            RefreshPlayerRefs();
            EnsureStyles();

            DrawBanner();
            DrawAtmosphereStatusPill();
            if ((bagOverlay != null && bagOverlay.IsOpen) || (npcOverlay != null && npcOverlay.IsOpen))
                return;

            DrawHubPortalLabels();
            DrawEliteAffixTags();
            DrawInteractPrompt();
            DrawShortcutStrip();
            DrawPartyInviteAndControls();
            DrawDungeonFallenPrompt();

            if (M2LootPopupState.IsOpen && (lootPopupOverlay == null || !lootPopupOverlay.IsUiBuilt))
                DrawLootPopup();
            if (DungeonRunManager.Active != null && DungeonRunManager.Active.ExtractionModalOpen) DrawExtractionModal();
        }

        private void EnsureStyles()
        {
            EnsureThemeTextures();

            if (headerStyle == null)
            {
                headerStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, richText = true };
                headerStyle.normal.textColor = new Color(0.94f, 0.92f, 0.88f, 1f);
            }
            if (smallStyle == null)
            {
                smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, richText = true, wordWrap = true };
                smallStyle.normal.textColor = new Color(0.92f, 0.90f, 0.86f, 1f);
            }
            if (centeredLabelStyle == null)
            {
                centeredLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    richText = true
                };
                centeredLabelStyle.normal.textColor = new Color(0.94f, 0.92f, 0.88f, 1f);
            }
            if (eliteTagStyle == null)
                eliteTagStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };

            if (darkWindowStyle == null)
            {
                darkWindowStyle = new GUIStyle(GUI.skin.box);
                darkWindowStyle.normal.background = darkPanelTex;
                darkWindowStyle.normal.textColor = new Color(0.90f, 0.71f, 0.30f, 1f);
                darkWindowStyle.fontSize = 13;
                darkWindowStyle.fontStyle = FontStyle.Bold;
                darkWindowStyle.alignment = TextAnchor.UpperCenter;
                darkWindowStyle.padding = new RectOffset(12, 12, 24, 12);
            }

            if (darkBoxStyle == null)
            {
                darkBoxStyle = new GUIStyle(GUI.skin.box);
                darkBoxStyle.normal.background = slotDarkTex;
                darkBoxStyle.normal.textColor = new Color(0.92f, 0.90f, 0.86f, 1f);
                darkBoxStyle.padding = new RectOffset(8, 8, 6, 6);
            }

            if (darkButtonStyle == null)
            {
                darkButtonStyle = new GUIStyle(GUI.skin.button);
                darkButtonStyle.normal.background = slotDarkTex;
                darkButtonStyle.hover.background = slotHoverTex;
                darkButtonStyle.active.background = slotHoverTex;
                darkButtonStyle.normal.textColor = new Color(0.94f, 0.92f, 0.88f, 1f);
                darkButtonStyle.hover.textColor = new Color(0.95f, 0.78f, 0.38f, 1f);
                darkButtonStyle.active.textColor = Color.white;
                darkButtonStyle.fontSize = 12;
                darkButtonStyle.fontStyle = FontStyle.Bold;
                darkButtonStyle.alignment = TextAnchor.MiddleCenter;
                darkButtonStyle.richText = true;
            }
        }

        private void EnsureHudAnchors()
        {
            if (quickTestDock != null && dockRect == null)
                dockRect = quickTestDock.GetComponent<RectTransform>();
        }

        private void DrawShortcutStrip()
        {
            if (quickTestDock == null || !userPrefersDockVisible || (bagOverlay != null && bagOverlay.IsOpen))
                return;

            EnsureHudAnchors();
            Rect strip;
            if (dockRect != null)
            {
                Vector3[] corners = new Vector3[4];
                dockRect.GetWorldCorners(corners);
                float w = Mathf.Max(220f, corners[2].x - corners[1].x);
                float h = 42f;
                float x = corners[1].x;
                float y = Mathf.Max(8f, (Screen.height - corners[1].y) - h - 6f);
                strip = new Rect(x, y, w, h);
            }
            else
            {
                strip = new Rect(Screen.width - 284f, 160f, 268f, 42f);
            }

            DrawObsidianBox(strip, null, goldBorder: false);
            GUI.Label(
                new Rect(strip.x + 8f, strip.y + 4f, strip.width - 16f, strip.height - 8f),
                "<color=#D6C8AC><size=10>[F1-F3] Class · [F4] Dock · [F5] Reset\n[F8] LvUp · [F9] Realm · [F10] +Bot · [G] Interact</size></color>",
                smallStyle);
        }

        private void DrawPartyInviteAndControls()
        {
            if (pendingInviteTimer > 0f && !string.IsNullOrEmpty(pendingInviteName))
            {
                Rect box = new Rect(Screen.width - 310f, 52f, 294f, 64f);
                DrawObsidianBox(box, null, goldBorder: true);
                GUI.Label(new Rect(box.x + 10f, box.y + 6f, box.width - 20f, 22f),
                    $"<color=#F4C430><b>{pendingInviteName}</b></color> invited you to a Party ({Mathf.CeilToInt(pendingInviteTimer)}s)",
                    smallStyle);

                if (GUI.Button(new Rect(box.x + 12f, box.y + 32f, 128f, 24f), "<color=#72E894>Accept</color>", darkButtonStyle))
                {
                    NetworkPlayerAvatar.LocalInstance?.RespondToPendingPartyInvite(true);
                    pendingInviteTimer = 0f;
                    pendingInviteName = string.Empty;
                }
                if (GUI.Button(new Rect(box.x + 154f, box.y + 32f, 128f, 24f), "<color=#FF7766>Decline</color>", darkButtonStyle))
                {
                    NetworkPlayerAvatar.LocalInstance?.RespondToPendingPartyInvite(false);
                    pendingInviteTimer = 0f;
                    pendingInviteName = string.Empty;
                }
            }

            if (cachedPartyManager == null)
                cachedPartyManager = FindFirstObjectByType<OptionalPartyManager>(FindObjectsInactive.Exclude);

            if (cachedPartyManager != null && cachedPartyManager.IsInParty)
            {
                DrawPartyMemberCards(cachedPartyManager.Members);
                if (NetworkPlayerAvatar.LocalInstance != null && NetworkPlayerAvatar.LocalInstance.IsNetworkSpawned)
                {
                    Rect leaveRect = new Rect(Screen.width - 134f, pendingInviteTimer > 0f ? 122f : 52f, 118f, 24f);
                    if (GUI.Button(leaveRect, "<color=#FF9977>Leave Party</color>", darkButtonStyle))
                        NetworkPlayerAvatar.LocalInstance.RequestLeaveParty();
                }
            }
        }

        private void DrawPartyMemberCards(IReadOnlyList<PartyMemberInfo> members)
        {
            if (members == null || members.Count == 0)
                return;

            if (emeraldAccentTex == null)
                emeraldAccentTex = MakeSolidTex(new Color(0.22f, 0.96f, 0.56f, 1f));

            if (cachedRemoteAllies == null)
                cachedRemoteAllies = FindFirstObjectByType<RemoteAllyVisualController>(FindObjectsInactive.Include);

            ulong localClientId = NetworkPlayerAvatar.LocalInstance != null
                ? NetworkPlayerAvatar.LocalInstance.NetworkOwnerClientId
                : CoreInterfaceBridge.GetLocalClientIdOrDefault();
            ZoneId activeZone = mapModeController != null ? ZoneRouterActiveOrFallback() : ZoneId.SanctuaryOfCinders;
            Vector3 localPos = player != null ? player.transform.position : Vector3.zero;

            int cardIdx = 0;
            for (int i = 0; i < members.Count; i++)
            {
                PartyMemberInfo m = members[i];
                if (m.ClientId == localClientId)
                    continue;

                Rect card = new Rect(14f, 56f + cardIdx * 44f, 206f, 40f);
                cardIdx++;

                DrawObsidianBox(card, null, goldBorder: false);
                GUI.DrawTexture(new Rect(card.x, card.y, 2.5f, card.height), emeraldAccentTex);

                string badge = m.IsLeader ? "★" : "♦";
                string statusText;
                if (m.CurrentHP <= 0)
                    statusText = "<color=#FF7766><b>[DEAD]</b></color>";
                else if (m.Zone != activeZone)
                    statusText = $"<color=#A9B8CC>{ShortZoneLabel(m.Zone)}</color>";
                else if (TryGetAllyPosition(m.ClientId, out Vector3 allyPos))
                    statusText = $"<color=#68FF9E>{Mathf.RoundToInt(Vector2.Distance(localPos, allyPos))}m</color>";
                else
                    statusText = "<color=#68FF9E>Near</color>";

                GUI.Label(
                    new Rect(card.x + 7f, card.y + 3f, 134f, 16f),
                    $"<color=#68FF9E>{badge} <b>{m.DisplayName}</b></color> <color=#B8C4D4><size=10>{ShortClassLabel(m.ClassType)}</size></color>",
                    smallStyle);

                GUI.Label(
                    new Rect(card.x + 140f, card.y + 3f, 60f, 16f),
                    statusText,
                    smallStyle);

                Rect barBg = new Rect(card.x + 7f, card.y + 23f, card.width - 14f, 11f);
                GUI.DrawTexture(barBg, slotDarkTex);
                float norm = m.MaxHP > 0 ? Mathf.Clamp01((float)m.CurrentHP / m.MaxHP) : 0f;
                GUI.DrawTexture(new Rect(barBg.x + 1f, barBg.y + 1f, (barBg.width - 2f) * norm, barBg.height - 2f), emeraldAccentTex);
                GUI.Label(barBg, $"<size=9><b>{m.CurrentHP}/{m.MaxHP}</b></size>", centeredLabelStyle);
            }
        }

        private ZoneId ZoneRouterActiveOrFallback()
        {
            if (NetworkPlayerAvatar.LocalInstance != null)
                return NetworkPlayerAvatar.LocalInstance.CurrentZone;
            return ZoneId.SanctuaryOfCinders;
        }

        private bool TryGetAllyPosition(ulong clientId, out Vector3 pos)
        {
            if (cachedRemoteAllies != null && cachedRemoteAllies.SpawnedAvatars != null)
            {
                IReadOnlyList<NetworkPlayerAvatar> avatars = cachedRemoteAllies.SpawnedAvatars;
                for (int i = 0; i < avatars.Count; i++)
                {
                    if (avatars[i] != null && avatars[i].NetworkOwnerClientId == clientId)
                    {
                        pos = avatars[i].transform.position;
                        return true;
                    }
                }
            }
            pos = Vector3.zero;
            return false;
        }

        private static string ShortClassLabel(CharacterClassType classType) => classType switch
        {
            CharacterClassType.FlameWeaver => "Mage",
            CharacterClassType.Hellblade => "Blade",
            _ => "Warden"
        };

        private static string ShortZoneLabel(ZoneId z) => z switch
        {
            ZoneId.ForgottenCrypt => "Crypt",
            ZoneId.ContestedFrontier => "Frontier",
            ZoneId.StormveilSanctum => "Stormveil",
            _ => "Hub"
        };

        private bool IsOpenMapAllowed()
        {
            if (cachedSessionController == null)
                cachedSessionController = FindFirstObjectByType<NetworkSessionController>(FindObjectsInactive.Include);
            return cachedSessionController == null || cachedSessionController.CanEnterZone(ZoneId.ContestedFrontier);
        }

        private void DrawHubPortalLabels()
        {
            if (mapModeController == null || mapModeController.CurrentMode != SandboxMapMode.EntranceHub) return;
            Camera cam = Camera.main;
            if (cam == null) return;

            DrawWorldPortalLabel(cam, M2EntranceHubBuilder.LeftPortalPosition + new Vector2(0f, 1.55f),
                "<color=#FF8866><b>FORGOTTEN CRYPT</b></color>\n<color=#E8DFD0>(5-Zone Dungeon)</color>");
            string rightSub = IsOpenMapAllowed()
                ? "<color=#E8DFD0>(Solo / P2P · Ignis-Vahl)</color>"
                : "<color=#FF7766>(Official Server Only)</color>";
            DrawWorldPortalLabel(cam, M2EntranceHubBuilder.RightPortalPosition + new Vector2(0f, 1.55f),
                $"<color=#66D9FF><b>CONTESTED FRONTIER</b></color>\n{rightSub}");
            DrawWorldPortalLabel(cam, M2EntranceHubBuilder.NorthPortalPosition + new Vector2(0f, 1.55f),
                "<color=#3EE68A><b>STORMVEIL SANCTUM</b></color>\n<color=#E8DFD0>(140×120 · Twin Boss & Ryujin)</color>");

            DrawWorldPortalLabel(cam, M2EntranceHubBuilder.BlacksmithNpcPosition + new Vector2(0f, 1.25f),
                "<color=#FFAD42><b>GORO · BLACKSMITH</b></color>\n<color=#E8DFD0>([G] Upgrade +0..+10)</color>");
            DrawWorldPortalLabel(cam, M2EntranceHubBuilder.BrokerNpcPosition + new Vector2(0f, 1.25f),
                "<color=#6BE6DC><b>ELDER REN · ALCHEMIST</b></color>\n<color=#E8DFD0>([G] Material Exchange)</color>");
            DrawWorldPortalLabel(cam, M2EntranceHubBuilder.SkillMentorNpcPosition + new Vector2(0f, 1.25f),
                "<color=#72E894><b>MASTER KURO · SAGE</b></color>\n<color=#E8DFD0>([G] Skill Tree [K])</color>");
            DrawWorldPortalLabel(cam, M2EntranceHubBuilder.FusionOracleNpcPosition + new Vector2(0f, 1.25f),
                "<color=#E08AFF><b>ARCHON SORYU · ORACLE</b></color>\n<color=#E8DFD0>([G] Lv.15+ Class Fusion)</color>");
        }

        private void DrawWorldPortalLabel(Camera cam, Vector2 worldPos, string labelText)
        {
            Vector3 sp = cam.WorldToScreenPoint(new Vector3(worldPos.x, worldPos.y, 0f));
            if (sp.z <= 0f) return;
            float guiY = Screen.height - sp.y;
            Rect box = new Rect(sp.x - 105f, guiY - 24f, 210f, 44f);
            DrawObsidianBox(box, null, goldBorder: false);
            GUI.Label(new Rect(box.x + 8f, box.y + 4f, box.width - 16f, box.height - 8f), labelText, centeredLabelStyle);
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
                DrawObsidianBox(box, null, goldBorder: false);
                GUI.Label(box, richTag, eliteTagStyle);
            }

            NetworkEnemyProxy[] netProxies = FindObjectsByType<NetworkEnemyProxy>(FindObjectsInactive.Exclude);
            for (int i = 0; i < netProxies.Length; i++)
            {
                NetworkEnemyProxy proxy = netProxies[i];
                if (proxy == null || proxy.IsDead || !proxy.IsElite || proxy.EliteAffixes.Count == 0) continue;

                string richTag = CorruptedEliteDecorator.FormatAffixRichTag(proxy.EliteAffixes);
                if (string.IsNullOrEmpty(richTag)) continue;

                Vector3 worldPos = proxy.transform.position + new Vector3(0f, 0.72f * proxy.transform.localScale.y, 0f);
                Vector3 sp = cam.WorldToScreenPoint(worldPos);
                if (sp.z <= 0f) continue;

                float guiY = Screen.height - sp.y;
                Rect box = new Rect(sp.x - 80f, guiY - 10f, 160f, 20f);
                DrawObsidianBox(box, null, goldBorder: false);
                GUI.Label(box, richTag, eliteTagStyle);
            }
        }

        private void DrawInteractPrompt()
        {
            if (player == null) return;
            Collider2D[] hits = Physics2D.OverlapCircleAll(player.transform.position, 1.8f);
            for (int i = 0; i < hits.Length; i++)
            {
                IInteractable inter = hits[i].GetComponentInParent<IInteractable>();
                if (inter == null || !inter.CanInteract(player.ClientId)) continue;

                string text = inter.InteractPrompt;
                if (inter is WorldLootDrop)
                {
                    int count = M2LootPopupState.CountNearbyDrops(player.transform.position, 2.8f);
                    if (count > 1) text = $"[G] Open Loot Pile ({count} items)";
                }
                else if (inter is NetworkLootProxy)
                {
                    int count = CountNearbyNetworkLootProxies(player.transform.position, 2.8f);
                    if (count > 1) text = $"[G] Open Loot Pile ({count} items)";
                }

                Rect promptRect = new Rect((Screen.width - 440f) * 0.5f, Screen.height - 95f, 440f, 32f);
                DrawObsidianBox(promptRect, text, goldBorder: true);
                return;
            }
        }

        private void DrawDungeonFallenPrompt()
        {
            if (player == null || !player.IsDead)
                return;

            ZoneRouter zr = FindFirstObjectByType<ZoneRouter>(FindObjectsInactive.Exclude);
            if (zr == null)
                return;

            if (zr.CurrentZone != ZoneId.ForgottenCrypt)
            {
                Rect openRect = new Rect((Screen.width - 520f) * 0.5f, Screen.height - 150f, 520f, 38f);
                DrawObsidianBox(openRect, "You fell in battle — respawning at Entrance...", goldBorder: true);
                return;
            }

            bool hasTeamInDungeon = false;
            NetworkPlayerAvatar[] avatars = FindObjectsByType<NetworkPlayerAvatar>(FindObjectsInactive.Exclude);
            for (int i = 0; i < avatars.Length; i++)
            {
                NetworkPlayerAvatar av = avatars[i];
                if (av != null && av.IsNetworkSpawned && av.IsRemoteProxy && av.CurrentZone == ZoneId.ForgottenCrypt)
                {
                    hasTeamInDungeon = true;
                    break;
                }
            }

            string msg = hasTeamInDungeon
                ? "You fell in battle — waiting for allies to defeat the Boss or party wipe to reset."
                : "You fell in battle — resetting Forgotten Crypt...";
            Rect rect = new Rect((Screen.width - 660f) * 0.5f, Screen.height - 150f, 660f, 38f);
            DrawObsidianBox(rect, msg, goldBorder: true);
        }

        private void DrawBanner()
        {
            if (bannerTimer <= 0f || string.IsNullOrEmpty(bannerText)) return;
            EnsureThemeTextures();
            float alpha = Mathf.Clamp01(bannerTimer / 0.6f);
            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            Rect bannerRect = new Rect((Screen.width - 660f) * 0.5f, 148f, 660f, 36f);
            DrawObsidianBox(bannerRect, bannerText, goldBorder: true);
            GUI.DrawTexture(new Rect(bannerRect.x + 2f, bannerRect.y + 4f, 3f, bannerRect.height - 8f), goldBorderTex);
            GUI.DrawTexture(new Rect(bannerRect.xMax - 5f, bannerRect.y + 4f, 3f, bannerRect.height - 8f), goldBorderTex);
            GUI.color = prev;
        }

        private void DrawAtmosphereStatusPill()
        {
            StormveilAtmosphereController atm = EnsureAtmosphereController();
            string status = atm != null ? atm.GetHudStatusLabel() : string.Empty;
            if (string.IsNullOrEmpty(status))
                return;

            Rect pill = new Rect((Screen.width - 520f) * 0.5f, 114f, 520f, 28f);
            DrawObsidianBox(pill, status, goldBorder: atm.CurrentState == StormveilAtmosphereState.CrimsonTempest);
        }

        private void DrawLootPopup()
        {
            EnsureThemeTextures();

            const float w = 360f;
            const float h = 340f;
            float x = Mathf.Clamp(Screen.width * 0.55f, 16f, Mathf.Max(16f, Screen.width - w - 16f));
            float y = Mathf.Clamp((Screen.height - h) * 0.5f, 20f, Mathf.Max(20f, Screen.height - h - 20f));
            Rect panel = new Rect(x, y, w, h);

            GUI.DrawTexture(panel, darkPanelTex);
            DrawFrameBorder(panel, goldBorderTex, 1.5f);
            GUILayout.BeginArea(panel, darkWindowStyle);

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

                GUILayout.BeginHorizontal(darkBoxStyle, GUILayout.Height(36f));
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
                if (GUILayout.Button(
                        $"<b>{coloredTitle}</b>\n<size=10><color=#BBBBBB>{entry.Subtitle}</color></size>",
                        smallStyle, GUILayout.Height(32f)))
                {
                    M2LootPopupState.TakeEntry(i, inventory, wallet, player);
                    GUILayout.EndHorizontal();
                    break;
                }

                if (Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                    hoveredLootIndex = i;

                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();

            int previewIdx = (hoveredLootIndex >= 0 && hoveredLootIndex < entries.Count) ? hoveredLootIndex : 0;
            string preview = entries.Count > 0 && entries[previewIdx] != null ? entries[previewIdx].QuickStats : string.Empty;
            GUILayout.Box(
                string.IsNullOrEmpty(preview) ? "Click an item row to loot it, or press [E]/[Space] to Loot All." : preview,
                darkBoxStyle, GUILayout.Height(46f));

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Loot All [E / Space]", darkButtonStyle, GUILayout.Height(30f)))
                M2LootPopupState.TakeAll(inventory, wallet, player);
            if (GUILayout.Button("Close [Esc]", darkButtonStyle, GUILayout.Height(30f), GUILayout.Width(105f)))
                M2LootPopupState.Close();
            GUILayout.EndHorizontal();

            GUILayout.EndArea();
        }

        private void DrawExtractionModal()
        {
            DungeonRunManager run = DungeonRunManager.Active;
            if (run == null) return;

            EnsureThemeTextures();
            Rect modal = new Rect((Screen.width - 440f) * 0.5f, (Screen.height - 310f) * 0.5f, 440f, 310f);
            GUI.DrawTexture(modal, darkPanelTex);
            DrawFrameBorder(modal, goldBorderTex, 1.5f);
            GUILayout.BeginArea(modal, "FORGOTTEN CRYPT SUMMARY", darkWindowStyle);
            GUILayout.Label($"<b>Run Status:</b> {run.RunState}", headerStyle);
            GUILayout.Label($"<b>Enemies Defeated:</b> {run.EnemiesDefeated}", smallStyle);
            GUILayout.Label($"<b>XP Earned:</b> {run.XpEarnedThisRun}", smallStyle);
            if (wallet != null)
            {
                GUILayout.Label(
                    $"<b>Current Currencies:</b> {wallet.AshShards} Ash Shards | {wallet.UnstableEmber} Unstable Ember | {wallet.EmberSparks} Ember Sparks",
                    smallStyle);
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Restart Forgotten Crypt", darkButtonStyle, GUILayout.Height(28f)))
            {
                run.ExtractionModalOpen = false;
                m2Bootstrap?.ResetFullDungeon();
            }
            bool canOpenMap = IsOpenMapAllowed();
            bool prevGuiEnabled = GUI.enabled;
            GUI.enabled = canOpenMap;
            string openMapLabel = canOpenMap ? "Enter Contested Frontier" : "Contested Frontier (Server Only)";
            if (GUILayout.Button(openMapLabel, darkButtonStyle, GUILayout.Height(28f)))
            {
                run.ExtractionModalOpen = false;
                mapModeController?.SwitchToOpenMap();
            }
            GUI.enabled = prevGuiEnabled;
            if (GUILayout.Button("Return to Sanctuary", darkButtonStyle, GUILayout.Height(28f)))
            {
                run.ExtractionModalOpen = false;
                mapModeController?.SwitchToHub();
            }
            if (GUILayout.Button("Close", darkButtonStyle, GUILayout.Height(28f)))
            {
                run.ExtractionModalOpen = false;
            }
            GUILayout.EndArea();
        }

        private void DrawObsidianBox(Rect rect, string centeredText, bool goldBorder)
        {
            EnsureThemeTextures();
            GUI.DrawTexture(rect, darkPanelTex);
            DrawFrameBorder(rect, goldBorder ? goldBorderTex : bronzeBorderTex, 1.3f);
            if (!string.IsNullOrEmpty(centeredText))
                GUI.Label(rect, centeredText, centeredLabelStyle);
        }

        private static void DrawFrameBorder(Rect rect, Texture2D borderTex, float thickness)
        {
            if (borderTex == null) return;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, thickness), borderTex);
            GUI.DrawTexture(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), borderTex);
            GUI.DrawTexture(new Rect(rect.x, rect.y, thickness, rect.height), borderTex);
            GUI.DrawTexture(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), borderTex);
        }

        private static void EnsureThemeTextures()
        {
            if (darkPanelTex == null)
                darkPanelTex = MakeSolidTex(new Color(0.06f, 0.07f, 0.10f, 0.95f));
            if (slotDarkTex == null)
                slotDarkTex = MakeSolidTex(new Color(0.11f, 0.13f, 0.18f, 0.98f));
            if (slotHoverTex == null)
                slotHoverTex = MakeSolidTex(new Color(0.19f, 0.21f, 0.28f, 1f));
            if (bronzeBorderTex == null)
                bronzeBorderTex = MakeSolidTex(new Color(0.66f, 0.49f, 0.22f, 1f));
            if (goldBorderTex == null)
                goldBorderTex = MakeSolidTex(new Color(0.86f, 0.67f, 0.30f, 1f));
        }

        private static int CountNearbyNetworkLootProxies(Vector2 origin, float radius)
        {
            NetworkLootProxy[] all = FindObjectsByType<NetworkLootProxy>(FindObjectsInactive.Exclude);
            int c = 0;
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && Vector2.Distance(origin, all[i].transform.position) <= radius)
                    c++;
            }
            return c;
        }

        private static Texture2D MakeSolidTex(Color color)
        {
            var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false, linear: true);
            tex.SetPixel(0, 0, color);
            tex.Apply();
            return tex;
        }

        private static void DrawSpriteOrSwatch(Rect rect, Sprite sp, Color fallbackColor)
        {
            if (sp == null || sp.texture == null)
            {
                GUI.color = fallbackColor;
                GUI.DrawTexture(new Rect(rect.x + 4f, rect.y + 4f, rect.width - 8f, rect.height - 8f), Texture2D.whiteTexture);
                GUI.color = Color.white;
                return;
            }

            Texture2D tex = sp.texture;
            Rect r = sp.textureRect;
            Rect uv = new Rect(r.x / tex.width, r.y / tex.height, r.width / tex.width, r.height / tex.height);
            GUI.DrawTextureWithTexCoords(rect, tex, uv, alphaBlend: true);
        }

        private static bool IsTypingInInputField()
        {
            if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null)
                return false;

            return EventSystem.current.currentSelectedGameObject.TryGetComponent<InputField>(out var field) && field.isFocused;
        }
    }
}
