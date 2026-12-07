using UnityEngine;
using UnityEngine.UI;

namespace Eldoria.UI
{
    /// <summary>
    /// Displays GDD Section 7.4 team roles and asset/audio license attributions.
    /// </summary>
    public sealed class CreditsOverlayUI : MonoBehaviour
    {
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private Text creditsBodyText;

        private const string DefaultCredits =
            "ELDORIA: ASHFALL CHRONICLES — CREDITS\n\n" +
            "DEVELOPMENT TEAM (HCMUT)\n" +
            "- Pham Minh Triet: AI, Boss Encounters, Combat & Level Design\n" +
            "- Nguyen Hoang Thong: Lead Gameplay, 2D Physics, Classes & VFX\n" +
            "- Nguyen Le Duc Phu: Networking, UI/UX, Audio & Seasonal Systems\n\n" +
            "THIRD-PARTY & ASSET ATTRIBUTIONS\n" +
            "- Unity Netcode for GameObjects & Unity Transport (Unity Companion License)\n" +
            "- A* Pathfinding Project Free (Aron Granberg)\n" +
            "- Inter Typeface (Rasmus Andersson — SIL OFL 1.1)\n" +
            "- Custom 2D Pixel Skill Icons & Dark Fantasy UI (Team Authored)\n" +
            "- Original Procedural BGM & Combat SFX (CC0)\n" +
            "- Gameplay SFX (Sonniss GDC Game Audio Bundle)";

        public void Configure(GameObject root, Text body)
        {
            panelRoot = root;
            creditsBodyText = body;
            if (creditsBodyText != null)
                creditsBodyText.text = DefaultCredits;
        }

        private void Start()
        {
            if (creditsBodyText != null && string.IsNullOrWhiteSpace(creditsBodyText.text))
                creditsBodyText.text = DefaultCredits;

            if (panelRoot != null)
                panelRoot.SetActive(false);
        }

        public void Open()
        {
            if (creditsBodyText != null)
                creditsBodyText.text = DefaultCredits;
            if (panelRoot != null)
                panelRoot.SetActive(true);
        }

        public void Close()
        {
            if (panelRoot != null)
                panelRoot.SetActive(false);
        }
    }
}
