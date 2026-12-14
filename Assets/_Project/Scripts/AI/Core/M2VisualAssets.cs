using System;
using Eldoria.Combat.Loot;
using Eldoria.Gameplay;
using UnityEngine;

namespace Eldoria.AI
{
    /// <summary>
    /// Central ScriptableObject holding all Craftpix dungeon animation frames, Ninja Adventure boss/enemy
    /// animation flipbooks, skill VFX clips, and item/weapon icons for Member 2's AI &amp; Dungeon systems.
    /// </summary>
    [CreateAssetMenu(menuName = "Eldoria/M2/Visual Assets Hub", fileName = "M2VisualAssets")]
    public class M2VisualAssets : ScriptableObject
    {
        [Serializable]
        public struct NamedSpriteEntry
        {
            public string Key;
            public Sprite Sprite;
        }

        [Serializable]
        public struct DirectionalFrames
        {
            public Sprite[] Down;
            public Sprite[] Up;
            public Sprite[] Left;
            public Sprite[] Right;
        }

        [Serializable]
        public struct ArchetypeAnimSet
        {
            public int ArchetypeIndex;
            public DirectionalFrames Walk;
        }

        public static M2VisualAssets Active { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetActive()
        {
            Active = null;
        }

        [Header("Craftpix Dungeon Animations")]
        public Sprite[] SpikeTrapFrames;
        public Sprite[] ChestOpenFrames;
        public Sprite[] GateBarFrames;
        public Sprite[] FireBrazierLargeFrames;
        public Sprite[] FireBrazierMedFrames;
        public Sprite[] FireTorchFrames;

        [Header("Entrance Hub Visuals (Ninja Adventure)")]
        public Sprite HubFloorSprite;
        public Sprite HubRedPedestalSprite;
        public Sprite HubBluePedestalSprite;
        public Sprite[] HubRedFlagFrames;
        public Sprite[] HubBlueFlagFrames;

        [Header("Stormveil Sanctum Visuals (Ninja Adventure)")]
        public Sprite StormveilFloorSprite;
        public Sprite StormveilTempleFloorSprite;
        public Sprite StormveilWaterSprite;
        public Sprite StormveilWallSprite;
        public Sprite StormveilBambooSprite;
        public Sprite StormveilGreenPedestalSprite;
        public Sprite[] StormveilGreenFlagFrames;
        public Sprite[] StormveilGrassTiles;
        public Sprite[] StormveilDirtRoad9Slice;
        public Sprite StormveilTempleBrickTile;
        public Sprite StormveilTempleMedallion;
        public Sprite StormveilTempleStairs;
        public Sprite[] StormveilWater9Slice;
        public Sprite[] StormveilBridgeTiles;
        public Sprite[] StormveilDetailTiles;
        public Sprite StormveilPineTree;
        public Sprite StormveilEmeraldTree;
        public Sprite StormveilSakuraTree;
        public Sprite StormveilPineCluster;
        public Sprite StormveilEmeraldCluster;
        public Sprite StormveilSakuraCluster;
        public Sprite StormveilSakuraFullTree;
        public Sprite StormveilEmeraldFullTree;
        public Sprite StormveilAutumnFullTree;
        public Sprite StormveilBambooStalk;
        public Sprite StormveilMossyCliff;
        public Sprite StormveilMossyBoulder;
        public Sprite StormveilToriiGate;
        public Sprite StormveilCrimsonDojo;
        public Sprite StormveilTealShrine;
        public Sprite StormveilSlateHouse;
        public Sprite StormveilWatchtower;
        public Sprite StormveilTempleFacade;
        public Sprite StormveilTemplePillar;
        public Sprite StormveilGargoyleStatue;
        public Sprite StormveilWaterFountain;
        public Sprite StormveilMossySamuraiStatue;
        public Sprite StormveilMossyFrogStatue;
        public Sprite StormveilStoneArch;
        public Sprite[] StormveilWaterfallTopFrames;
        public Sprite[] StormveilWaterfallMidFrames;
        public Sprite[] StormveilWaterfallBotFrames;
        public Sprite[] StormveilWaterRippleFrames;

        [Header("Sanctuary Hub NPCs (Ninja Adventure)")]
        public Sprite HubBlacksmithSprite;
        public Sprite HubBrokerSprite;
        public Sprite HubSkillMentorSprite;
        public Sprite HubFusionOracleSprite;

        [Header("Skill & Impact VFX Clips")]
        public VfxClip ExplosionClip;
        public VfxClip FlameBurstClip;
        public VfxClip AshCloudClip;
        public VfxClip ShieldAuraClip;
        public VfxClip PriestAuraClip;
        public VfxClip FireSlashClip;
        public VfxClip PurpleSlamClip;
        public VfxClip GreenHealClip;
        public VfxClip ThunderStrikeClip;
        public VfxClip IceNovaClip;
        public VfxClip RootBurstClip;
        public VfxClip RockSpikeClip;
        public VfxClip CrimsonSlashClip;
        public VfxClip ConvergenceRuneClip;
        public Texture2D StormFogTexture;
        public Sprite[] StormRainFrames;
        public Sprite ArrowSprite;
        public Sprite[] FireballFrames;
        public Sprite[] EnergyBallFrames;

        [Header("Boss Animation Sheets")]
        public Sprite[] MalakorIdleFrames;
        public Sprite[] MalakorWalkFrames;
        public Sprite[] MalakorChargeFrames;
        public Sprite[] MalakorAttackFrames;
        public Sprite[] MalakorHitFrames;
        public Sprite[] IgnisIdleFrames;
        public Sprite[] IgnisHitFrames;
        public Sprite[] TenguIdleFrames;
        public Sprite[] TenguWalkFrames;
        public Sprite[] TenguAttackFrames;
        public Sprite[] TenguHitFrames;
        public Sprite[] TenguTransFrames;
        public Sprite[] BambooIdleFrames;
        public Sprite[] BambooWalkFrames;
        public Sprite[] BambooChargeFrames;
        public Sprite[] BambooAttackFrames;
        public Sprite[] BambooHitFrames;
        public Sprite DragonHeadSprite;
        public Sprite DragonWingSprite;
        public Sprite DragonBody1Sprite;
        public Sprite DragonBody2Sprite;
        public Sprite DragonTailSprite;
        public Sprite GreenDragonHeadSprite;
        public Sprite GreenDragonWingSprite;
        public Sprite GreenDragonBody1Sprite;
        public Sprite GreenDragonBody2Sprite;
        public Sprite GreenDragonTailSprite;

        [Header("Tier 1 & Tier 2 Enemy Directional Walk Sheets")]
        public ArchetypeAnimSet[] EnemyWalkAnims;

        [Header("Weapon, Armor & Currency Icons")]
        public NamedSpriteEntry[] ItemIcons;

        public void RegisterItemIcons()
        {
            if (ItemIcons == null) return;
            for (int i = 0; i < ItemIcons.Length; i++)
            {
                ItemIconRegistry.RegisterIcon(ItemIcons[i].Key, ItemIcons[i].Sprite);
            }
        }

        public bool TryGetWalkFrames(int archetypeIndex, out DirectionalFrames frames)
        {
            if (EnemyWalkAnims != null)
            {
                for (int i = 0; i < EnemyWalkAnims.Length; i++)
                {
                    if (EnemyWalkAnims[i].ArchetypeIndex == archetypeIndex)
                    {
                        frames = EnemyWalkAnims[i].Walk;
                        return true;
                    }
                }
            }
            frames = default;
            return false;
        }
    }
}
