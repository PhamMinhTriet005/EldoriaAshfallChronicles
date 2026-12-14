using System;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    /// <summary>
    /// Builds the first-login Entrance Sanctuary Hub ("Ashen Sanctuary") built from Ninja Adventure
    /// Tilesets/Flags + Craftpix braziers with two realm portals:
    /// - Left Portal (-4.5, 2.5): Forgotten Crypt (5-Zone Dungeon)
    /// - Right Portal (4.5, 2.5): Contested Frontier (Open Map &amp; World Boss Ignis-Vahl)
    /// </summary>
    public class M2EntranceHubBuilder : MonoBehaviour
    {
        public static readonly Vector2 LeftPortalPosition = new Vector2(-4.5f, 2.5f);
        public static readonly Vector2 RightPortalPosition = new Vector2(4.5f, 2.5f);
        public static readonly Vector2 NorthPortalPosition = new Vector2(0f, 4.3f);

        public static Action OnForgottenCryptPortalActivated;
        public static Action OnContestedFrontierPortalActivated;
        public static Action OnStormveilSanctumPortalActivated;

        private GameObject hubRoot;

        public bool IsHubActive => hubRoot != null && hubRoot.activeSelf;

        public void SetHubActive(bool active)
        {
            if (active)
            {
                if (hubRoot == null) BuildHub();
                else hubRoot.SetActive(true);
            }
            else if (hubRoot != null)
            {
                hubRoot.SetActive(false);
            }
        }

        private void BuildHub()
        {
            hubRoot = new GameObject("M2_EntranceHub");

            BuildTiledFloor(new Vector2(20f, 15.5f));
            BuildPerimeterWalls(halfW: 9.8f, halfH: 7.4f);

            M2VisualAssets hub = M2VisualAssets.Active;

            // Left Portal: Forgotten Crypt (5-Zone Dungeon)
            BuildRealmPortal(
                "HubPortal_ForgottenCrypt",
                LeftPortalPosition,
                "[G] Enter Forgotten Crypt (5-Zone Dungeon)",
                new Color32(0xFF, 0x6B, 0x1A, 0xFF),
                hub != null ? hub.HubRedPedestalSprite : null,
                hub != null ? hub.HubRedFlagFrames : null,
                () =>
                {
                    if (OnForgottenCryptPortalActivated != null)
                        OnForgottenCryptPortalActivated.Invoke();
                    else
                        FindAnyObjectByType<M2MapModeController>()?.SwitchToDungeon();
                });

            // Right Portal: Contested Frontier (Open Map)
            BuildRealmPortal(
                "HubPortal_ContestedFrontier",
                RightPortalPosition,
                "[G] Enter Contested Frontier (Open Map & World Boss)",
                new Color32(0x00, 0xA8, 0xE8, 0xFF),
                hub != null ? hub.HubBluePedestalSprite : null,
                hub != null ? hub.HubBlueFlagFrames : null,
                () =>
                {
                    if (OnContestedFrontierPortalActivated != null)
                        OnContestedFrontierPortalActivated.Invoke();
                    else
                        FindAnyObjectByType<M2MapModeController>()?.SwitchToOpenMap();
                });

            // North-Center Portal: Stormveil Sanctum (Ninja Adventure Realm & Storm Tengu Boss)
            BuildRealmPortal(
                "HubPortal_StormveilSanctum",
                NorthPortalPosition,
                "[G] Enter Stormveil Sanctum (Ninja Ruins & Storm Tengu)",
                new Color32(0x3E, 0xE6, 0x8A, 0xFF),
                hub != null && hub.StormveilGreenPedestalSprite != null ? hub.StormveilGreenPedestalSprite : (hub != null ? hub.HubBluePedestalSprite : null),
                hub != null && hub.StormveilGreenFlagFrames != null && hub.StormveilGreenFlagFrames.Length > 0 ? hub.StormveilGreenFlagFrames : (hub != null ? hub.HubBlueFlagFrames : null),
                () =>
                {
                    if (OnStormveilSanctumPortalActivated != null)
                        OnStormveilSanctumPortalActivated.Invoke();
                    else
                        FindAnyObjectByType<M2MapModeController>()?.SwitchToStormveilSanctum();
                });

            // Center-south Sanctuary Shrine & Anvil Station
            var shrineGo = new GameObject("Hub_EmberShrine");
            shrineGo.transform.SetParent(hubRoot.transform, false);
            shrineGo.transform.position = new Vector2(0f, -3.2f);
            var shrine = shrineGo.AddComponent<EmberShrineCheckpoint>();
            shrine.Configure(useStatue: false);

            var solidColGo = new GameObject("Hub_EmberShrine_SolidCollider");
            solidColGo.transform.SetParent(shrineGo.transform, false);
            solidColGo.transform.localPosition = Vector3.zero;
            AddSolidBoxCollider(solidColGo, new Vector2(0.9f, 0.75f), new Vector2(0f, -0.1f));

            Sprite anvilSp = ItemCatalogSpriteLookup("EmberAnvil");
            if (anvilSp != null)
            {
                var anvilGo = new GameObject("Hub_EmberAnvilDecor");
                anvilGo.transform.SetParent(hubRoot.transform, false);
                anvilGo.transform.position = new Vector2(-1.6f, -3.2f);
                var sr = anvilGo.AddComponent<SpriteRenderer>();
                sr.sprite = anvilSp;
                M2VisualHelper.ApplySpriteSorting(sr, 4);
                AddSolidBoxCollider(anvilGo, new Vector2(0.85f, 0.65f), new Vector2(0f, -0.05f));
            }
        }

        private void BuildRealmPortal(
            string name,
            Vector2 center,
            string prompt,
            Color tint,
            Sprite pedestalSprite,
            Sprite[] flagFrames,
            Action onActivate)
        {
            var portalGo = new GameObject(name);
            portalGo.transform.SetParent(hubRoot.transform, false);
            portalGo.transform.position = center;
            var portal = portalGo.AddComponent<ExtractionPortal>();
            portal.Configure(prompt, openSummaryModal: false, overrideTint: tint);
            portal.Activated += onActivate;

            // Flanking Ninja Adventure pedestals + animated flags + Craftpix braziers
            float[] sideOffsets = { -1.45f, 1.45f };
            for (int i = 0; i < sideOffsets.Length; i++)
            {
                if (pedestalSprite != null)
                {
                    var pedGo = new GameObject($"{name}_Pedestal_{i}");
                    pedGo.transform.SetParent(hubRoot.transform, false);
                    pedGo.transform.position = center + new Vector2(sideOffsets[i], -0.25f);
                    var pedSr = pedGo.AddComponent<SpriteRenderer>();
                    pedSr.sprite = pedestalSprite;
                    M2VisualHelper.ApplySpriteSorting(pedSr, 4);
                    AddSolidBoxCollider(pedGo, new Vector2(0.85f, 0.75f), new Vector2(0f, -0.05f));
                }

                if (flagFrames != null && flagFrames.Length > 0)
                {
                    var flagGo = new GameObject($"{name}_Flag_{i}");
                    flagGo.transform.SetParent(hubRoot.transform, false);
                    flagGo.transform.position = center + new Vector2(sideOffsets[i], 0.4f);
                    var flagSr = flagGo.AddComponent<SpriteRenderer>();
                    flagSr.sprite = flagFrames[0];
                    M2VisualHelper.ApplySpriteSorting(flagSr, 5);
                    var anim = flagGo.AddComponent<M2SpriteAnimator2D>();
                    anim.Bind(flagSr);
                    anim.PlayLoop(flagFrames, 7f);
                }
            }

            if (M2VisualAssets.Active != null && M2VisualAssets.Active.FireBrazierMedFrames != null && M2VisualAssets.Active.FireBrazierMedFrames.Length > 0)
            {
                var fireGo = new GameObject($"{name}_Brazier");
                fireGo.transform.SetParent(hubRoot.transform, false);
                fireGo.transform.position = center + new Vector2(0f, 1.25f);
                fireGo.transform.localScale = Vector3.one * 0.7f;
                var fireSr = fireGo.AddComponent<SpriteRenderer>();
                fireSr.sprite = M2VisualAssets.Active.FireBrazierMedFrames[0];
                M2VisualHelper.ApplySpriteSorting(fireSr, 5);
                var anim = fireGo.AddComponent<M2SpriteAnimator2D>();
                anim.Bind(fireSr);
                anim.PlayLoop(M2VisualAssets.Active.FireBrazierMedFrames, 8f);

                int obsLayer = PhysicsLayers.ObstacleLayer;
                if (obsLayer >= 0) fireGo.layer = obsLayer;
                var fireCol = fireGo.AddComponent<CircleCollider2D>();
                fireCol.isTrigger = false;
                fireCol.radius = 0.55f;
            }
        }

        private void BuildTiledFloor(Vector2 size)
        {
            var floorGo = new GameObject("Hub_Floor");
            floorGo.transform.SetParent(hubRoot.transform, false);
            var sr = floorGo.AddComponent<SpriteRenderer>();
            Sprite hubSp = M2VisualAssets.Active != null ? M2VisualAssets.Active.HubFloorSprite : null;
            if (hubSp != null)
            {
                sr.sprite = hubSp;
                sr.drawMode = SpriteDrawMode.Tiled;
                sr.size = size;
                sr.color = new Color(0.88f, 0.88f, 0.92f, 1f);
            }
            else
            {
                sr.sprite = CreateFallbackFloorSprite();
                sr.drawMode = SpriteDrawMode.Sliced;
                sr.size = size;
                sr.color = new Color(0.16f, 0.16f, 0.21f, 1f);
            }

            int groundLayerId = SortingLayer.NameToID("Ground");
            if (groundLayerId != 0) sr.sortingLayerID = groundLayerId;
            sr.sortingOrder = 0;
        }

        private void BuildPerimeterWalls(float halfW, float halfH)
        {
            CreateWall("HubWall_North", new Vector2(0f, halfH), new Vector2(halfW * 2f + 1f, 1f));
            CreateWall("HubWall_South", new Vector2(0f, -halfH), new Vector2(halfW * 2f + 1f, 1f));
            CreateWall("HubWall_West", new Vector2(-halfW, 0f), new Vector2(1f, halfH * 2f + 1f));
            CreateWall("HubWall_East", new Vector2(halfW, 0f), new Vector2(1f, halfH * 2f + 1f));
        }

        private void CreateWall(string name, Vector2 pos, Vector2 size)
        {
            var wallGo = new GameObject(name);
            wallGo.transform.SetParent(hubRoot.transform, false);
            wallGo.transform.position = pos;
            int obsLayer = PhysicsLayers.ObstacleLayer;
            if (obsLayer >= 0) wallGo.layer = obsLayer;

            var col = wallGo.AddComponent<BoxCollider2D>();
            col.size = size;

            var sr = wallGo.AddComponent<SpriteRenderer>();
            sr.sprite = CreateFallbackFloorSprite();
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.size = size;
            sr.color = new Color(0.08f, 0.08f, 0.12f, 1f);
            M2VisualHelper.ApplySpriteSorting(sr, 2);
        }

        private static void AddSolidBoxCollider(GameObject go, Vector2 size, Vector2 offset)
        {
            int obsLayer = PhysicsLayers.ObstacleLayer;
            if (obsLayer >= 0) go.layer = obsLayer;
            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = false;
            col.size = size;
            col.offset = offset;
        }

        private static Sprite ItemCatalogSpriteLookup(string key) => Eldoria.Combat.Loot.ItemIconRegistry.GetIcon(key);

        private static Sprite fallbackFloor;
        private static Sprite CreateFallbackFloorSprite()
        {
            if (fallbackFloor != null) return fallbackFloor;
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color[16 * 16];
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                bool rim = x == 0 || y == 0 || x == 15 || y == 15;
                px[y * 16 + x] = rim ? new Color(0.7f, 0.7f, 0.75f, 1f) : Color.white;
            }
            tex.SetPixels(px);
            tex.Apply();
            fallbackFloor = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            return fallbackFloor;
        }
    }
}
