using Eldoria.Core;

namespace Eldoria.AI
{
    /// <summary>
    /// Tier 1 Hazard (GDD Table 4.2): 100 HP / 14 ATK, leaves a 2.0m lava puddle (3s) upon death.
    /// </summary>
    public class EmberSlimeAI : AshHuskAI
    {
        public const float LavaPuddleRadius = 2.0f;
        public const float LavaPuddleDuration = 3.0f;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.EmberSlime();

        protected override void OnDeathEffect()
        {
            DamagePayload puddlePayload = BuildEnemyPayload(0.45f, DamageType.Fire, 0f);
            DelayedHazardZone.SpawnPersistentPuddle(
                transform.position,
                LavaPuddleRadius,
                LavaPuddleDuration,
                0.5f,
                puddlePayload,
                GroundTelegraph2D.EmberOrange);
        }
    }
}
