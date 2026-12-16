namespace Eldoria.AI
{
    /// <summary>
    /// Tier 1 Flanker (GDD Table 4.2): 50 HP / 15 ATK, fast 5.2 m/s Boids steering flanker.
    /// </summary>
    public class CryptSkittererAI : AshHuskAI
    {
        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.CryptSkitterer();

        protected override void OnDeathEffect()
        {
            // Crypt Skitterers rely on speed & flanking rather than an ash death cloud.
        }
    }
}
