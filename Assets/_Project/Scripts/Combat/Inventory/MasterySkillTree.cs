namespace Eldoria.Combat.Inventory
{
    public enum MasteryNodeId
    {
        EmberEdge = 0,
        CrimsonPrecision = 1,
        ShatteringWrath = 2,
        AshenVitality = 3,
        TemperedBastion = 4,
        EmberRecovery = 5,
        Windstrider = 6,
        TempestHaste = 7,
        FortuneOfAsh = 8
    }

    public readonly struct MasteryNodeSpec
    {
        public readonly MasteryNodeId Id;
        public readonly int BranchIndex;
        public readonly string BranchName;
        public readonly string Title;
        public readonly string Summary;
        public readonly int MaxRank;
        public readonly int PrerequisiteNode;
        public readonly int PrerequisiteRank;

        public MasteryNodeSpec(
            MasteryNodeId id,
            int branchIndex,
            string branchName,
            string title,
            string summary,
            int maxRank,
            int prerequisiteNode,
            int prerequisiteRank)
        {
            Id = id;
            BranchIndex = branchIndex;
            BranchName = branchName;
            Title = title;
            Summary = summary;
            MaxRank = maxRank;
            PrerequisiteNode = prerequisiteNode;
            PrerequisiteRank = prerequisiteRank;
        }
    }

    /// <summary>
    /// Static metadata for the 3-Branch, 9-Node Mastery Skill Tree ([K] / Master Kuro).
    /// </summary>
    public static class MasterySkillTree
    {
        public const int NodeCount = 9;
        public const int RespecCostAshShards = 50;
        public const int BonusPointCostSparks = 1;

        public static readonly MasteryNodeSpec[] Nodes =
        {
            // Branch 0: Path of Ember (Offense)
            new MasteryNodeSpec(MasteryNodeId.EmberEdge, 0, "Path of Ember", "Ember Edge", "+5% Base ATK per rank", 5, -1, 0),
            new MasteryNodeSpec(MasteryNodeId.CrimsonPrecision, 0, "Path of Ember", "Crimson Precision", "+3% Crit Chance & +10% Crit DMG per rank", 5, (int)MasteryNodeId.EmberEdge, 2),
            new MasteryNodeSpec(MasteryNodeId.ShatteringWrath, 0, "Path of Ember", "Shattering Wrath", "+12% Poise & +8% Fire DMG per rank", 3, (int)MasteryNodeId.CrimsonPrecision, 2),

            // Branch 1: Path of Iron (Defense & Sustain)
            new MasteryNodeSpec(MasteryNodeId.AshenVitality, 1, "Path of Iron", "Ashen Vitality", "+35 Max HP per rank", 5, -1, 0),
            new MasteryNodeSpec(MasteryNodeId.TemperedBastion, 1, "Path of Iron", "Tempered Bastion", "+18 Armor & +4% Tenacity per rank", 5, (int)MasteryNodeId.AshenVitality, 2),
            new MasteryNodeSpec(MasteryNodeId.EmberRecovery, 1, "Path of Iron", "Ember Recovery", "Restore 2% Max HP per enemy kill per rank", 3, (int)MasteryNodeId.TemperedBastion, 2),

            // Branch 2: Path of Tempest (Agility & Utility)
            new MasteryNodeSpec(MasteryNodeId.Windstrider, 2, "Path of Tempest", "Windstrider", "+5% Move Speed per rank", 5, -1, 0),
            new MasteryNodeSpec(MasteryNodeId.TempestHaste, 2, "Path of Tempest", "Tempest Haste", "+6% Attack & Cooldown Speed per rank", 5, (int)MasteryNodeId.Windstrider, 2),
            new MasteryNodeSpec(MasteryNodeId.FortuneOfAsh, 2, "Path of Tempest", "Fortune of Ash", "+15% Bonus XP & Ash Shards per rank", 3, (int)MasteryNodeId.TempestHaste, 2)
        };

        public static MasteryNodeSpec GetSpec(MasteryNodeId id)
        {
            int idx = (int)id;
            if (idx < 0 || idx >= Nodes.Length)
                return Nodes[0];
            return Nodes[idx];
        }
    }
}
