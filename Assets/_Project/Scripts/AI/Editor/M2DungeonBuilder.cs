using System.Collections.Generic;
using System.IO;
using IoPath = System.IO.Path;
using Eldoria.AI.Dungeon;
using Eldoria.Combat.Editor;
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
        public const string EnemyArtRoot = "Assets/_Project/Art/Enemies";
        public const string VfxArtRoot = "Assets/_Project/Art/VFX/M2";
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
            (ZoneEnemyArchetype.WardenMalakor, "warden_malakor", @"Actor\Boss\GiantRedSamurai\Idle.png", "WardenMalakor", 48, 48, 28f),
            (ZoneEnemyArchetype.IgnisVahl, "ignis_vahl", @"Actor\Boss\GiantFlam\Idle.png", "IgnisVahl", 50, 50, 24f)
        };

        private static readonly (string srcRel, string dstRel)[] VfxAssets =
        {
            (@"FX\Magic\Shield\SpriteSheetBlue.png", "ShieldBlue.png"),
            (@"FX\Magic\Aura\SpriteSheet.png", "PriestAura.png"),
            (@"FX\Projectile\Fireball.png", "Fireball.png"),
            (@"FX\Projectile\Arrow.png", "Arrow.png"),
            (@"FX\Smoke\SmokeCircular\SpriteSheet.png", "AshCloud.png"),
            (@"FX\Elemental\Explosion\SpriteSheet.png", "Explosion.png"),
            (@"FX\Elemental\Flam\SpriteSheet.png", "Flame.png")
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
            BuildEnemyDefinitions(sprites);
            BuildEnemyPrefabs(sprites);
            WireSandboxM2Scene(sprites);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[M2DungeonBuilder] Completed M2 data, Ninja Adventure imports, enemy prefabs, and Sandbox_M2_AI wiring.");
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
            if (File.Exists(dstFull)) return;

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
                (ZoneEnemyArchetype.IgnisVahl, EnemyCatalogFactory.IgnisVahl())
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
        }

        private static void CreateEnemyPrefab<T>(string prefabName, ZoneEnemyArchetype type, Dictionary<ZoneEnemyArchetype, Sprite> sprites) where T : EnemyBase
        {
            string path = $"{EnemyPrefabRoot}/{prefabName}.prefab";
            var go = new GameObject(prefabName);
            bool isIgnis = typeof(T) == typeof(IgnisVahlAI);
            bool isMalakor = typeof(T) == typeof(WardenMalakorAI);
            go.AddComponent<CircleCollider2D>().radius = isIgnis ? 0.85f : (isMalakor ? 0.7f : 0.38f);
            var sr = go.AddComponent<SpriteRenderer>();
            M2VisualHelper.ApplySpriteSorting(sr, isIgnis ? 10 : (isMalakor ? 9 : 6));
            if (sprites.TryGetValue(type, out Sprite sp) && sp != null) sr.sprite = sp;
            go.AddComponent<KinematicMotor2D>();
            go.AddComponent<Seeker>();
            go.AddComponent<T>();

            PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
        }

        public static void WireSandboxM2Scene(Dictionary<ZoneEnemyArchetype, Sprite> sprites)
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
            spriteArr.arraySize = 8;
            for (int i = 0; i < 8; i++)
            {
                sprites.TryGetValue((ZoneEnemyArchetype)i, out Sprite sp);
                spriteArr.GetArrayElementAtIndex(i).objectReferenceValue = sp;
            }

            Sprite chestSp = AssetDatabase.LoadAssetAtPath<Sprite>($"{M2DataBuilder.ItemArtRoot}/World/EmberChest.png");
            if (chestSp != null)
            {
                so.FindProperty("chestSprite").objectReferenceValue = chestSp;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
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
