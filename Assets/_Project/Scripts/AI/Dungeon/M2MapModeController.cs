using Eldoria.Combat;
using Eldoria.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Eldoria.AI.Dungeon
{
    public enum SandboxMapMode
    {
        Dungeon5Zone,
        ForgottenCryptOpenMap
    }

    /// <summary>
    /// Switches Sandbox_M2_AI.unity cleanly between the 5-Zone Dungeon (active Grid) and
    /// Forgotten Crypt Open-Map Mode (inactive Grid [OFF]) via [F9] or Portal interaction,
    /// updating A* Graph, DifficultyScaler (Instanced vs 25m Proximity), and player position.
    /// </summary>
    public class M2MapModeController : MonoBehaviour
    {
        private M2DungeonBootstrap bootstrap;
        private OpenWorldZonePopulator openWorldPopulator;

        public SandboxMapMode CurrentMode { get; private set; } = SandboxMapMode.Dungeon5Zone;

        private void Awake()
        {
            bootstrap = GetComponent<M2DungeonBootstrap>();
            openWorldPopulator = GetComponent<OpenWorldZonePopulator>();
            if (openWorldPopulator == null) openWorldPopulator = gameObject.AddComponent<OpenWorldZonePopulator>();
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.f9Key.wasPressedThisFrame)
            {
                ToggleMapMode();
            }
        }

        public void ToggleMapMode()
        {
            if (CurrentMode == SandboxMapMode.Dungeon5Zone) SwitchToOpenMap();
            else SwitchToDungeon();
        }

        public void SwitchToOpenMap()
        {
            if (bootstrap == null) bootstrap = FindAnyObjectByType<M2DungeonBootstrap>();
            if (bootstrap == null || bootstrap.OpenMapGrid == null) return;

            CurrentMode = SandboxMapMode.ForgottenCryptOpenMap;
            M2DungeonBootstrap.ClearTransientWorldObjects();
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

            TeleportPlayerToOrigin();
            DungeonRunManager.Active?.NotifyZoneEntered(0, "Forgotten Crypt (Open Map · 25m Scaling)");
            CombatEvents.RaiseStatusBanner("Entered Forgotten Crypt Open Map! Harvest Unstable Ember, battle Squads & challenge World Boss IGNIS-VAHL (East Arena)!");
        }

        public void SwitchToDungeon()
        {
            if (bootstrap == null) bootstrap = FindAnyObjectByType<M2DungeonBootstrap>();
            if (bootstrap == null) return;

            CurrentMode = SandboxMapMode.Dungeon5Zone;
            M2DungeonBootstrap.ClearTransientWorldObjects();
            openWorldPopulator?.SetOpenWorldActive(false);

            if (bootstrap.OpenMapGrid != null) bootstrap.OpenMapGrid.gameObject.SetActive(false);
            bootstrap.SetDungeonContentActive(true);

            if (DifficultyScaler.Active != null)
            {
                DifficultyScaler.Active.Mode = ScalingMode.InstancedDungeon;
            }

            TeleportPlayerToOrigin();
            DungeonRunManager.Active?.NotifyZoneEntered(1, "Zone 1: Exploration & Approach");
            CombatEvents.RaiseStatusBanner("Returned to 5-Zone Dungeon!");
        }

        private void TeleportPlayerToOrigin()
        {
            if (bootstrap != null && bootstrap.PlayerObject != null)
            {
                bootstrap.PlayerObject.transform.position = Vector3.zero;
                bootstrap.PlayerCombatant?.Revive(1f);
            }
        }
    }
}
