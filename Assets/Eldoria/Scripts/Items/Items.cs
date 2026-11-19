using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    public enum Rarity { Common, Magic, Rare, EmberForged }
    public enum ItemSlot { Weapon, Armor, Amulet }
    public enum AffixStat { FireDamage, DamagePct, Armor, HP, AttackSpeed, CritChance, CritDamage, Attribute, MoveSpeed, EmberOnHit }

    [System.Serializable]
    public class Affix
    {
        public string name;
        public AffixStat stat;
        public float value;
        public bool prefix;

        public string Describe()
        {
            switch (stat)
            {
                case AffixStat.FireDamage: return "+" + Mathf.RoundToInt(value) + " Fire Damage";
                case AffixStat.DamagePct: return "+" + Mathf.RoundToInt(value * 100) + "% Damage";
                case AffixStat.Armor: return "+" + Mathf.RoundToInt(value) + " Armor";
                case AffixStat.HP: return "+" + Mathf.RoundToInt(value) + " Max HP";
                case AffixStat.AttackSpeed: return "+" + Mathf.RoundToInt(value * 100) + "% Attack Speed";
                case AffixStat.CritChance: return "+" + Mathf.RoundToInt(value * 100) + "% Critical Chance";
                case AffixStat.CritDamage: return "+" + Mathf.RoundToInt(value * 100) + "% Critical Damage";
                case AffixStat.Attribute: return "+" + Mathf.RoundToInt(value) + " Attack Attribute";
                case AffixStat.MoveSpeed: return "+" + Mathf.RoundToInt(value * 100) + "% Movement Speed";
                case AffixStat.EmberOnHit: return "+" + value.ToString("0.#") + " Ember per Hit";
            }
            return stat.ToString();
        }
    }

    [System.Serializable]
    public class Item
    {
        public string uid;
        public string baseName;
        public ItemSlot slot;
        public Rarity rarity;
        public string icon;
        public int itemLevel = 1;
        public float minDmg, maxDmg, attackSpeed = 1.2f;
        public float baseArmor, baseHP, baseCrit, baseFirePct;
        public string baseNote = "";
        public List<Affix> affixes = new List<Affix>();
        public string uniqueId = "";
        public string uniqueText = "";
        public bool identified = true;

        public string DisplayName
        {
            get
            {
                if (!identified) return "Unidentified " + baseName;
                if (rarity == Rarity.Magic)
                {
                    string pre = "", suf = "";
                    foreach (var a in affixes) { if (a.prefix) pre = a.name + " "; else suf = " " + a.name; }
                    return pre + baseName + suf;
                }
                return baseName;
            }
        }

        public Color RarityColor { get { return ItemDB.RarityColor(rarity); } }

        public string Tooltip()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("<b><color=" + Pal.Tag(RarityColor) + ">" + DisplayName + "</color></b>");
            sb.AppendLine("<color=#A8A9B4>" + ItemDB.RarityName(rarity) + " " + slot + "  ·  iLvl " + itemLevel + "</color>");
            if (slot == ItemSlot.Weapon) sb.AppendLine(Mathf.RoundToInt(minDmg) + "–" + Mathf.RoundToInt(maxDmg) + " Damage, " + attackSpeed.ToString("0.0#") + " hits/s");
            if (baseArmor > 0) sb.AppendLine("+" + Mathf.RoundToInt(baseArmor) + " Armor");
            if (baseHP > 0) sb.AppendLine("+" + Mathf.RoundToInt(baseHP) + " Max HP");
            if (baseCrit > 0) sb.AppendLine("+" + Mathf.RoundToInt(baseCrit * 100) + "% Critical Chance");
            if (baseFirePct > 0) sb.AppendLine("+" + Mathf.RoundToInt(baseFirePct * 100) + "% Fire Damage");
            if (!string.IsNullOrEmpty(baseNote)) sb.AppendLine("<color=#A8A9B4>" + baseNote + "</color>");
            if (!identified)
            {
                sb.AppendLine("<color=#D91E36>Unidentified — affixes hidden. Identify at the Ember Forge.</color>");
            }
            else
            {
                foreach (var a in affixes)
                    sb.AppendLine("<color=" + (a.prefix ? "#9FD8FF" : "#C8F7C5") + ">" + (a.prefix ? "[Prefix] " : "[Suffix] ") + a.Describe() + "</color>");
                if (!string.IsNullOrEmpty(uniqueText)) sb.AppendLine("<color=#FF6B1A>Unique: " + uniqueText + "</color>");
            }
            return sb.ToString().TrimEnd();
        }

        public int SalvageShards()
        {
            switch (rarity)
            {
                case Rarity.Common: return 3 + itemLevel / 3;
                case Rarity.Magic: return 7 + itemLevel / 2;
                case Rarity.Rare: return 18 + itemLevel;
                default: return 45 + itemLevel * 2;
            }
        }

        public int SalvageEmber()
        {
            return rarity == Rarity.Rare ? 1 : rarity == Rarity.EmberForged ? 6 : 0;
        }
    }

    class BaseItem
    {
        public string name, icon, note;
        public ItemSlot slot;
        public float min, max, aspd, armor, hp, crit, firePct;
        public bool legendaryOnly;
        public string unique, uniqueText;
        public Rarity minRarity = Rarity.Common;
    }

    class AffixDef
    {
        public string name;
        public AffixStat stat;
        public float min, max;     // values at item level 1
        public float perLevel;     // scaling per item level
        public bool prefix;
        public ItemSlot[] slots;
    }

    /// <summary>Procedural Prefix/Suffix loot generator across four rarity tiers (GDD 3.3, Table 4.3).</summary>
    public static class ItemDB
    {
        static readonly List<BaseItem> bases = new List<BaseItem>
        {
            new BaseItem { name = "Ashen Iron Blade", icon = "weapon_regular_sword", slot = ItemSlot.Weapon, min = 14, max = 18, aspd = 1.3f },
            new BaseItem { name = "Rusted Crypt Sword", icon = "weapon_rusty_sword", slot = ItemSlot.Weapon, min = 11, max = 16, aspd = 1.35f },
            new BaseItem { name = "Warden's Mace", icon = "weapon_mace", slot = ItemSlot.Weapon, min = 17, max = 23, aspd = 1.1f },
            new BaseItem { name = "Spiked Cinder Baton", icon = "weapon_baton_with_spikes", slot = ItemSlot.Weapon, min = 16, max = 21, aspd = 1.15f },
            new BaseItem { name = "Ashwood Staff", icon = "weapon_green_magic_staff", slot = ItemSlot.Weapon, min = 15, max = 20, aspd = 1.2f, firePct = 0.08f },
            new BaseItem { name = "Ember Katana", icon = "weapon_katana", slot = ItemSlot.Weapon, min = 13, max = 19, aspd = 1.45f, crit = 0.05f },
            new BaseItem { name = "Cinderforged Greatsword", icon = "weapon_anime_sword", slot = ItemSlot.Weapon, min = 32, max = 40, aspd = 1.0f, note = "High Poise damage.", minRarity = Rarity.Rare },
            new BaseItem { name = "Staff of the Eternal Pyre", icon = "weapon_red_magic_staff", slot = ItemSlot.Weapon, min = 26, max = 34, aspd = 1.15f, firePct = 0.20f, legendaryOnly = true, unique = "eternal_pyre", uniqueText = "Fireballs split into 3 projectiles on impact." },
            new BaseItem { name = "Twin Fangs of Dusk", icon = "weapon_knife", slot = ItemSlot.Weapon, min = 18, max = 24, aspd = 1.6f, crit = 0.15f, legendaryOnly = true, unique = "twin_fangs", uniqueText = "Backstabs refund 50% of Dodge cooldown." },
            new BaseItem { name = "Emberheart Cleaver", icon = "weapon_cleaver", slot = ItemSlot.Weapon, min = 24, max = 32, aspd = 1.2f, legendaryOnly = true, unique = "cleave_pull", uniqueText = "Molten Cleave now pulls enemies inward." },

            new BaseItem { name = "Ashen Chainmail", icon = "armor", slot = ItemSlot.Armor, armor = 35, hp = 20 },
            new BaseItem { name = "Weaver's Cinder Robe", icon = "armor", slot = ItemSlot.Armor, armor = 15, hp = 35, firePct = 0.05f },
            new BaseItem { name = "Cryptguard Plate", icon = "armor", slot = ItemSlot.Armor, armor = 60, hp = 10 },
            new BaseItem { name = "Aegis of the First Ashfall", icon = "armor", slot = ItemSlot.Armor, armor = 120, hp = 80, legendaryOnly = true, unique = "aegis", uniqueText = "Hits exceeding 25% Max HP trigger a knockback nova." },

            new BaseItem { name = "Ember Charm", icon = "amulet", slot = ItemSlot.Amulet, hp = 15 },
            new BaseItem { name = "Ashbound Talisman", icon = "amulet", slot = ItemSlot.Amulet, crit = 0.03f },
        };

        static readonly List<AffixDef> affixPool = new List<AffixDef>
        {
            // Prefixes
            new AffixDef { name = "Blazing", stat = AffixStat.FireDamage, min = 8, max = 15, perLevel = 0.8f, prefix = true, slots = new[] { ItemSlot.Weapon, ItemSlot.Amulet } },
            new AffixDef { name = "Savage", stat = AffixStat.DamagePct, min = 0.06f, max = 0.12f, perLevel = 0.004f, prefix = true, slots = new[] { ItemSlot.Weapon, ItemSlot.Amulet } },
            new AffixDef { name = "Tempered", stat = AffixStat.Armor, min = 12, max = 25, perLevel = 2.5f, prefix = true, slots = new[] { ItemSlot.Armor, ItemSlot.Amulet } },
            new AffixDef { name = "Vital", stat = AffixStat.HP, min = 15, max = 30, perLevel = 3f, prefix = true, slots = new[] { ItemSlot.Armor, ItemSlot.Amulet, ItemSlot.Weapon } },
            new AffixDef { name = "Ashen", stat = AffixStat.Attribute, min = 3, max = 7, perLevel = 0.5f, prefix = true, slots = new[] { ItemSlot.Weapon, ItemSlot.Armor, ItemSlot.Amulet } },
            // Suffixes
            new AffixDef { name = "of the Lynx", stat = AffixStat.AttackSpeed, min = 0.05f, max = 0.10f, perLevel = 0.002f, prefix = false, slots = new[] { ItemSlot.Weapon, ItemSlot.Amulet } },
            new AffixDef { name = "of Precision", stat = AffixStat.CritChance, min = 0.03f, max = 0.06f, perLevel = 0.001f, prefix = false, slots = new[] { ItemSlot.Weapon, ItemSlot.Amulet } },
            new AffixDef { name = "of Ruin", stat = AffixStat.CritDamage, min = 0.12f, max = 0.25f, perLevel = 0.006f, prefix = false, slots = new[] { ItemSlot.Weapon, ItemSlot.Amulet } },
            new AffixDef { name = "of Haste", stat = AffixStat.MoveSpeed, min = 0.04f, max = 0.08f, perLevel = 0.001f, prefix = false, slots = new[] { ItemSlot.Armor, ItemSlot.Amulet } },
            new AffixDef { name = "of Embers", stat = AffixStat.EmberOnHit, min = 1f, max = 2f, perLevel = 0.05f, prefix = false, slots = new[] { ItemSlot.Weapon, ItemSlot.Amulet } },
            new AffixDef { name = "of the Bastion", stat = AffixStat.Armor, min = 10, max = 20, perLevel = 2f, prefix = false, slots = new[] { ItemSlot.Armor } },
        };

        static readonly string[] forgedUniques = { "eternal_pyre", "aegis", "cleave_pull", "twin_fangs" };

        public static Color RarityColor(Rarity r)
        {
            switch (r)
            {
                case Rarity.Magic: return Pal.Magic;
                case Rarity.Rare: return Pal.Gold;
                case Rarity.EmberForged: return Pal.Ember;
            }
            return Pal.Common;
        }

        public static string RarityName(Rarity r)
        {
            switch (r)
            {
                case Rarity.Magic: return "Magic";
                case Rarity.Rare: return "Rare";
                case Rarity.EmberForged: return "Ember-Forged";
            }
            return "Common";
        }

        public static Sprite Icon(Item it)
        {
            if (it == null) return null;
            if (it.icon == "armor") return Art.ShieldIcon;
            if (it.icon == "amulet") return Art.AmuletIcon;
            return Art.Get(it.icon) ?? Art.Square;
        }

        /// <summary>Rarity roll: Common 55 / Magic 30 / Rare 12 / Ember-Forged 3, modified by luck.</summary>
        public static Rarity RollRarity(float luck)
        {
            float r = Random.value * 100f;
            float leg = 3f * luck, rare = 12f * luck, magic = 30f;
            if (r < leg) return Rarity.EmberForged;
            if (r < leg + rare) return Rarity.Rare;
            if (r < leg + rare + magic) return Rarity.Magic;
            return Rarity.Common;
        }

        public static Item Generate(int itemLevel, float luck = 1f, Rarity? forced = null)
        {
            Rarity rar = forced.HasValue ? forced.Value : RollRarity(luck);
            List<BaseItem> candidates;
            if (rar == Rarity.EmberForged && Random.value < 0.75f)
                candidates = bases.FindAll(b => b.legendaryOnly);
            else
                candidates = bases.FindAll(b => !b.legendaryOnly && (int)rar >= (int)b.minRarity);
            if (candidates.Count == 0) candidates = bases.FindAll(b => !b.legendaryOnly);
            var bi = candidates[Random.Range(0, candidates.Count)];
            return Build(bi, rar, itemLevel);
        }

        static Item Build(BaseItem bi, Rarity rar, int itemLevel)
        {
            float lvlScale = 1f + 0.06f * (itemLevel - 1);
            var it = new Item
            {
                uid = System.Guid.NewGuid().ToString("N").Substring(0, 10),
                baseName = bi.name,
                slot = bi.slot,
                rarity = rar,
                icon = bi.icon,
                itemLevel = itemLevel,
                minDmg = bi.min * lvlScale,
                maxDmg = bi.max * lvlScale,
                attackSpeed = bi.aspd > 0 ? bi.aspd : 1.2f,
                baseArmor = bi.armor * lvlScale,
                baseHP = bi.hp * lvlScale,
                baseCrit = bi.crit,
                baseFirePct = bi.firePct,
                baseNote = bi.note ?? "",
                uniqueId = bi.unique ?? "",
                uniqueText = bi.uniqueText ?? "",
            };
            RollAffixes(it);
            if (rar == Rarity.EmberForged && string.IsNullOrEmpty(it.uniqueId)) AddRandomUnique(it);
            // Rare and Ember-Forged drops arrive unidentified (GDD 6.4.2)
            it.identified = rar < Rarity.Rare;
            return it;
        }

        /// <summary>Common: 0 affixes. Magic: 1 Prefix + 1 Suffix. Rare / Ember-Forged: 2 Prefixes + 2 Suffixes.</summary>
        public static void RollAffixes(Item it)
        {
            it.affixes.Clear();
            int pre = 0, suf = 0;
            if (it.rarity == Rarity.Magic) { pre = 1; suf = 1; }
            else if (it.rarity >= Rarity.Rare) { pre = 2; suf = 2; }
            AddAffixes(it, true, pre);
            AddAffixes(it, false, suf);
        }

        static void AddAffixes(Item it, bool prefix, int count)
        {
            var pool = affixPool.FindAll(a => a.prefix == prefix && System.Array.IndexOf(a.slots, it.slot) >= 0);
            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                var d = pool[Random.Range(0, pool.Count)];
                pool.Remove(d);
                float v = Random.Range(d.min, d.max) + d.perLevel * (it.itemLevel - 1);
                it.affixes.Add(new Affix { name = d.name, stat = d.stat, value = v, prefix = prefix });
            }
        }

        static void AddRandomUnique(Item it)
        {
            var u = forgedUniques[Random.Range(0, forgedUniques.Length)];
            foreach (var b in bases)
            {
                if (b.unique == u) { it.uniqueId = b.unique; it.uniqueText = b.uniqueText; return; }
            }
        }

        /// <summary>Ember Forge: upgrade a Rare item to Ember-Forged (keeps affixes, adds a build-defining unique).</summary>
        public static void ForgeUpgrade(Item it)
        {
            it.rarity = Rarity.EmberForged;
            if (string.IsNullOrEmpty(it.uniqueId)) AddRandomUnique(it);
        }

        public static Item StarterWeapon(string classId)
        {
            BaseItem b = classId == "weaver" ? bases.Find(x => x.name == "Ashwood Staff") : bases.Find(x => x.name == "Ashen Iron Blade");
            var it = Build(b, Rarity.Common, 1);
            it.identified = true;
            return it;
        }

        public static Item StarterArmor()
        {
            var it = Build(bases.Find(x => x.name == "Ashen Chainmail"), Rarity.Common, 1);
            it.identified = true;
            return it;
        }
    }
}
