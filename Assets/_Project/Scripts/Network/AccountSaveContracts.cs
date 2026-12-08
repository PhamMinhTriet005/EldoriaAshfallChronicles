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
        public List<SavedEquippedSlot> Equipped = new List<SavedEquippedSlot>();
        public List<SavedGearData> Bag = new List<SavedGearData>();
    }

    /// <summary>
    /// Persists player progression (class, level, XP, currencies, equipped gear, bag, legacy perks)
    /// to Unity Cloud Save keyed by authenticated PlayerId, with automatic local JSON backup.
    /// </summary>
    public static class AccountSaveRepository
    {
        public const string CloudSaveProfileKey = "eldoria_player_profile_v1";

        public static PlayerSaveProfile ActiveProfile { get; private set; }
        public static bool IsProfileLoaded { get; private set; }
        public static bool HasSavedCharacter => ActiveProfile != null && ActiveProfile.HasSavedCharacter;
        public static string LastSaveStatus { get; private set; } = string.Empty;
        public static string OverrideLocalSaveDirectoryForTests { get; set; }

        public static event Action<PlayerSaveProfile> ActiveProfileChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ActiveProfile = null;
            IsProfileLoaded = false;
            LastSaveStatus = string.Empty;
            OverrideLocalSaveDirectoryForTests = null;
            ActiveProfileChanged = null;
        }

        public static void SetActiveProfile(PlayerSaveProfile profile, bool markLoaded = true)
        {
            ActiveProfile = profile;
            IsProfileLoaded = markLoaded && profile != null;
            ActiveProfileChanged?.Invoke(ActiveProfile);
        }

        public static void ClearActiveProfile()
        {
            ActiveProfile = null;
            IsProfileLoaded = false;
            LastSaveStatus = string.Empty;
            ActiveProfileChanged?.Invoke(null);
        }

        public static async Task<PlayerSaveProfile> LoadForAccountAsync(string playerId, string username)
        {
            string resolvedId = string.IsNullOrWhiteSpace(playerId) ? "offline_local" : playerId.Trim();
            string resolvedName = string.IsNullOrWhiteSpace(username) ? "Ashborn" : username.Trim();

            PlayerSaveProfile cloudProfile = null;
            string cloudFailure = null;

#if ELDORIA_UGS_MULTIPLAYER && ELDORIA_UGS_CLOUDSAVE
            if (UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn)
            {
                try
                {
                    var keys = new HashSet<string> { CloudSaveProfileKey };
                    Dictionary<string, Item> loaded = await CloudSaveService.Instance.Data.Player.LoadAsync(keys);
                    if (loaded != null && loaded.TryGetValue(CloudSaveProfileKey, out Item item) && item?.Value != null)
                    {
                        string json = item.Value.GetAsString();
                        cloudProfile = DeserializeProfile(json);
                    }
                }
                catch (Exception ex)
                {
                    cloudFailure = ex.Message;
                    Debug.LogWarning($"[AccountSaveRepository] Cloud Save load failed, falling back to local cache: {ex.Message}");
                }
            }
#endif

            PlayerSaveProfile localProfile = ReadLocalBackup(resolvedId);
            PlayerSaveProfile chosen = SelectNewestProfile(cloudProfile, localProfile);

            if (chosen == null)
            {
                chosen = new PlayerSaveProfile
                {
                    AccountPlayerId = resolvedId,
                    Username = resolvedName,
                    DisplayName = resolvedName,
                    HasSavedCharacter = false,
                    SavedAtUtcTicks = 0
                };
                LastSaveStatus = string.IsNullOrEmpty(cloudFailure)
                    ? "New account ready — choose your class."
                    : "New account ready (local backup mode).";
            }
            else
            {
                chosen.AccountPlayerId = resolvedId;
                if (string.IsNullOrWhiteSpace(chosen.Username))
                    chosen.Username = resolvedName;
                LastSaveStatus = cloudProfile != null
                    ? "Loaded progress from Unity Cloud Save."
                    : "Loaded progress from local backup.";
            }

            SetActiveProfile(chosen, markLoaded: true);
            return chosen;
        }

        public static async Task<bool> SaveProfileAsync(PlayerSaveProfile profile)
        {
            if (profile == null)
                return false;

            if (string.IsNullOrWhiteSpace(profile.AccountPlayerId))
                profile.AccountPlayerId = "offline_local";

            profile.SavedAtUtcTicks = DateTime.UtcNow.Ticks;
            string json = SerializeProfile(profile);
            WriteLocalBackup(profile.AccountPlayerId, json);
            SetActiveProfile(profile, markLoaded: true);

#if ELDORIA_UGS_MULTIPLAYER && ELDORIA_UGS_CLOUDSAVE
            if (UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn)
            {
                try
                {
                    var payload = new Dictionary<string, object> { { CloudSaveProfileKey, json } };
                    await CloudSaveService.Instance.Data.Player.SaveAsync(payload);
                    LastSaveStatus = "Progress saved to Unity Cloud Save.";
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
            LastSaveStatus = "Progress saved locally.";
            return true;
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
