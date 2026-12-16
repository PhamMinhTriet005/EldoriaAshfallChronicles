using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Eldoria.Core;
using UnityEngine;
#if ELDORIA_UGS_MULTIPLAYER
using Unity.Services.Authentication;
using Unity.Services.Core;
#endif
#if ELDORIA_UGS_CLOUDSAVE
using Unity.Services.CloudSave;
using Unity.Services.CloudSave.Models;
#endif

namespace Eldoria.Network
{
    [Serializable]
    public struct SavedAffixData
    {
        public string AffixId;
        public string AffixName;
        public int Kind;
        public int StatType;
        public float Value;
        public float MinRoll;
        public float MaxRoll;
        public bool IsPercentage;
    }

    [Serializable]
    public class SavedGearData
    {
        public string BaseId = string.Empty;
        public int Rarity;
        public int ItemLevel = 1;
        public int EnhancementLevel;
        public bool IsIdentified;
        public float RolledBaseDamage;
        public float RolledAttackSpeed;
        public float RolledBaseArmor;
        public float RolledBaseHP;
        public float RolledBaseFireDamagePercent;
        public float RolledBaseCritChancePercent;
        public float RolledBasePoiseBonusPercent;
        public int UniqueModifier;
        public string UniqueDescription = string.Empty;
        public List<SavedAffixData> Prefixes = new List<SavedAffixData>();
        public List<SavedAffixData> Suffixes = new List<SavedAffixData>();
    }

    [Serializable]
    public class SavedEquippedSlot
    {
        public int SlotType;
        public SavedGearData Gear;
    }

    [Serializable]
    public class PlayerSaveProfile
    {
        public int Version = 1;
        public string CharacterId = string.Empty;
        public bool HasSavedCharacter;
        public long SavedAtUtcTicks;
        public string AccountPlayerId = string.Empty;
        public string Username = string.Empty;
        public string DisplayName = "Ashborn";
        public int ClassType = (int)CharacterClassType.AshWarden;
        public int Faction = (int)FactionType.AshesOrder;
        public int Level = 1;
        public int CurrentXp;
        public int AshShards;
        public int UnstableEmber;
        public int EmberSparks;
        public int SeasonNumber = 1;
        public int MoveSpeedPerkRanks;
        public int ExtraStashTabRanks;
        public int LegacyBonusMasteryPoints;
        public int[] SkillTreeRanks = new int[9];
        public List<SavedEquippedSlot> Equipped = new List<SavedEquippedSlot>();
        public List<SavedGearData> Bag = new List<SavedGearData>();
    }

    [Serializable]
    public class AccountRosterProfile
    {
        public int Version = 2;
        public string AccountPlayerId = string.Empty;
        public string Username = string.Empty;
        public string LastSelectedCharacterId = string.Empty;
        public long SavedAtUtcTicks;
        public List<PlayerSaveProfile> Characters = new List<PlayerSaveProfile>();
    }

    /// <summary>
    /// Persists player progression (up to 3 characters per account: class, level, XP, currencies,
    /// equipped gear, bag, legacy perks) to Unity Cloud Save keyed by authenticated PlayerId,
    /// with automatic v1->v2 migration and local JSON backup.
    /// </summary>
    public static class AccountSaveRepository
    {
        public const int MaxCharacterSlots = 3;
        public const string CloudSaveProfileKey = "eldoria_player_profile_v1";
        public const string CloudSaveRosterKey = "eldoria_account_roster_v2";

        public static AccountRosterProfile ActiveRoster { get; private set; }
        public static IReadOnlyList<PlayerSaveProfile> Characters => ActiveRoster != null && ActiveRoster.Characters != null
            ? (IReadOnlyList<PlayerSaveProfile>)ActiveRoster.Characters
            : Array.Empty<PlayerSaveProfile>();
        public static int SelectedCharacterIndex { get; private set; } = -1;
        public static PlayerSaveProfile ActiveProfile { get; private set; }
        public static bool IsProfileLoaded { get; private set; }
        public static bool HasSavedCharacter => ActiveProfile != null && ActiveProfile.HasSavedCharacter;
        public static string LastSaveStatus { get; private set; } = string.Empty;
        public static string OverrideLocalSaveDirectoryForTests { get; set; }

        public static event Action<PlayerSaveProfile> ActiveProfileChanged;
        public static event Action<AccountRosterProfile> RosterChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveRoster = null;
            SelectedCharacterIndex = -1;
            ActiveProfile = null;
            IsProfileLoaded = false;
            LastSaveStatus = string.Empty;
            OverrideLocalSaveDirectoryForTests = null;
            ActiveProfileChanged = null;
            RosterChanged = null;
        }

