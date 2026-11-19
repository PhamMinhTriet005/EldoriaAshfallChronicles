using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    /// <summary>Class archetype data (GDD Table 3.2). Speed is in m/s (1 world unit = 1 m).</summary>
    public class ClassDef
    {
        public string id, name, role, sprite, weapon, signature, signatureDesc, lore;
        public float hp, hpG, ember, atk, atkG, armor, armorG, speed;
        public Color tint = Color.white;
        public bool hybrid;
        public string parentA, parentB;
        public bool playableInMVP = true;
        public System.Func<Skill[]> makeSkills;
        public TalentDef[] talents;

        public float HPAt(int lvl) { return hp + hpG * (lvl - 1); }
        public float ATKAt(int lvl) { return atk + atkG * (lvl - 1); }
        public float ArmorAt(int lvl) { return armor + armorG * (lvl - 1); }
    }

    public enum TalentStat { HPPct, Attribute, CritChance, ArmorPct, CooldownReduction, EmberRegen, MaxEmber, DamagePct, IgnitePct, BarrierPct, MoveSpeedPct }

    public class TalentDef
    {
        public string id, name, desc;
        public int maxRank;
        public TalentStat stat;
        public float perRank;
        public int requiresLevel;
        public TalentDef(string id, string name, string desc, TalentStat stat, float perRank, int maxRank, int reqLevel = 1)
        {
            this.id = id; this.name = name; this.desc = desc; this.stat = stat; this.perRank = perRank; this.maxRank = maxRank; requiresLevel = reqLevel;
        }
    }

    public static class Classes
    {
        public static readonly ClassDef Warden = new ClassDef
        {
            id = "warden", name = "Ash-Warden", role = "Base (Tank)", sprite = "knight_m", weapon = "weapon_knight_sword",
            hp = 220, hpG = 35, ember = 100, atk = 18, atkG = 3.0f, armor = 60, armorG = 12, speed = 4.2f,
            signature = "Ash Barrier", signatureDesc = "Gains a shield equal to 15% Max HP on slam.",
            lore = "Hardened survivors of many Ashfalls who wield heavy armor and ash energy to mitigate damage.",
            makeSkills = () => new Skill[] { new WardenStrike(), new AshSlam(), new ShieldCharge(), new WarCry(), new LockedHybrid() },
            talents = new[]
            {
                new TalentDef("w_hide", "Iron Hide", "+6% Armor per rank", TalentStat.ArmorPct, 0.06f, 5),
                new TalentDef("w_vigor", "Ashen Vigor", "+5% Max HP per rank", TalentStat.HPPct, 0.05f, 5),
                new TalentDef("w_brute", "Brutality", "+3 Attack attribute per rank", TalentStat.Attribute, 3f, 5),
                new TalentDef("w_bulwark", "Bulwark", "Ash Barrier shield +5% Max HP per rank", TalentStat.BarrierPct, 0.05f, 3, 5),
                new TalentDef("w_warlord", "Warlord", "-5% skill cooldowns per rank", TalentStat.CooldownReduction, 0.05f, 3, 8),
                new TalentDef("w_heart", "Ember Heart", "+1 Ember regeneration per second per rank", TalentStat.EmberRegen, 1f, 3, 10),
            }
        };

        public static readonly ClassDef Weaver = new ClassDef
        {
            id = "weaver", name = "Flame-Weaver", role = "Base (Mage)", sprite = "wizzard_m", weapon = "weapon_red_magic_staff",
            hp = 130, hpG = 18, ember = 180, atk = 28, atkG = 5.2f, armor = 20, armorG = 4, speed = 4.5f,
            signature = "Ignite", signatureDesc = "Spells apply stacking burn (4% ATK/s for 4s).",
            lore = "Masters of Ember manipulation who channel raw arcana into massive area-of-effect spells.",
            makeSkills = () => new Skill[] { new Firebolt(), new Fireball(), new FlameNova(), new RicochetEmber(), new LockedHybrid() },
            talents = new[]
            {
                new TalentDef("f_kindle", "Kindling", "+3 Attack attribute per rank", TalentStat.Attribute, 3f, 5),
                new TalentDef("f_pyro", "Pyromancy", "+5% damage per rank", TalentStat.DamagePct, 0.05f, 5),
                new TalentDef("f_focus", "Searing Focus", "+3% Critical Chance per rank", TalentStat.CritChance, 0.03f, 5),
                new TalentDef("f_wild", "Wildfire", "+15% Ignite damage per rank", TalentStat.IgnitePct, 0.15f, 3, 5),
                new TalentDef("f_flow", "Arcane Flow", "-5% skill cooldowns per rank", TalentStat.CooldownReduction, 0.05f, 3, 8),
                new TalentDef("f_well", "Ember Well", "+15 Max Ember per rank", TalentStat.MaxEmber, 15f, 3, 10),
            }
        };

        public static readonly ClassDef Stalker = new ClassDef
        {
            id = "stalker", name = "Shadow-Stalker", role = "Base (Rogue)", sprite = "elf_m", weapon = "weapon_knife",
            hp = 150, hpG = 22, ember = 120, atk = 24, atkG = 4.5f, armor = 30, armorG = 6, speed = 5.4f,
            signature = "Backstab", signatureDesc = "+25% Crit Chance when striking from behind.",
            lore = "Lethal opportunists who exploit environmental chaos to land precise critical strikes.",
            playableInMVP = false
        };

        public static readonly ClassDef Hellblade = new ClassDef
        {
            id = "hellblade", name = "Hellblade", role = "Hybrid (Warden + Weaver)", sprite = "knight_f", weapon = "weapon_lavish_sword",
            hp = 190, hpG = 29, ember = 140, atk = 24, atkG = 4.2f, armor = 45, armorG = 9, speed = 4.5f,
            hybrid = true, parentA = "warden", parentB = "weaver", tint = new Color(1f, 0.82f, 0.75f),
            signature = "Molten Cleave", signatureDesc = "Melee attacks trigger fiery AoE shockwaves.",
            lore = "A melee spell-blade who fuses the Warden's steel with the Weaver's ember.",
            makeSkills = () => new Skill[] { new MoltenCleave(), new InfernalSlam(), new BlazingDash(), new EmberBolts(), new HellfireEruption() },
            talents = new[]
            {
                new TalentDef("h_temper", "Tempered Soul", "+5% Max HP per rank", TalentStat.HPPct, 0.05f, 5),
                new TalentDef("h_brand", "Ember Brand", "+3 Attack attribute per rank", TalentStat.Attribute, 3f, 5),
                new TalentDef("h_molten", "Molten Core", "+5% damage per rank", TalentStat.DamagePct, 0.05f, 5),
                new TalentDef("h_scorch", "Scorchmark", "+15% Ignite damage per rank", TalentStat.IgnitePct, 0.15f, 3, 15),
                new TalentDef("h_fury", "Infernal Fury", "-5% skill cooldowns per rank", TalentStat.CooldownReduction, 0.05f, 3, 15),
                new TalentDef("h_plate", "Cinder Plate", "+6% Armor per rank", TalentStat.ArmorPct, 0.06f, 5, 15),
            }
        };

        public static readonly ClassDef DuskReaver = new ClassDef
        {
            id = "duskreaver", name = "Dusk-Reaver", role = "Hybrid (Warden + Stalker)", sprite = "lizard_m",
            hp = 195, hpG = 30, ember = 110, atk = 22, atkG = 4f, armor = 48, armorG = 9, speed = 4.9f, hybrid = true,
            signature = "Blood Counter", signatureDesc = "Parrying attacks triggers an instant bleed dash.", playableInMVP = false
        };

        public static readonly ClassDef PyrePhantom = new ClassDef
        {
            id = "pyrephantom", name = "Pyre-Phantom", role = "Hybrid (Weaver + Stalker)", sprite = "elf_f",
            hp = 140, hpG = 20, ember = 150, atk = 27, atkG = 5f, armor = 25, armorG = 5, speed = 5.2f, hybrid = true,
            signature = "Flashfire Clone", signatureDesc = "Dodge-roll leaves an exploding ember decoy.", playableInMVP = false
        };

        public static readonly List<ClassDef> AllClasses = new List<ClassDef> { Warden, Weaver, Stalker, Hellblade, DuskReaver, PyrePhantom };

        public static ClassDef Get(string id)
        {
            foreach (var c in AllClasses) if (c.id == id) return c;
            return Warden;
        }

        /// <summary>Soul-Binding result for a base class + secondary soul.</summary>
        public static ClassDef HybridOf(string a, string b)
        {
            if ((a == "warden" && b == "weaver") || (a == "weaver" && b == "warden")) return Hellblade;
            if ((a == "warden" && b == "stalker") || (a == "stalker" && b == "warden")) return DuskReaver;
            if ((a == "weaver" && b == "stalker") || (a == "stalker" && b == "weaver")) return PyrePhantom;
            return null;
        }
    }
}
