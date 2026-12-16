using Eldoria.Core;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Second Secret Convergence Sky Dragon of Stormveil Sanctum: Seiryu, the Jade Maelstrom
    /// ("DragonGreen" modular flying dragon rig).
    /// Summoned on the Central Convergence Island when Takekage falls last (> 5s after Kurokaze),
    /// or summoned alongside Ryujin during a &lt;= 5s synchronized Twin Convergence.
    /// Emits corrosive emerald gale waves and lingering venom squall hazards.
    /// </summary>
    public sealed class JadeDragonAI : CrimsonShogunAI
    {
        private static readonly Color JadeTelegraphColor = new Color32(0x2E, 0xCC, 0x71, 0xFF);

        protected override DragonVariant RigVariant => DragonVariant.Jade;
        protected override string DefaultBossName => "Seiryu, the Jade Maelstrom";
        protected override string Phase1Subtitle => "Jade Maelstrom";
        protected override string Phase2Subtitle => "Eye of the Jade Gale";
        protected override string Phase2Banner => "Seiryu, the Jade Maelstrom unleashes the Emerald Gale!";
        protected override string PrimaryCleaveWarning => "JADE GALE SLASH!";
        protected override string WaveWarning => "CORROSIVE VENOM SQUALL!";
        protected override string DashWarning => "EMERALD CYCLONE DIVE!";
        protected override string BarrageWarning => "JADE TEMPEST — VENOM BARRAGE!";
        protected override Color TelegraphTint => JadeTelegraphColor;

        protected override EnemyData CreateDefaultData() => EnemyCatalogFactory.JadeDragon();

        protected override void OnPhase2ImpactFx(Vector2 origin)
        {
            M2VfxHelper.PlayRootBurst(origin, 2.3f);
            M2VfxHelper.PlayGreenHeal(origin, 2.0f);
        }

        protected override void OnWaveImpactFx(Vector2 curOrigin)
        {
            M2VfxHelper.PlayRootBurst(curOrigin, 2.1f);
            M2VfxHelper.PlayGreenHeal(curOrigin, 1.8f);
            DelayedHazardZone.SpawnPersistentPuddle(
                curOrigin,
                3.2f,
                3.5f,
                0.85f,
                BuildEnemyPayload(0.32f, DamageType.Arcane, 2f),
                new Color(0.18f, 0.84f, 0.44f, 0.72f));
        }

        protected override void OnBarrageImpactFx(Vector2 center)
        {
            M2VfxHelper.PlayRootBurst(center, 1.8f);
            M2VfxHelper.PlayGreenHeal(center, 1.35f);
        }
    }
}