        public static void SetActiveProfile(PlayerSaveProfile profile, bool markLoaded = true)
        {
            ActiveProfile = profile;
            IsProfileLoaded = markLoaded && profile != null;
            ActiveProfileChanged?.Invoke(ActiveProfile);
        }

        public static void SetActiveRosterForTests(AccountRosterProfile roster, int selectIndex = 0)
        {
            ActiveRoster = roster;
            if (ActiveRoster != null)
            {
                NormalizeRoster(ActiveRoster, ActiveRoster.AccountPlayerId, ActiveRoster.Username);
                if (ActiveRoster.Characters.Count > 0)
                {
                    int idx = Mathf.Clamp(selectIndex, 0, ActiveRoster.Characters.Count - 1);
                    SelectCharacter(idx);
                    IsProfileLoaded = true;
                    return;
                }
            }
            SelectedCharacterIndex = -1;
            IsProfileLoaded = roster != null;
            SetActiveProfile(null, markLoaded: roster != null);
            RosterChanged?.Invoke(ActiveRoster);
        }

        public static void ClearActiveProfile()
        {
            ActiveRoster = null;
            SelectedCharacterIndex = -1;
            ActiveProfile = null;
            IsProfileLoaded = false;
            LastSaveStatus = string.Empty;
            ActiveProfileChanged?.Invoke(null);
            RosterChanged?.Invoke(null);
        }

        public static bool SelectCharacter(int index)
        {
            if (ActiveRoster == null || ActiveRoster.Characters == null || index < 0 || index >= ActiveRoster.Characters.Count)
                return false;

            SelectedCharacterIndex = index;
            PlayerSaveProfile chosen = ActiveRoster.Characters[index];
            ActiveRoster.LastSelectedCharacterId = chosen.CharacterId;
            SetActiveProfile(chosen, markLoaded: true);
            RosterChanged?.Invoke(ActiveRoster);
            return true;
        }

        public static async Task<PlayerSaveProfile> CreateCharacterAsync(string displayName, CharacterClassType classType, FactionType faction)
        {
            if (ActiveRoster == null)
            {
                ActiveRoster = new AccountRosterProfile
                {
                    AccountPlayerId = "offline_local",
                    Username = "Ashborn"
                };
            }

            ActiveRoster.Characters ??= new List<PlayerSaveProfile>();
            if (ActiveRoster.Characters.Count >= MaxCharacterSlots)
            {
                LastSaveStatus = $"Maximum {MaxCharacterSlots} characters reached.";
                return null;
            }

            PlayerSaveProfile created = CreateProfileForClass(
                ActiveRoster.AccountPlayerId,
                ActiveRoster.Username,
                displayName,
                classType,
                faction);

            ActiveRoster.Characters.Add(created);
            SelectedCharacterIndex = ActiveRoster.Characters.Count - 1;
            ActiveRoster.LastSelectedCharacterId = created.CharacterId;
            SetActiveProfile(created, markLoaded: true);
            RosterChanged?.Invoke(ActiveRoster);

            await SaveRosterAsync(ActiveRoster);
            return created;
        }

        public static async Task<bool> DeleteCharacterAsync(int index)
        {
            if (ActiveRoster == null || ActiveRoster.Characters == null || index < 0 || index >= ActiveRoster.Characters.Count)
                return false;

            ActiveRoster.Characters.RemoveAt(index);
            if (ActiveRoster.Characters.Count > 0)
            {
                int nextIdx = Mathf.Clamp(index, 0, ActiveRoster.Characters.Count - 1);
                SelectedCharacterIndex = nextIdx;
                PlayerSaveProfile next = ActiveRoster.Characters[nextIdx];
                ActiveRoster.LastSelectedCharacterId = next.CharacterId;
                SetActiveProfile(next, markLoaded: true);
            }
            else
            {
                SelectedCharacterIndex = -1;
                ActiveRoster.LastSelectedCharacterId = string.Empty;
                SetActiveProfile(null, markLoaded: true);
            }

            RosterChanged?.Invoke(ActiveRoster);
            await SaveRosterAsync(ActiveRoster);
            return true;
        }

