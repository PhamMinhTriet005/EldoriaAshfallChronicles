using UnityEngine;

namespace Eldoria.PhysicsSystems
{
    /// <summary>
    /// Central place for the physics layer names declared in ProjectSettings/TagManager.asset.
    /// Gameplay code must use these helpers instead of hard-coded layer indices.
    /// </summary>
    public static class PhysicsLayers
    {
        public const string Player = "Player";
        public const string Enemy = "Enemy";
        public const string Obstacle = "Obstacle";
        public const string Projectile = "Projectile";

        public static int PlayerLayer => LayerMask.NameToLayer(Player);
        public static int EnemyLayer => LayerMask.NameToLayer(Enemy);
        public static int ObstacleLayer => LayerMask.NameToLayer(Obstacle);
        public static int ProjectileLayer => LayerMask.NameToLayer(Projectile);

        /// <summary>Solid dungeon geometry used for LoS raycasts and projectile ricochets.</summary>
        public static LayerMask ObstacleMask => LayerMask.GetMask(Obstacle);

        /// <summary>Every body that can take hits (players for PvP, enemies for PvE).</summary>
        public static LayerMask UnitMask => LayerMask.GetMask(Player, Enemy);

        public static LayerMask EnemyMask => LayerMask.GetMask(Enemy);

        public static bool IsInMask(int layer, LayerMask mask) => (mask.value & (1 << layer)) != 0;
    }
}
