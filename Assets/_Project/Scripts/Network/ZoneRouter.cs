using UnityEngine;

namespace Eldoria.Network
{
    /// <summary>
    /// Manages transitions between Sanctuary of Cinders (Hub), Forgotten Crypt (15:00 Rift), and Contested Frontier.
    /// </summary>
    public sealed class ZoneRouter : MonoBehaviour
    {
        public const float RiftDurationSeconds = 900f; // 15:00

        [SerializeField] private ZoneId currentZone = ZoneId.SanctuaryOfCinders;
        [SerializeField] private float riftRemainingSeconds = RiftDurationSeconds;
        [SerializeField] private bool isRiftActive;

        public ZoneId CurrentZone => currentZone;
        public float RiftRemainingSeconds => Mathf.Max(0f, riftRemainingSeconds);
        public bool IsRiftActive => isRiftActive;

        public string FormattedRiftTimer
        {
            get
            {
                int totalSeconds = Mathf.CeilToInt(RiftRemainingSeconds);
                int minutes = totalSeconds / 60;
                int seconds = totalSeconds % 60;
                return $"{minutes:00}:{seconds:00}";
            }
        }

        private void Update()
        {
            if (!isRiftActive)
                return;

            riftRemainingSeconds = Mathf.Max(0f, riftRemainingSeconds - Time.deltaTime);
            if (riftRemainingSeconds <= 0f)
                isRiftActive = false;
        }

        public void TravelToZone(ZoneId targetZone)
        {
            currentZone = targetZone;
            if (targetZone == ZoneId.ForgottenCrypt)
            {
                riftRemainingSeconds = RiftDurationSeconds;
                isRiftActive = true;
            }
            else
            {
                isRiftActive = false;
            }

            M3EventBus.RaiseZoneChanged(currentZone);
        }

        public void SetSyncedRiftState(bool active, float remainingSeconds)
        {
            isRiftActive = active;
            riftRemainingSeconds = Mathf.Clamp(remainingSeconds, 0f, RiftDurationSeconds);
        }

        public static string GetDisplayName(ZoneId zone)
        {
            return zone switch
            {
                ZoneId.SanctuaryOfCinders => "Sanctuary of Cinders",
                ZoneId.ForgottenCrypt => "Forgotten Crypt",
                ZoneId.ContestedFrontier => "Contested Frontier",
                ZoneId.StormveilSanctum => "Stormveil Sanctum",
                _ => zone.ToString()
            };
        }
    }
}