        public static PlayerSaveProfile CreateProfileForClass(
            string accountPlayerId,
            string username,
            string displayName,
            CharacterClassType classType,
            FactionType faction)
        {
            string cleanName = string.IsNullOrWhiteSpace(displayName)
                ? (string.IsNullOrWhiteSpace(username) ? "Ashborn" : username.Trim())
                : displayName.Trim();

            return new PlayerSaveProfile
            {
                Version = 2,
                CharacterId = Guid.NewGuid().ToString("N"),
                HasSavedCharacter = true,
                SavedAtUtcTicks = DateTime.UtcNow.Ticks,
                AccountPlayerId = string.IsNullOrWhiteSpace(accountPlayerId) ? "offline_local" : accountPlayerId.Trim(),
                Username = string.IsNullOrWhiteSpace(username) ? cleanName : username.Trim(),
                DisplayName = cleanName,
                ClassType = (int)classType,
                Faction = (int)faction,
                Level = classType == CharacterClassType.Hellblade ? 15 : 1,
                CurrentXp = 0,
                SeasonNumber = 1
            };
        }

        public static async Task<PlayerSaveProfile> LoadForAccountAsync(string playerId, string username)
        {
            string resolvedId = string.IsNullOrWhiteSpace(playerId) ? "offline_local" : playerId.Trim();
            string resolvedName = string.IsNullOrWhiteSpace(username) ? "Ashborn" : username.Trim();

            AccountRosterProfile cloudRoster = null;
            PlayerSaveProfile cloudLegacyV1 = null;
            string cloudFailure = null;

#if ELDORIA_UGS_MULTIPLAYER && ELDORIA_UGS_CLOUDSAVE
            if (UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn)
            {
                try
                {
                    var keys = new HashSet<string> { CloudSaveRosterKey, CloudSaveProfileKey };
                    Dictionary<string, Item> loaded = await CloudSaveService.Instance.Data.Player.LoadAsync(keys);
                    if (loaded != null)
                    {
                        if (loaded.TryGetValue(CloudSaveRosterKey, out Item rosterItem) && rosterItem?.Value != null)
                            cloudRoster = DeserializeRoster(rosterItem.Value.GetAsString());
                        if (loaded.TryGetValue(CloudSaveProfileKey, out Item legacyItem) && legacyItem?.Value != null)
                            cloudLegacyV1 = DeserializeProfile(legacyItem.Value.GetAsString());
                    }
                }
                catch (Exception ex)
                {
                    cloudFailure = ex.Message;
                    Debug.LogWarning($"[AccountSaveRepository] Cloud Save load failed, falling back to local cache: {ex.Message}");
                }
            }
#endif

            AccountRosterProfile localRoster = ReadLocalRosterBackup(resolvedId);
            AccountRosterProfile chosenRoster = SelectNewestRoster(cloudRoster, localRoster);

            PlayerSaveProfile localLegacyV1 = ReadLocalBackup(resolvedId);
            PlayerSaveProfile legacyProfile = SelectNewestProfile(cloudLegacyV1, localLegacyV1);

            bool migratedLegacy = false;
            if ((chosenRoster == null || chosenRoster.Characters == null || chosenRoster.Characters.Count == 0) &&
                legacyProfile != null && legacyProfile.HasSavedCharacter)
            {
                chosenRoster = MigrateLegacyV1ToRoster(resolvedId, resolvedName, legacyProfile);
                migratedLegacy = true;
            }
            else if (chosenRoster == null)
            {
                chosenRoster = new AccountRosterProfile
                {
                    Version = 2,
                    AccountPlayerId = resolvedId,
                    Username = resolvedName,
                    Characters = new List<PlayerSaveProfile>()
                };
            }

            NormalizeRoster(chosenRoster, resolvedId, resolvedName);
            ActiveRoster = chosenRoster;

            PlayerSaveProfile selected = null;
            SelectedCharacterIndex = -1;
            if (chosenRoster.Characters.Count > 0)
            {
                int idx = FindCharacterIndexById(chosenRoster.Characters, chosenRoster.LastSelectedCharacterId);
                if (idx < 0)
                    idx = 0;
                SelectedCharacterIndex = idx;
                selected = chosenRoster.Characters[idx];
                chosenRoster.LastSelectedCharacterId = selected.CharacterId;
            }

            if (migratedLegacy)
            {
                WriteLocalRosterBackup(resolvedId, SerializeRoster(chosenRoster));
                _ = SaveRosterAsync(chosenRoster);
                LastSaveStatus = "Migrated legacy character into Slot 1.";
            }
            else if (selected != null)
            {
                LastSaveStatus = cloudRoster != null
                    ? $"Loaded {chosenRoster.Characters.Count}/{MaxCharacterSlots} heroes from Cloud Save."
                    : $"Loaded {chosenRoster.Characters.Count}/{MaxCharacterSlots} heroes from local backup.";
            }
            else
            {
                LastSaveStatus = string.IsNullOrEmpty(cloudFailure)
                    ? "No characters yet — create your hero (up to 3 slots)."
                    : "No characters yet (local backup mode).";
            }

            SetActiveProfile(selected, markLoaded: true);
            RosterChanged?.Invoke(ActiveRoster);
            return selected;
        }

