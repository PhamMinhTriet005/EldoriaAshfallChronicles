using System.IO;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEditor;
using UnityEngine;

namespace Eldoria.Gameplay.Editor
{
    /// <summary>
    /// Packages the player: Prefabs/Player/Player.prefab plus one ClassDefinition asset per MVP class
    /// (Prefabs/Player/Classes), so other modules (UI skill bar, network spawner) use real assets.
    /// Runs once automatically when the prefab is missing; re-run from the Eldoria menu after changes.
    /// </summary>
    public static class PlayerPrefabBuilder
    {
        public const string PlayerFolder = "Assets/_Project/Prefabs/Player";
        public const string ClassFolder = PlayerFolder + "/Classes";
        public const string PrefabPath = PlayerFolder + "/Player.prefab";

        private const string VfxFolder = "Assets/_Project/Art/VFX/Skills";
        private const string AnimatorPath = "Assets/_Project/Art/Animations/Player.controller";
        private const string IdleSpritePath = "Assets/_Project/Art/Sprites/idle/IdleFront.png";
        private const long IdleSpriteFileId = -6383675189048885704; // the sprite Triết's scenes use for the player

        // Per-class art from Art/Animations (read only here).
        private const string AnimationFolder = "Assets/_Project/Art/Animations";
        private static readonly (CharacterClassType type, string folder, string controller)[] ClassArt =
        {
            (CharacterClassType.AshWarden, "AshWarden", "AshWarden.controller"),
            (CharacterClassType.FlameWeaver, "FlameWeaver", "Flame Weaver.controller"),
            (CharacterClassType.Hellblade, "HellBlade", "HellBlade.controller"),
        };

        private static readonly CharacterClassType[] MvpClasses =
            { CharacterClassType.AshWarden, CharacterClassType.FlameWeaver, CharacterClassType.Hellblade };

