using System.Collections.Generic;
using Eldoria.AI;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.Network;
using Eldoria.UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;
using UnityEngine.UI;
#if ELDORIA_NGO
using Unity.Netcode;
#endif

namespace Eldoria.Integration
{
    public enum MinimapSizeMode
    {
        Compact = 0,
        Expanded = 1,
        Collapsed = 2
    }

    public enum MinimapMarkerKind
    {
        PartyTeammate,
        Ally,
        AllyPvpHostile,
        Enemy,
        Elite,
        Boss,
        GateLocked,
        GateUnlocked,
        Shrine,
        Portal,
        Chest,
        EmberNode
    }

    /// <summary>
    /// Lightweight Dark-Fantasy Tactical Minimap (Option 1: uGUI Radar + cached Tilemap terrain silhouette)
    /// anchored at Top-Right of Screen_Combat. Works identically in Singleplayer, NGO Host, and NGO Client
    /// without touching any M1/M2 files or adding a second URP 2D Camera.
    /// </summary>
    public sealed class MinimapController : MonoBehaviour
    {
        public const int MaxEntityMarkers = 64;
        public const int MaxLandmarkMarkers = 28;

        private const float HeaderHeight = 28f;
        private const float CompactSize = 224f;
        private const float ExpandedSize = 332f;
        private const float EdgeMargin = 8f;
        private const float DynamicCacheRefreshInterval = 0.25f;
        private const float LandmarkRefreshInterval = 0.50f;

        private static readonly float[] ZoomRadii = { 18f, 28f, 44f };

        private static readonly Color FrameBg = new Color(0.06f, 0.07f, 0.10f, 0.94f);
        private static readonly Color ViewportBg = new Color(0.045f, 0.055f, 0.082f, 0.96f);
        private static readonly Color BronzeTrim = new Color(0.66f, 0.49f, 0.22f, 1f);
        private static readonly Color GoldTrim = new Color(0.86f, 0.67f, 0.30f, 1f);
        private static readonly Color AccentGold = new Color(0.96f, 0.80f, 0.38f, 1f);
        private static readonly Color BtnBg = new Color(0.11f, 0.13f, 0.18f, 0.96f);
        private static readonly Color GridLineColor = new Color(0.45f, 0.38f, 0.22f, 0.20f);

        private static readonly Color PlayerColor = new Color(1.00f, 0.92f, 0.45f, 1f);
        private static readonly Color PartyTeammateColor = new Color(0.22f, 1.00f, 0.56f, 1f);
        private static readonly Color AllyColor = new Color(0.45f, 0.72f, 0.92f, 1f);
        private static readonly Color AllyHostileColor = new Color(1.00f, 0.52f, 0.24f, 1f);
        private static readonly Color EnemyColor = new Color(0.88f, 0.28f, 0.28f, 1f);
        private static readonly Color EliteColor = new Color(0.84f, 0.42f, 1.00f, 1f);
        private static readonly Color BossColor = new Color(1.00f, 0.72f, 0.18f, 1f);
        private static readonly Color GateLockedColor = new Color(0.95f, 0.38f, 0.20f, 0.95f);
        private static readonly Color GateOpenColor = new Color(0.28f, 0.78f, 0.48f, 0.55f);
        private static readonly Color ShrineColor = new Color(0.96f, 0.80f, 0.24f, 1f);
        private static readonly Color PortalColor = new Color(0.40f, 0.86f, 1.00f, 1f);
        private static readonly Color ChestColor = new Color(1.00f, 0.84f, 0.30f, 1f);
        private static readonly Color EmberNodeColor = new Color(0.36f, 0.92f, 0.86f, 0.95f);

        [Header("Dependencies (auto-discovered if null)")]
        [SerializeField] private ScreenFlowController screenFlow;
        [SerializeField] private ZoneRouter zoneRouter;
        [SerializeField] private SettingsOverlayUI settingsOverlay;
        [SerializeField] private WorldOverlayUI worldOverlay;
        [SerializeField] private M2DungeonBootstrap m2Bootstrap;
        [SerializeField] private M2MapModeController mapModeController;
        [SerializeField] private RemoteAllyVisualController remoteAllies;
        [SerializeField] private NetworkEnemySyncController enemySync;

        private sealed class MarkerSlot
        {
            public RectTransform Rect;
            public Image Icon;
            public Outline Ring;
        }

        private readonly List<MarkerSlot> entityPool = new List<MarkerSlot>(MaxEntityMarkers);
        private readonly List<MarkerSlot> landmarkPool = new List<MarkerSlot>(MaxLandmarkMarkers);

        private readonly List<EnemyBase> cachedHostEnemies = new List<EnemyBase>(48);
        private readonly List<ZoneBarrierGate> cachedGates = new List<ZoneBarrierGate>(8);
        private readonly List<EmberShrineCheckpoint> cachedShrines = new List<EmberShrineCheckpoint>(4);
        private readonly List<ExtractionPortal> cachedPortals = new List<ExtractionPortal>(4);
        private readonly List<BossEmberChest> cachedChests = new List<BossEmberChest>(4);
        private readonly List<UnstableEmberNode> cachedEmberNodes = new List<UnstableEmberNode>(8);
        private readonly List<NetworkPlayerAvatar> fallbackAvatars = new List<NetworkPlayerAvatar>(8);

        private RectTransform panelRect;
        private RectTransform viewportRect;
        private RawImage terrainRawImage;
        private RectTransform terrainRect;
        private RectTransform playerArrowRect;
        private Image playerArrowImage;
        private Text sizeButtonLabel;

        private Texture2D cachedTerrainTexture;
        private Rect cachedTerrainWorldBounds;
        private SandboxMapMode bakedMapMode = (SandboxMapMode)(-1);
        private bool terrainBaked;

        private Sprite solidSprite;
        private Sprite diamondSprite;
        private Sprite circleSprite;
        private Sprite playerChevronSprite;