        public static AccountRosterProfile MigrateLegacyV1ToRoster(string playerId, string username, PlayerSaveProfile legacyProfile)
        {
            var roster = new AccountRosterProfile
            {
                Version = 2,
                AccountPlayerId = playerId,
                Username = username,
                SavedAtUtcTicks = legacyProfile != null && legacyProfile.SavedAtUtcTicks > 0
                    ? legacyProfile.SavedAtUtcTicks
                    : DateTime.UtcNow.Ticks,
                Characters = new List<PlayerSaveProfile>()
            };

            if (legacyProfile != null && legacyProfile.HasSavedCharacter)
            {
                if (string.IsNullOrWhiteSpace(legacyProfile.CharacterId))
                    legacyProfile.CharacterId = Guid.NewGuid().ToString("N");
                legacyProfile.AccountPlayerId = playerId;
                if (string.IsNullOrWhiteSpace(legacyProfile.Username))
                    legacyProfile.Username = username;
                roster.Characters.Add(legacyProfile);
                roster.LastSelectedCharacterId = legacyProfile.CharacterId;
            }

            return roster;
        }

        public static async Task<bool> SaveProfileAsync(PlayerSaveProfile profile)
        {
            if (profile == null)
                return false;

            if (string.IsNullOrWhiteSpace(profile.AccountPlayerId))
                profile.AccountPlayerId = ActiveRoster != null && !string.IsNullOrWhiteSpace(ActiveRoster.AccountPlayerId)
                    ? ActiveRoster.AccountPlayerId
                    : "offline_local";

            if (string.IsNullOrWhiteSpace(profile.CharacterId))
                profile.CharacterId = Guid.NewGuid().ToString("N");

            profile.HasSavedCharacter = true;
            profile.SavedAtUtcTicks = DateTime.UtcNow.Ticks;

            SyncProfileIntoActiveRoster(profile);
            WriteLocalBackup(profile.AccountPlayerId, SerializeProfile(profile));
            SetActiveProfile(profile, markLoaded: true);

            if (ActiveRoster != null)
                return await SaveRosterAsync(ActiveRoster);

#if ELDORIA_UGS_MULTIPLAYER && ELDORIA_UGS_CLOUDSAVE
            if (UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn)
            {
                try
                {
                    var payload = new Dictionary<string, object> { { CloudSaveProfileKey, SerializeProfile(profile) } };
                    await CloudSaveService.Instance.Data.Player.SaveAsync(payload);
                    LastSaveStatus = "Progress saved to Unity Cloud Save.";
                    return true;
                }
                catch (Exception ex)
                {
                    LastSaveStatus = $"Saved locally (Cloud Save error: {ex.Message})";
                    return false;
                }
            }
#endif
            LastSaveStatus = "Progress saved locally.";
            return true;
        }

        public static void SaveProfileSyncLocalOnly(PlayerSaveProfile profile)
        {
            if (profile == null)
                return;

            if (string.IsNullOrWhiteSpace(profile.AccountPlayerId))
                profile.AccountPlayerId = ActiveRoster != null && !string.IsNullOrWhiteSpace(ActiveRoster.AccountPlayerId)
                    ? ActiveRoster.AccountPlayerId
                    : "offline_local";
            if (string.IsNullOrWhiteSpace(profile.CharacterId))
                profile.CharacterId = Guid.NewGuid().ToString("N");

            profile.HasSavedCharacter = true;
            profile.SavedAtUtcTicks = DateTime.UtcNow.Ticks;
            SyncProfileIntoActiveRoster(profile);
            WriteLocalBackup(profile.AccountPlayerId, SerializeProfile(profile));
            if (ActiveRoster != null)
                WriteLocalRosterBackup(ActiveRoster.AccountPlayerId, SerializeRoster(ActiveRoster));
            SetActiveProfile(profile, markLoaded: true);
        }

