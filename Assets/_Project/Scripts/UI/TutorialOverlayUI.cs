using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Eldoria.UI
{
    /// <summary>
    /// Interactive 4-tab Dark Fantasy "How to Play" overlay accessible from the Login screen.
    /// Covers Controls, Combat & Classes, Realms & Offline/P2P/Relay Co-op, and Loot/Forge/Seasons.
    /// </summary>
    public sealed class TutorialOverlayUI : MonoBehaviour
    {
        private readonly struct TutorialPage
        {
            public readonly string TabLabel;
            public readonly string SectionTitle;
            public readonly string Body;

            public TutorialPage(string tabLabel, string sectionTitle, string body)
            {
                TabLabel = tabLabel;
                SectionTitle = sectionTitle;
                Body = body;
            }
        }

        private static readonly Color ActiveTabBg = new Color(0.16f, 0.13f, 0.09f, 0.98f);
        private static readonly Color IdleTabBg = new Color(0.09f, 0.10f, 0.14f, 0.96f);
        private static readonly Color ActiveTabBorder = new Color(0.92f, 0.72f, 0.28f, 1f);
        private static readonly Color IdleTabBorder = new Color(0.55f, 0.43f, 0.22f, 0.85f);

        private static readonly TutorialPage[] Pages =
        {
            new TutorialPage(
                "1. Controls",
                "CONTROLS & NAVIGATION",
                "<color=#E6B54C><b>MOVEMENT & COMBAT</b></color>\n" +
                "• <b>W / A / S / D</b> (or Arrow Keys): 8-directional movement decoupled from aim.\n" +
                "• <b>Mouse Cursor</b> (or Right Stick): Aim weapon swings, projectiles, and ground slams.\n" +
                "• <b>Left Mouse (LMB)</b>: Primary Attack — generates <b>+5 Ember</b> per enemy hit.\n" +
                "• <b>Right Mouse (RMB)</b>: Core Signature Skill — consumes <b>Ember</b> for burst damage or shields.\n" +
                "• <b>Q / E</b>: Cooldown-based Active Skills (mobility, stun, ricochet, or piercing).\n" +
                "• <b>R</b>: Hybrid Ultimate — unlocked at <b>Level 15 Soul-Binding</b> (Hellblade).\n" +
                "• <b>Spacebar</b>: Dodge-Roll — 0.25s dash with <b>0.2s invulnerability frames (i-frames)</b>; passes through units.\n" +
                "• <b>1 / F</b>: Drink Health Potion (3 charges; restores <b>35% Max HP over 2s</b>; refilled by green orbs & Shrines).\n\n" +
                "<color=#E6B54C><b>WORLD, INTERFACE & SOCIAL</b></color>\n" +
                "• <b>G</b>: Interact with Realm Portals, Loot Drops, Boss Ember Chests, Ember Shrines, and Unstable Ember Nodes.\n" +
                "• <b>I</b>: Open Inventory Bag, Equipment Compare, Item Identification, Salvage & <b>Ember Forge</b>.\n" +
                "• <b>M</b>: Open Sanctuary Realm Map & Copy your <b>P2P / Relay Room Code</b>.\n" +
                "• <b>Enter / Tab</b>: Focus Chat or cycle channels (<b>All · Zone · Party · Whisper</b>); supports <color=#F4C430>/all</color>, <color=#F4C430>/z</color>, <color=#F4C430>/p</color>, <color=#F4C430>/w Name Msg</color>.\n" +
                "• <b>P</b>: Toggle Faction PvP Hostility in Contested Frontier (10s channel).\n" +
                "• <b>ESC</b>: Open Settings (Audio sliders, Aim Sensitivity, Keybind Remapping, Return to Title, Exit Game)."
            ),
            new TutorialPage(
                "2. Combat & Classes",
                "CLASSES, EMBER & ENEMY COUNTERPLAY",
                "<color=#E6B54C><b>PLAYABLE HERO ARCHETYPES</b></color>\n" +
                "• <color=#8CC7FA><b>Ash-Warden (Tank)</b></color>: Highest HP & Armor. Uses <i>Shield Bash [LMB]</i>, <i>Cinder Slam [RMB]</i> (grants 15% Max HP Ash Barrier), <i>Bulwark Charge [Q]</i> (+100% Armor & landing stun), and <i>Tremor Wave [E]</i>.\n" +
                "• <color=#FF9E47><b>Flame-Weaver (Mage)</b></color>: High ranged burst & stacking <b>Ignite</b> burn. Casts <i>Ember Bolt [LMB]</i>, <i>Fireball [RMB]</i>, wall-bouncing <i>Rebounding Cinder [Q]</i>, and piercing <i>Flame Lance [E]</i>.\n" +
                "• <color=#F56B5C><b>Hellblade (Lv.15 Hybrid)</b></color>: Soul-Bound bruiser firing Fiery AoE waves on every melee attack, unlocking <i>Soulfire Cataclysm [R]</i>.\n\n" +
                "<color=#E6B54C><b>TACTICAL COMBAT & BOSS MECHANICS</b></color>\n" +
                "• <b>Ember Loop</b>: Build Ember with <b>LMB</b> attacks, then spend it on high-impact <b>RMB / R</b> skills.\n" +
                "• <b>Red Floor Telegraphs</b>: Bosses and Elites telegraph lethal slams/rings for 0.8–1.5s — use <b>Space</b> i-frames to dodge through!\n" +
                "• <b>Boss Poise / Stagger</b>: Heavy skills drain the golden Poise bar beneath the Boss HP bar. At 0 Poise, the boss is <b>Staggered for 4s</b> and takes <b>+30% damage</b>.\n" +
                "• <b>Squad & Elite Counterplay</b>: Dive backline <b>Ash-Priests</b> (healers) first, flank <b>Iron-Bound Sentinels</b> (70% frontal shield), corner dodging <b>Cinder-Archers</b>, and watch Elite affix tags (<i>Molten / Vampiric / Hasted</i>)."
            ),
            new TutorialPage(
                "3. Realms & Co-op",
                "REALMS, OFFLINE SOLO & SELF-HOST P2P / RELAY",
                "<color=#E6B54C><b>THE THREE REALMS OF ELDORIA</b></color>\n" +
                "• <b>Sanctuary of Cinders (Safe Hub)</b>: Non-combat town with an <b>Ember Shrine</b>, Forging Anvil, and two Realm Portals. Press <b>M</b> anytime to switch or invite friends.\n" +
                "• <b>Forgotten Crypt (5-Zone PvE Dungeon)</b>: Clear Zones 1–3 (watch Zone 3 spike/lava traps & activate the Ember Shrine checkpoint), defeat multi-phase <b>Warden Malakor</b> in Zone 4 within the <b>15:00 Rift Timer</b>, and claim Zone 5's Boss Ember Chest & Extraction Portal.\n" +
                "• <b>Contested Frontier (Open Map & World Boss)</b>: Roaming packs, Tactical Squads, Corrupted Elites, harvestable <b>Unstable Ember</b> crystal nodes, Faction PvP, and Global World Boss <b>Ignis-Vahl</b> (destroy Ember Pillars during shield phase!).\n\n" +
                "<color=#E6B54C><b>HOW TO PLAY SOLO OR CO-OP (NO DEDICATED SERVER NEEDED)</b></color>\n" +
                "1. After signing in, click <b>OFFLINE & SELF-HOST (P2P / RELAY)</b> directly below PLAY.\n" +
                "2. <b>Play Solo (Offline)</b>: Enter any realm alone — both <b>Forgotten Crypt</b> and <b>Contested Frontier</b> are unlocked!\n" +
                "3. <b>Host Co-op (Relay / LAN)</b>: Pick your hero to host a 1–4 player room. Press <b>M</b> in-game to view & <b>Copy</b> your 6-character Unity Relay Room Code (or LAN IP).\n" +
                "4. <b>Join Room</b>: Enter your friend's 6-char Relay Code (or IP:7777), pick your hero, and spawn directly into their active realm.\n" +
                "<i>Tip: In Forgotten Crypt, the dungeon only resets if ALL living party members fall at once!</i>"
            ),
            new TutorialPage(
                "4. Loot & Seasons",
                "ITEMIZATION, EMBER FORGE & THE GREAT ASHFALL",
                "<color=#E6B54C><b>GEAR RARITIES & PREFIX / SUFFIX AFFIXES</b></color>\n" +
                "• <color=#E8E6E0><b>Common (White)</b></color>: Base stats only. Salvage into <b>Ash Shards</b>.\n" +
                "• <color=#4DA6FF><b>Magic (Blue)</b></color>: Up to 1 Prefix + 1 Suffix.\n" +
                "• <color=#F4C430><b>Rare (Yellow)</b></color>: 2 Prefixes + 2 Suffixes — core mid-game gear.\n" +
                "• <color=#FF6B1A><b>Ember-Forged (Orange)</b></color>: 2 Prefixes + 2 Suffixes + a build-defining <b>Unique Modifier</b>!\n\n" +
                "<color=#E6B54C><b>INVENTORY [I], LOOT LOCKS & EMBER FORGE</b></color>\n" +
                "• Press <b>G</b> near dropped loot or chests to inspect and take items. In Forgotten Crypt, loot is shared by the party; in Contested Frontier, killer ownership lasts <b>10s</b> before unlocking.\n" +
                "• Press <b>I</b> to equip items, <b>Identify</b> Rare/Ember-Forged gear, <b>Salvage</b> extras for Ash Shards, or use the <b>Ember Forge</b> to upgrade rarity and reroll affixes.\n\n" +
                "<color=#E6B54C><b>THE GREAT ASHFALL (SEASONAL LEGACY)</b></color>\n" +
                "• Triggering <b>The Great Ashfall</b> (via Sanctuary Hub <b>M</b>) resets seasonal levels, gear, and Ash Shards, converting <b>Unstable Ember (100 : 1)</b> into permanent account-wide <b>Ember Sparks</b> for Legacy Mastery perks."
            )
        };

        [Header("UI References")]
        [SerializeField] private GameObject panelRoot;
        [SerializeField] private Text sectionTitleText;
        [SerializeField] private Text bodyText;
        [SerializeField] private Text pageCounterText;
        [SerializeField] private Button[] tabButtons;
        [SerializeField] private Image[] tabBackgrounds;
        [SerializeField] private Outline[] tabOutlines;
        [SerializeField] private Button prevButton;
        [SerializeField] private Button nextButton;
        [SerializeField] private ScrollRect contentScrollRect;

        private bool isOpen;
        private int currentPageIndex;

        public bool IsOpen => isOpen;
        public int CurrentPageIndex => currentPageIndex;
        public int PageCount => Pages.Length;
        public int LastClosedFrame { get; private set; } = -1;

        public void Configure(
            GameObject root,
            Text sectionTitle,
            Text body,
            Text pageCounter,
            Button[] tabs,
            Image[] tabBgs,
            Outline[] tabBorders,
            Button previousBtn,
            Button nextBtn,
            ScrollRect scrollRect)
        {
            panelRoot = root;
            sectionTitleText = sectionTitle;
            bodyText = body;
            pageCounterText = pageCounter;
            tabButtons = tabs;
            tabBackgrounds = tabBgs;
            tabOutlines = tabBorders;
            prevButton = previousBtn;
            nextButton = nextBtn;
            contentScrollRect = scrollRect;

            RefreshPage();
        }

        private void Start()
        {
            RefreshPage();
            isOpen = false;
            if (panelRoot != null)
                panelRoot.SetActive(false);
        }

        private void Update()
        {
            if (!isOpen)
                return;

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
                Close();
        }

        public void Open()
        {
            isOpen = true;
            RefreshPage();
            if (panelRoot != null)
                panelRoot.SetActive(true);
        }

        public void Close()
        {
            isOpen = false;
            LastClosedFrame = Time.frameCount;
            if (panelRoot != null)
                panelRoot.SetActive(false);
        }

        public void Toggle()
        {
            if (isOpen)
                Close();
            else
                Open();
        }

        public void SelectPage(int pageIndex)
        {
            currentPageIndex = Mathf.Clamp(pageIndex, 0, Pages.Length - 1);
            RefreshPage();
        }

        public void NextPage()
        {
            if (currentPageIndex < Pages.Length - 1)
            {
                currentPageIndex++;
                RefreshPage();
            }
        }

        public void PreviousPage()
        {
            if (currentPageIndex > 0)
            {
                currentPageIndex--;
                RefreshPage();
            }
        }

        private void RefreshPage()
        {
            currentPageIndex = Mathf.Clamp(currentPageIndex, 0, Pages.Length - 1);
            TutorialPage page = Pages[currentPageIndex];

            if (sectionTitleText != null)
                sectionTitleText.text = page.SectionTitle;
            if (bodyText != null)
                bodyText.text = page.Body;
            if (pageCounterText != null)
                pageCounterText.text = $"Page {currentPageIndex + 1} / {Pages.Length}";

            if (prevButton != null)
                prevButton.interactable = currentPageIndex > 0;
            if (nextButton != null)
                nextButton.interactable = currentPageIndex < Pages.Length - 1;

            if (tabButtons != null)
            {
                for (int i = 0; i < tabButtons.Length && i < Pages.Length; i++)
                {
                    bool active = i == currentPageIndex;
                    if (tabButtons[i] != null)
                    {
                        Text tabTxt = tabButtons[i].GetComponentInChildren<Text>(true);
                        if (tabTxt != null)
                        {
                            tabTxt.text = Pages[i].TabLabel;
                            tabTxt.color = active ? new Color(0.95f, 0.80f, 0.42f, 1f) : new Color(0.84f, 0.84f, 0.86f, 1f);
                        }
                    }
                    if (tabBackgrounds != null && i < tabBackgrounds.Length && tabBackgrounds[i] != null)
                        tabBackgrounds[i].color = active ? ActiveTabBg : IdleTabBg;
                    if (tabOutlines != null && i < tabOutlines.Length && tabOutlines[i] != null)
                    {
                        tabOutlines[i].effectColor = active ? ActiveTabBorder : IdleTabBorder;
                        tabOutlines[i].effectDistance = active ? new Vector2(1.8f, -1.8f) : new Vector2(1.1f, -1.1f);
                    }
                }
            }

            if (contentScrollRect != null)
                contentScrollRect.verticalNormalizedPosition = 1f;
        }
    }
}