        private MinimapSizeMode sizeMode = MinimapSizeMode.Compact;
        private int zoomIndex = 1; // Default 28m view radius
        private float dynamicScanTimer;
        private float landmarkScanTimer;
        private PlayerCombatant cachedPlayer;
        private PlayerController cachedController;
        private int activeEntityCount;
        private int activeLandmarkCount;
        private bool uiBuilt;

        public MinimapSizeMode SizeMode => sizeMode;
        public float CurrentViewRadius => ZoomRadii[Mathf.Clamp(zoomIndex, 0, ZoomRadii.Length - 1)];
        public int ActiveEntityCount => activeEntityCount;
        public int ActiveLandmarkCount => activeLandmarkCount;
        public bool IsUiBuilt => uiBuilt;
        public bool IsPanelActive => panelRect != null && panelRect.gameObject.activeSelf;

        public void Configure(
            ScreenFlowController flow,
            ZoneRouter router,
            SettingsOverlayUI settings,
            WorldOverlayUI overlay,
            M2DungeonBootstrap bootstrap,
            M2MapModeController mapMode,
            RemoteAllyVisualController allies,
            NetworkEnemySyncController sync)
        {
            screenFlow = flow;
            zoneRouter = router;
            settingsOverlay = settings;
            worldOverlay = overlay;
            m2Bootstrap = bootstrap;
            mapModeController = mapMode;
            remoteAllies = allies;
            enemySync = sync;
        }

        public void CycleSizeMode()
        {
            sizeMode = (MinimapSizeMode)(((int)sizeMode + 1) % 3);
            ApplyLayoutState();
        }

        public void SetSizeMode(MinimapSizeMode mode)
        {
            sizeMode = mode;
            ApplyLayoutState();
        }

        public void ZoomIn()
        {
            if (zoomIndex > 0)
                zoomIndex--;
        }

        public void ZoomOut()
        {
            if (zoomIndex < ZoomRadii.Length - 1)
                zoomIndex++;
        }

        public void SetZoomIndex(int index)
        {
            zoomIndex = Mathf.Clamp(index, 0, ZoomRadii.Length - 1);
        }

        public void InvalidateTerrainCache()
        {
            terrainBaked = false;
            bakedMapMode = (SandboxMapMode)(-1);
        }

        /// <summary>
        /// Pure coordinate projection helper converting a world position into viewport-local anchored
        /// coordinates centered on <paramref name="centerWorldPos"/>.
        /// </summary>
        public static Vector2 WorldToViewportPosition(
            Vector2 worldPos,
            Vector2 centerWorldPos,
            float viewRadius,
            Vector2 viewportSize,
            bool clampToEdge,
            out bool isClamped,
            float margin = EdgeMargin)
        {
            isClamped = false;
            float halfW = Mathf.Max(1f, viewportSize.x * 0.5f);
            float halfH = Mathf.Max(1f, viewportSize.y * 0.5f);
            float safeRadius = Mathf.Max(0.5f, viewRadius);
            float scale = Mathf.Min(halfW, halfH) / safeRadius;

            Vector2 local = (worldPos - centerWorldPos) * scale;
            float maxX = Mathf.Max(1f, halfW - margin);
            float maxY = Mathf.Max(1f, halfH - margin);

            float ratio = Mathf.Max(Mathf.Abs(local.x) / maxX, Mathf.Abs(local.y) / maxY);
            if (ratio > 1f)
            {
                isClamped = true;
                if (clampToEdge)
                    local /= ratio;
            }

            return local;
        }

        private void OnDestroy()
        {
            if (cachedTerrainTexture != null)
            {
                if (Application.isPlaying)
                    Destroy(cachedTerrainTexture);
                else
                    DestroyImmediate(cachedTerrainTexture);
                cachedTerrainTexture = null;
            }
        }

        private void LateUpdate()
        {
            ResolveMissingDependencies();
            EnsureUiBuilt();
            if (!uiBuilt || panelRect == null)
                return;

            bool shouldShow = ShouldShowMinimap();
            if (panelRect.gameObject.activeSelf != shouldShow)
                panelRect.gameObject.SetActive(shouldShow);

            if (!shouldShow)
                return;

            HandleHotkey();

            if (sizeMode == MinimapSizeMode.Collapsed)
                return;

            Vector2 centerPos = ResolvePlayerPosition(out Vector2 facingDir);
            UpdatePlayerMarker(facingDir);
            EnsureTerrainLayerSynced(centerPos);

            dynamicScanTimer -= Time.deltaTime;
            if (dynamicScanTimer <= 0f)
            {
                dynamicScanTimer = DynamicCacheRefreshInterval;
                RefreshHostEnemyCache();
            }

            landmarkScanTimer -= Time.deltaTime;
            if (landmarkScanTimer <= 0f)
            {
                landmarkScanTimer = LandmarkRefreshInterval;
                RefreshLandmarkCaches();
            }

            RenderMarkers(centerPos);
        }

        private bool ShouldShowMinimap()
        {
            if (screenFlow != null && screenFlow.CurrentScreen != GameScreenId.Combat)
                return false;
            if (settingsOverlay != null && settingsOverlay.IsOpen)
                return false;
            if (worldOverlay != null && worldOverlay.IsBlockingCombatInput)
                return false;
            return true;
        }

        private void HandleHotkey()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null || !kb.nKey.wasPressedThisFrame)
                return;

            if (IsTypingInInputField())
                return;