        public static async Task<bool> SaveRosterAsync(AccountRosterProfile roster)
        {
            if (roster == null)
                return false;

            if (string.IsNullOrWhiteSpace(roster.AccountPlayerId))
                roster.AccountPlayerId = "offline_local";

            roster.SavedAtUtcTicks = DateTime.UtcNow.Ticks;
            string json = SerializeRoster(roster);
            WriteLocalRosterBackup(roster.AccountPlayerId, json);

#if ELDORIA_UGS_MULTIPLAYER && ELDORIA_UGS_CLOUDSAVE
            if (UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn)
            {
                try
                {
                    var payload = new Dictionary<string, object> { { CloudSaveRosterKey, json } };
                    await CloudSaveService.Instance.Data.Player.SaveAsync(payload);
                    LastSaveStatus = "Roster saved to Unity Cloud Save.";
                    return true;
                }
                catch (Exception ex)
                {
                    LastSaveStatus = $"Saved locally (Cloud Save error: {ex.Message})";
                    Debug.LogWarning($"[AccountSaveRepository] Cloud Save failed, kept local backup: {ex.Message}");
                    return false;
                }
            }
#endif
            LastSaveStatus = "Roster saved locally.";
            return true;
        }

        private static void SyncProfileIntoActiveRoster(PlayerSaveProfile profile)
        {
            if (ActiveRoster == null)
                return;

            ActiveRoster.Characters ??= new List<PlayerSaveProfile>();
            int idx = FindCharacterIndexById(ActiveRoster.Characters, profile.CharacterId);
            if (idx >= 0)
            {
                ActiveRoster.Characters[idx] = profile;
                SelectedCharacterIndex = idx;
            }
            else if (ActiveRoster.Characters.Count < MaxCharacterSlots)
            {
                ActiveRoster.Characters.Add(profile);
                SelectedCharacterIndex = ActiveRoster.Characters.Count - 1;
            }
            else if (SelectedCharacterIndex >= 0 && SelectedCharacterIndex < ActiveRoster.Characters.Count)
            {
                ActiveRoster.Characters[SelectedCharacterIndex] = profile;
            }

            ActiveRoster.LastSelectedCharacterId = profile.CharacterId;
            ActiveRoster.SavedAtUtcTicks = profile.SavedAtUtcTicks;
            RosterChanged?.Invoke(ActiveRoster);
        }

        private static void NormalizeRoster(AccountRosterProfile roster, string accountId, string username)
        {
            if (roster == null)
                return;

            roster.Version = 2;
            roster.AccountPlayerId = string.IsNullOrWhiteSpace(accountId) ? roster.AccountPlayerId : accountId;
            if (!string.IsNullOrWhiteSpace(username))
                roster.Username = username;
            roster.Characters ??= new List<PlayerSaveProfile>();

            for (int i = roster.Characters.Count - 1; i >= 0; i--)
            {
                if (roster.Characters[i] == null || !roster.Characters[i].HasSavedCharacter)
                    roster.Characters.RemoveAt(i);
            }

            if (roster.Characters.Count > MaxCharacterSlots)
                roster.Characters.RemoveRange(MaxCharacterSlots, roster.Characters.Count - MaxCharacterSlots);

            for (int i = 0; i < roster.Characters.Count; i++)
            {
                PlayerSaveProfile c = roster.Characters[i];
                if (string.IsNullOrWhiteSpace(c.CharacterId))
                    c.CharacterId = Guid.NewGuid().ToString("N");
                c.AccountPlayerId = roster.AccountPlayerId;
                if (string.IsNullOrWhiteSpace(c.Username))
                    c.Username = roster.Username;
                c.Equipped ??= new List<SavedEquippedSlot>();
                c.Bag ??= new List<SavedGearData>();
            }
        }

