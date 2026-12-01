using System.Collections.Generic;
using Eldoria.Core;
using Eldoria.PhysicsSystems;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Eldoria.Gameplay.Sandbox
{
    /// <summary>
    /// Builds the M1 Physics sandbox at runtime (arena walls, LoS pillar, player, training dummies of
    /// every mass tier) so the module can be play-tested before art and prefabs exist.
    /// F1/F2/F3 = Ash-Warden / Flame-Weaver / Hellblade (Lv 15), F5 = reset dummies, F6 = toggle hit-stop.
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

        private static Sprite squareSprite;
        private static Material spriteMaterial;

        private PlayerCombatant player;
        private PlayerController controller;
        private SkillCaster caster;
        private readonly List<TrainingDummy> dummies = new List<TrainingDummy>();
        private GUIStyle labelStyle;

        public PlayerCombatant Player => player;
        public IReadOnlyList<TrainingDummy> Dummies => dummies;

        private void Start()
        {
            BuildArena();
            SpawnDummies();
            SpawnPlayer();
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
            return dummy;
        }

        public static PlayerCombatant CreatePlayer(Vector2 position, CharacterClassType classType, int level)
        {
            var go = new GameObject("Player");
            go.SetActive(false); // configure fully before Awake runs
            go.transform.position = position;
            go.transform.localScale = Vector3.one * 0.8f;
            go.AddComponent<CircleCollider2D>().radius = 0.5f;
            AddSprite(go, PlayerColor, 6);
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

        private void SpawnPlayer()
        {
            player = CreatePlayer(new Vector2(-7f, 0f), startingClass, startingClass == CharacterClassType.Hellblade ? 15 : 1);
            controller = player.GetComponent<PlayerController>();
            caster = player.GetComponent<SkillCaster>();

            Camera cam = Camera.main;
            if (cam == null) return;
            cam.orthographic = true;
            cam.orthographicSize = 8f;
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
            GUILayout.Label($"<b>{player.ClassType}</b> Lv {player.Level}   HP {player.CurrentHP}/{player.MaxHP}   Shield {player.Shield:0}", labelStyle);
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
            GUILayout.Label($"F1 Warden · F2 Weaver · F3 Hellblade · F5 reset · F6 hit-stop ({(GameFeel.HitStopEnabled ? "on" : "off")}) · F7 fill Ember", labelStyle);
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
