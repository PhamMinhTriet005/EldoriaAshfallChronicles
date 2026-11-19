using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    [System.Serializable]
    public class KeyBindingEntry
    {
        public GameAction action;
        public int code;
    }

    /// <summary>Player options (GDD 2.2 / 6.6): rebinds, sensitivity, deadzone, camera smoothing, audio mix, clutter, chat filter.</summary>
    [System.Serializable]
    public class GameSettings
    {
        public List<KeyBindingEntry> bindings = new List<KeyBindingEntry>();
        public float aimSensitivity = 1f;     // 0.1x – 3.0x
        public float deadzone = 0.15f;        // 5% – 25%
        public float cameraSmoothing = 0.6f;  // 0 = rigid, 1 = very smooth
        public float master = 0.8f, bgm = 0.6f, sfx = 0.8f, bossAlerts = 1f;
        public float allySpellOpacity = 1f;   // 25% – 100%
        public bool profanityFilter = true;
        public bool screenShake = true;
        public bool damageNumbers = true;
        public List<string> mutedPlayers = new List<string>();

        public int GetBinding(GameAction a)
        {
            foreach (var b in bindings) if (b.action == a) return b.code;
            var d = InputMap.DefaultBindings();
            int code = d[a];
            bindings.Add(new KeyBindingEntry { action = a, code = code });
            return code;
        }

        /// <summary>Rebinds an action. Returns the action that previously used this key (it gets swapped), or null.</summary>
        public GameAction? SetBinding(GameAction a, int code)
        {
            GameAction? conflict = null;
            int old = GetBinding(a);
            foreach (var b in bindings)
            {
                if (b.action != a && b.code == code)
                {
                    conflict = b.action;
                    b.code = old; // swap to resolve the conflict automatically
                }
            }
            foreach (var b in bindings) if (b.action == a) b.code = code;
            return conflict;
        }

        public void ResetBindings()
        {
            bindings.Clear();
            foreach (var kv in InputMap.DefaultBindings()) bindings.Add(new KeyBindingEntry { action = kv.Key, code = kv.Value });
        }

        const string Key = "eldoria_settings_v1";
        public static GameSettings Load()
        {
            var json = PlayerPrefs.GetString(Key, "");
            GameSettings s = null;
            if (!string.IsNullOrEmpty(json)) { try { s = JsonUtility.FromJson<GameSettings>(json); } catch { s = null; } }
            if (s == null) { s = new GameSettings(); s.ResetBindings(); }
            return s;
        }
        public void Save() { PlayerPrefs.SetString(Key, JsonUtility.ToJson(this)); PlayerPrefs.Save(); }
    }

    /// <summary>Account-bound, permanent across seasons (GDD 3.3 Legacy System).</summary>
    [System.Serializable]
    public class AccountData
    {
        public string accountName = "";
        public string realm = "Cinderfall-01";
        public int season = 1;
        public long seasonStartTicks;
        public int emberSparks;
        public List<string> legacyNodes = new List<string>();
        public List<string> titles = new List<string>();
        public string activeTitle = "";
        public List<string> cosmetics = new List<string>();
        public string activeCosmetic = "";
        public long regionalBuffUntilTicks;
        public Faction regionalBuffFaction;
        public int totalAshfalls;

        public const int SeasonLengthDays = 100; // ~3–4 months

        public bool HasNode(string id) { return legacyNodes.Contains(id); }

        public System.DateTime SeasonEnd
        {
            get
            {
                if (seasonStartTicks == 0) seasonStartTicks = System.DateTime.UtcNow.Ticks;
                return new System.DateTime(seasonStartTicks, System.DateTimeKind.Utc).AddDays(SeasonLengthDays);
            }
        }

        public bool RegionalBuffActive(Faction f)
        {
            return regionalBuffFaction == f && System.DateTime.UtcNow.Ticks < regionalBuffUntilTicks;
        }

        const string KeyName = "eldoria_account_v1";
        public static AccountData Load()
        {
            var json = PlayerPrefs.GetString(KeyName, "");
            AccountData a = null;
            if (!string.IsNullOrEmpty(json)) { try { a = JsonUtility.FromJson<AccountData>(json); } catch { a = null; } }
            if (a == null) a = new AccountData();
            if (a.seasonStartTicks == 0) a.seasonStartTicks = System.DateTime.UtcNow.Ticks;
            return a;
        }
        public void Save() { PlayerPrefs.SetString(KeyName, JsonUtility.ToJson(this)); PlayerPrefs.Save(); }
    }

    [System.Serializable]
    public class TalentRank
    {
        public string id;
        public int rank;
    }

    /// <summary>Seasonal character: wiped by The Great Ashfall.</summary>
    [System.Serializable]
    public class CharacterData
    {
        public string name = "Wanderer";
        public string baseClass = "warden";
        public string classId = "warden";
        public string secondSoul = "";
        public Faction faction = Faction.AshesOrder;
        public int xp;
        public int ashShards;
        public int unstableEmber;     // banked
        public int carriedEmber;      // unbanked (dropped 20% on death in contested zones)
        public int potions = 3;
        public int corruptionTier;
        public int highestTierCleared = -1;
        public List<Item> inventory = new List<Item>();
        public Item weapon, armor, amulet;
        public List<TalentRank> talents = new List<TalentRank>();
        // seasonal achievement counters -> Ember Sparks at season end
        public int bossKills, worldBossKills, pvpKills, dungeonClears, emberEarned;
        public bool exists;

        public int Level { get { return CombatMath.LevelFromXP(xp); } }

        public bool IsHybrid { get { return !string.IsNullOrEmpty(secondSoul); } }

        public int TalentRankOf(string id)
        {
            foreach (var t in talents) if (t.id == id) return t.rank;
            return 0;
        }

        public int TalentPointsSpent()
        {
            int s = 0; foreach (var t in talents) s += t.rank; return s;
        }

        public void AddTalent(string id)
        {
            foreach (var t in talents) if (t.id == id) { t.rank++; return; }
            talents.Add(new TalentRank { id = id, rank = 1 });
        }

        public int InventoryCapacity(AccountData acc)
        {
            return 30 + (acc != null && acc.HasNode("stash_tab") ? 10 : 0);
        }

        const string KeyName = "eldoria_character_v1";
        public static CharacterData Load()
        {
            var json = PlayerPrefs.GetString(KeyName, "");
            CharacterData c = null;
            if (!string.IsNullOrEmpty(json)) { try { c = JsonUtility.FromJson<CharacterData>(json); } catch { c = null; } }
            if (c == null) c = new CharacterData();
            if (c.weapon != null && string.IsNullOrEmpty(c.weapon.baseName)) c.weapon = null;
            if (c.armor != null && string.IsNullOrEmpty(c.armor.baseName)) c.armor = null;
            if (c.amulet != null && string.IsNullOrEmpty(c.amulet.baseName)) c.amulet = null;
            return c;
        }
        public void Save() { PlayerPrefs.SetString(KeyName, JsonUtility.ToJson(this)); PlayerPrefs.Save(); }
        public static void Delete() { PlayerPrefs.DeleteKey(KeyName); PlayerPrefs.Save(); }
    }
}
