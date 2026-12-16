using System;
using Eldoria.Network;
using UnityEngine;

namespace Eldoria.UI
{
    /// <summary>
    /// Pure Seasonal Reset ("The Great Ashfall") logic converting Unstable Ember to Ember Sparks at 100:1
    /// and advancing persistent Legacy Mastery.
    /// </summary>
    [Serializable]
    public sealed class SeasonalResetState
    {
        public const int EmberToSparksRatio = 100;
        public const int SparksPerMasteryLevel = 5;

        public int SeasonNumber = 1;
        public int TotalEmberSparks;
        public int LegacyMasteryLevel = 1;

        public static int CalculateSparksPreview(int unstableEmber)
        {
            return Mathf.Max(0, unstableEmber) / EmberToSparksRatio;
        }

        public void ExecuteReset(ref int unstableEmber, out int sparksEarned, out int spentEmber)
        {
            spentEmber = Mathf.Max(0, unstableEmber);
            sparksEarned = CalculateSparksPreview(spentEmber);
            unstableEmber = 0;

            TotalEmberSparks += sparksEarned;
            LegacyMasteryLevel = 1 + (TotalEmberSparks / SparksPerMasteryLevel);
            SeasonNumber++;
        }
    }

    /// <summary>
    /// Persists The Great Ashfall seasonal progression using PlayerPrefs.
    /// </summary>
    public sealed class SeasonalResetManager : MonoBehaviour
    {
        private const string PrefPrefix = "Eldoria.M3.Season.";

        private readonly SeasonalResetState state = new SeasonalResetState();

        public event Action SeasonalStateChanged;

        public int SeasonNumber => state.SeasonNumber;
        public int TotalEmberSparks => state.TotalEmberSparks;
        public int LegacyMasteryLevel => state.LegacyMasteryLevel;

        private void Awake()
        {
            Load();
        }

        public int PreviewSparks(int unstableEmber) => SeasonalResetState.CalculateSparksPreview(unstableEmber);

        public void TriggerAshfallReset(NetworkPlayerAvatar playerAvatar, out int sparksEarned)
        {
            int unstable = playerAvatar != null ? playerAvatar.UnbankedEmber : 0;
            state.ExecuteReset(ref unstable, out sparksEarned, out int spentEmber);

            if (playerAvatar != null)
            {
                playerAvatar.UnbankedEmber = 0;
                playerAvatar.EmberSparks = state.TotalEmberSparks;
                playerAvatar.HealAndRestoreFull();
            }

            Save();
            M3EventBus.RaiseAshfallReset(spentEmber, sparksEarned);
            SeasonalStateChanged?.Invoke();
        }

        public void Save()
        {
            PlayerPrefs.SetInt(PrefPrefix + "SeasonNumber", state.SeasonNumber);
            PlayerPrefs.SetInt(PrefPrefix + "TotalSparks", state.TotalEmberSparks);
            PlayerPrefs.SetInt(PrefPrefix + "LegacyMastery", state.LegacyMasteryLevel);
            PlayerPrefs.Save();
        }

        public void Load()
        {
            state.SeasonNumber = Mathf.Max(1, PlayerPrefs.GetInt(PrefPrefix + "SeasonNumber", 1));
            state.TotalEmberSparks = Mathf.Max(0, PlayerPrefs.GetInt(PrefPrefix + "TotalSparks", 0));
            state.LegacyMasteryLevel = Mathf.Max(1, PlayerPrefs.GetInt(PrefPrefix + "LegacyMastery", 1));
        }
    }
}
