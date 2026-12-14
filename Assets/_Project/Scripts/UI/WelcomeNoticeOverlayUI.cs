using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Eldoria.UI
{
    /// <summary>
    /// Displays an automatic Welcome &amp; Developer Notice dialog on startup (version-keyed so
    /// "Don't show again" resets cleanly on future releases), featuring game overview, dev team,
    /// asset credits, and developer contact email (phamtriet15@gmail.com).
    /// </summary>
    public sealed class WelcomeNoticeOverlayUI : MonoBehaviour
    {
        public const string ContactEmail = "phamtriet15@gmail.com";
        private const string DismissedVersionPrefKey = "Eldoria_WelcomeNoticeDismissedVer";

        [SerializeField] private GameObject panelRoot;
        [SerializeField] private Text bodyText;
        [SerializeField] private Text contactBannerText;
        [SerializeField] private Toggle dontShowAgainToggle;
        [SerializeField] private Text copyEmailButtonLabel;

        public static bool SuppressAutoShowForTests { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            SuppressAutoShowForTests = false;
        }

        public bool IsOpen => panelRoot != null && panelRoot.activeSelf;

        public void Configure(GameObject root, Text body, Toggle dontShowToggle, Text copyBtnLabel, Text contactBanner = null)
        {
            panelRoot = root;
            bodyText = body;
            contactBannerText = contactBanner;
            dontShowAgainToggle = dontShowToggle;
            copyEmailButtonLabel = copyBtnLabel;
            if (bodyText != null)
                bodyText.text = BuildNoticeText();
            if (contactBannerText != null)
                contactBannerText.text = BuildContactBannerText();
        }

        public static bool ShouldAutoShowForVersion(string currentVersion, string savedDismissedVersion)
        {
            string ver = string.IsNullOrWhiteSpace(currentVersion) ? "0.0.0" : currentVersion.Trim();
            if (string.IsNullOrWhiteSpace(savedDismissedVersion))
                return true;
            return !string.Equals(savedDismissedVersion.Trim(), ver, StringComparison.OrdinalIgnoreCase);
        }

        public void TryAutoShowOnStartup(bool isDedicatedServer)
        {
            if (isDedicatedServer || SuppressAutoShowForTests || Application.isBatchMode)
                return;

            string ver = GetSafeVersion();
            string dismissedVer = PlayerPrefs.GetString(DismissedVersionPrefKey, string.Empty);
            if (ShouldAutoShowForVersion(ver, dismissedVer))
                Open();
        }

        public void Open()
        {
            if (bodyText != null)
                bodyText.text = BuildNoticeText();
            if (contactBannerText != null)
                contactBannerText.text = BuildContactBannerText();
            if (copyEmailButtonLabel != null)
                copyEmailButtonLabel.text = "Copy Email";
            if (panelRoot != null)
                panelRoot.SetActive(true);
        }

        public void Close()
        {
            if (dontShowAgainToggle != null && dontShowAgainToggle.isOn)
            {
                PlayerPrefs.SetString(DismissedVersionPrefKey, GetSafeVersion());
                PlayerPrefs.Save();
            }
            if (panelRoot != null)
                panelRoot.SetActive(false);
        }

        public void CopyContactEmailClicked()
        {
            GUIUtility.systemCopyBuffer = ContactEmail;
            if (copyEmailButtonLabel != null)
                copyEmailButtonLabel.text = "Copied!";
        }

        private void Update()
        {
            if (!IsOpen)
                return;

            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            if (kb.escapeKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)
                Close();
        }

        private static string GetSafeVersion() =>
            string.IsNullOrWhiteSpace(Application.version) ? "0.0.0" : Application.version.Trim();

        public static string BuildContactBannerText() =>
            "If you have any problem, idea about the game, or something else, please contact:\n" +
            $"<color=#F4C430><b>{ContactEmail}</b></color>";

        public static string BuildNoticeText()
        {
            string ver = GetSafeVersion();
            return
                $"<color=#F4C430><b>WELCOME TO ELDORIA: ASHFALL CHRONICLES (v{ver} Pre-Release)</b></color>\n\n" +
                "<color=#F4C430><b>ABOUT THIS BUILD</b></color>\n" +
                "Explore Ashen Sanctuary, delve the 5-Zone Forgotten Crypt, clash in Contested Frontier PvPvE, " +
                "or brave Stormveil Sanctum (25+ players, Kurokaze, Takekage & Twin Convergence Sky Dragons). " +
                "Upgrade gear to +10, hunt animated Prismatic Mythics, allocate 3 Mastery Skill Tree branches [K], " +
                "and optionally fuse into Hellblade at Lv.15+ (Max Level 20 for all classes).\n\n" +
                "<color=#F4C430><b>DEVELOPMENT TEAM (HCMUT)</b></color>\n" +
                "• Pham Minh Triet — AI, Bosses, Combat Math, Loot & Level Design\n" +
                "• Nguyen Hoang Thong — Gameplay, 2D Physics, Classes & VFX\n" +
                "• Nguyen Le Duc Phu — Networking, UI/UX, Audio & Seasonal Systems\n\n" +
                "<color=#F4C430><b>CREDITS & LICENSES</b></color>\n" +
                $"Ninja Adventure (CC0), CraftPix Pixel Dungeon & Undead Tilesets, BDragon1727 16x16 VFX, Unity NGO/UGS, A* Pathfinding, Inter Font · Contact: {ContactEmail}";
        }
    }
}
