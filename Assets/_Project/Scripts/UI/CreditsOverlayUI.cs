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

        private static string BuildCreditsText()
        {
            string ver = string.IsNullOrWhiteSpace(Application.version) ? "0.0.0" : Application.version.Trim();
            return
                $"ELDORIA: ASHFALL CHRONICLES (v{ver}) — CREDITS\n\n" +
                "DEVELOPMENT TEAM (HCMUT)\n" +
                "- Pham Minh Triet: AI, Bosses, Combat Math, Loot & Level Design\n" +
                "- Nguyen Hoang Thong: Gameplay, 2D Physics, Classes & VFX\n" +
                "- Nguyen Le Duc Phu: Networking, UI/UX, Audio & Seasonal Systems\n\n" +
                "THIRD-PARTY & ASSET ATTRIBUTIONS\n" +
                "- Ninja Adventure Asset Pack (Pixel-Boy & AAA — CC0 1.0)\n" +
                "- Pixel Dungeon & Undead Tileset Packs (CraftPix Free License)\n" +
                "- Free Effect and Bullet 16x16 VFX (BDragon1727)\n" +
                "- Unity NGO, UGS & A* Pathfinding Free (Aron Granberg)\n" +
                "- Inter Typeface (Rasmus Andersson — SIL OFL 1.1)\n\n" +
                "CONTACT & FEEDBACK\n" +
                "- Bug reports, ideas & suggestions: phamtriet15@gmail.com";
        }

        public void Configure(GameObject root, Text body)
        {
            panelRoot = root;
            creditsBodyText = body;
            if (creditsBodyText != null)
                creditsBodyText.text = BuildCreditsText();
        }

        private void Start()
        {
            if (creditsBodyText != null)
                creditsBodyText.text = BuildCreditsText();

            if (panelRoot != null)
                panelRoot.SetActive(false);
        }

        public void Open()
        {
            if (creditsBodyText != null)
                creditsBodyText.text = BuildCreditsText();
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