        [InitializeOnLoadMethod]
        private static void BuildOnceIfMissing()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null) return;
                Build(resetClassData: false);
            };
        }

        [MenuItem("Eldoria/Player/Build Player Prefab + Class Data")]
        private static void BuildMenu() => Build(resetClassData: false);

        [MenuItem("Eldoria/Player/Reset Class Data To Code Defaults")]
        private static void ResetMenu()
        {
            if (EditorUtility.DisplayDialog("Reset class data",
                    "Overwrite the 3 ClassDefinition assets with the values in ClassDefinition.cs? Manual tuning in the assets is lost.",
                    "Reset", "Cancel"))
                Build(resetClassData: true);
        }

        public static void Build(bool resetClassData)
        {
            EnsureFolder(ClassFolder);

            var classes = new ClassDefinition[MvpClasses.Length];
            for (int i = 0; i < MvpClasses.Length; i++) classes[i] = CreateOrResetClass(MvpClasses[i], resetClassData);
            AssetDatabase.SaveAssets();

            BuildPrefab(classes);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Eldoria] Player prefab and class data written to {PlayerFolder}.");
        }

        // ------------------------------------------------------------------ class data

        private static ClassDefinition CreateOrResetClass(CharacterClassType type, bool reset)
        {
            string path = $"{ClassFolder}/Class_{type}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<ClassDefinition>(path);
            if (existing != null && !reset) return existing;

            ClassDefinition fresh = ClassDefinition.CreateDefault(type);
            if (existing == null)
            {
                fresh.name = $"Class_{type}";
                AssetDatabase.CreateAsset(fresh, path);
                AddSkillsAsSubAssets(fresh);
                return fresh;
            }

            // Reset in place so the GUID (and every reference to it) survives.
            foreach (Object sub in AssetDatabase.LoadAllAssetRepresentationsAtPath(path))
            {
                if (sub is SkillDefinition)
                {
                    AssetDatabase.RemoveObjectFromAsset(sub);
                    Object.DestroyImmediate(sub, true);
                }
            }
            string keepName = existing.name;
            EditorUtility.CopySerialized(fresh, existing);
            existing.name = keepName;
            AddSkillsAsSubAssets(existing);
            Object.DestroyImmediate(fresh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static void AddSkillsAsSubAssets(ClassDefinition def)
        {
            foreach (SkillDefinition skill in def.Skills)
            {
                if (skill == null) continue;
                skill.name = $"{(int)skill.Slot}_{skill.Slot}_{skill.DisplayName}";
                AssetDatabase.AddObjectToAsset(skill, def);
            }
            EditorUtility.SetDirty(def);
        }

        // ------------------------------------------------------------------ prefab

        private static void BuildPrefab(ClassDefinition[] classes)
        {
            var go = new GameObject("Player");
            try
            {
                go.tag = "Player"; // CameraTrackingTarget finds the player by tag
                int layer = LayerMask.NameToLayer(PhysicsLayers.Player);
                if (layer >= 0) go.layer = layer;

                // Sprite + animator on a child: class idle clips bob the Transform, which must not move the body.
                var visual = new GameObject("Visual");
                visual.layer = go.layer;
                visual.transform.SetParent(go.transform, false);
                var sr = visual.AddComponent<SpriteRenderer>();
                sr.sprite = LoadIdleSprite();
                sr.sortingLayerName = "Player";

                var animator = visual.AddComponent<Animator>();
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AnimatorPath);

                var body = go.AddComponent<Rigidbody2D>();
                body.gravityScale = 0f;
                body.freezeRotation = true;
                body.interpolation = RigidbodyInterpolation2D.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

                var collider = go.AddComponent<CircleCollider2D>();
                collider.radius = 0.4f;

                go.AddComponent<KinematicMotor2D>();
                var combatant = go.AddComponent<PlayerCombatant>();
                var caster = go.AddComponent<SkillCaster>();
                var controller = go.AddComponent<PlayerController>();
                var driver = go.AddComponent<StatusVfxDriver>();

                var so = new SerializedObject(combatant);
                so.FindProperty("classType").intValue = (int)CharacterClassType.AshWarden;
                SetArray(so.FindProperty("classLibrary"), classes);
                so.ApplyModifiedPropertiesWithoutUndo();

                so = new SerializedObject(caster);
                SetArray(so.FindProperty("vfxSets"), new Object[]
                {
                    AssetDatabase.LoadAssetAtPath<SkillVfxSet>($"{VfxFolder}/AshWarden/AshWarden_SkillVfx.asset"),
                    AssetDatabase.LoadAssetAtPath<SkillVfxSet>($"{VfxFolder}/FlameWeaver/FlameWeaver_SkillVfx.asset"),
                    AssetDatabase.LoadAssetAtPath<SkillVfxSet>($"{VfxFolder}/Hellblade/Hellblade_SkillVfx.asset"),
                });
                so.ApplyModifiedPropertiesWithoutUndo();

                so = new SerializedObject(controller);
                so.FindProperty("bodySprite").objectReferenceValue = sr;
                so.FindProperty("animator").objectReferenceValue = animator;
                so.FindProperty("playerSfx").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<PlayerSfxSet>(PlayerFolder + "/PlayerSfx.asset");
                SerializedProperty visuals = so.FindProperty("classVisuals");
                visuals.arraySize = ClassArt.Length;
                for (int i = 0; i < ClassArt.Length; i++)
                {
                    string folder = ClassArt[i].folder;
                    SerializedProperty v = visuals.GetArrayElementAtIndex(i);
                    v.FindPropertyRelative("ClassType").intValue = (int)ClassArt[i].type;
                    v.FindPropertyRelative("Animator").objectReferenceValue =
                        AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{AnimationFolder}/{folder}/{ClassArt[i].controller}");
                    v.FindPropertyRelative("IdleSprite").objectReferenceValue = FirstFrame($"{AnimationFolder}/{folder}/IdleDown.anim");
                }
                so.ApplyModifiedPropertiesWithoutUndo();

                so = new SerializedObject(driver);
                so.FindProperty("sharedVfx").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<SharedVfxSet>($"{VfxFolder}/Shared/SharedVfx.asset");
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(go, PrefabPath); // overwrites in place, GUID preserved
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        private static Sprite LoadIdleSprite()
        {
            Sprite fallback = null;
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(IdleSpritePath))
            {
                if (!(asset is Sprite sprite)) continue;
                fallback ??= sprite;
                if (AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out _, out long id) && id == IdleSpriteFileId) return sprite;
            }
            return fallback;
        }

        /// <summary>First sprite key of a clip (the frame shown before the animator updates).</summary>
        private static Sprite FirstFrame(string clipPath)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (clip == null) return null;
            foreach (EditorCurveBinding binding in AnimationUtility.GetObjectReferenceCurveBindings(clip))
            {
                ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);
                if (keys != null && keys.Length > 0 && keys[0].value is Sprite sprite) return sprite;
            }
            return null;
        }

        private static void SetArray(SerializedProperty array, Object[] values)
        {
            array.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