            CycleSizeMode();
        }

        private void ResolveMissingDependencies()
        {
            if (screenFlow == null)
                screenFlow = FindFirstObjectByType<ScreenFlowController>(FindObjectsInactive.Include);
            if (zoneRouter == null)
                zoneRouter = FindFirstObjectByType<ZoneRouter>(FindObjectsInactive.Include);
            if (settingsOverlay == null)
                settingsOverlay = FindFirstObjectByType<SettingsOverlayUI>(FindObjectsInactive.Include);
            if (worldOverlay == null)
                worldOverlay = GetComponent<WorldOverlayUI>();
            if (m2Bootstrap == null)
                m2Bootstrap = FindFirstObjectByType<M2DungeonBootstrap>(FindObjectsInactive.Include);
            if (mapModeController == null && m2Bootstrap != null)
                mapModeController = m2Bootstrap.GetComponent<M2MapModeController>();
            if (remoteAllies == null)
                remoteAllies = GetComponent<RemoteAllyVisualController>();
            if (enemySync == null)
                enemySync = GetComponent<NetworkEnemySyncController>();

            if (cachedPlayer == null && m2Bootstrap != null && m2Bootstrap.PlayerCombatant != null)
            {
                cachedPlayer = m2Bootstrap.PlayerCombatant;
                cachedController = cachedPlayer.GetComponent<PlayerController>();
            }
            if (cachedPlayer == null)
            {
                cachedPlayer = FindFirstObjectByType<PlayerCombatant>(FindObjectsInactive.Exclude);
                if (cachedPlayer != null)
                    cachedController = cachedPlayer.GetComponent<PlayerController>();
            }
        }

        public void EnsureUiBuilt()
        {
            if (uiBuilt && panelRect != null)
                return;

            GameObject combatScreen = FindSceneObjectByName("Screen_Combat");
            if (combatScreen == null)
                return;

            Transform existing = combatScreen.transform.Find("MinimapPanel");
            if (existing != null)
            {
                if (Application.isPlaying)
                    Destroy(existing.gameObject);
                else
                    DestroyImmediate(existing.gameObject);
            }

            EnsureSprites();
            Font boldFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (boldFont == null)
                boldFont = Font.CreateDynamicFontFromOSFont("Arial", 14);

            GameObject panelGo = CreatePanel(
                combatScreen.transform, "MinimapPanel", FrameBg,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-18f, -18f), new Vector2(CompactSize, CompactSize + HeaderHeight));
            panelRect = panelGo.GetComponent<RectTransform>();
            AddOutline(panelGo, BronzeTrim, 1.4f);

            // Header strip (clean bar with zoom & size controls)
            GameObject headerGo = CreatePanel(
                panelGo.transform, "Header", new Color(0.08f, 0.09f, 0.13f, 0.98f),
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(0f, HeaderHeight));
            AddOutline(headerGo, new Color(0.42f, 0.32f, 0.16f, 0.85f), 1f);

            CreateHeaderButton(headerGo.transform, "Btn_ZoomOut", "-", boldFont, -54f, ZoomOut);
            CreateHeaderButton(headerGo.transform, "Btn_ZoomIn", "+", boldFont, -31f, ZoomIn);
            Button sizeBtn = CreateHeaderButton(headerGo.transform, "Btn_CycleSize", "N", boldFont, -6f, CycleSizeMode);
            sizeButtonLabel = sizeBtn.GetComponentInChildren<Text>(true);

            // Clipped map viewport
            GameObject vpGo = CreatePanel(
                panelGo.transform, "Viewport", ViewportBg,
                new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -HeaderHeight * 0.5f), new Vector2(-10f, -(HeaderHeight + 10f)));
            viewportRect = vpGo.GetComponent<RectTransform>();
            vpGo.AddComponent<RectMask2D>();
            AddOutline(vpGo, new Color(0.32f, 0.25f, 0.14f, 0.9f), 1f);

            // Baked terrain silhouette layer
            var terrainGo = new GameObject("TerrainSilhouette", typeof(RectTransform), typeof(RawImage));
            terrainGo.transform.SetParent(vpGo.transform, false);
            terrainRect = terrainGo.GetComponent<RectTransform>();
            terrainRect.anchorMin = new Vector2(0.5f, 0.5f);
            terrainRect.anchorMax = new Vector2(0.5f, 0.5f);
            terrainRect.pivot = new Vector2(0.5f, 0.5f);
            terrainRawImage = terrainGo.GetComponent<RawImage>();
            terrainRawImage.raycastTarget = false;
            terrainRawImage.color = Color.white;
            terrainRawImage.enabled = false;

            // Subtle radar crosshairs
            CreateCrosshairLine(vpGo.transform, "CrosshairH", stretchHorizontal: true);
            CreateCrosshairLine(vpGo.transform, "CrosshairV", stretchHorizontal: false);

            // Pooled markers (landmarks behind entities)
            landmarkPool.Clear();
            for (int i = 0; i < MaxLandmarkMarkers; i++)
                landmarkPool.Add(CreateMarkerSlot(vpGo.transform, $"Landmark_{i}", 8f, withRing: false));

            entityPool.Clear();
            for (int i = 0; i < MaxEntityMarkers; i++)
                entityPool.Add(CreateMarkerSlot(vpGo.transform, $"Entity_{i}", 7f, withRing: true));

            // Center Local Player Marker (always on top)
            var playerGo = new GameObject("PlayerMarker", typeof(RectTransform), typeof(Image));
            playerGo.transform.SetParent(vpGo.transform, false);
            playerArrowRect = playerGo.GetComponent<RectTransform>();
            playerArrowRect.anchorMin = new Vector2(0.5f, 0.5f);
            playerArrowRect.anchorMax = new Vector2(0.5f, 0.5f);
            playerArrowRect.pivot = new Vector2(0.5f, 0.5f);
            playerArrowRect.sizeDelta = new Vector2(12f, 12f);
            playerArrowImage = playerGo.GetComponent<Image>();
            playerArrowImage.sprite = playerChevronSprite;
            playerArrowImage.color = PlayerColor;
            playerArrowImage.raycastTarget = false;
            AddOutline(playerGo, new Color(0.04f, 0.04f, 0.06f, 0.95f), 1.1f);

            uiBuilt = true;
            ApplyLayoutState();
        }

        private void ApplyLayoutState()
        {
            if (panelRect == null)
                return;

            float targetSize = sizeMode == MinimapSizeMode.Expanded ? ExpandedSize : CompactSize;
            float panelHeight = sizeMode == MinimapSizeMode.Collapsed ? HeaderHeight : targetSize + HeaderHeight;
            panelRect.sizeDelta = new Vector2(targetSize, panelHeight);

            if (viewportRect != null)
                viewportRect.gameObject.SetActive(sizeMode != MinimapSizeMode.Collapsed);

            if (sizeButtonLabel != null)
            {
                sizeButtonLabel.text = sizeMode switch
                {
                    MinimapSizeMode.Expanded => "S",
                    MinimapSizeMode.Collapsed => "+",
                    _ => "N"
                };
            }
        }

        public static int ResolveDungeonZoneIndex(float worldY)
        {
            if (worldY >= 105.5f) return 5;
            if (worldY >= 75.5f) return 4;
            if (worldY >= 40.5f) return 3;
            if (worldY >= 19.5f) return 2;
            return 1;
        }

        private SandboxMapMode ResolveCurrentMapMode()
        {
            if (mapModeController != null)
                return mapModeController.CurrentMode;
            if (zoneRouter != null)
            {
                return zoneRouter.CurrentZone switch
                {
                    ZoneId.ForgottenCrypt => SandboxMapMode.ForgottenCryptDungeon,
                    ZoneId.ContestedFrontier => SandboxMapMode.ContestedFrontierOpenMap,
                    ZoneId.StormveilSanctum => SandboxMapMode.StormveilSanctum,
                    _ => SandboxMapMode.EntranceHub
                };
            }
            return SandboxMapMode.EntranceHub;
        }

        private Vector2 ResolvePlayerPosition(out Vector2 facingDir)
        {
            facingDir = Vector2.up;
            if (cachedController != null)
            {
                if (cachedController.AimDirection.sqrMagnitude > 0.01f)
                    facingDir = cachedController.AimDirection.normalized;
                return cachedController.transform.position;
            }
            if (cachedPlayer != null)
                return cachedPlayer.transform.position;
            if (NetworkPlayerAvatar.LocalInstance != null)
                return NetworkPlayerAvatar.LocalInstance.transform.position;
            return Vector2.zero;
        }

        private void UpdatePlayerMarker(Vector2 facingDir)
        {
            if (playerArrowRect == null)
                return;

            playerArrowRect.anchoredPosition = Vector2.zero;
            float angle = Mathf.Atan2(facingDir.y, facingDir.x) * Mathf.Rad2Deg - 90f;
            playerArrowRect.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        private void EnsureTerrainLayerSynced(Vector2 centerPos)
        {
            if (terrainRawImage == null || terrainRect == null || viewportRect == null)
                return;

            SandboxMapMode mode = ResolveCurrentMapMode();
            if (!terrainBaked || bakedMapMode != mode)
                BakeTerrainForMode(mode);

            if (cachedTerrainTexture == null || cachedTerrainWorldBounds.width <= 0.01f || cachedTerrainWorldBounds.height <= 0.01f)
            {
                terrainRawImage.enabled = false;
                return;
            }

            terrainRawImage.enabled = true;
            terrainRawImage.texture = cachedTerrainTexture;

            Vector2 vpSize = viewportRect.rect.size;
            float halfMin = Mathf.Max(1f, Mathf.Min(vpSize.x, vpSize.y) * 0.5f);
            float scale = halfMin / Mathf.Max(0.5f, CurrentViewRadius);

            terrainRect.sizeDelta = new Vector2(
                cachedTerrainWorldBounds.width * scale,
                cachedTerrainWorldBounds.height * scale);
            Vector2 terrainOffset = (cachedTerrainWorldBounds.center - centerPos) * scale;
            terrainRect.anchoredPosition = terrainOffset;
        }

        private void BakeTerrainForMode(SandboxMapMode mode)
        {
            bakedMapMode = mode;
            terrainBaked = true;

            if (cachedTerrainTexture != null)
            {
                if (Application.isPlaying)
                    Destroy(cachedTerrainTexture);
                else
                    DestroyImmediate(cachedTerrainTexture);
                cachedTerrainTexture = null;
            }

            if (mode == SandboxMapMode.TutorialArena)
            {
                BakeStaticBoxTerrain(new Rect(-10f, -7.5f, 20f, 15f));
                return;
            }

            Grid targetGrid = null;
            if (mode == SandboxMapMode.EntranceHub)
            {
                M2EntranceHubBuilder hubBuilder = FindAnyObjectByType<M2EntranceHubBuilder>(FindObjectsInactive.Include);
                targetGrid = hubBuilder != null ? hubBuilder.HubGrid : null;
                if (targetGrid == null)
                {
                    BakeStaticBoxTerrain(new Rect(-18f, -14f, 36f, 28f));
                    return;
                }
            }
            else if (mode == SandboxMapMode.StormveilSanctum)
            {
                M2StormveilSanctumBuilder stormveil = FindAnyObjectByType<M2StormveilSanctumBuilder>(FindObjectsInactive.Include);
                targetGrid = stormveil != null ? stormveil.StormveilGrid : null;
                if (targetGrid == null)
                {
                    BakeStaticBoxTerrain(new Rect(-70f, -60f, 140f, 120f));
                    return;
                }
            }
            else if (m2Bootstrap != null)
            {
                targetGrid = mode == SandboxMapMode.ContestedFrontierOpenMap
                    ? m2Bootstrap.OpenMapGrid
                    : m2Bootstrap.DungeonGrid;
            }

            if (targetGrid == null)
            {
                cachedTerrainWorldBounds = default;
                return;
            }

            Tilemap groundMap = FindTilemap(targetGrid, "Ground");
            Tilemap bossGroundMap = FindTilemap(targetGrid, "Ground_Boss");
            Tilemap collisionMap = FindTilemap(targetGrid, "Collision");
            Tilemap waterMap = FindTilemap(targetGrid, "Water");
            Tilemap bridgeMap = FindTilemap(targetGrid, "Bridges");

            if (groundMap == null && bossGroundMap == null && collisionMap == null)
            {
                cachedTerrainWorldBounds = default;
                return;
            }

            BoundsInt bounds = ComputeCombinedCellBounds(groundMap, bossGroundMap, collisionMap, waterMap);
            if (bounds.size.x <= 0 || bounds.size.y <= 0 || bounds.size.x > 512 || bounds.size.y > 512)
            {
                cachedTerrainWorldBounds = default;
                return;
            }

            int w = bounds.size.x;
            int h = bounds.size.y;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            Color32[] pixels = new Color32[w * h];
            Color32 emptyCol = new Color32(0, 0, 0, 0);
            Color32 floorCol = mode == SandboxMapMode.StormveilSanctum
                ? new Color32(34, 62, 36, 235)
                : new Color32(28, 35, 48, 235);
            Color32 bossFloorCol = new Color32(56, 44, 38, 240);
            Color32 bridgeCol = new Color32(138, 92, 52, 245);
            Color32 waterCol = new Color32(24, 92, 118, 230);
            Color32 wallCol = new Color32(84, 72, 54, 250);

            for (int y = 0; y < h; y++)
            {
                int cy = bounds.yMin + y;
                for (int x = 0; x < w; x++)
                {
                    int cx = bounds.xMin + x;
                    var cell = new Vector3Int(cx, cy, 0);

                    bool hasWall = collisionMap != null && collisionMap.HasTile(cell);
                    bool hasBridge = bridgeMap != null && bridgeMap.HasTile(cell);
                    bool hasBossFloor = bossGroundMap != null && bossGroundMap.HasTile(cell);
                    bool hasGround = groundMap != null && groundMap.HasTile(cell);
                    bool hasWater = waterMap != null && waterMap.HasTile(cell);

                    if (hasWall)
                        pixels[y * w + x] = wallCol;
                    else if (hasBridge)
                        pixels[y * w + x] = bridgeCol;
                    else if (hasBossFloor)
                        pixels[y * w + x] = bossFloorCol;
                    else if (hasWater)
                        pixels[y * w + x] = waterCol;
                    else if (hasGround)
                        pixels[y * w + x] = floorCol;
                    else
                        pixels[y * w + x] = emptyCol;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            cachedTerrainTexture = tex;

            Vector3 cellSize = targetGrid.cellSize;
            Vector3 origin = targetGrid.transform.position;
            cachedTerrainWorldBounds = new Rect(
                origin.x + bounds.xMin * cellSize.x,
                origin.y + bounds.yMin * cellSize.y,
                bounds.size.x * cellSize.x,
                bounds.size.y * cellSize.y);
        }

        private void BakeStaticBoxTerrain(Rect worldRect)
        {
            int w = Mathf.Max(4, Mathf.RoundToInt(worldRect.width));
            int h = Mathf.Max(4, Mathf.RoundToInt(worldRect.height));
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            Color32[] pixels = new Color32[w * h];
            Color32 floorCol = new Color32(28, 35, 48, 235);
            Color32 wallCol = new Color32(84, 72, 54, 250);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1;
                    pixels[y * w + x] = edge ? wallCol : floorCol;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            cachedTerrainTexture = tex;
            cachedTerrainWorldBounds = worldRect;
        }

        private void RefreshHostEnemyCache()
        {
            cachedHostEnemies.Clear();
            if (IsClientWithProxySync())
                return;

            EnemyBase[] all = FindObjectsByType<EnemyBase>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && !all[i].IsDead)
                    cachedHostEnemies.Add(all[i]);
            }
        }

        private void RefreshLandmarkCaches()
        {
            cachedGates.Clear();
            cachedShrines.Clear();
            cachedPortals.Clear();
            cachedChests.Clear();
            cachedEmberNodes.Clear();

            ZoneBarrierGate[] gates = FindObjectsByType<ZoneBarrierGate>(FindObjectsInactive.Exclude);
            for (int i = 0; i < gates.Length; i++)
            {
                if (gates[i] != null)
                    cachedGates.Add(gates[i]);
            }

            EmberShrineCheckpoint[] shrines = FindObjectsByType<EmberShrineCheckpoint>(FindObjectsInactive.Exclude);
            for (int i = 0; i < shrines.Length; i++)
            {
                if (shrines[i] != null)
                    cachedShrines.Add(shrines[i]);
            }

            ExtractionPortal[] portals = FindObjectsByType<ExtractionPortal>(FindObjectsInactive.Exclude);
            for (int i = 0; i < portals.Length; i++)
            {
                if (portals[i] != null)
                    cachedPortals.Add(portals[i]);
            }

            BossEmberChest[] chests = FindObjectsByType<BossEmberChest>(FindObjectsInactive.Exclude);
            for (int i = 0; i < chests.Length; i++)
            {
                if (chests[i] != null && !chests[i].IsOpened)
                    cachedChests.Add(chests[i]);
            }

            UnstableEmberNode[] nodes = FindObjectsByType<UnstableEmberNode>(FindObjectsInactive.Exclude);
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i] != null && nodes[i].CanInteract(0))
                    cachedEmberNodes.Add(nodes[i]);
            }
        }

        private void RenderMarkers(Vector2 centerPos)
        {
            if (viewportRect == null)
                return;

            Vector2 vpSize = viewportRect.rect.size;
            if (vpSize.x <= 4f || vpSize.y <= 4f)
                return;

            float radius = CurrentViewRadius;
            activeLandmarkCount = 0;
            activeEntityCount = 0;

            // 1. Landmarks (Portals, Shrines, Chests, Ember Nodes, Gates) - shown only within view radius
            for (int i = 0; i < cachedPortals.Count && activeLandmarkCount < MaxLandmarkMarkers; i++)
            {
                ExtractionPortal p = cachedPortals[i];
                if (p == null) continue;
                PlaceMarker(landmarkPool[activeLandmarkCount++], p.transform.position, centerPos, radius, vpSize, MinimapMarkerKind.Portal, clampToEdge: false);
            }

            for (int i = 0; i < cachedShrines.Count && activeLandmarkCount < MaxLandmarkMarkers; i++)
            {
                EmberShrineCheckpoint s = cachedShrines[i];
                if (s == null) continue;
                PlaceMarker(landmarkPool[activeLandmarkCount++], s.transform.position, centerPos, radius, vpSize, MinimapMarkerKind.Shrine, clampToEdge: false);
            }

            for (int i = 0; i < cachedChests.Count && activeLandmarkCount < MaxLandmarkMarkers; i++)
            {
                BossEmberChest c = cachedChests[i];
                if (c == null || c.IsOpened) continue;
                PlaceMarker(landmarkPool[activeLandmarkCount++], c.transform.position, centerPos, radius, vpSize, MinimapMarkerKind.Chest, clampToEdge: false);
            }

            for (int i = 0; i < cachedEmberNodes.Count && activeLandmarkCount < MaxLandmarkMarkers; i++)
            {
                UnstableEmberNode n = cachedEmberNodes[i];
                if (n == null || !n.CanInteract(0)) continue;
                PlaceMarker(landmarkPool[activeLandmarkCount++], n.transform.position, centerPos, radius, vpSize, MinimapMarkerKind.EmberNode, clampToEdge: false);
            }

            for (int i = 0; i < cachedGates.Count && activeLandmarkCount < MaxLandmarkMarkers; i++)
            {
                ZoneBarrierGate g = cachedGates[i];
                if (g == null) continue;
                PlaceMarker(
                    landmarkPool[activeLandmarkCount++],
                    g.transform.position,
                    centerPos,
                    radius,
                    vpSize,
                    g.IsLocked ? MinimapMarkerKind.GateLocked : MinimapMarkerKind.GateUnlocked,
                    clampToEdge: false);
            }

            for (int i = activeLandmarkCount; i < landmarkPool.Count; i++)
                landmarkPool[i].Rect.gameObject.SetActive(false);

            // 2. Remote Allies (same zone, clamped to edge so teammates remain trackable)
            IReadOnlyList<NetworkPlayerAvatar> avatars = ResolveAvatarsList();
            ZoneId activeZone = zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders;
            bool localPvp = cachedPlayer != null && cachedPlayer.PvPEnabled;
            FactionType localFaction = cachedPlayer != null ? cachedPlayer.Faction : FactionType.AshesOrder;

            for (int i = 0; i < avatars.Count && activeEntityCount < MaxEntityMarkers; i++)
            {
                NetworkPlayerAvatar av = avatars[i];
                if (av == null || !av.IsRemoteProxy || !av.IsNetworkSpawned || av.CurrentZone != activeZone)
                    continue;

                MinimapMarkerKind kind = ClassifyRemotePlayerMarker(av, NetworkPlayerAvatar.LocalInstance, localPvp, localFaction);
                PlaceMarker(
                    entityPool[activeEntityCount++],
                    av.transform.position,
                    centerPos,
                    radius,
                    vpSize,
                    kind,
                    clampToEdge: kind == MinimapMarkerKind.PartyTeammate || kind == MinimapMarkerKind.AllyPvpHostile);
            }

            // 3. Enemies & Bosses (Client uses NetworkEnemyProxy; Host/Solo uses EnemyBase)
            if (IsClientWithProxySync() && enemySync != null)
            {
                foreach (NetworkEnemyProxy proxy in enemySync.ClientProxies)
                {
                    if (activeEntityCount >= MaxEntityMarkers)
                        break;
                    if (proxy == null || proxy.IsDead || !proxy.gameObject.activeInHierarchy)
                        continue;

                    MinimapMarkerKind kind = proxy.IsBoss
                        ? MinimapMarkerKind.Boss
                        : (proxy.IsElite ? MinimapMarkerKind.Elite : MinimapMarkerKind.Enemy);
                    PlaceMarker(
                        entityPool[activeEntityCount++],
                        proxy.transform.position,
                        centerPos,
                        radius,
                        vpSize,
                        kind,
                        clampToEdge: proxy.IsBoss);
                }
            }
            else
            {
                for (int i = 0; i < cachedHostEnemies.Count && activeEntityCount < MaxEntityMarkers; i++)
                {
                    EnemyBase enemy = cachedHostEnemies[i];
                    if (enemy == null || enemy.IsDead || !enemy.gameObject.activeInHierarchy)
                        continue;

                    bool isBoss = enemy is IBossHudSource;
                    MinimapMarkerKind kind = isBoss
                        ? MinimapMarkerKind.Boss
                        : (enemy.IsElite ? MinimapMarkerKind.Elite : MinimapMarkerKind.Enemy);
                    PlaceMarker(
                        entityPool[activeEntityCount++],
                        enemy.transform.position,
                        centerPos,
                        radius,
                        vpSize,
                        kind,
                        clampToEdge: isBoss);
                }
            }

            for (int i = activeEntityCount; i < entityPool.Count; i++)
                entityPool[i].Rect.gameObject.SetActive(false);
        }

        private void PlaceMarker(
            MarkerSlot slot,
            Vector2 worldPos,
            Vector2 centerPos,
            float viewRadius,
            Vector2 vpSize,
            MinimapMarkerKind kind,
            bool clampToEdge)
        {
            Vector2 pos = WorldToViewportPosition(worldPos, centerPos, viewRadius, vpSize, clampToEdge, out bool isClamped);
            if (isClamped && !clampToEdge)
            {
                slot.Rect.gameObject.SetActive(false);
                return;
            }

            slot.Rect.gameObject.SetActive(true);
            slot.Rect.anchoredPosition = pos;
            ApplyMarkerStyle(slot, kind, isClamped);
        }

        private void ApplyMarkerStyle(MarkerSlot slot, MinimapMarkerKind kind, bool isClamped)
        {
            float alpha = isClamped ? 0.68f : 1f;
            switch (kind)
            {
                case MinimapMarkerKind.Boss:
                    slot.Rect.sizeDelta = new Vector2(13f, 13f);
                    slot.Icon.sprite = diamondSprite;
                    slot.Icon.color = WithAlpha(BossColor, alpha);
                    if (slot.Ring != null) slot.Ring.enabled = true;
                    break;
                case MinimapMarkerKind.Elite:
                    slot.Rect.sizeDelta = new Vector2(9f, 9f);
                    slot.Icon.sprite = diamondSprite;
                    slot.Icon.color = WithAlpha(EliteColor, alpha);
                    if (slot.Ring != null) slot.Ring.enabled = true;
                    break;
                case MinimapMarkerKind.Enemy:
                    slot.Rect.sizeDelta = new Vector2(6f, 6f);
                    slot.Icon.sprite = circleSprite;
                    slot.Icon.color = WithAlpha(EnemyColor, alpha);
                    if (slot.Ring != null) slot.Ring.enabled = false;
                    break;
                case MinimapMarkerKind.PartyTeammate:
                    slot.Rect.sizeDelta = new Vector2(10f, 10f);
                    slot.Icon.sprite = circleSprite;
                    slot.Icon.color = WithAlpha(PartyTeammateColor, alpha);
                    if (slot.Ring != null) slot.Ring.enabled = true;
                    break;
                case MinimapMarkerKind.Ally:
                    slot.Rect.sizeDelta = new Vector2(7.5f, 7.5f);
                    slot.Icon.sprite = circleSprite;
                    slot.Icon.color = WithAlpha(AllyColor, alpha);
                    if (slot.Ring != null) slot.Ring.enabled = false;
                    break;
                case MinimapMarkerKind.AllyPvpHostile:
                    slot.Rect.sizeDelta = new Vector2(9f, 9f);
                    slot.Icon.sprite = diamondSprite;
                    slot.Icon.color = WithAlpha(AllyHostileColor, alpha);
                    if (slot.Ring != null) slot.Ring.enabled = true;
                    break;
                case MinimapMarkerKind.GateLocked:
                    slot.Rect.sizeDelta = new Vector2(18f, 4f);
                    slot.Icon.sprite = solidSprite;
                    slot.Icon.color = GateLockedColor;
                    if (slot.Ring != null) slot.Ring.enabled = false;
                    break;
                case MinimapMarkerKind.GateUnlocked:
                    slot.Rect.sizeDelta = new Vector2(18f, 3f);
                    slot.Icon.sprite = solidSprite;
                    slot.Icon.color = GateOpenColor;
                    if (slot.Ring != null) slot.Ring.enabled = false;
                    break;
                case MinimapMarkerKind.Shrine:
                    slot.Rect.sizeDelta = new Vector2(10f, 10f);
                    slot.Icon.sprite = diamondSprite;
                    slot.Icon.color = WithAlpha(ShrineColor, alpha);
                    if (slot.Ring != null) slot.Ring.enabled = false;
                    break;
                case MinimapMarkerKind.Portal:
                    slot.Rect.sizeDelta = new Vector2(10f, 10f);
                    slot.Icon.sprite = circleSprite;
                    slot.Icon.color = WithAlpha(PortalColor, alpha);
                    if (slot.Ring != null) slot.Ring.enabled = false;
                    break;
                case MinimapMarkerKind.Chest:
                    slot.Rect.sizeDelta = new Vector2(8f, 8f);
                    slot.Icon.sprite = solidSprite;
                    slot.Icon.color = ChestColor;
                    if (slot.Ring != null) slot.Ring.enabled = false;
                    break;
                case MinimapMarkerKind.EmberNode:
                    slot.Rect.sizeDelta = new Vector2(7f, 7f);
                    slot.Icon.sprite = diamondSprite;
                    slot.Icon.color = EmberNodeColor;
                    if (slot.Ring != null) slot.Ring.enabled = false;
                    break;
            }
        }

        public static MinimapMarkerKind ClassifyRemotePlayerMarker(
            NetworkPlayerAvatar remote,
            NetworkPlayerAvatar local,
            bool localPvp,
            FactionType localFaction)
        {
            if (RemoteAllyVisualController.IsTeammateAvatar(remote, local))
                return MinimapMarkerKind.PartyTeammate;
            bool hostile = localPvp && remote != null && remote.PvPEnabled && remote.Faction != localFaction;
            return hostile ? MinimapMarkerKind.AllyPvpHostile : MinimapMarkerKind.Ally;
        }

        public static MinimapMarkerKind ClassifyRemotePlayerMarkerForTest(
            GameObject remoteGo,
            GameObject localGo,
            bool localPvp,
            FactionType localFaction)
        {
            NetworkPlayerAvatar remote = remoteGo != null ? remoteGo.GetComponent<NetworkPlayerAvatar>() : null;
            NetworkPlayerAvatar local = localGo != null ? localGo.GetComponent<NetworkPlayerAvatar>() : null;
            return ClassifyRemotePlayerMarker(remote, local, localPvp, localFaction);
        }

        private IReadOnlyList<NetworkPlayerAvatar> ResolveAvatarsList()
        {
            if (remoteAllies != null && remoteAllies.SpawnedAvatars != null && remoteAllies.SpawnedAvatars.Count > 0)
                return remoteAllies.SpawnedAvatars;

            fallbackAvatars.Clear();
            return fallbackAvatars;
        }

        private static bool IsClientWithProxySync()
        {
#if ELDORIA_NGO
            NetworkManager nm = NetworkManager.Singleton;
            return nm != null && nm.IsListening && !nm.IsServer;
#else
            return false;
#endif
        }

        private static Tilemap FindTilemap(Grid grid, string childName)
        {
            if (grid == null)
                return null;
            Transform t = grid.transform.Find(childName);
            return t != null ? t.GetComponent<Tilemap>() : null;
        }

        private static BoundsInt ComputeCombinedCellBounds(params Tilemap[] maps)
        {
            bool hasAny = false;
            int minX = int.MaxValue;
            int minY = int.MaxValue;
            int maxX = int.MinValue;
            int maxY = int.MinValue;

            for (int i = 0; i < maps.Length; i++)
            {
                Tilemap m = maps[i];
                if (m == null) continue;
                m.CompressBounds();
                BoundsInt b = m.cellBounds;
                if (b.size.x <= 0 || b.size.y <= 0) continue;

                hasAny = true;
                if (b.xMin < minX) minX = b.xMin;
                if (b.yMin < minY) minY = b.yMin;
                if (b.xMax > maxX) maxX = b.xMax;
                if (b.yMax > maxY) maxY = b.yMax;
            }

            return hasAny
                ? new BoundsInt(minX, minY, 0, maxX - minX, maxY - minY, 1)
                : new BoundsInt(0, 0, 0, 0, 0, 0);
        }

        private MarkerSlot CreateMarkerSlot(Transform parent, string name, float size, bool withRing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);

            var img = go.GetComponent<Image>();
            img.sprite = circleSprite;
            img.raycastTarget = false;

            Outline ring = null;
            if (withRing)
                ring = AddOutline(go, new Color(0.03f, 0.04f, 0.06f, 0.95f), 1f);

            go.SetActive(false);
            return new MarkerSlot { Rect = rt, Icon = img, Ring = ring };
        }

        private void CreateCrosshairLine(Transform parent, string name, bool stretchHorizontal)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            if (stretchHorizontal)
            {
                rt.anchorMin = new Vector2(0f, 0.5f);
                rt.anchorMax = new Vector2(1f, 0.5f);
                rt.sizeDelta = new Vector2(0f, 1f);
            }
            else
            {
                rt.anchorMin = new Vector2(0.5f, 0f);
                rt.anchorMax = new Vector2(0.5f, 1f);
                rt.sizeDelta = new Vector2(1f, 0f);
            }
            rt.anchoredPosition = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.color = GridLineColor;
            img.raycastTarget = false;
        }

        private Button CreateHeaderButton(
            Transform parent, string name, string labelText, Font font, float rightOffsetX, UnityEngine.Events.UnityAction onClick)
        {
            GameObject go = CreatePanel(
                parent, name, BtnBg,
                new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(rightOffsetX, 0f), new Vector2(20f, 20f));
            AddOutline(go, BronzeTrim, 1f);

            Button btn = go.AddComponent<Button>();
            ColorBlock colors = btn.colors;
            colors.normalColor = BtnBg;
            colors.highlightedColor = new Color(0.20f, 0.22f, 0.28f, 1f);
            colors.pressedColor = new Color(0.28f, 0.22f, 0.14f, 1f);
            btn.colors = colors;
            btn.onClick.AddListener(onClick);

            Text lbl = CreateText(
                go.transform, "Label", labelText, 11, GoldTrim, font,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f),
                Vector2.zero, Vector2.zero, TextAnchor.MiddleCenter);
            lbl.raycastTarget = false;
            return btn;
        }

        private void EnsureSprites()
        {
            if (solidSprite == null)
            {
                var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                solidSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f));
            }

            if (circleSprite == null)
                circleSprite = CreateCircleSprite(16);

            if (diamondSprite == null)
                diamondSprite = CreateDiamondSprite(16);

            if (playerChevronSprite == null)
                playerChevronSprite = CreateChevronSprite(16);
        }

        private static Sprite CreateCircleSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (size - 1) * 0.5f;
            float r = half - 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(half, half));
                    float a = Mathf.Clamp01(r - dist + 0.75f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        private static Sprite CreateDiamondSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float manhattan = Mathf.Abs(x - half) + Mathf.Abs(y - half);
                    float a = Mathf.Clamp01(half - manhattan + 0.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        private static Sprite CreateChevronSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float ny = y / (float)(size - 1); // 0 bottom, 1 top
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x - half) / half;
                    bool insideTriangle = ny >= 0.15f && dx <= (1f - ny) * 0.92f;
                    bool notchCut = ny < 0.35f && dx < (0.35f - ny) * 0.85f;
                    tex.SetPixel(x, y, (insideTriangle && !notchCut) ? Color.white : Color.clear);
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        private static GameObject CreatePanel(
            Transform parent, string name, Color bg,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 anchoredPos, Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            go.GetComponent<Image>().color = bg;
            return go;
        }

        private static Text CreateText(
            Transform parent, string name, string content, int fontSize, Color color, Font font,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 anchoredPos, Vector2 sizeDelta, TextAnchor alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;

            var txt = go.GetComponent<Text>();
            txt.font = font;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = FontStyle.Bold;
            txt.color = color;
            txt.alignment = alignment;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            return txt;
        }

        private static Outline AddOutline(GameObject go, Color color, float thickness)
        {
            var outline = go.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(thickness, -thickness);
            return outline;
        }

        private static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, c.a * a);

        private static GameObject FindSceneObjectByName(string objectName)
        {
            foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
            {
                if (go.name == objectName && go.scene.IsValid())
                    return go;
            }
            return null;
        }

        private static bool IsTypingInInputField()
        {
            if (EventSystem.current == null || EventSystem.current.currentSelectedGameObject == null)
                return false;

            return EventSystem.current.currentSelectedGameObject.TryGetComponent<InputField>(out var field) && field.isFocused;
        }
    }
}
