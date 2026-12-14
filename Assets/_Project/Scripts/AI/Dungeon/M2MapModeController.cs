using Eldoria.Combat;
using Eldoria.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Eldoria.AI.Dungeon
{
    public enum SandboxMapMode
    {
        EntranceHub,
        ForgottenCryptDungeon,
        ContestedFrontierOpenMap,
        TutorialArena,
        StormveilSanctum
    }

    /// <summary>
    /// Switches Sandbox_M2_AI.unity cleanly between:
    /// - Ashen Sanctuary (Entrance Hub with portals to both realms)
    /// - Forgotten Crypt (5-Zone Dungeon, active Grid)
    /// - Contested Frontier (Open Map &amp; World Boss Ignis-Vahl, Grid [OFF])
    /// via [F9] or Portal interaction, updating A* Graph, DifficultyScaler, and player position.
    /// </summary>
    public class M2MapModeController : MonoBehaviour
    {
        private M2DungeonBootstrap bootstrap;
        private OpenWorldZonePopulator openWorldPopulator;
        private M2EntranceHubBuilder hubBuilder;
        private M2TutorialArenaBuilder tutorialArenaBuilder;
        private M2StormveilSanctumBuilder stormveilBuilder;

        public SandboxMapMode CurrentMode { get; private set; } = SandboxMapMode.EntranceHub;
        public bool AllowF9Shortcut { get; set; } = true;

        private void Awake()
        {
            bootstrap = GetComponent<M2DungeonBootstrap>();
            openWorldPopulator = GetComponent<OpenWorldZonePopulator>();
            if (openWorldPopulator == null) openWorldPopulator = gameObject.AddComponent<OpenWorldZonePopulator>();
            hubBuilder = GetComponent<M2EntranceHubBuilder>();
            if (hubBuilder == null) hubBuilder = gameObject.AddComponent<M2EntranceHubBuilder>();
            tutorialArenaBuilder = GetComponent<M2TutorialArenaBuilder>();
            if (tutorialArenaBuilder == null) tutorialArenaBuilder = gameObject.AddComponent<M2TutorialArenaBuilder>();
            stormveilBuilder = GetComponent<M2StormveilSanctumBuilder>();
            if (stormveilBuilder == null) stormveilBuilder = gameObject.AddComponent<M2StormveilSanctumBuilder>();
        }

        private void Update()
        {
            if (!AllowF9Shortcut)
                return;

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.f9Key.wasPressedThisFrame)
            {
                ToggleMapMode();
            }
        }

        public void SuspendAllWorldsForTitleScreen()
        {
            if (bootstrap == null) bootstrap = FindAnyObjectByType<M2DungeonBootstrap>();

            M2DungeonBootstrap.ClearTransientWorldObjects();
            hubBuilder?.SetHubActive(false);
            tutorialArenaBuilder?.SetArenaActive(false);
            stormveilBuilder?.SetRealmActive(false);
            openWorldPopulator?.SetOpenWorldActive(false);
            if (bootstrap != null && bootstrap.OpenMapGrid != null)
                bootstrap.OpenMapGrid.gameObject.SetActive(false);
            bootstrap?.SetDungeonContentActive(false);
            if (bootstrap != null && bootstrap.PlayerObject != null)
                bootstrap.PlayerObject.SetActive(false);
        }

        public void ToggleMapMode()
        {
            switch (CurrentMode)
            {
                case SandboxMapMode.EntranceHub: SwitchToDungeon(); break;
                case SandboxMapMode.ForgottenCryptDungeon: SwitchToOpenMap(); break;
                case SandboxMapMode.ContestedFrontierOpenMap: SwitchToStormveilSanctum(); break;
                default: SwitchToHub(); break;
            }
        }

        public void SwitchToHub()
        {
            if (bootstrap == null) bootstrap = FindAnyObjectByType<M2DungeonBootstrap>();
            if (bootstrap == null) return;

            CurrentMode = SandboxMapMode.EntranceHub;
            M2DungeonBootstrap.ClearTransientWorldObjects();
            tutorialArenaBuilder?.SetArenaActive(false);
            stormveilBuilder?.SetRealmActive(false);
            openWorldPopulator?.SetOpenWorldActive(false);
            if (bootstrap.OpenMapGrid != null) bootstrap.OpenMapGrid.gameObject.SetActive(false);
            bootstrap.SetDungeonContentActive(false);

            if (hubBuilder == null) hubBuilder = gameObject.AddComponent<M2EntranceHubBuilder>();
            hubBuilder.SetHubActive(true);
            M2DungeonBootstrap.ConfigureAStarGrid(Vector3.zero, 40, 32);

            if (DifficultyScaler.Active != null)
            {
                DifficultyScaler.Active.Mode = ScalingMode.InstancedDungeon;
            }

            TeleportPlayerTo(new Vector2(0f, -2.0f));
            DungeonRunManager.Active?.NotifyZoneEntered(0, "Ashen Sanctuary (Entrance Hub)");
            CombatEvents.RaiseStatusBanner("Welcome to Ashen Sanctuary! Choose a Portal: Forgotten Crypt (West), Contested Frontier (East), or Stormveil Sanctum (North) [G]!");
        }

        public void SwitchToOpenMap()
        {
            if (bootstrap == null) bootstrap = FindAnyObjectByType<M2DungeonBootstrap>();
            if (bootstrap == null || bootstrap.OpenMapGrid == null) return;

            CurrentMode = SandboxMapMode.ContestedFrontierOpenMap;
            M2DungeonBootstrap.ClearTransientWorldObjects();
            hubBuilder?.SetHubActive(false);
            tutorialArenaBuilder?.SetArenaActive(false);
            stormveilBuilder?.SetRealmActive(false);
            bootstrap.SetDungeonContentActive(false);

            bootstrap.OpenMapGrid.gameObject.SetActive(true);
            M2DungeonBootstrap.SetCollisionLayerToObstacle(bootstrap.OpenMapGrid.transform);
            M2DungeonBootstrap.ConfigureAStarGrid(new Vector3(20f, -4f, 0f), 116, 104);

            if (DifficultyScaler.Active != null)
            {
                DifficultyScaler.Active.Mode = ScalingMode.OpenWorldProximity;
            }

            if (openWorldPopulator == null) openWorldPopulator = gameObject.AddComponent<OpenWorldZonePopulator>();
            openWorldPopulator.SetOpenWorldActive(true);
            openWorldPopulator.MaskAStarGraphToDryGround();

            TeleportPlayerTo(Vector2.zero);
            DungeonRunManager.Active?.NotifyZoneEntered(0, "Contested Frontier (Open Map · 25m Scaling)");
            CombatEvents.RaiseStatusBanner("Entered Contested Frontier Open Map! Harvest Unstable Ember, battle Squads & challenge World Boss IGNIS-VAHL (East Arena)!");
        }

        public void SwitchToDungeon()
        {
            if (bootstrap == null) bootstrap = FindAnyObjectByType<M2DungeonBootstrap>();
            if (bootstrap == null) return;

            CurrentMode = SandboxMapMode.ForgottenCryptDungeon;
            M2DungeonBootstrap.ClearTransientWorldObjects();
            hubBuilder?.SetHubActive(false);
            tutorialArenaBuilder?.SetArenaActive(false);
            stormveilBuilder?.SetRealmActive(false);
            openWorldPopulator?.SetOpenWorldActive(false);

            if (bootstrap.OpenMapGrid != null) bootstrap.OpenMapGrid.gameObject.SetActive(false);
            bootstrap.SetDungeonContentActive(true);

            if (DifficultyScaler.Active != null)
            {
                DifficultyScaler.Active.Mode = ScalingMode.InstancedDungeon;
            }

            TeleportPlayerTo(Vector2.zero);
            DungeonRunManager.Active?.NotifyZoneEntered(1, "Forgotten Crypt · Zone 1: Exploration & Approach");
            CombatEvents.RaiseStatusBanner("Entered Forgotten Crypt (5-Zone Dungeon)! Clear Zone 1 to unlock the progression gate.");
        }

        public void SwitchToTutorialArena()
        {
            if (bootstrap == null) bootstrap = FindAnyObjectByType<M2DungeonBootstrap>();
            if (bootstrap == null) return;

            CurrentMode = SandboxMapMode.TutorialArena;
            M2DungeonBootstrap.ClearTransientWorldObjects();
            hubBuilder?.SetHubActive(false);
            stormveilBuilder?.SetRealmActive(false);
            openWorldPopulator?.SetOpenWorldActive(false);
            if (bootstrap.OpenMapGrid != null) bootstrap.OpenMapGrid.gameObject.SetActive(false);
            bootstrap.SetDungeonContentActive(false);

            if (tutorialArenaBuilder == null) tutorialArenaBuilder = gameObject.AddComponent<M2TutorialArenaBuilder>();
            tutorialArenaBuilder.SetArenaActive(true);
            M2DungeonBootstrap.ConfigureAStarGrid(Vector3.zero, 22, 17);

            if (DifficultyScaler.Active != null)
            {
                DifficultyScaler.Active.Mode = ScalingMode.InstancedDungeon;
            }

            TeleportPlayerTo(new Vector2(0f, -1.5f));
            bootstrap.PlayerCombatant?.RefillPotion(PlayerCombatant.MaxPotionCharges);
            DungeonRunManager.Active?.NotifyZoneEntered(0, "Proving Grounds (Interactive Tutorial)");
        }

        public void SwitchToStormveilSanctum()
        {
            if (bootstrap == null) bootstrap = FindAnyObjectByType<M2DungeonBootstrap>();
            if (bootstrap == null) return;

            CurrentMode = SandboxMapMode.StormveilSanctum;
            M2DungeonBootstrap.ClearTransientWorldObjects();
            hubBuilder?.SetHubActive(false);
            tutorialArenaBuilder?.SetArenaActive(false);
            openWorldPopulator?.SetOpenWorldActive(false);
            if (bootstrap.OpenMapGrid != null) bootstrap.OpenMapGrid.gameObject.SetActive(false);
            bootstrap.SetDungeonContentActive(false);

            if (stormveilBuilder == null) stormveilBuilder = gameObject.AddComponent<M2StormveilSanctumBuilder>();
            stormveilBuilder.SetRealmActive(true);
            M2DungeonBootstrap.ConfigureAStarGrid(Vector3.zero, 144, 124);

            if (DifficultyScaler.Active != null)
                DifficultyScaler.Active.Mode = ScalingMode.OpenWorldProximity;

            TeleportPlayerTo(new Vector2(0f, -45.5f));
            DungeonRunManager.Active?.NotifyZoneEntered(0, "Stormveil Sanctum · 140x120 Ninja Realm");
            CombatEvents.RaiseStatusBanner("Entered Stormveil Sanctum! Defeat Jade Stalkers, Cursed Lanterns, Azure Onis & Kurokaze, the Storm Tengu!");
        }

        private void TeleportPlayerTo(Vector2 pos)
        {
            if (bootstrap != null && bootstrap.PlayerObject != null)
            {
                if (!bootstrap.PlayerObject.activeSelf)
                    bootstrap.PlayerObject.SetActive(true);
                bootstrap.PlayerObject.transform.position = pos;
                bootstrap.PlayerCombatant?.Revive(1f);
            }
        }
    }
}