        private static int FindCharacterIndexById(List<PlayerSaveProfile> list, string characterId)
        {
            if (list == null || string.IsNullOrWhiteSpace(characterId))
                return -1;

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && string.Equals(list[i].CharacterId, characterId, StringComparison.Ordinal))
                    return i;
            }
            return -1;
        }

        public static string SerializeRoster(AccountRosterProfile roster)
        {
            return roster == null ? string.Empty : JsonUtility.ToJson(roster);
        }

        public static AccountRosterProfile DeserializeRoster(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;
            try
            {
                AccountRosterProfile r = JsonUtility.FromJson<AccountRosterProfile>(json);
                if (r == null)
                    return null;
                r.Characters ??= new List<PlayerSaveProfile>();
                for (int i = 0; i < r.Characters.Count; i++)
                {
                    if (r.Characters[i] == null)
                        continue;
                    r.Characters[i].Equipped ??= new List<SavedEquippedSlot>();
                    r.Characters[i].Bag ??= new List<SavedGearData>();
                }
                return r;
            }
            catch
            {
                return null;
            }
        }

        public static AccountRosterProfile SelectNewestRoster(AccountRosterProfile cloudRoster, AccountRosterProfile localRoster)
        {
            if (cloudRoster != null && localRoster != null)
            {
                int cloudCount = cloudRoster.Characters != null ? cloudRoster.Characters.Count : 0;
                int localCount = localRoster.Characters != null ? localRoster.Characters.Count : 0;
                if ((cloudCount > 0) != (localCount > 0))
                    return cloudCount > 0 ? cloudRoster : localRoster;
                return cloudRoster.SavedAtUtcTicks >= localRoster.SavedAtUtcTicks ? cloudRoster : localRoster;
            }
            return cloudRoster ?? localRoster;
        }

        public static string SerializeProfile(PlayerSaveProfile profile)
        {
            return profile == null ? string.Empty : JsonUtility.ToJson(profile);
        }

        public static PlayerSaveProfile DeserializeProfile(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;
            try
            {
                PlayerSaveProfile p = JsonUtility.FromJson<PlayerSaveProfile>(json);
                if (p == null)
                    return null;
                p.Equipped ??= new List<SavedEquippedSlot>();
                p.Bag ??= new List<SavedGearData>();
                return p;
            }
            catch
            {
                return null;
            }
        }

        public static PlayerSaveProfile SelectNewestProfile(PlayerSaveProfile cloudProfile, PlayerSaveProfile localProfile)
        {
            if (cloudProfile != null && localProfile != null)
            {
                if (cloudProfile.HasSavedCharacter != localProfile.HasSavedCharacter)
                    return cloudProfile.HasSavedCharacter ? cloudProfile : localProfile;
                return cloudProfile.SavedAtUtcTicks >= localProfile.SavedAtUtcTicks ? cloudProfile : localProfile;
            }
            return cloudProfile ?? localProfile;
        }

        public static string GetLocalBackupPath(string accountPlayerId)
        {
            string root = !string.IsNullOrEmpty(OverrideLocalSaveDirectoryForTests)
                ? OverrideLocalSaveDirectoryForTests
                : Path.Combine(Application.persistentDataPath, "EldoriaAccounts");
            string safe = SanitizeFileName(string.IsNullOrWhiteSpace(accountPlayerId) ? "offline_local" : accountPlayerId);
            return Path.Combine(root, safe + ".json");
        }

        public static string GetLocalRosterPath(string accountPlayerId)
        {
            string root = !string.IsNullOrEmpty(OverrideLocalSaveDirectoryForTests)
                ? OverrideLocalSaveDirectoryForTests
                : Path.Combine(Application.persistentDataPath, "EldoriaAccounts");
            string safe = SanitizeFileName(string.IsNullOrWhiteSpace(accountPlayerId) ? "offline_local" : accountPlayerId);
            return Path.Combine(root, safe + "_roster_v2.json");
        }

        private static void WriteLocalBackup(string accountPlayerId, string json)
        {
            try
            {
                string path = GetLocalBackupPath(accountPlayerId);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(path, json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AccountSaveRepository] Failed writing local backup: {ex.Message}");
            }
        }

        private static void WriteLocalRosterBackup(string accountPlayerId, string json)
        {
            try
            {
                string path = GetLocalRosterPath(accountPlayerId);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(path, json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[AccountSaveRepository] Failed writing local roster backup: {ex.Message}");
            }
        }

        private static PlayerSaveProfile ReadLocalBackup(string accountPlayerId)
        {
            try
            {
                string path = GetLocalBackupPath(accountPlayerId);
                if (!File.Exists(path))
                    return null;
                return DeserializeProfile(File.ReadAllText(path));
            }
            catch
            {
                return null;
            }
        }

        private static AccountRosterProfile ReadLocalRosterBackup(string accountPlayerId)
        {
            try
            {
                string path = GetLocalRosterPath(accountPlayerId);
                if (!File.Exists(path))
                    return null;
                return DeserializeRoster(File.ReadAllText(path));
            }
            catch
            {
                return null;
            }
        }

        private static string SanitizeFileName(string raw)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            var buf = raw.ToCharArray();
            for (int i = 0; i < buf.Length; i++)
            {
                if (Array.IndexOf(invalid, buf[i]) >= 0)
                    buf[i] = '_';
            }
            return new string(buf);
        }
    }
}
