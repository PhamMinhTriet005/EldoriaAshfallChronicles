using System.Collections;
using System.Collections.Generic;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace Eldoria.Gameplay.Sandbox
{
    /// <summary>
    /// Builds the M1 Physics sandbox at runtime: player and training dummies of every mass tier.
    /// With <c>useOpenMap</c> the team's open map (Production scene) is loaded additively and read-only:
    /// only its tilemaps are kept, its "Collision" tilemap is treated as Obstacle for this session, and
    /// its player sprite/animator are reused. Otherwise (or if the map cannot be loaded) a plain arena
    /// with an LoS pillar and a ricochet deflector is built.
    /// F1/F2/F3 = Ash-Warden / Flame-Weaver / Hellblade (Lv 15), F5 = reset dummies, F6 = toggle hit-stop, F7 = fill Ember, F8 = level up.
    /// </summary>
    public class PhysicsSandbox : MonoBehaviour
    {
        private static readonly Color WallColor = new Color32(0x2B, 0x2D, 0x38, 0xFF);
        private static readonly Color PlayerColor = new Color32(0x00, 0xA8, 0xE8, 0xFF);
        private static readonly Color StandardColor = new Color(0.85f, 0.85f, 0.85f);
        private static readonly Color EliteColor = new Color32(0xF4, 0xC4, 0x30, 0xFF);
        private static readonly Color BossColor = new Color32(0xD9, 0x1E, 0x36, 0xFF);

        [SerializeField] private CharacterClassType startingClass = CharacterClassType.AshWarden;
        [SerializeField] private Vector2 arenaSize = new Vector2(26f, 16f);
        [SerializeField] private bool showHud = true;
        [Tooltip("Sprite effects per class (Art/VFX/Skills/<Class>/<Class>_SkillVfx).")]
        [SerializeField] private SkillVfxSet[] skillVfx;
        [Tooltip("Dodge trail, heal, shield, stun, burn and armor-buff effects shared by every class.")]
        [SerializeField] private SharedVfxSet sharedVfx;
        [Tooltip("Per-class animator + idle sprite; switching class (F1-F3) swaps the art.")]
        [SerializeField] private ClassVisual[] classVisuals;
        [Tooltip("Dodge / potion / level-up / skill sounds.")]
        [SerializeField] private PlayerSfxSet playerSfx;

        [Header("Open map (loaded additively, never modified)")]
        [SerializeField] private bool useOpenMap = true;
        [SerializeField] private string openMapScenePath = "Assets/Scenes/Production/Forgotten_Crypt.unity";
        [Tooltip("Name of the map's wall tilemap; it is put on the Obstacle layer at runtime only.")]
        [SerializeField] private string mapCollisionTilemap = "Collision";
        [SerializeField, Min(1f)] private float mapCameraSize = 8f;

        private static Sprite squareSprite;
        private static Material spriteMaterial;

        private PlayerCombatant player;
        private PlayerController controller;
        private SkillCaster caster;
        private readonly List<TrainingDummy> dummies = new List<TrainingDummy>();
        private GUIStyle labelStyle;

        // Captured from the map scene's own player before it is disabled.
        private Sprite mapPlayerSprite;
        private Material mapPlayerMaterial;
        private RuntimeAnimatorController mapPlayerAnimator;
        private int mapSortingLayerId;
        private bool mapLoaded;

        public PlayerCombatant Player => player;
        public IReadOnlyList<TrainingDummy> Dummies => dummies;
        public bool IsReady { get; private set; }
        public bool UsingOpenMap => mapLoaded;

        private void Awake()
        {
            if (sharedVfx != null) SharedVfxSet.Active = sharedVfx;
            if (playerSfx != null) PlayerSfxSet.Active = playerSfx;
        }

        private IEnumerator Start()
        {
            if (useOpenMap) yield return LoadOpenMap();

            if (mapLoaded)
            {
                Projectile2D.RuntimeSortingLayerId = mapSortingLayerId;
                SpawnMapDummies();
                SpawnPlayer(new Vector2(0f, 0f), mapCameraSize);
            }
            else
            {
                BuildArena();
                SpawnDummies();
                SpawnPlayer(new Vector2(-7f, 0f), 8f);
            }
            IsReady = true;
        }

        private void OnDestroy()
        {
            Projectile2D.RuntimeSortingLayerId = 0;
            if (SharedVfxSet.Active == sharedVfx) SharedVfxSet.Active = null;
            if (PlayerSfxSet.Active == playerSfx) PlayerSfxSet.Active = null;
        }

        // ------------------------------------------------------------------ open map

        private IEnumerator LoadOpenMap()
        {
            AsyncOperation op = null;
            var parameters = new LoadSceneParameters(LoadSceneMode.Additive);
#if UNITY_EDITOR
            if (UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(openMapScenePath) != null)
                op = UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(openMapScenePath, parameters);
#else
            if (SceneUtility.GetBuildIndexByScenePath(openMapScenePath) >= 0)
                op = SceneManager.LoadSceneAsync(openMapScenePath, parameters);
#endif
            if (op == null)
            {
                Debug.LogWarning($"[PhysicsSandbox] Open map '{openMapScenePath}' not found, using the plain arena.", this);
                yield break;
            }

            // sceneLoaded fires before the map's own Start/Update, so its player, boss and cameras never run.
            SceneManager.sceneLoaded += OnMapLoaded;
            yield return op;
            SceneManager.sceneLoaded -= OnMapLoaded;
        }

        private void OnMapLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Additive || scene.path != openMapScenePath) return;
            SceneManager.sceneLoaded -= OnMapLoaded;

            int obstacleLayer = PhysicsLayers.ObstacleLayer;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.GetComponent<Grid>() != null)
                {
                    foreach (TilemapCollider2D walls in root.GetComponentsInChildren<TilemapCollider2D>(true))
                    {
                        if (obstacleLayer >= 0 && walls.gameObject.name == mapCollisionTilemap) walls.gameObject.layer = obstacleLayer;
                    }
                    continue;
                }

                // The map scene's player is only used as a visual template.
                if (root.layer == PhysicsLayers.PlayerLayer && root.TryGetComponent(out SpriteRenderer sr))
                {
                    mapPlayerSprite = sr.sprite;
                    mapPlayerMaterial = sr.sharedMaterial;
                    mapSortingLayerId = sr.sortingLayerID;
                    if (root.TryGetComponent(out Animator anim)) mapPlayerAnimator = anim.runtimeAnimatorController;
                }

                // Keep plain markers (e.g. MapBounds); disable cameras, characters and AI.
                bool plainMarker = root.GetComponents<Component>().Length == 1;
                if (!plainMarker) root.SetActive(false);
            }
            mapLoaded = true;
        }

        private void SpawnMapDummies()
        {
            // Laid out on the open clearing around the map's spawn (0,0) of the current open map.
            dummies.Add(CreateDummy("Dummy Standard (m=1.0)", new Vector2(5f, 2.5f), KinematicMotor2D.MassStandard, false, 0f, 600, 40f, 0f, StandardColor));
            dummies.Add(CreateDummy("Dummy Elite (m=2.5, T=0.2)", new Vector2(5f, 0f), KinematicMotor2D.MassElite, false, 0.2f, 1500, 80f, 0f, EliteColor, 1.17f));
            dummies.Add(CreateDummy("Dummy Boss (m=inf, Poise)", new Vector2(5f, -2.5f), KinematicMotor2D.MassImmune, true, 1f, 2800, 120f, 100f, BossColor, 1.6f));
            // Hidden behind the rock block at x -6..-2, y 0..2: AoE cast from the spawn must not reach it.
            dummies.Add(CreateDummy("Dummy Behind Rock (LoS)", new Vector2(-7.5f, 1f), KinematicMotor2D.MassStandard, false, 0f, 600, 40f, 0f, StandardColor));

            for (int i = 0; i < 4; i++)
            {
                Vector2 p = new Vector2(8f + (i % 2) * 1.1f, -1.5f + (i / 2) * 1.1f);
                dummies.Add(CreateDummy($"Dummy Pack {i + 1}", p, KinematicMotor2D.MassStandard, false, 0f, 300, 20f, 0f, StandardColor, 0.7f));
            }

            foreach (TrainingDummy d in dummies)
            {
                if (d.TryGetComponent(out SpriteRenderer sr)) sr.sortingLayerID = mapSortingLayerId;
            }
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null || player == null) return;

            if (kb.f1Key.wasPressedThisFrame) player.ApplyClass(CharacterClassType.AshWarden, 1);
            if (kb.f2Key.wasPressedThisFrame) player.ApplyClass(CharacterClassType.FlameWeaver, 1);
            if (kb.f3Key.wasPressedThisFrame) player.ApplyClass(CharacterClassType.Hellblade, 15);
            if (kb.f5Key.wasPressedThisFrame) ResetDummies();
            if (kb.f6Key.wasPressedThisFrame) GameFeel.HitStopEnabled = !GameFeel.HitStopEnabled;
            if (kb.f7Key.wasPressedThisFrame) player.AddEmber(player.MaxEmber);
            if (kb.f8Key.wasPressedThisFrame) player.LevelUp();
        }

        public void ResetDummies()
        {
            foreach (TrainingDummy d in dummies)
            {
                d.ResetDummy();
                d.ReturnHome();
            }
        }

        // ------------------------------------------------------------------ construction helpers

        public static Sprite SquareSprite()
        {
            if (squareSprite != null) return squareSprite;
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
            tex.SetPixels(pixels);
            tex.Apply();
            squareSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
            return squareSprite;
        }

        private static SpriteRenderer AddSprite(GameObject go, Color color, int order)
        {
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SquareSprite();
            sr.color = color;
            sr.sortingOrder = order;
            if (spriteMaterial == null)
            {
                Shader unlit = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (unlit != null) spriteMaterial = new Material(unlit);
            }
            if (spriteMaterial != null) sr.sharedMaterial = spriteMaterial;
            return sr;
        }

        public static GameObject CreateWall(Vector2 center, Vector2 size, Transform parent = null)
        {
            var go = new GameObject("Wall");
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            int layer = PhysicsLayers.ObstacleLayer;
            if (layer >= 0) go.layer = layer;
            go.AddComponent<BoxCollider2D>().size = Vector2.one;
            AddSprite(go, WallColor, 0);
            return go;
        }

        public static TrainingDummy CreateDummy(string name, Vector2 position, float mass, bool immune, float tenacity,
                                                int hp, float armor, float poise, Color color, float size = 0.9f)
        {
            var go = new GameObject(name);
            go.transform.position = position;
            go.transform.localScale = Vector3.one * size;
            go.AddComponent<CircleCollider2D>().radius = 0.5f;
            AddSprite(go, color, 5);
            var motor = go.AddComponent<KinematicMotor2D>();
            motor.Configure(0f, mass, tenacity, immune);
            var dummy = go.AddComponent<TrainingDummy>();
            dummy.Configure(hp, armor, poise);
            StatusVfxDriver.Ensure(go);
            return dummy;
        }

        public static PlayerCombatant CreatePlayer(Vector2 position, CharacterClassType classType, int level)
            => CreatePlayer(position, classType, level, null, null, null, 0);

        /// <summary>Creates a player; with a sprite (and optional animator controller) it uses that art instead of a square.</summary>
        public static PlayerCombatant CreatePlayer(Vector2 position, CharacterClassType classType, int level,
                                                   Sprite sprite, Material material, RuntimeAnimatorController animatorController, int sortingLayerId)
        {
            var go = new GameObject("Player") { tag = "Player" };
            go.SetActive(false); // configure fully before Awake runs
            go.transform.position = position;
            if (sprite != null)
            {
                go.AddComponent<CircleCollider2D>().radius = 0.4f;
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = sprite;
                if (material != null) sr.sharedMaterial = material;
                sr.sortingLayerID = sortingLayerId;
                sr.sortingOrder = 1;
                if (animatorController != null) go.AddComponent<Animator>().runtimeAnimatorController = animatorController;
            }
            else
            {
                go.transform.localScale = Vector3.one * 0.8f;
                go.AddComponent<CircleCollider2D>().radius = 0.5f;
                AddSprite(go, PlayerColor, 6);
            }
            go.AddComponent<KinematicMotor2D>();
            var combatant = go.AddComponent<PlayerCombatant>();
            go.AddComponent<SkillCaster>();
            go.AddComponent<PlayerController>();
            go.SetActive(true);
            combatant.ApplyClass(classType, level);
            return combatant;
        }

        private void BuildArena()
        {
            var root = new GameObject("Arena").transform;
            float w = arenaSize.x, h = arenaSize.y, t = 1f;
            CreateWall(new Vector2(0f, h * 0.5f), new Vector2(w + t, t), root);
            CreateWall(new Vector2(0f, -h * 0.5f), new Vector2(w + t, t), root);
            CreateWall(new Vector2(-w * 0.5f, 0f), new Vector2(t, h + t), root);
            CreateWall(new Vector2(w * 0.5f, 0f), new Vector2(t, h + t), root);

            // Line-of-Sight pillar: the dummy behind it must be immune to AoE cast from the front.
            CreateWall(new Vector2(6.5f, 0f), new Vector2(1f, 4f), root);
            // Angled deflector for ricochet tests.
            GameObject deflector = CreateWall(new Vector2(-4f, 5f), new Vector2(4f, 0.6f), root);
            deflector.transform.rotation = Quaternion.Euler(0f, 0f, 30f);
        }

        private void SpawnDummies()
        {
            dummies.Add(CreateDummy("Dummy Standard (m=1.0)", new Vector2(2f, 3.5f), KinematicMotor2D.MassStandard, false, 0f, 600, 40f, 0f, StandardColor));
            dummies.Add(CreateDummy("Dummy Elite (m=2.5, T=0.2)", new Vector2(2f, 0f), KinematicMotor2D.MassElite, false, 0.2f, 1500, 80f, 0f, EliteColor, 1.17f));
            dummies.Add(CreateDummy("Dummy Boss (m=inf, Poise)", new Vector2(2f, -4f), KinematicMotor2D.MassImmune, true, 1f, 2800, 120f, 100f, BossColor, 1.6f));
            dummies.Add(CreateDummy("Dummy Behind Pillar (LoS)", new Vector2(8.5f, 0f), KinematicMotor2D.MassStandard, false, 0f, 600, 40f, 0f, StandardColor));

            for (int i = 0; i < 4; i++)
            {
                Vector2 p = new Vector2(-2f + (i % 2) * 1.1f, -4.5f + (i / 2) * 1.1f);
                dummies.Add(CreateDummy($"Dummy Pack {i + 1}", p, KinematicMotor2D.MassStandard, false, 0f, 300, 20f, 0f, StandardColor, 0.7f));
            }
        }

        private void SpawnPlayer(Vector2 position, float cameraSize)
        {
            int level = startingClass == CharacterClassType.Hellblade ? 15 : 1;
            player = mapLoaded
                ? CreatePlayer(position, startingClass, level, mapPlayerSprite, mapPlayerMaterial, mapPlayerAnimator, mapSortingLayerId)
                : CreatePlayer(position, startingClass, level);
            controller = player.GetComponent<PlayerController>();
            caster = player.GetComponent<SkillCaster>();
            caster.SetVfxSets(skillVfx);
            controller.SetClassVisuals(classVisuals);

            Camera cam = Camera.main;
            if (cam == null) return;
            cam.orthographic = true;
            cam.orthographicSize = cameraSize;
            cam.backgroundColor = new Color(0.07f, 0.07f, 0.09f);
            CameraRig2D rig = cam.GetComponent<CameraRig2D>();
            if (rig == null) rig = cam.gameObject.AddComponent<CameraRig2D>();
            rig.Target = player.transform;
            rig.SnapToTarget();
            controller.SetCameraRig(rig);
        }

        // ------------------------------------------------------------------ debug HUD

        private void OnGUI()
        {
            if (!showHud || player == null) return;
            labelStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true };

            GUILayout.BeginArea(new Rect(10, 10, 430, 330), GUI.skin.box);
            GUILayout.Label($"<b>{player.ClassType}</b> Lv {player.Level}   HP {player.CurrentHP}/{player.MaxHP}   Shield {player.Shield:0}   Armor {player.Armor:0}{(player.ArmorBuff > 0f ? $" (+{player.ArmorBuff:0} {player.ArmorBuffRemaining:0.0}s)" : "")}", labelStyle);
            GUILayout.Label($"Ember {player.Ember:0}/{player.MaxEmber:0}   Potions {player.PotionCharges}/{PlayerCombatant.MaxPotionCharges}   Dodge CD {controller.DodgeCooldownRemaining:0.0}s", labelStyle);
            for (int i = 0; i < 5; i++)
            {
                var slot = (SkillSlot)i;
                SkillDefinition skill = player.Class.GetSkill(slot);
                if (skill == null) continue;
                string state = !caster.IsSlotUnlocked(slot) ? "locked (Lv15)" : caster.CooldownRemaining(slot) > 0f ? $"{caster.CooldownRemaining(slot):0.0}s" : "ready";
                string cost = skill.EmberCost > 0f ? $" [{skill.EmberCost:0} Ember]" : "";
                GUILayout.Label($"{SlotKey(slot)}  {skill.DisplayName}{cost}  - {state}", labelStyle);
            }
            GUILayout.Space(6);
            GUILayout.Label("WASD move · Mouse aim · Space dodge · 1/F potion · G interact", labelStyle);
            GUILayout.Label($"F1 Warden · F2 Weaver · F3 Hellblade · F5 reset · F6 hit-stop ({(GameFeel.HitStopEnabled ? "on" : "off")}) · F7 fill Ember · F8 level up", labelStyle);
            GUILayout.EndArea();

            Camera cam = Camera.main;
            if (cam == null) return;
            foreach (TrainingDummy d in dummies)
            {
                if (d == null) continue;
                Vector3 screen = cam.WorldToScreenPoint(d.transform.position + Vector3.up * 0.9f);
                if (screen.z < 0f) continue;
                string poise = d.MaxPoise > 0f ? $"\nPoise {d.CurrentPoise:0}/{d.MaxPoise:0}{(d.IsStaggered ? " STAGGER" : "")}" : "";
                string hit = d.LastDamage > 0 ? $"\n-{d.LastDamage}{(d.LastWasCrit ? "!" : "")}" : "";
                if (d.TryGetComponent(out KinematicMotor2D dm) && dm.IsStunned) hit += $"\nSTUN {dm.StunRemaining:0.0}s";
                GUI.Label(new Rect(screen.x - 60f, Screen.height - screen.y - 40f, 160f, 60f), $"{d.CurrentHP}/{d.MaxHP}{poise}{hit}", labelStyle);
            }
        }

        private static string SlotKey(SkillSlot slot)
        {
            switch (slot)
            {
                case SkillSlot.Primary: return "[LMB]";
                case SkillSlot.Core: return "[RMB]";
                case SkillSlot.Skill1: return "[Q]";
                case SkillSlot.Skill2: return "[E]";
                default: return "[R]";
            }
        }
    }
}
