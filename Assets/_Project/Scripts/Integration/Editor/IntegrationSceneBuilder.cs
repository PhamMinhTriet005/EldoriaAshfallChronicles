using Eldoria.AI.Dungeon;
using Eldoria.Audio;
using Eldoria.Gameplay;
using Eldoria.Network;
using Eldoria.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Eldoria.Integration.Editor
{
    /// <summary>
    /// Builds Assets/Scenes/Production/Eldoria_Integrated.unity combining:
    /// - M2 (5-Zone Dungeon, Contested Frontier, A*, Loot, Wallet, Progression)
    /// - M1 (Player Combat, VFX, Physics)
    /// - M3 (NGO Networking, 5-Screen Flow, HUD 1.1x + XP bar, Audio, Settings)
    /// - Integration (InventoryBagOverlayUI [I], WorldOverlayUI, WorldHudBridge, RemoteAllyVisualController)
    /// Leaves Sandbox_M1_Physics, Sandbox_M2_AI, Sandbox_M3_NetUI, and Forgotten_Crypt untouched.
    /// </summary>
    public static class IntegrationSceneBuilder
    {
        private const string M2SandboxPath = "Assets/Scenes/Sandboxes/Sandbox_M2_AI.unity";
        private const string M3SandboxPath = "Assets/Scenes/Sandboxes/Sandbox_M3_NetUI.unity";
        private const string IntegratedScenePath = "Assets/Scenes/Production/Eldoria_Integrated.unity";

        private static readonly string[] M3RootNames =
        {
            "M3_NetworkManager",
            "M3_ChatRelay",
            "M3_PlayerAvatar",
            "M3_SandboxRoot"
        };

        [MenuItem("Eldoria/Integration/Build Playable Integrated Scene (M1 + M2 + M3)")]
        public static void BuildIntegratedScene()
        {
            Eldoria.UI.Editor.M3SandboxBuilder.BuildSandboxScene();

            Scene mainScene = EditorSceneManager.OpenScene(M2SandboxPath, OpenSceneMode.Single);
            Scene m3Scene = EditorSceneManager.OpenScene(M3SandboxPath, OpenSceneMode.Additive);

            bool mainHasEventSystem = HasComponentInScene<EventSystem>(mainScene);
            foreach (GameObject root in m3Scene.GetRootGameObjects())
            {
                if (IsM3TransferRoot(root.name) || (!mainHasEventSystem && root.GetComponent<EventSystem>() != null))
                    SceneManager.MoveGameObjectToScene(root, mainScene);
            }

            EditorSceneManager.CloseScene(m3Scene, true);
            SceneManager.SetActiveScene(mainScene);

            GameObject oldIntegration = GameObject.Find("Eldoria_IntegrationRoot");
            if (oldIntegration != null)
                Object.DestroyImmediate(oldIntegration);

            // Make Screen_Combat background transparent so tilemaps, players and monsters render beneath the HUD.
            GameObject combatScreen = FindInactiveByName("Screen_Combat");
            if (combatScreen != null && combatScreen.TryGetComponent(out Image combatBg))
            {
                combatBg.color = new Color(0f, 0f, 0f, 0f);
                combatBg.raycastTarget = false;
            }

            var integrationRoot = new GameObject("Eldoria_IntegrationRoot");
            var bagOverlay = integrationRoot.AddComponent<InventoryBagOverlayUI>();
            var lootPopupOverlay = integrationRoot.AddComponent<LootPopupOverlayUI>();
            var overlay = integrationRoot.AddComponent<WorldOverlayUI>();
            var remoteAllies = integrationRoot.AddComponent<RemoteAllyVisualController>();
            var floatingNumbers = integrationRoot.AddComponent<FloatingDamageNumbersController>();
            var enemySync = integrationRoot.AddComponent<NetworkEnemySyncController>();
            var lootSync = integrationRoot.AddComponent<NetworkLootSyncController>();
            var minimap = integrationRoot.AddComponent<MinimapController>();
            var progressSync = integrationRoot.AddComponent<PlayerProgressSyncController>();
            var bridge = integrationRoot.AddComponent<WorldHudBridge>();

            var bootstrap = Object.FindFirstObjectByType<M2DungeonBootstrap>(FindObjectsInactive.Include);
            var mapMode = bootstrap != null ? bootstrap.GetComponent<M2MapModeController>() : null;
            if (bootstrap != null && mapMode == null)
                mapMode = bootstrap.gameObject.AddComponent<M2MapModeController>();

            var flow = Object.FindFirstObjectByType<ScreenFlowController>(FindObjectsInactive.Include);
            var router = Object.FindFirstObjectByType<ZoneRouter>(FindObjectsInactive.Include);
            var pvp = Object.FindFirstObjectByType<PvPFlagController>(FindObjectsInactive.Include);
            var party = Object.FindFirstObjectByType<OptionalPartyManager>(FindObjectsInactive.Include);
            var settings = Object.FindFirstObjectByType<SettingsOverlayUI>(FindObjectsInactive.Include);
            var avatar = Object.FindFirstObjectByType<NetworkPlayerAvatar>(FindObjectsInactive.Include);
            var audio = Object.FindFirstObjectByType<AudioMixManager>(FindObjectsInactive.Include);

            GameObject bubbleBox = FindInactiveByName("FloatingChatBubbleBox");
            RectTransform bubbleRect = bubbleBox != null ? bubbleBox.GetComponent<RectTransform>() : null;
            GameObject quickTestDock = FindInactiveByName("SandboxQuickTestDock");

            Sprite[] classIdleSprites =
            {
                FirstAnimationFrame("Assets/_Project/Art/Animations/AshWarden/IdleDown.anim"),
                FirstAnimationFrame("Assets/_Project/Art/Animations/FlameWeaver/IdleDown.anim"),
                FirstAnimationFrame("Assets/_Project/Art/Animations/HellBlade/IdleDown.anim")
            };

            RuntimeAnimatorController[] classAnimators =
            {
                AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/Art/Animations/AshWarden/AshWarden.controller"),
                AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/Art/Animations/FlameWeaver/Flame Weaver.controller"),
                AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/Art/Animations/HellBlade/HellBlade.controller")
            };

            ClassDefinition[] classDefs =
            {
                AssetDatabase.LoadAssetAtPath<ClassDefinition>("Assets/_Project/Prefabs/Player/Classes/Class_AshWarden.asset"),
                AssetDatabase.LoadAssetAtPath<ClassDefinition>("Assets/_Project/Prefabs/Player/Classes/Class_FlameWeaver.asset"),
                AssetDatabase.LoadAssetAtPath<ClassDefinition>("Assets/_Project/Prefabs/Player/Classes/Class_Hellblade.asset")
            };

            SkillVfxSet[] classVfxSets =
            {
                AssetDatabase.LoadAssetAtPath<SkillVfxSet>("Assets/_Project/Art/VFX/Skills/AshWarden/AshWarden_SkillVfx.asset"),
                AssetDatabase.LoadAssetAtPath<SkillVfxSet>("Assets/_Project/Art/VFX/Skills/FlameWeaver/FlameWeaver_SkillVfx.asset"),
                AssetDatabase.LoadAssetAtPath<SkillVfxSet>("Assets/_Project/Art/VFX/Skills/Hellblade/Hellblade_SkillVfx.asset")
            };

            Sprite[] enemyArchetypeSprites = ExtractArchetypeSprites(bootstrap);
            remoteAllies.Configure(party, router, classIdleSprites, classAnimators, classDefs, classVfxSets);
            enemySync.Configure(router, enemyArchetypeSprites);
            lootSync.Configure(router);
            overlay.Configure(flow, settings, quickTestDock, bootstrap, mapMode, bagOverlay, lootPopupOverlay, lootSync);
            minimap.Configure(flow, router, settings, overlay, bootstrap, mapMode, remoteAllies, enemySync);
            bridge.Configure(
                bootstrap, mapMode, flow, router, pvp, settings, avatar, audio,
                bubbleRect, quickTestDock, overlay, remoteAllies, floatingNumbers, enemySync, minimap, lootSync, progressSync);

            EditorSceneManager.SaveScene(mainScene, IntegratedScenePath);
            EnsureSceneInBuildSettings(IntegratedScenePath);
            Debug.Log("[IntegrationSceneBuilder] Built Eldoria_Integrated.unity (M1 + M2 + M3 + Bag + LAN Co-op) cleanly!");
        }

        private static void EnsureSceneInBuildSettings(string scenePath)
        {
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>();
            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] != null && existing[i].path != scenePath)
                    scenes.Add(existing[i]);
            }
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static bool IsM3TransferRoot(string objectName)
        {
            for (int i = 0; i < M3RootNames.Length; i++)
            {
                if (M3RootNames[i] == objectName)
                    return true;
            }
            return false;
        }

        private static bool HasComponentInScene<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.GetComponentInChildren<T>(true) != null)
                    return true;
            }
            return false;
        }

        private static GameObject FindInactiveByName(string objectName)
        {
            foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
            {
                if (go.name == objectName && go.scene.IsValid())
                    return go;
            }
            return null;
        }

        private static Sprite[] ExtractArchetypeSprites(M2DungeonBootstrap bootstrap)
        {
            if (bootstrap == null)
                return null;

            var so = new SerializedObject(bootstrap);
            SerializedProperty prop = so.FindProperty("archetypeSprites");
            if (prop == null || !prop.isArray || prop.arraySize == 0)
                return null;

            var sprites = new Sprite[prop.arraySize];
            for (int i = 0; i < prop.arraySize; i++)
                sprites[i] = prop.GetArrayElementAtIndex(i).objectReferenceValue as Sprite;
            return sprites;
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
    }
}
