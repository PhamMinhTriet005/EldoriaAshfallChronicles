using Eldoria.PhysicsSystems;
using UnityEngine;

namespace Eldoria.Combat
{
    public enum ScalingMode
    {
        InstancedDungeon,
        OpenWorldProximity
    }

    /// <summary>
    /// Contextual player count evaluator for GDD §3.5 / Eq. (3.6):
    /// - Instanced Dungeon: N = number of players in instance (1..4).
    /// - Open World: N = online players within 25m combat proximity radius.
    /// </summary>
    public class DifficultyScaler : MonoBehaviour
    {
        public const float OpenWorldProximityRadius = 25f;

        [SerializeField] private ScalingMode mode = ScalingMode.InstancedDungeon;
        [SerializeField, Range(1, 4)] private int instancePlayerCount = 1;
        [SerializeField, Range(0, 3)] private int simulatedExtraOpenWorldPlayers = 0;

        public static DifficultyScaler Active { get; private set; }

        public ScalingMode Mode
        {
            get => mode;
            set => mode = value;
        }

        public int InstancePlayerCount
        {
            get => instancePlayerCount;
            set => instancePlayerCount = Mathf.Clamp(value, 1, 4);
        }

        public int SimulatedExtraOpenWorldPlayers
        {
            get => simulatedExtraOpenWorldPlayers;
            set => simulatedExtraOpenWorldPlayers = Mathf.Clamp(value, 0, 3);
        }

        private void Awake()
        {
            Active = this;
        }

        private void OnDestroy()
        {
            if (Active == this) Active = null;
        }

        public int EvaluateActivePlayerCount(Vector2 worldPosition)
        {
            if (mode == ScalingMode.InstancedDungeon)
            {
                return Mathf.Clamp(instancePlayerCount, 1, 4);
            }

            int layer = PhysicsLayers.PlayerLayer;
            int count = 0;
            if (layer >= 0)
            {
                Collider2D[] hits = Physics2D.OverlapCircleAll(worldPosition, OpenWorldProximityRadius, 1 << layer);
                if (hits != null) count = hits.Length;
            }
            return Mathf.Max(1, count + simulatedExtraOpenWorldPlayers);
        }

        public static int EvaluateStatic(Vector2 worldPosition)
        {
            if (Active != null) return Active.EvaluateActivePlayerCount(worldPosition);
            return 1;
        }
    }
}
