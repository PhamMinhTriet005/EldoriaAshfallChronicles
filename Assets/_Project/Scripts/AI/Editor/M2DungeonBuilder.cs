using System.Collections.Generic;
using System.IO;
using IoPath = System.IO.Path;
using Eldoria.AI.Dungeon;
using Eldoria.Combat.Editor;
using Eldoria.Gameplay;
using Eldoria.PhysicsSystems;
using Pathfinding;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Eldoria.AI.Editor
{
    /// <summary>
    /// Copies Ninja Adventure enemy/boss sprites, VFX, and SFX into Member 2's folders,
    /// extracts clean Idle sprites, generates EnemyDefinition assets and prefabs,
    /// and wires Sandbox_M2_AI.unity cleanly without modifying any Tilemap tiles or M1/M3/Production assets.
    /// </summary>
    public static class M2DungeonBuilder
    {
        public const string NinjaPackRoot = M2DataBuilder.NinjaPackRoot;
        public const string DungeonPackRoot = @"C:\Users\ADMIN\Downloads\free-2d-top-down-pixel-dungeon-asset-pack\PNG";
        public const string EnemyArtRoot = "Assets/_Project/Art/Enemies";
        public const string DungeonArtRoot = "Assets/_Project/Art/DungeonM2";
        public const string VfxArtRoot = "Assets/_Project/Art/VFX/M2";
        public const string VisualAssetsPath = M2DataBuilder.DataRoot + "/M2VisualAssets.asset";
        public const string EnemyPrefabRoot = "Assets/_Project/Prefabs/Enemies";
        public const string SandboxScenePath = "Assets/Scenes/Sandboxes/Sandbox_M2_AI.unity";
        public const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player/Player.prefab";

        private static readonly (ZoneEnemyArchetype archetype, string id, string srcRel, string folder, int cellW, int cellH, float ppu)[] EnemySprites =
        {
            (ZoneEnemyArchetype.CryptSkitterer, "crypt_skitterer", @"Actor\Monster\SpiderRed\SpriteSheet.png", "CryptSkitterer", 16, 16, 16f),
            (ZoneEnemyArchetype.EmberSlime, "ember_slime", @"Actor\Monster\Flam\SpriteSheet.png", "EmberSlime", 16, 16, 16f),
            (ZoneEnemyArchetype.IronBoundSentinel, "iron_bound_sentinel", @"Actor\Character\Knight\SpriteSheet.png", "IronBoundSentinel", 16, 16, 16f),
            (ZoneEnemyArchetype.CinderArcher, "cinder_archer", @"Actor\Character\Hunter\SpriteSheet.png", "CinderArcher", 16, 16, 16f),
            (ZoneEnemyArchetype.AshPriest, "ash_priest", @"Actor\Character\SorcererBlack\SpriteSheet.png", "AshPriest", 16, 16, 16f),
            (ZoneEnemyArchetype.WardenMalakor, "warden_malakor", @"Actor\Boss\GiantRedSamurai\Idle.png", "WardenMalakor", 96, 48, 28f),
            (ZoneEnemyArchetype.IgnisVahl, "ignis_vahl", @"Actor\Boss\GiantFlam\Idle.png", "IgnisVahl", 50, 50, 24f),
            (ZoneEnemyArchetype.JadeStalker, "jade_stalker", @"Actor\Monster\Bamboo\SpriteSheet.png", "JadeStalker", 16, 16, 16f),
            (ZoneEnemyArchetype.CursedLantern, "cursed_lantern", @"Actor\Monster\LanternRed\SpriteSheet.png", "CursedLantern", 16, 16, 16f),
            (ZoneEnemyArchetype.AzureOni, "azure_oni", @"Actor\Monster\Cyclope2\SpriteSheet.png", "AzureOni", 16, 16, 16f),
            (ZoneEnemyArchetype.StormTengu, "storm_tengu", @"Actor\Boss\TenguBlue\Idle.png", "StormTengu", 68, 68, 28f),
            (ZoneEnemyArchetype.BambooColossus, "bamboo_colossus", @"Actor\Boss\GiantBamboo\Idle.png", "BambooColossus", 62, 62, 26f),
            (ZoneEnemyArchetype.CrimsonShogun, "crimson_shogun", @"Actor\Boss\DragonBlue\Head.png", "CrimsonShogun", 44, 46, 22f),
            (ZoneEnemyArchetype.JadeDragon, "jade_dragon", @"Actor\Boss\DragonGreen\Head.png", "JadeDragon", 44, 46, 22f),
            (ZoneEnemyArchetype.TempestDrake, "tempest_drake", @"Actor\Monster\Dragon\SpriteSheet.png", "TempestDrake", 16, 16, 16f),
            (ZoneEnemyArchetype.StormWisp, "storm_wisp", @"Actor\Monster\Spirit\SpriteSheet.png", "StormWisp", 16, 16, 16f)
        };

        private static readonly (string srcRel, string dstRel)[] VfxAssets =
        {
            (@"FX\Magic\Shield\SpriteSheetBlue.png", "ShieldBlue.png"),
            (@"FX\Magic\Aura\SpriteSheet.png", "PriestAura.png"),
            (@"FX\Projectile\Fireball.png", "Fireball.png"),
            (@"FX\Projectile\EnergyBall.png", "EnergyBall.png"),
            (@"FX\Projectile\Arrow.png", "Arrow.png"),
            (@"FX\Smoke\SmokeCircular\SpriteSheet.png", "AshCloud.png"),
            (@"FX\Elemental\Explosion\SpriteSheet.png", "Explosion.png"),
            (@"FX\Elemental\Flam\SpriteSheet.png", "Flame.png"),
            (@"FX\Elemental\Thunder\SpriteSheet.png", "Thunder.png"),
            (@"FX\Elemental\Ice\SpriteSheet.png", "Ice.png"),
            (@"FX\Elemental\Plant\SpriteSheet.png", "Plant.png"),
            (@"FX\Elemental\RockSpike\SpriteSheet.png", "RockSpike.png"),
            (@"FX\Attack\CircularSlash\SpriteSheet.png", "CircularSlash.png"),
            (@"FX\Magic\Circle\SpriteSheetOrange.png", "MagicCircleOrange.png"),
            (@"FX\Environment\Fog.png", "StormFog.png"),
            (@"FX\Particle\Rain.png", "StormRain.png")
        };

        private static readonly (string srcRel, string dstFile)[] EnemySfx =
        {
            (@"Audio\Sounds\Elemental\Explosion.wav", "sfx_husk_burst.wav"),
            (@"Audio\Sounds\Magic & Skill\Heal.wav", "sfx_priest_chant.wav"),
            (@"Audio\Sounds\Alert\Alert3.wav", "sfx_boss_telegraph.wav"),
            (@"Audio\Sounds\Hit & Impact\Impact3.wav", "sfx_poise_break.wav")
        };

        public static void BuildAllFromCli()
        {
            BuildAllAndWireScene();
        }

        [MenuItem("Eldoria/M2/Build All & Wire Sandbox_M2_AI")]
        public static void BuildAllAndWireScene()
        {
            M2DataBuilder.BuildAllData();
            Dictionary<ZoneEnemyArchetype, Sprite> sprites = ImportEnemyVisualsAndAudio();
            M2VisualAssets visualHub = BuildVisualAssetsHub();
            BuildEnemyDefinitions(sprites);
            BuildEnemyPrefabs(sprites);
            WireSandboxM2Scene(sprites, visualHub);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[M2DungeonBuilder] Completed M2 data, Ninja Adventure & Craftpix imports, visual hub, enemy prefabs, and Sandbox_M2_AI wiring.");
        }

        private static Dictionary<ZoneEnemyArchetype, Sprite> ImportEnemyVisualsAndAudio()
        {
            var sprites = new Dictionary<ZoneEnemyArchetype, Sprite>();
            EnsureFolder("Assets/_Project/Art");
            EnsureFolder(EnemyArtRoot);
            EnsureFolder("Assets/_Project/Art/VFX");
            EnsureFolder(VfxArtRoot);
            EnsureFolder(M2DataBuilder.EnemySfxRoot);

            // Reuse Triet's existing Ash Husk sprite if present
            Sprite existingAshHusk = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Project/Prefabs/Enemies/Ash Husk.png");
            if (existingAshHusk != null) sprites[ZoneEnemyArchetype.AshHusk] = existingAshHusk;

            if (!Directory.Exists(NinjaPackRoot))
            {
                Debug.LogWarning($"[M2DungeonBuilder] Ninja Adventure pack not found at {NinjaPackRoot}");
                return sprites;
            }

            string projectRoot = IoPath.GetFullPath(IoPath.Combine(Application.dataPath, ".."));
            foreach (var e in EnemySprites)
            {
                string sheetAsset = $"{EnemyArtRoot}/{e.folder}/SpriteSheet.png";
                CopyIfMissing(IoPath.Combine(NinjaPackRoot, e.srcRel), IoPath.Combine(projectRoot, sheetAsset));
            }
            foreach (var v in VfxAssets)
            {
                CopyIfMissing(IoPath.Combine(NinjaPackRoot, v.srcRel), IoPath.Combine(projectRoot, VfxArtRoot, v.dstRel));
            }
            foreach (var s in EnemySfx)
            {
                CopyIfMissing(IoPath.Combine(NinjaPackRoot, s.srcRel), IoPath.Combine(projectRoot, M2DataBuilder.EnemySfxRoot, s.dstFile));
            }

            AssetDatabase.Refresh();

            // Extract frame 0 as a clean Single Sprite Idle.png for reliable sprite rendering
            foreach (var e in EnemySprites)
            {
                string sheetAsset = $"{EnemyArtRoot}/{e.folder}/SpriteSheet.png";
                string idleAsset = $"{EnemyArtRoot}/{e.folder}/Idle.png";
                ExtractTopLeftFrame(sheetAsset, idleAsset, e.cellW, e.cellH, e.ppu);
            }

            AssetDatabase.Refresh();

            foreach (var e in EnemySprites)
            {
                string idleAsset = $"{EnemyArtRoot}/{e.folder}/Idle.png";
                var importer = AssetImporter.GetAtPath(idleAsset) as TextureImporter;
                if (importer != null)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.spritePixelsPerUnit = e.ppu;
                    importer.filterMode = FilterMode.Point;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.SaveAndReimport();
                }

                Sprite s = AssetDatabase.LoadAssetAtPath<Sprite>(idleAsset);
                if (s != null) sprites[e.archetype] = s;
            }

            return sprites;
        }

        private static void ExtractTopLeftFrame(string srcSheetAsset, string dstIdleAsset, int cellW, int cellH, float ppu)
        {
            string projectRoot = IoPath.GetFullPath(IoPath.Combine(Application.dataPath, ".."));
            string dstFull = IoPath.Combine(projectRoot, dstIdleAsset);
            if (File.Exists(dstFull))
            {
                Texture2D existing = LoadDiskTexture(dstFull);
                bool matches = existing != null && existing.width == cellW && existing.height == cellH;
                if (existing != null) Object.DestroyImmediate(existing);
                if (matches) return;
            }

            var imp = AssetImporter.GetAtPath(srcSheetAsset) as TextureImporter;
            if (imp != null && !imp.isReadable)
            {
                imp.isReadable = true;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }

            Texture2D srcTex = AssetDatabase.LoadAssetAtPath<Texture2D>(srcSheetAsset);
            if (srcTex == null || srcTex.width < cellW || srcTex.height < cellH) return;

            int y = srcTex.height - cellH;
            Color[] pixels = srcTex.GetPixels(0, y, cellW, cellH);
            var outTex = new Texture2D(cellW, cellH, TextureFormat.RGBA32, false);
            outTex.SetPixels(pixels);
            outTex.Apply();

            byte[] png = outTex.EncodeToPNG();
            Object.DestroyImmediate(outTex);
            Directory.CreateDirectory(IoPath.GetDirectoryName(dstFull));
            File.WriteAllBytes(dstFull, png);
        }

        private static void CopyIfMissing(string src, string dst)
        {
            if (!File.Exists(src) || File.Exists(dst)) return;
            Directory.CreateDirectory(IoPath.GetDirectoryName(dst));
            File.Copy(src, dst, false);
        }

        private static void CopyOverwrite(string src, string dst)
        {
            if (!File.Exists(src)) return;
            Directory.CreateDirectory(IoPath.GetDirectoryName(dst));
            File.Copy(src, dst, true);
        }

        private static void BuildEnemyDefinitions(Dictionary<ZoneEnemyArchetype, Sprite> sprites)
        {
            EnsureFolder(M2DataBuilder.DataRoot + "/Enemies");
            (ZoneEnemyArchetype type, EnemyData data)[] defs =
            {
                (ZoneEnemyArchetype.AshHusk, EnemyCatalogFactory.AshHusk()),
                (ZoneEnemyArchetype.CryptSkitterer, EnemyCatalogFactory.CryptSkitterer()),
                (ZoneEnemyArchetype.EmberSlime, EnemyCatalogFactory.EmberSlime()),
                (ZoneEnemyArchetype.IronBoundSentinel, EnemyCatalogFactory.IronBoundSentinel()),
                (ZoneEnemyArchetype.CinderArcher, EnemyCatalogFactory.CinderArcher()),
                (ZoneEnemyArchetype.AshPriest, EnemyCatalogFactory.AshPriest()),
                (ZoneEnemyArchetype.WardenMalakor, EnemyCatalogFactory.WardenMalakor()),
                (ZoneEnemyArchetype.IgnisVahl, EnemyCatalogFactory.IgnisVahl()),
                (ZoneEnemyArchetype.JadeStalker, EnemyCatalogFactory.JadeStalker()),
                (ZoneEnemyArchetype.CursedLantern, EnemyCatalogFactory.CursedLantern()),
                (ZoneEnemyArchetype.AzureOni, EnemyCatalogFactory.AzureOni()),
                (ZoneEnemyArchetype.StormTengu, EnemyCatalogFactory.StormTengu()),
                (ZoneEnemyArchetype.BambooColossus, EnemyCatalogFactory.BambooColossus()),
                (ZoneEnemyArchetype.CrimsonShogun, EnemyCatalogFactory.CrimsonShogun()),
                (ZoneEnemyArchetype.JadeDragon, EnemyCatalogFactory.JadeDragon()),
                (ZoneEnemyArchetype.TempestDrake, EnemyCatalogFactory.TempestDrake()),
                (ZoneEnemyArchetype.StormWisp, EnemyCatalogFactory.StormWisp())
            };

            foreach (var entry in defs)
            {
                string path = $"{M2DataBuilder.DataRoot}/Enemies/Enemy_{entry.data.Id}.asset";
                var asset = AssetDatabase.LoadAssetAtPath<EnemyDefinition>(path);
                sprites.TryGetValue(entry.type, out Sprite sp);
                if (asset == null)
                {
                    asset = ScriptableObject.CreateInstance<EnemyDefinition>();
                    asset.Data = entry.data;
                    asset.Sprite = sp;
                    AssetDatabase.CreateAsset(asset, path);
                }
                else
                {
                    asset.Data = entry.data;
                    if (sp != null) asset.Sprite = sp;
                    EditorUtility.SetDirty(asset);
                }
            }
        }

        private static void BuildEnemyPrefabs(Dictionary<ZoneEnemyArchetype, Sprite> sprites)
        {
            EnsureFolder(EnemyPrefabRoot);
            CreateEnemyPrefab<AshHuskAI>("AshHusk_M2", ZoneEnemyArchetype.AshHusk, sprites);
            CreateEnemyPrefab<CryptSkittererAI>("CryptSkitterer_M2", ZoneEnemyArchetype.CryptSkitterer, sprites);
            CreateEnemyPrefab<EmberSlimeAI>("EmberSlime_M2", ZoneEnemyArchetype.EmberSlime, sprites);
            CreateEnemyPrefab<IronBoundSentinelAI>("IronBoundSentinel_M2", ZoneEnemyArchetype.IronBoundSentinel, sprites);
            CreateEnemyPrefab<CinderArcherAI>("CinderArcher_M2", ZoneEnemyArchetype.CinderArcher, sprites);
            CreateEnemyPrefab<AshPriestAI>("AshPriest_M2", ZoneEnemyArchetype.AshPriest, sprites);
            CreateEnemyPrefab<WardenMalakorAI>("WardenMalakor_M2", ZoneEnemyArchetype.WardenMalakor, sprites);
            CreateEnemyPrefab<IgnisVahlAI>("IgnisVahl_M2", ZoneEnemyArchetype.IgnisVahl, sprites);
            CreateEnemyPrefab<JadeStalkerAI>("JadeStalker_M2", ZoneEnemyArchetype.JadeStalker, sprites);
            CreateEnemyPrefab<CursedLanternAI>("CursedLantern_M2", ZoneEnemyArchetype.CursedLantern, sprites);
            CreateEnemyPrefab<AzureOniAI>("AzureOni_M2", ZoneEnemyArchetype.AzureOni, sprites);
            CreateEnemyPrefab<StormTenguAI>("StormTengu_M2", ZoneEnemyArchetype.StormTengu, sprites);
            CreateEnemyPrefab<BambooColossusAI>("BambooColossus_M2", ZoneEnemyArchetype.BambooColossus, sprites);
            CreateEnemyPrefab<CrimsonShogunAI>("CrimsonShogun_M2", ZoneEnemyArchetype.CrimsonShogun, sprites);
            CreateEnemyPrefab<JadeDragonAI>("JadeDragon_M2", ZoneEnemyArchetype.JadeDragon, sprites);
            CreateEnemyPrefab<TempestDrakeAI>("TempestDrake_M2", ZoneEnemyArchetype.TempestDrake, sprites);
            CreateEnemyPrefab<StormWispAI>("StormWisp_M2", ZoneEnemyArchetype.StormWisp, sprites);
        }

        private static void CreateEnemyPrefab<T>(string prefabName, ZoneEnemyArchetype type, Dictionary<ZoneEnemyArchetype, Sprite> sprites) where T : EnemyBase
        {
            string path = $"{EnemyPrefabRoot}/{prefabName}.prefab";
            var go = new GameObject(prefabName);
            bool isIgnis = typeof(T) == typeof(IgnisVahlAI);
            bool isTengu = typeof(T) == typeof(StormTenguAI);
            bool isBamboo = typeof(T) == typeof(BambooColossusAI);
            bool isShogun = typeof(T) == typeof(CrimsonShogunAI) || typeof(T) == typeof(JadeDragonAI);
            bool isMalakor = typeof(T) == typeof(WardenMalakorAI);
            go.AddComponent<CircleCollider2D>().radius = isIgnis ? 0.85f : (isShogun ? 0.90f : ((isTengu || isBamboo) ? 0.80f : (isMalakor ? 0.7f : 0.38f)));
            var sr = go.AddComponent<SpriteRenderer>();
            M2VisualHelper.ApplySpriteSorting(sr, (isIgnis || isTengu || isBamboo || isShogun) ? 10 : (isMalakor ? 9 : 6));
            if (sprites.TryGetValue(type, out Sprite sp) && sp != null) sr.sprite = sp;
            go.AddComponent<KinematicMotor2D>();
            go.AddComponent<Seeker>();
            go.AddComponent<T>();

            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
        }

        public static void WireSandboxM2Scene(Dictionary<ZoneEnemyArchetype, Sprite> sprites, M2VisualAssets visualHub = null)
        {
            Scene scene = EditorSceneManager.OpenScene(SandboxScenePath, OpenSceneMode.Single);
            if (!scene.IsValid()) return;

            int obstacleLayer = PhysicsLayers.ObstacleLayer;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.GetComponent<Grid>() != null && obstacleLayer >= 0)
                {
                    Transform col = root.transform.Find("Collision");
                    if (col != null) col.gameObject.layer = obstacleLayer;
                }
            }

            AstarPath astar = Object.FindAnyObjectByType<AstarPath>();
            if (astar != null && astar.data.gridGraph != null)
            {
                GridGraph gg = astar.data.gridGraph;
                gg.center = new Vector3(0f, 52f, 0f);
                gg.SetDimensions(50, 126, 1f);
                if (obstacleLayer >= 0) gg.collision.mask = PhysicsLayers.ObstacleMask;
                gg.collision.use2D = true;
            }

            M2DungeonBootstrap bootstrap = Object.FindAnyObjectByType<M2DungeonBootstrap>();
            if (bootstrap == null)
            {
                var bootGo = new GameObject("M2_Bootstrap");
                bootstrap = bootGo.AddComponent<M2DungeonBootstrap>();
            }

            var so = new SerializedObject(bootstrap);
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (playerPrefab != null)
            {
                so.FindProperty("playerPrefab").objectReferenceValue = playerPrefab;
            }

            SerializedProperty spriteArr = so.FindProperty("archetypeSprites");
            int archetypeCount = System.Enum.GetValues(typeof(ZoneEnemyArchetype)).Length;
            spriteArr.arraySize = archetypeCount;
            for (int i = 0; i < archetypeCount; i++)
            {
                sprites.TryGetValue((ZoneEnemyArchetype)i, out Sprite sp);
                spriteArr.GetArrayElementAtIndex(i).objectReferenceValue = sp;
            }

            Sprite chestSp = AssetDatabase.LoadAssetAtPath<Sprite>($"{M2DataBuilder.ItemArtRoot}/World/EmberChest.png");
            if (chestSp != null)
            {
                so.FindProperty("chestSprite").objectReferenceValue = chestSp;
            }

            if (visualHub == null) visualHub = AssetDatabase.LoadAssetAtPath<M2VisualAssets>(VisualAssetsPath);
            if (visualHub != null)
            {
                so.FindProperty("visualAssets").objectReferenceValue = visualHub;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static M2VisualAssets BuildVisualAssetsHub()
        {
            string projectRoot = IoPath.GetFullPath(IoPath.Combine(Application.dataPath, ".."));
            EnsureFolder(DungeonArtRoot);
            EnsureFolder(DungeonArtRoot + "/SpikeTrap");
            EnsureFolder(DungeonArtRoot + "/ChestOpen");
            EnsureFolder(DungeonArtRoot + "/GateBars");
            EnsureFolder(DungeonArtRoot + "/FireBrazier");
            EnsureFolder(DungeonArtRoot + "/Hub");
            EnsureFolder(DungeonArtRoot + "/Stormveil");
            EnsureFolder(VfxArtRoot + "/Clips");
            EnsureFolder(EnemyArtRoot + "/WardenMalakor/Frames");
            EnsureFolder(EnemyArtRoot + "/IgnisVahl/Frames");
            EnsureFolder(EnemyArtRoot + "/StormTengu/Frames");

            // Remove stale half-sliced Malakor files (legacy 12/8 frame splits)
            DeleteExtraIndexedSprites($"{EnemyArtRoot}/WardenMalakor/Frames/Idle", 6, 12);
            DeleteExtraIndexedSprites($"{EnemyArtRoot}/WardenMalakor/Frames/Walk", 6, 12);
            DeleteExtraIndexedSprites($"{EnemyArtRoot}/WardenMalakor/Frames/Hit", 4, 8);

            // 1. Copy Craftpix fire_animation.png (trap_animation & doors_lever_chest already in Assets/_Project/Art/Tileset/)
            string firePngAsset = $"{DungeonArtRoot}/fire_animation.png";
            CopyIfMissing(IoPath.Combine(DungeonPackRoot, "fire_animation.png"), IoPath.Combine(projectRoot, firePngAsset));

            var trapTex = LoadDiskTexture(IoPath.Combine(projectRoot, "Assets/_Project/Art/Tileset/trap_animation.png"));
            var doorChestTex = LoadDiskTexture(IoPath.Combine(projectRoot, "Assets/_Project/Art/Tileset/doors_lever_chest_animation.png"));
            var fireTex = LoadDiskTexture(IoPath.Combine(projectRoot, firePngAsset));

            // Extract Craftpix frames (using top-down pixel coordinates)
            var pendingImports = new List<(string assetPath, float ppu, Vector2 pivot)>();

            var spikePaths = SliceTopDownSequence(trapTex, 5, f => (128, 64 + f * 96, 16, 32), $"{DungeonArtRoot}/SpikeTrap/Spike", 16f, new Vector2(0.5f, 0.25f), projectRoot, pendingImports);
            var chestPaths = SliceTopDownSequence(doorChestTex, 5, f => (128, f * 48, 32, 48), $"{DungeonArtRoot}/ChestOpen/Chest", 16f, new Vector2(0.5f, 0.0f), projectRoot, pendingImports, overwrite: true);
            var gatePaths = SliceTopDownSequence(doorChestTex, 5, f => (64, f * 48, 32, 48), $"{DungeonArtRoot}/GateBars/Gate", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);
            var brazierLargePaths = SliceTopDownSequence(fireTex, 6, f => (80, f * 48, 48, 48), $"{DungeonArtRoot}/FireBrazier/Large", 16f, new Vector2(0.5f, 0.42f), projectRoot, pendingImports);
            var brazierMedPaths = SliceTopDownSequence(fireTex, 6, f => (128, f * 48, 48, 48), $"{DungeonArtRoot}/FireBrazier/Med", 16f, new Vector2(0.5f, 0.42f), projectRoot, pendingImports);
            var torchPaths = SliceTopDownSequence(fireTex, 6, f => (32, f * 48, 32, 48), $"{DungeonArtRoot}/FireBrazier/Torch", 16f, new Vector2(0.5f, 0.25f), projectRoot, pendingImports, overwrite: true);

            // Entrance Hub sprites from Ninja Adventure Backgrounds
            var hubFloorTex = LoadDiskTexture(IoPath.Combine(NinjaPackRoot, @"Backgrounds\Tilesets\TilesetFloor.png"));
            var hubDungeonTex = LoadDiskTexture(IoPath.Combine(NinjaPackRoot, @"Backgrounds\Tilesets\TilesetDungeon.png"));
            var hubRedFlagTex = LoadDiskTexture(IoPath.Combine(NinjaPackRoot, @"Backgrounds\Animated\Flag\FlagRed16x16.png"));
            var hubBlueFlagTex = LoadDiskTexture(IoPath.Combine(NinjaPackRoot, @"Backgrounds\Animated\Flag\FlagBlue16x16.png"));

            string hubFloorPath = $"{DungeonArtRoot}/Hub/HubFloor.png";
            SaveSubTextureTopDown(hubFloorTex, 192, 240, 16, 16, IoPath.Combine(projectRoot, hubFloorPath), overwrite: true);
            pendingImports.Add((hubFloorPath, 16f, new Vector2(0.5f, 0.5f)));

            string hubRedPedestalPath = $"{DungeonArtRoot}/Hub/RedPedestal.png";
            SaveSubTextureTopDown(hubDungeonTex, 96, 32, 16, 16, IoPath.Combine(projectRoot, hubRedPedestalPath), overwrite: true);
            pendingImports.Add((hubRedPedestalPath, 16f, new Vector2(0.5f, 0.5f)));

            string hubBluePedestalPath = $"{DungeonArtRoot}/Hub/BluePedestal.png";
            SaveSubTextureTopDown(hubDungeonTex, 64, 32, 16, 16, IoPath.Combine(projectRoot, hubBluePedestalPath), overwrite: true);
            pendingImports.Add((hubBluePedestalPath, 16f, new Vector2(0.5f, 0.5f)));

            var hubRedFlagPaths = SliceHorizontalStrip(hubRedFlagTex, 4, 16, 16, $"{DungeonArtRoot}/Hub/RedFlag", 16f, new Vector2(0.5f, 0.15f), projectRoot, pendingImports);
            var hubBlueFlagPaths = SliceHorizontalStrip(hubBlueFlagTex, 4, 16, 16, $"{DungeonArtRoot}/Hub/BlueFlag", 16f, new Vector2(0.5f, 0.15f), projectRoot, pendingImports);

            // Sanctuary Hub NPCs from Ninja Adventure Character Idle sheets (front-facing frame 0)
            EnsureFolder($"{DungeonArtRoot}/Hub/NPCs");
            string ImportHubNpc(string charFolder, string outName)
            {
                string src = IoPath.Combine(NinjaPackRoot, $@"Actor\Character\{charFolder}\SeparateAnim\Idle.png");
                string ap = $"{DungeonArtRoot}/Hub/NPCs/{outName}.png";
                Texture2D npcTex = LoadDiskTexture(src);
                if (npcTex != null)
                {
                    SaveSubTextureTopDown(npcTex, 0, 0, 16, 16, IoPath.Combine(projectRoot, ap), overwrite: true);
                    pendingImports.Add((ap, 16f, new Vector2(0.5f, 0.15f)));
                    Object.DestroyImmediate(npcTex);
                }
                return ap;
            }
            string npcBlacksmithPath = ImportHubNpc("KnightGold", "Npc_Blacksmith");
            string npcBrokerPath = ImportHubNpc("OldMan", "Npc_Broker");
            string npcSkillMentorPath = ImportHubNpc("Master", "Npc_SkillMentor");
            string npcFusionOraclePath = ImportHubNpc("Monk", "Npc_FusionOracle");

            // Stormveil Sanctum tiles & decorations from Ninja Adventure Backgrounds
            var svTempleTex = LoadDiskTexture(IoPath.Combine(NinjaPackRoot, @"Backgrounds\Tilesets\TilesetTemple.png"));
            var svWaterTex = LoadDiskTexture(IoPath.Combine(NinjaPackRoot, @"Backgrounds\Tilesets\TilesetWater.png"));
            var svNatureTex = LoadDiskTexture(IoPath.Combine(NinjaPackRoot, @"Backgrounds\Tilesets\TilesetNature.png"));
            var svHouseTex = LoadDiskTexture(IoPath.Combine(NinjaPackRoot, @"Backgrounds\Tilesets\TilesetHouse.png"));
            var svDetailTex = LoadDiskTexture(IoPath.Combine(NinjaPackRoot, @"Backgrounds\Tilesets\TilesetFloorDetail.png"));
            var svGreenFlagTex = LoadDiskTexture(IoPath.Combine(NinjaPackRoot, @"Backgrounds\Animated\Flag\FlagGreen16x16.png"));
            var svWfTopTex = LoadDiskTexture(IoPath.Combine(NinjaPackRoot, @"Backgrounds\Animated\Waterfall\TopSheet16x16.png"));
            var svWfMidTex = LoadDiskTexture(IoPath.Combine(NinjaPackRoot, @"Backgrounds\Animated\Waterfall\MiddleSheet16x16.png"));
            var svWfBotTex = LoadDiskTexture(IoPath.Combine(NinjaPackRoot, @"Backgrounds\Animated\Waterfall\BottomSheet16x16.png"));
            var svRippleTex = LoadDiskTexture(IoPath.Combine(NinjaPackRoot, @"Backgrounds\Animated\Water Ripples\SpriteSheet16x16.png"));

            string ExtractSv(Texture2D tex, int x, int yTop, int w, int h, string fileName, Vector2 pivot)
            {
                string ap = $"{DungeonArtRoot}/Stormveil/{fileName}.png";
                if (tex != null)
                {
                    SaveSubTextureTopDown(tex, x, yTop, w, h, IoPath.Combine(projectRoot, ap), overwrite: true);
                    pendingImports.Add((ap, 16f, pivot));
                }
                return ap;
            }

            string svFloorPath = ExtractSv(hubFloorTex, 176, 192, 16, 16, "StormveilFloor", new Vector2(0.5f, 0.5f));
            string svTempleFloorPath = ExtractSv(svTempleTex, 192, 80, 16, 16, "StormveilTempleFloor", new Vector2(0.5f, 0.5f));
            string svWallPath = ExtractSv(hubDungeonTex, 0, 32, 16, 16, "StormveilWall", new Vector2(0.5f, 0.5f));
            string svWaterPath = ExtractSv(svWaterTex, 16, 16, 16, 16, "StormveilWater", new Vector2(0.5f, 0.5f));
            string svBambooPath = ExtractSv(svNatureTex, 0, 32, 32, 32, "StormveilBamboo", new Vector2(0.5f, 0.35f));
            string svGreenPedestalPath = ExtractSv(hubDungeonTex, 32, 32, 16, 16, "GreenPedestal", new Vector2(0.5f, 0.5f));

            var svGrassPaths = new List<string>(4)
            {
                ExtractSv(hubFloorTex, 176, 192, 16, 16, "Grass_0", new Vector2(0.5f, 0.5f)),
                ExtractSv(hubFloorTex, 192, 192, 16, 16, "Grass_1", new Vector2(0.5f, 0.5f)),
                ExtractSv(hubFloorTex, 208, 192, 16, 16, "Grass_2", new Vector2(0.5f, 0.5f)),
                ExtractSv(hubFloorTex, 224, 192, 16, 16, "Grass_3", new Vector2(0.5f, 0.5f))
            };

            // 9-slice Dirt Road in forest green block (cols 11..13 -> x 176..208, rows 7..9 -> y 112..144)
            var svRoadPaths = new List<string>(9);
            for (int ry = 0; ry < 3; ry++)
            for (int rx = 0; rx < 3; rx++)
                svRoadPaths.Add(ExtractSv(hubFloorTex, 176 + rx * 16, 112 + ry * 16, 16, 16, $"Road9_{ry * 3 + rx}", new Vector2(0.5f, 0.5f)));

            // 9-slice Water with Green Grass Banks (cols 0..2 -> x 0..32, rows 6..8 -> y 96..128)
            var svWater9Paths = new List<string>(9);
            for (int wy = 0; wy < 3; wy++)
            for (int wx = 0; wx < 3; wx++)
                svWater9Paths.Add(ExtractSv(svWaterTex, wx * 16, 96 + wy * 16, 16, 16, $"Water9_{wy * 3 + wx}", new Vector2(0.5f, 0.5f)));

            // Wooden Plank Bridges (x 0, 16, 48 at y 208)
            var svBridgePaths = new List<string>(3)
            {
                ExtractSv(svWaterTex, 0, 208, 16, 16, "Bridge_L", new Vector2(0.5f, 0.5f)),
                ExtractSv(svWaterTex, 16, 208, 16, 16, "Bridge_M", new Vector2(0.5f, 0.5f)),
                ExtractSv(svWaterTex, 48, 208, 16, 16, "Bridge_R", new Vector2(0.5f, 0.5f))
            };

            // Floor details (grass tufts, flowers, clover, pebbles)
            var svDetailPaths = new List<string>(6)
            {
                ExtractSv(svDetailTex, 0, 32, 16, 16, "Detail_0", new Vector2(0.5f, 0.5f)),
                ExtractSv(svDetailTex, 16, 32, 16, 16, "Detail_1", new Vector2(0.5f, 0.5f)),
                ExtractSv(svDetailTex, 48, 32, 16, 16, "Detail_2", new Vector2(0.5f, 0.5f)),
                ExtractSv(svDetailTex, 80, 32, 16, 16, "Detail_3", new Vector2(0.5f, 0.5f)),
                ExtractSv(svDetailTex, 112, 32, 16, 16, "Detail_4", new Vector2(0.5f, 0.5f)),
                ExtractSv(svDetailTex, 0, 16, 16, 16, "Detail_5", new Vector2(0.5f, 0.5f))
            };

            // Temple structures & tiles
            string svTempleBrickPath = ExtractSv(svTempleTex, 64, 96, 16, 16, "TempleBrickTile", new Vector2(0.5f, 0.5f));
            string svTempleMedallionPath = ExtractSv(svTempleTex, 80, 48, 48, 48, "TempleMedallion", new Vector2(0.5f, 0.5f));
            string svTempleStairsPath = ExtractSv(svTempleTex, 32, 160, 48, 32, "TempleStairs", new Vector2(0.5f, 0.5f));
            string svTempleFacadePath = ExtractSv(svTempleTex, 176, 0, 144, 96, "TempleFacade", new Vector2(0.5f, 0.20f));
            string svTemplePillarPath = ExtractSv(svTempleTex, 0, 0, 16, 48, "TemplePillar", new Vector2(0.5f, 0.20f));
            string svGargoylePath = ExtractSv(svTempleTex, 16, 192, 32, 48, "GargoyleStatue", new Vector2(0.5f, 0.22f));
            string svFountainPath = ExtractSv(svTempleTex, 176, 192, 48, 48, "WaterFountain", new Vector2(0.5f, 0.35f));

            // Nature: Pine, Emerald, Sakura trees, Clusters, Bamboo, Cliffs, Boulders
            string svPineTreePath = ExtractSv(svNatureTex, 32, 0, 32, 32, "PineTree", new Vector2(0.5f, 0.22f));
            string svEmeraldTreePath = ExtractSv(svNatureTex, 0, 0, 32, 32, "EmeraldTree", new Vector2(0.5f, 0.22f));
            string svSakuraTreePath = ExtractSv(svNatureTex, 224, 0, 32, 32, "SakuraTree", new Vector2(0.5f, 0.22f));
            string svPineClusterPath = ExtractSv(svNatureTex, 0, 32, 64, 48, "PineCluster", new Vector2(0.5f, 0.22f));
            string svEmeraldClusterPath = ExtractSv(svNatureTex, 64, 32, 64, 48, "EmeraldCluster", new Vector2(0.5f, 0.22f));
            string svSakuraClusterPath = ExtractSv(svNatureTex, 192, 32, 64, 48, "SakuraCluster", new Vector2(0.5f, 0.22f));
            string svSakuraFullPath = ExtractSv(svNatureTex, 0, 288, 48, 48, "SakuraFullTree", new Vector2(0.5f, 0.20f));
            string svEmeraldFullPath = ExtractSv(svNatureTex, 48, 288, 48, 48, "EmeraldFullTree", new Vector2(0.5f, 0.20f));
            string svAutumnFullPath = ExtractSv(svNatureTex, 144, 288, 48, 48, "AutumnFullTree", new Vector2(0.5f, 0.20f));
            string svBambooStalkPath = ExtractSv(svNatureTex, 176, 128, 16, 48, "BambooStalk", new Vector2(0.5f, 0.18f));
            string svMossyCliffPath = ExtractSv(svNatureTex, 272, 224, 64, 48, "MossyCliff", new Vector2(0.5f, 0.25f));
            string svMossyBoulderPath = ExtractSv(svNatureTex, 240, 224, 32, 32, "MossyBoulder", new Vector2(0.5f, 0.30f));

            // Village & Shrine Buildings
            string svToriiPath = ExtractSv(svHouseTex, 0, 80, 48, 32, "ToriiGate", new Vector2(0.5f, 0.22f));
            string svCrimsonDojoPath = ExtractSv(svHouseTex, 192, 0, 64, 48, "CrimsonDojo", new Vector2(0.5f, 0.20f));
            string svTealShrinePath = ExtractSv(svHouseTex, 256, 0, 48, 48, "TealShrine", new Vector2(0.5f, 0.20f));
            string svSlateHousePath = ExtractSv(svHouseTex, 304, 0, 64, 48, "SlateHouse", new Vector2(0.5f, 0.20f));
            string svWatchtowerPath = ExtractSv(svHouseTex, 256, 96, 48, 80, "Watchtower", new Vector2(0.5f, 0.18f));
            string svSamuraiStatuePath = ExtractSv(svHouseTex, 80, 336, 32, 32, "MossySamuraiStatue", new Vector2(0.5f, 0.22f));
            string svFrogStatuePath = ExtractSv(svHouseTex, 48, 336, 32, 32, "MossyFrogStatue", new Vector2(0.5f, 0.22f));
            string svStoneArchPath = ExtractSv(svHouseTex, 464, 320, 48, 48, "StoneArch", new Vector2(0.5f, 0.22f));

            var svGreenFlagPaths = SliceHorizontalStrip(svGreenFlagTex, 4, 16, 16, $"{DungeonArtRoot}/Stormveil/GreenFlag", 16f, new Vector2(0.5f, 0.15f), projectRoot, pendingImports);
            var svWfTopPaths = SliceHorizontalStrip(svWfTopTex, 5, 16, 16, $"{DungeonArtRoot}/Stormveil/WaterfallTop", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports, overwrite: true);
            var svWfMidPaths = SliceHorizontalStrip(svWfMidTex, 5, 16, 16, $"{DungeonArtRoot}/Stormveil/WaterfallMid", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports, overwrite: true);
            var svWfBotPaths = SliceHorizontalStrip(svWfBotTex, 3, 16, 16, $"{DungeonArtRoot}/Stormveil/WaterfallBot", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports, overwrite: true);
            var svRipplePaths = SliceHorizontalStrip(svRippleTex, 4, 16, 16, $"{DungeonArtRoot}/Stormveil/WaterRipple", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports, overwrite: true);

            if (svTempleTex != null) Object.DestroyImmediate(svTempleTex);
            if (svWaterTex != null) Object.DestroyImmediate(svWaterTex);
            if (svNatureTex != null) Object.DestroyImmediate(svNatureTex);
            if (svHouseTex != null) Object.DestroyImmediate(svHouseTex);
            if (svDetailTex != null) Object.DestroyImmediate(svDetailTex);
            if (svGreenFlagTex != null) Object.DestroyImmediate(svGreenFlagTex);

            Object.DestroyImmediate(trapTex);
            Object.DestroyImmediate(doorChestTex);
            Object.DestroyImmediate(fireTex);
            if (hubFloorTex != null) Object.DestroyImmediate(hubFloorTex);
            if (hubDungeonTex != null) Object.DestroyImmediate(hubDungeonTex);

            // 2. Boss action sheets from Ninja Adventure (GiantRedSamurai Idle/Walk/Hit are 96x48 per frame!)
            string malWalkSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\GiantRedSamurai\Walk.png");
            string malChargeSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\GiantRedSamurai\ChargeRight.png");
            string malAtkSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\GiantRedSamurai\AttackRight.png");
            string malHitSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\GiantRedSamurai\Hit.png");
            string ignHitSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\GiantFlam\Hit.png");

            var malIdlePaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{EnemyArtRoot}/WardenMalakor/SpriteSheet.png")), 6, 96, 48, $"{EnemyArtRoot}/WardenMalakor/Frames/Idle", 28f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports, overwrite: true);
            var malWalkPaths = SliceHorizontalStrip(LoadDiskTexture(malWalkSrc), 6, 96, 48, $"{EnemyArtRoot}/WardenMalakor/Frames/Walk", 28f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports, overwrite: true);
            var malChargePaths = SliceHorizontalStrip(LoadDiskTexture(malChargeSrc), 3, 96, 96, $"{EnemyArtRoot}/WardenMalakor/Frames/Charge", 28f, new Vector2(0.5f, 0.25f), projectRoot, pendingImports, overwrite: true);
            var malAtkPaths = SliceHorizontalStrip(LoadDiskTexture(malAtkSrc), 4, 96, 96, $"{EnemyArtRoot}/WardenMalakor/Frames/Attack", 28f, new Vector2(0.5f, 0.25f), projectRoot, pendingImports, overwrite: true);
            var malHitPaths = SliceHorizontalStrip(LoadDiskTexture(malHitSrc), 4, 96, 48, $"{EnemyArtRoot}/WardenMalakor/Frames/Hit", 28f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports, overwrite: true);

            var ignIdlePaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{EnemyArtRoot}/IgnisVahl/SpriteSheet.png")), 5, 50, 50, $"{EnemyArtRoot}/IgnisVahl/Frames/Idle", 24f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);
            var ignHitPaths = SliceHorizontalStrip(LoadDiskTexture(ignHitSrc), 3, 50, 50, $"{EnemyArtRoot}/IgnisVahl/Frames/Hit", 24f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);

            // Storm Tengu (Kurokaze) animation sheets from Ninja Adventure TenguBlue
            string tenguIdleSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\TenguBlue\Idle.png");
            string tenguWalkSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\TenguBlue\Walk.png");
            string tenguAtkSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\TenguBlue\Attack.png");
            string tenguHitSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\TenguBlue\Hit.png");
            string tenguTransSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\TenguBlue\Trans.png");

            var tenguIdlePaths = SliceHorizontalStrip(LoadDiskTexture(tenguIdleSrc), 6, 68, 68, $"{EnemyArtRoot}/StormTengu/Frames/Idle", 28f, new Vector2(0.5f, 0.45f), projectRoot, pendingImports, overwrite: true);
            var tenguWalkPaths = SliceHorizontalStrip(LoadDiskTexture(tenguWalkSrc), 10, 82, 82, $"{EnemyArtRoot}/StormTengu/Frames/Walk", 28f, new Vector2(0.5f, 0.45f), projectRoot, pendingImports, overwrite: true);
            var tenguAtkPaths = SliceHorizontalStrip(LoadDiskTexture(tenguAtkSrc), 15, 82, 82, $"{EnemyArtRoot}/StormTengu/Frames/Attack", 28f, new Vector2(0.5f, 0.45f), projectRoot, pendingImports, overwrite: true);
            var tenguHitPaths = SliceHorizontalStrip(LoadDiskTexture(tenguHitSrc), 8, 68, 68, $"{EnemyArtRoot}/StormTengu/Frames/Hit", 28f, new Vector2(0.5f, 0.45f), projectRoot, pendingImports, overwrite: true);
            var tenguTransPaths = SliceHorizontalStrip(LoadDiskTexture(tenguTransSrc), 11, 68, 68, $"{EnemyArtRoot}/StormTengu/Frames/Trans", 28f, new Vector2(0.5f, 0.45f), projectRoot, pendingImports, overwrite: true);

            // Bamboo Colossus (Takekage) animation sheets from Ninja Adventure GiantBamboo (62x62 per frame)
            string bamIdleSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\GiantBamboo\Idle.png");
            string bamWalkSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\GiantBamboo\Walk.png");
            string bamChargeSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\GiantBamboo\Charge.png");
            string bamAtkSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\GiantBamboo\Attack.png");
            string bamHitSrc = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\GiantBamboo\Hit.png");

            var bamIdlePaths = SliceHorizontalStrip(LoadDiskTexture(bamIdleSrc), 6, 62, 62, $"{EnemyArtRoot}/BambooColossus/Frames/Idle", 26f, new Vector2(0.5f, 0.25f), projectRoot, pendingImports, overwrite: true);
            var bamWalkPaths = SliceHorizontalStrip(LoadDiskTexture(bamWalkSrc), 12, 62, 62, $"{EnemyArtRoot}/BambooColossus/Frames/Walk", 26f, new Vector2(0.5f, 0.25f), projectRoot, pendingImports, overwrite: true);
            var bamChargePaths = SliceHorizontalStrip(LoadDiskTexture(bamChargeSrc), 3, 62, 62, $"{EnemyArtRoot}/BambooColossus/Frames/Charge", 26f, new Vector2(0.5f, 0.25f), projectRoot, pendingImports, overwrite: true);
            var bamAtkPaths = SliceHorizontalStrip(LoadDiskTexture(bamAtkSrc), 5, 62, 62, $"{EnemyArtRoot}/BambooColossus/Frames/Attack", 26f, new Vector2(0.5f, 0.25f), projectRoot, pendingImports, overwrite: true);
            var bamHitPaths = SliceHorizontalStrip(LoadDiskTexture(bamHitSrc), 4, 62, 62, $"{EnemyArtRoot}/BambooColossus/Frames/Hit", 26f, new Vector2(0.5f, 0.25f), projectRoot, pendingImports, overwrite: true);

            // Ryujin, the Tempest Dragon modular sprite parts from Ninja Adventure DragonBlue
            string dragRoot = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\DragonBlue");
            string dragHeadPath = $"{EnemyArtRoot}/CrimsonShogun/Dragon/Head.png";
            string dragWingPath = $"{EnemyArtRoot}/CrimsonShogun/Dragon/Wing.png";
            string dragB1Path = $"{EnemyArtRoot}/CrimsonShogun/Dragon/Body1.png";
            string dragB2Path = $"{EnemyArtRoot}/CrimsonShogun/Dragon/Body2.png";
            string dragTailPath = $"{EnemyArtRoot}/CrimsonShogun/Dragon/BodyEnd.png";
            CopyOverwrite(IoPath.Combine(dragRoot, "Head.png"), IoPath.Combine(projectRoot, dragHeadPath));
            CopyOverwrite(IoPath.Combine(dragRoot, "Wing.png"), IoPath.Combine(projectRoot, dragWingPath));
            CopyOverwrite(IoPath.Combine(dragRoot, "Body1.png"), IoPath.Combine(projectRoot, dragB1Path));
            CopyOverwrite(IoPath.Combine(dragRoot, "Body2.png"), IoPath.Combine(projectRoot, dragB2Path));
            CopyOverwrite(IoPath.Combine(dragRoot, "BodyEnd.png"), IoPath.Combine(projectRoot, dragTailPath));
            pendingImports.Add((dragHeadPath, 22f, new Vector2(0.5f, 0.5f)));
            pendingImports.Add((dragWingPath, 22f, new Vector2(0.12f, 0.22f)));
            pendingImports.Add((dragB1Path, 22f, new Vector2(0.5f, 0.5f)));
            pendingImports.Add((dragB2Path, 22f, new Vector2(0.5f, 0.5f)));
            pendingImports.Add((dragTailPath, 22f, new Vector2(0.5f, 0.80f)));

            // Seiryu, the Jade Maelstrom modular sprite parts from Ninja Adventure DragonGreen
            string jadeDragRoot = IoPath.Combine(NinjaPackRoot, @"Actor\Boss\DragonGreen");
            string jadeDragHeadPath = $"{EnemyArtRoot}/JadeDragon/Dragon/Head.png";
            string jadeDragWingPath = $"{EnemyArtRoot}/JadeDragon/Dragon/Wing.png";
            string jadeDragB1Path = $"{EnemyArtRoot}/JadeDragon/Dragon/Body1.png";
            string jadeDragB2Path = $"{EnemyArtRoot}/JadeDragon/Dragon/Body2.png";
            string jadeDragTailPath = $"{EnemyArtRoot}/JadeDragon/Dragon/BodyEnd.png";
            CopyOverwrite(IoPath.Combine(jadeDragRoot, "Head.png"), IoPath.Combine(projectRoot, jadeDragHeadPath));
            CopyOverwrite(IoPath.Combine(jadeDragRoot, "Wing.png"), IoPath.Combine(projectRoot, jadeDragWingPath));
            CopyOverwrite(IoPath.Combine(jadeDragRoot, "Body1.png"), IoPath.Combine(projectRoot, jadeDragB1Path));
            CopyOverwrite(IoPath.Combine(jadeDragRoot, "Body2.png"), IoPath.Combine(projectRoot, jadeDragB2Path));
            CopyOverwrite(IoPath.Combine(jadeDragRoot, "BodyEnd.png"), IoPath.Combine(projectRoot, jadeDragTailPath));
            pendingImports.Add((jadeDragHeadPath, 22f, new Vector2(0.5f, 0.5f)));
            pendingImports.Add((jadeDragWingPath, 22f, new Vector2(0.12f, 0.22f)));
            pendingImports.Add((jadeDragB1Path, 22f, new Vector2(0.5f, 0.5f)));
            pendingImports.Add((jadeDragB2Path, 22f, new Vector2(0.5f, 0.5f)));
            pendingImports.Add((jadeDragTailPath, 22f, new Vector2(0.5f, 0.80f)));

            // 3. VFX strips
            var expPaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{VfxArtRoot}/Explosion.png")), 9, 40, 40, $"{VfxArtRoot}/Clips/Explosion", 20f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);
            var flamePaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{VfxArtRoot}/Flame.png")), 8, 25, 30, $"{VfxArtRoot}/Clips/Flame", 16f, new Vector2(0.5f, 0.35f), projectRoot, pendingImports);
            var ashPaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{VfxArtRoot}/AshCloud.png")), 8, 30, 14, $"{VfxArtRoot}/Clips/AshCloud", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);
            var shieldPaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{VfxArtRoot}/ShieldBlue.png")), 6, 24, 26, $"{VfxArtRoot}/Clips/Shield", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);
            var priestPaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{VfxArtRoot}/PriestAura.png")), 5, 25, 24, $"{VfxArtRoot}/Clips/Priest", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);
            var fireballPaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{VfxArtRoot}/Fireball.png")), 4, 16, 16, $"{VfxArtRoot}/Clips/Fireball", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);
            var energyBallPaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{VfxArtRoot}/EnergyBall.png")), 4, 16, 16, $"{VfxArtRoot}/Clips/EnergyBall", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);
            var thunderPaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{VfxArtRoot}/Thunder.png")), 8, 20, 28, $"{VfxArtRoot}/Clips/Thunder", 16f, new Vector2(0.5f, 0.35f), projectRoot, pendingImports);
            var icePaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{VfxArtRoot}/Ice.png")), 10, 32, 32, $"{VfxArtRoot}/Clips/Ice", 16f, new Vector2(0.5f, 0.45f), projectRoot, pendingImports);
            var plantPaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{VfxArtRoot}/Plant.png")), 8, 30, 28, $"{VfxArtRoot}/Clips/Plant", 22f, new Vector2(0.5f, 0.35f), projectRoot, pendingImports, overwrite: true);
            var rockSpikePaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{VfxArtRoot}/RockSpike.png")), 9, 60, 48, $"{VfxArtRoot}/Clips/RockSpike", 26f, new Vector2(0.5f, 0.30f), projectRoot, pendingImports, overwrite: true);
            var circularSlashPaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{VfxArtRoot}/CircularSlash.png")), 4, 32, 32, $"{VfxArtRoot}/Clips/CircularSlash", 20f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports, overwrite: true);
            var convergenceRunePaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{VfxArtRoot}/MagicCircleOrange.png")), 4, 32, 32, $"{VfxArtRoot}/Clips/ConvergenceRune", 18f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports, overwrite: true);
            var stormRainPaths = SliceHorizontalStrip(LoadDiskTexture(IoPath.Combine(projectRoot, $"{VfxArtRoot}/StormRain.png")), 3, 8, 8, $"{VfxArtRoot}/Clips/StormRain", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports, overwrite: true);

            string stormFogAssetPath = $"{VfxArtRoot}/StormFog.png";
            if (AssetImporter.GetAtPath(stormFogAssetPath) is TextureImporter fogImp)
            {
                bool fogDirty = fogImp.textureType != TextureImporterType.Default || fogImp.wrapMode != TextureWrapMode.Repeat || fogImp.filterMode != FilterMode.Point;
                if (fogDirty)
                {
                    fogImp.textureType = TextureImporterType.Default;
                    fogImp.wrapMode = TextureWrapMode.Repeat;
                    fogImp.filterMode = FilterMode.Point;
                    fogImp.textureCompression = TextureImporterCompression.Uncompressed;
                    fogImp.SaveAndReimport();
                }
            }

            // Existing Skill Effect sheets (read raw PNG from disk without modifying M1 metas!)
            var fireSkillTex = LoadDiskTexture(IoPath.Combine(projectRoot, "Assets/_Project/Art/VFX/Skills/Shared/Fire Effect and Bullet 16x16.png"));
            var purpleSkillTex = LoadDiskTexture(IoPath.Combine(projectRoot, "Assets/_Project/Art/VFX/Skills/AshWarden/Purple Effect and Bullet 16x16.png"));
            var greenSkillTex = LoadDiskTexture(IoPath.Combine(projectRoot, "Assets/_Project/Art/VFX/Skills/Shared/Green Effect and Bullet 16x16.png"));

            var fireSlashPaths = SliceTopDownSequence(fireSkillTex, 4, f => ((14 + f) * 16, 16, 16, 16), $"{VfxArtRoot}/Clips/FireSlash", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);
            var purpleSlamPaths = SliceTopDownSequence(purpleSkillTex, 4, f => ((14 + f) * 16, 16, 16, 16), $"{VfxArtRoot}/Clips/PurpleSlam", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);
            var greenHealPaths = SliceTopDownSequence(greenSkillTex, 4, f => ((14 + f) * 16, 16, 16, 16), $"{VfxArtRoot}/Clips/GreenHeal", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);

            Object.DestroyImmediate(fireSkillTex);
            Object.DestroyImmediate(purpleSkillTex);
            Object.DestroyImmediate(greenSkillTex);

            // Configure Arrow sprite as clean Single Sprite
            string arrowAssetPath = $"{VfxArtRoot}/Arrow.png";
            pendingImports.Add((arrowAssetPath, 16f, new Vector2(0.5f, 0.5f)));

            // 4. Tier 1 & Tier 2 4-directional walk animations (Ninja Character/Monster 4x4 grid: cols Down,Up,Left,Right)
            var walkPathTable = new Dictionary<int, (List<string> down, List<string> up, List<string> left, List<string> right)>();
            foreach (var e in EnemySprites)
            {
                if (e.cellW != 16 || e.cellH != 16) continue;
                EnsureFolder($"{EnemyArtRoot}/{e.folder}/WalkFrames");
                Texture2D sheetTex = LoadDiskTexture(IoPath.Combine(projectRoot, $"{EnemyArtRoot}/{e.folder}/SpriteSheet.png"));
                if (sheetTex == null) continue;

                var dList = SliceTopDownSequence(sheetTex, 4, f => (0, f * 16, 16, 16), $"{EnemyArtRoot}/{e.folder}/WalkFrames/Down", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);
                var uList = SliceTopDownSequence(sheetTex, 4, f => (16, f * 16, 16, 16), $"{EnemyArtRoot}/{e.folder}/WalkFrames/Up", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);
                var lList = SliceTopDownSequence(sheetTex, 4, f => (32, f * 16, 16, 16), $"{EnemyArtRoot}/{e.folder}/WalkFrames/Left", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);
                var rList = SliceTopDownSequence(sheetTex, 4, f => (48, f * 16, 16, 16), $"{EnemyArtRoot}/{e.folder}/WalkFrames/Right", 16f, new Vector2(0.5f, 0.5f), projectRoot, pendingImports);
                Object.DestroyImmediate(sheetTex);
                walkPathTable[(int)e.archetype] = (dList, uList, lList, rList);
            }

            AssetDatabase.Refresh();
            for (int i = 0; i < pendingImports.Count; i++)
            {
                ConfigureSingleSpriteImporter(pendingImports[i].assetPath, pendingImports[i].ppu, pendingImports[i].pivot);
            }

            // Build or update M2VisualAssets ScriptableObject
            var hub = AssetDatabase.LoadAssetAtPath<M2VisualAssets>(VisualAssetsPath);
            bool createNew = hub == null;
            if (createNew) hub = ScriptableObject.CreateInstance<M2VisualAssets>();

            hub.SpikeTrapFrames = LoadSprites(spikePaths);
            hub.ChestOpenFrames = LoadSprites(chestPaths);
            hub.GateBarFrames = LoadSprites(gatePaths);
            hub.FireBrazierLargeFrames = LoadSprites(brazierLargePaths);
            hub.FireBrazierMedFrames = LoadSprites(brazierMedPaths);
            hub.FireTorchFrames = LoadSprites(torchPaths);

            hub.HubFloorSprite = AssetDatabase.LoadAssetAtPath<Sprite>(hubFloorPath);
            hub.HubRedPedestalSprite = AssetDatabase.LoadAssetAtPath<Sprite>(hubRedPedestalPath);
            hub.HubBluePedestalSprite = AssetDatabase.LoadAssetAtPath<Sprite>(hubBluePedestalPath);
            hub.HubRedFlagFrames = LoadSprites(hubRedFlagPaths);
            hub.HubBlueFlagFrames = LoadSprites(hubBlueFlagPaths);
            hub.HubBlacksmithSprite = AssetDatabase.LoadAssetAtPath<Sprite>(npcBlacksmithPath);
            hub.HubBrokerSprite = AssetDatabase.LoadAssetAtPath<Sprite>(npcBrokerPath);
            hub.HubSkillMentorSprite = AssetDatabase.LoadAssetAtPath<Sprite>(npcSkillMentorPath);
            hub.HubFusionOracleSprite = AssetDatabase.LoadAssetAtPath<Sprite>(npcFusionOraclePath);

            hub.StormveilFloorSprite = AssetDatabase.LoadAssetAtPath<Sprite>(svFloorPath);
            hub.StormveilTempleFloorSprite = AssetDatabase.LoadAssetAtPath<Sprite>(svTempleFloorPath);
            hub.StormveilWallSprite = AssetDatabase.LoadAssetAtPath<Sprite>(svWallPath);
            hub.StormveilWaterSprite = AssetDatabase.LoadAssetAtPath<Sprite>(svWaterPath);
            hub.StormveilBambooSprite = AssetDatabase.LoadAssetAtPath<Sprite>(svBambooPath);
            hub.StormveilGreenPedestalSprite = AssetDatabase.LoadAssetAtPath<Sprite>(svGreenPedestalPath);
            hub.StormveilGreenFlagFrames = LoadSprites(svGreenFlagPaths);
            hub.StormveilGrassTiles = LoadSprites(svGrassPaths);
            hub.StormveilDirtRoad9Slice = LoadSprites(svRoadPaths);
            hub.StormveilWater9Slice = LoadSprites(svWater9Paths);
            hub.StormveilBridgeTiles = LoadSprites(svBridgePaths);
            hub.StormveilDetailTiles = LoadSprites(svDetailPaths);
            hub.StormveilTempleBrickTile = AssetDatabase.LoadAssetAtPath<Sprite>(svTempleBrickPath);
            hub.StormveilTempleMedallion = AssetDatabase.LoadAssetAtPath<Sprite>(svTempleMedallionPath);
            hub.StormveilTempleStairs = AssetDatabase.LoadAssetAtPath<Sprite>(svTempleStairsPath);
            hub.StormveilTempleFacade = AssetDatabase.LoadAssetAtPath<Sprite>(svTempleFacadePath);
            hub.StormveilTemplePillar = AssetDatabase.LoadAssetAtPath<Sprite>(svTemplePillarPath);
            hub.StormveilGargoyleStatue = AssetDatabase.LoadAssetAtPath<Sprite>(svGargoylePath);
            hub.StormveilWaterFountain = AssetDatabase.LoadAssetAtPath<Sprite>(svFountainPath);
            hub.StormveilPineTree = AssetDatabase.LoadAssetAtPath<Sprite>(svPineTreePath);
            hub.StormveilEmeraldTree = AssetDatabase.LoadAssetAtPath<Sprite>(svEmeraldTreePath);
            hub.StormveilSakuraTree = AssetDatabase.LoadAssetAtPath<Sprite>(svSakuraTreePath);
            hub.StormveilPineCluster = AssetDatabase.LoadAssetAtPath<Sprite>(svPineClusterPath);
            hub.StormveilEmeraldCluster = AssetDatabase.LoadAssetAtPath<Sprite>(svEmeraldClusterPath);
            hub.StormveilSakuraCluster = AssetDatabase.LoadAssetAtPath<Sprite>(svSakuraClusterPath);
            hub.StormveilSakuraFullTree = AssetDatabase.LoadAssetAtPath<Sprite>(svSakuraFullPath);
            hub.StormveilEmeraldFullTree = AssetDatabase.LoadAssetAtPath<Sprite>(svEmeraldFullPath);
            hub.StormveilAutumnFullTree = AssetDatabase.LoadAssetAtPath<Sprite>(svAutumnFullPath);
            hub.StormveilBambooStalk = AssetDatabase.LoadAssetAtPath<Sprite>(svBambooStalkPath);
            hub.StormveilMossyCliff = AssetDatabase.LoadAssetAtPath<Sprite>(svMossyCliffPath);
            hub.StormveilMossyBoulder = AssetDatabase.LoadAssetAtPath<Sprite>(svMossyBoulderPath);
            hub.StormveilToriiGate = AssetDatabase.LoadAssetAtPath<Sprite>(svToriiPath);
            hub.StormveilCrimsonDojo = AssetDatabase.LoadAssetAtPath<Sprite>(svCrimsonDojoPath);
            hub.StormveilTealShrine = AssetDatabase.LoadAssetAtPath<Sprite>(svTealShrinePath);
            hub.StormveilSlateHouse = AssetDatabase.LoadAssetAtPath<Sprite>(svSlateHousePath);
            hub.StormveilWatchtower = AssetDatabase.LoadAssetAtPath<Sprite>(svWatchtowerPath);
            hub.StormveilMossySamuraiStatue = AssetDatabase.LoadAssetAtPath<Sprite>(svSamuraiStatuePath);
            hub.StormveilMossyFrogStatue = AssetDatabase.LoadAssetAtPath<Sprite>(svFrogStatuePath);
            hub.StormveilStoneArch = AssetDatabase.LoadAssetAtPath<Sprite>(svStoneArchPath);
            hub.StormveilWaterfallTopFrames = LoadSprites(svWfTopPaths);
            hub.StormveilWaterfallMidFrames = LoadSprites(svWfMidPaths);
            hub.StormveilWaterfallBotFrames = LoadSprites(svWfBotPaths);
            hub.StormveilWaterRippleFrames = LoadSprites(svRipplePaths);

            hub.ExplosionClip = new VfxClip { Frames = LoadSprites(expPaths), FrameRate = 16f, Scale = 1.4f };
            hub.FlameBurstClip = new VfxClip { Frames = LoadSprites(flamePaths), FrameRate = 14f, Scale = 1.3f };
            hub.AshCloudClip = new VfxClip { Frames = LoadSprites(ashPaths), FrameRate = 16f, Scale = 1.6f };
            hub.ShieldAuraClip = new VfxClip { Frames = LoadSprites(shieldPaths), FrameRate = 10f, Scale = 1.1f };
            hub.PriestAuraClip = new VfxClip { Frames = LoadSprites(priestPaths), FrameRate = 10f, Scale = 1.3f };
            hub.FireSlashClip = new VfxClip { Frames = LoadSprites(fireSlashPaths), FrameRate = 16f, Scale = 1.6f, AlignToDirection = true };
            hub.PurpleSlamClip = new VfxClip { Frames = LoadSprites(purpleSlamPaths), FrameRate = 16f, Scale = 1.7f };
            hub.GreenHealClip = new VfxClip { Frames = LoadSprites(greenHealPaths), FrameRate = 14f, Scale = 1.4f };
            hub.ThunderStrikeClip = new VfxClip { Frames = LoadSprites(thunderPaths), FrameRate = 16f, Scale = 1.65f };
            hub.IceNovaClip = new VfxClip { Frames = LoadSprites(icePaths), FrameRate = 16f, Scale = 1.45f };
            hub.RootBurstClip = new VfxClip { Frames = LoadSprites(plantPaths), FrameRate = 12f, Scale = 1.45f };
            hub.RockSpikeClip = new VfxClip { Frames = LoadSprites(rockSpikePaths), FrameRate = 14f, Scale = 1.35f };
            hub.CrimsonSlashClip = new VfxClip { Frames = LoadSprites(circularSlashPaths), FrameRate = 14f, Scale = 1.65f, AlignToDirection = true };
            hub.ConvergenceRuneClip = new VfxClip { Frames = LoadSprites(convergenceRunePaths), FrameRate = 10f, Scale = 2.1f };
            hub.StormFogTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(stormFogAssetPath);
            hub.StormRainFrames = LoadSprites(stormRainPaths);
            hub.ArrowSprite = AssetDatabase.LoadAssetAtPath<Sprite>(arrowAssetPath);
            hub.FireballFrames = LoadSprites(fireballPaths);
            hub.EnergyBallFrames = LoadSprites(energyBallPaths);

            hub.MalakorIdleFrames = LoadSprites(malIdlePaths);
            hub.MalakorWalkFrames = LoadSprites(malWalkPaths);
            hub.MalakorChargeFrames = LoadSprites(malChargePaths);
            hub.MalakorAttackFrames = LoadSprites(malAtkPaths);
            hub.MalakorHitFrames = LoadSprites(malHitPaths);
            hub.IgnisIdleFrames = LoadSprites(ignIdlePaths);
            hub.IgnisHitFrames = LoadSprites(ignHitPaths);
            hub.TenguIdleFrames = LoadSprites(tenguIdlePaths);
            hub.TenguWalkFrames = LoadSprites(tenguWalkPaths);
            hub.TenguAttackFrames = LoadSprites(tenguAtkPaths);
            hub.TenguHitFrames = LoadSprites(tenguHitPaths);
            hub.TenguTransFrames = LoadSprites(tenguTransPaths);
            hub.BambooIdleFrames = LoadSprites(bamIdlePaths);
            hub.BambooWalkFrames = LoadSprites(bamWalkPaths);
            hub.BambooChargeFrames = LoadSprites(bamChargePaths);
            hub.BambooAttackFrames = LoadSprites(bamAtkPaths);
            hub.BambooHitFrames = LoadSprites(bamHitPaths);
            hub.DragonHeadSprite = AssetDatabase.LoadAssetAtPath<Sprite>(dragHeadPath);
            hub.DragonWingSprite = AssetDatabase.LoadAssetAtPath<Sprite>(dragWingPath);
            hub.DragonBody1Sprite = AssetDatabase.LoadAssetAtPath<Sprite>(dragB1Path);
            hub.DragonBody2Sprite = AssetDatabase.LoadAssetAtPath<Sprite>(dragB2Path);
            hub.DragonTailSprite = AssetDatabase.LoadAssetAtPath<Sprite>(dragTailPath);
            hub.GreenDragonHeadSprite = AssetDatabase.LoadAssetAtPath<Sprite>(jadeDragHeadPath);
            hub.GreenDragonWingSprite = AssetDatabase.LoadAssetAtPath<Sprite>(jadeDragWingPath);
            hub.GreenDragonBody1Sprite = AssetDatabase.LoadAssetAtPath<Sprite>(jadeDragB1Path);
            hub.GreenDragonBody2Sprite = AssetDatabase.LoadAssetAtPath<Sprite>(jadeDragB2Path);
            hub.GreenDragonTailSprite = AssetDatabase.LoadAssetAtPath<Sprite>(jadeDragTailPath);

            var walkSets = new List<M2VisualAssets.ArchetypeAnimSet>();
            foreach (var kvp in walkPathTable)
            {
                walkSets.Add(new M2VisualAssets.ArchetypeAnimSet
                {
                    ArchetypeIndex = kvp.Key,
                    Walk = new M2VisualAssets.DirectionalFrames
                    {
                        Down = LoadSprites(kvp.Value.down),
                        Up = LoadSprites(kvp.Value.up),
                        Left = LoadSprites(kvp.Value.left),
                        Right = LoadSprites(kvp.Value.right)
                    }
                });
            }
            hub.EnemyWalkAnims = walkSets.ToArray();

            var exportedIcons = M2DataBuilder.GetExportedIconAssetPaths();
            var iconEntries = new List<M2VisualAssets.NamedSpriteEntry>(exportedIcons.Count);
            for (int i = 0; i < exportedIcons.Count; i++)
            {
                Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(exportedIcons[i].assetPath);
                if (sp != null)
                {
                    iconEntries.Add(new M2VisualAssets.NamedSpriteEntry { Key = exportedIcons[i].key, Sprite = sp });
                }
            }
            hub.ItemIcons = iconEntries.ToArray();

            if (createNew) AssetDatabase.CreateAsset(hub, VisualAssetsPath);
            else EditorUtility.SetDirty(hub);

            return hub;
        }

        private static Texture2D LoadDiskTexture(string fullPath)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return null;
            byte[] bytes = File.ReadAllBytes(fullPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            return tex.LoadImage(bytes) ? tex : null;
        }

        private static void DeleteExtraIndexedSprites(string dstPrefix, int fromIdx, int toExclusive)
        {
            for (int i = fromIdx; i < toExclusive; i++)
            {
                string p = $"{dstPrefix}_{i}.png";
                if (AssetDatabase.LoadAssetAtPath<Object>(p) != null)
                {
                    AssetDatabase.DeleteAsset(p);
                }
            }
        }

        private static List<string> SliceTopDownSequence(
            Texture2D src,
            int count,
            System.Func<int, (int x, int yTop, int w, int h)> rectSelector,
            string dstPrefix,
            float ppu,
            Vector2 pivot,
            string projectRoot,
            List<(string assetPath, float ppu, Vector2 pivot)> pendingImports,
            bool overwrite = false)
        {
            var paths = new List<string>(count);
            if (src == null) return paths;

            for (int i = 0; i < count; i++)
            {
                var r = rectSelector(i);
                string assetPath = $"{dstPrefix}_{i}.png";
                string fullOut = IoPath.Combine(projectRoot, assetPath);
                SaveSubTextureTopDown(src, r.x, r.yTop, r.w, r.h, fullOut, overwrite);
                pendingImports.Add((assetPath, ppu, pivot));
                paths.Add(assetPath);
            }
            return paths;
        }

        private static List<string> SliceHorizontalStrip(
            Texture2D src,
            int count,
            int frameW,
            int frameH,
            string dstPrefix,
            float ppu,
            Vector2 pivot,
            string projectRoot,
            List<(string assetPath, float ppu, Vector2 pivot)> pendingImports,
            bool overwrite = false)
        {
            var list = SliceTopDownSequence(src, count, f => (f * frameW, 0, frameW, frameH), dstPrefix, ppu, pivot, projectRoot, pendingImports, overwrite);
            if (src != null) Object.DestroyImmediate(src);
            return list;
        }

        private static void SaveSubTextureTopDown(Texture2D src, int x, int yTop, int w, int h, string fullOutPath, bool overwrite = false)
        {
            if (src == null || (!overwrite && File.Exists(fullOutPath))) return;
            int unityY = src.height - yTop - h;
            if (x < 0 || unityY < 0 || x + w > src.width || unityY + h > src.height) return;

            Color[] px = src.GetPixels(x, unityY, w, h);
            var outTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            outTex.SetPixels(px);
            outTex.Apply();
            byte[] png = outTex.EncodeToPNG();
            Object.DestroyImmediate(outTex);

            Directory.CreateDirectory(IoPath.GetDirectoryName(fullOutPath));
            File.WriteAllBytes(fullOutPath, png);
        }

        private static void ConfigureSingleSpriteImporter(string assetPath, float ppu, Vector2 pivot)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            bool changed = importer.textureType != TextureImporterType.Sprite
                || importer.spriteImportMode != SpriteImportMode.Single
                || Mathf.Abs(importer.spritePixelsPerUnit - ppu) > 0.01f
                || (importer.spritePivot - pivot).sqrMagnitude > 0.001f
                || importer.filterMode != FilterMode.Point
                || importer.textureCompression != TextureImporterCompression.Uncompressed;

            if (!changed) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = ppu;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = pivot;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
        }

        private static Sprite[] LoadSprites(List<string> assetPaths)
        {
            if (assetPaths == null) return System.Array.Empty<Sprite>();
            var list = new List<Sprite>(assetPaths.Count);
            for (int i = 0; i < assetPaths.Count; i++)
            {
                Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(assetPaths[i]);
                if (sp != null) list.Add(sp);
            }
            return list.ToArray();
        }

        private static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = IoPath.GetDirectoryName(folder).Replace('\\', '/');
            string leaf = IoPath.GetFileName(folder);
            if (!AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }
    }
}
