using System;
using Eldoria.Combat;
using Eldoria.Gameplay;
using UnityEngine;

namespace Eldoria.AI.Dungeon
{
    public enum DungeonRunState
    {
        Active,
        Victory,
        Failed
    }

    /// <summary>
    /// Manages the 15-minute Rift Stability Timer (GDD Table 2.2), active zone tracking,
    /// Ember Shrine respawn checkpoint, and run summary/win/lose rules.
    /// </summary>
    public class DungeonRunManager : MonoBehaviour
    {
        public const float RiftDurationSeconds = 15f * 60f; // 15 minutes

        [SerializeField] private Vector2 defaultSpawnPoint = Vector2.zero;

        public static DungeonRunManager Active { get; private set; }

        public DungeonRunState RunState { get; private set; } = DungeonRunState.Active;
        public float RiftTimeRemaining { get; private set; } = RiftDurationSeconds;
        public int CurrentZoneIndex { get; private set; } = 1;
        public string CurrentZoneName { get; private set; } = "Entrance";
        public int EnemiesDefeated { get; private set; }
        public int XpEarnedThisRun { get; private set; }
        public bool ExtractionModalOpen { get; set; }
        public Vector2 ActiveCheckpoint { get; private set; }

        public event Action ExtractionOpened;

        private PlayerCombatant player;
        private float respawnDelayTimer = -1f;

        private void Awake()
        {
            Active = this;
            ActiveCheckpoint = defaultSpawnPoint;
            RiftTimeRemaining = RiftDurationSeconds;
        }

        private void OnEnable()
        {
            CombatEvents.EnemyKilled += OnEnemyKilled;
            CombatEvents.ZoneCleared += OnZoneCleared;
        }

        private void OnDisable()
        {
            CombatEvents.EnemyKilled -= OnEnemyKilled;
            CombatEvents.ZoneCleared -= OnZoneCleared;
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
        }

        public void BindPlayer(PlayerCombatant combatant)
        {
            if (player != null) player.Died -= OnPlayerDied;
            player = combatant;
            if (player != null) player.Died += OnPlayerDied;
        }

        public void SetCheckpoint(Vector2 checkpoint)
        {
            ActiveCheckpoint = checkpoint;
        }

        public void NotifyZoneEntered(int index, string zoneName)
        {
            CurrentZoneIndex = index;
            CurrentZoneName = zoneName;
        }

        public void OpenExtractionSummary()
        {
            ExtractionModalOpen = true;
            ExtractionOpened?.Invoke();
        }

        public void ResetRun()
        {
            RunState = DungeonRunState.Active;
            RiftTimeRemaining = RiftDurationSeconds;
            CurrentZoneIndex = 1;
            CurrentZoneName = "Entrance";
            EnemiesDefeated = 0;
            XpEarnedThisRun = 0;
            ExtractionModalOpen = false;
            ActiveCheckpoint = defaultSpawnPoint;
            respawnDelayTimer = -1f;
        }

        private void Update()
        {
            if (RunState != DungeonRunState.Active) return;

            RiftTimeRemaining -= Time.deltaTime;
            if (RiftTimeRemaining <= 0f)
            {
                RiftTimeRemaining = 0f;
                RunState = DungeonRunState.Failed;
                CombatEvents.RaiseStatusBanner("Rift Collapsed (15:00 Expired)! Press [F5] or Portal to restart.");
            }

            if (respawnDelayTimer > 0f)
            {
                respawnDelayTimer -= Time.deltaTime;
                if (respawnDelayTimer <= 0f && player != null)
                {
                    player.transform.position = ActiveCheckpoint;
                    player.Revive(1f);
                    CombatEvents.RaiseStatusBanner("Respawned at Checkpoint.");
                }
            }
        }

        private void OnPlayerDied()
        {
            respawnDelayTimer = 2.5f;
            CombatEvents.RaiseStatusBanner("You fell! Respawning at Ember Shrine / Entrance in 2.5s...");
        }

        private void OnEnemyKilled(EnemyKilledInfo info)
        {
            EnemiesDefeated++;
            XpEarnedThisRun += info.XpReward;
            if (info.IsBoss)
            {
                RunState = DungeonRunState.Victory;
                CurrentZoneIndex = 5;
                CurrentZoneName = "Zone 5: Extraction";
                CombatEvents.RaiseStatusBanner("Warden Malakor Defeated! Enter Zone 5 for the Boss Ember Chest!");
            }
        }

        private void OnZoneCleared(int idx, string name)
        {
            if (idx == 4)
            {
                RunState = DungeonRunState.Victory;
            }
        }
    }
}
