using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Eldoria
{
    public static class Modals
    {
        public static RectTransform Message(UIRoot ui, string title, string text, string button, System.Action onClick, Color? accent = null)
        {
            var dim = UIK.Img(ui.modalLayer, "Modal", new Color(0, 0, 0, 0.6f), null, true);
            UIK.Stretch(dim.rectTransform);
            var tag = dim.gameObject.AddComponent<ModalTag>();
            tag.escCloses = button == "Close";
            var win = UIK.Panel(dim.transform, "Window", Pal.PanelBg);
            UIK.Place(win.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 560));
            var o = win.GetComponent<Outline>();
            if (o != null && accent.HasValue) o.effectColor = accent.Value;
            var t = UIK.Label(win.transform, title, 30, accent ?? Pal.Gold, TextAnchor.UpperCenter, FontStyle.Bold);
            UIK.Place(t.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -20), new Vector2(780, 40));
            var body = UIK.Label(win.transform, text, 18, Color.white, TextAnchor.UpperLeft);
            UIK.Stretch(body.rectTransform, 34, 34, 78, 86);
            var b = UIK.Button(win.transform, button, onClick, 20);
            UIK.Place((RectTransform)b.transform, new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(460, 50));
            return dim.rectTransform;
        }

        public static RectTransform Confirm(UIRoot ui, string title, string text, System.Action onYes, System.Action onNo)
        {
            var dim = UIK.Img(ui.modalLayer, "Confirm", new Color(0, 0, 0, 0.6f), null, true);
            UIK.Stretch(dim.rectTransform);
            var win = UIK.Panel(dim.transform, "Window", Pal.PanelBg);
            UIK.Place(win.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(700, 320));
            var o = win.GetComponent<Outline>();
            if (o != null) o.effectColor = Pal.Red;
            var t = UIK.Label(win.transform, title, 26, Pal.Red, TextAnchor.UpperCenter, FontStyle.Bold);
            UIK.Place(t.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(660, 36));
            var body = UIK.Label(win.transform, text, 18, Color.white, TextAnchor.UpperCenter);
            UIK.Stretch(body.rectTransform, 24, 24, 66, 80);
            var yes = UIK.Button(win.transform, "Confirm", onYes, 20);
            UIK.Place((RectTransform)yes.transform, new Vector2(0.5f, 0), new Vector2(-130, 20), new Vector2(230, 48));
            yes.GetComponent<Image>().color = Pal.Hex("5A2228");
            var no = UIK.Button(win.transform, "Cancel", onNo, 20);
            UIK.Place((RectTransform)no.transform, new Vector2(0.5f, 0), new Vector2(130, 20), new Vector2(230, 48));
            return dim.rectTransform;
        }
    }

    public static class DungeonPrepModal
    {
        public static RectTransform Build(UIRoot ui)
        {
            var g = Game.I;
            var c = g.character;
            var dim = UIK.Img(ui.modalLayer, "DungeonPrep", new Color(0, 0, 0, 0.6f), null, true);
            UIK.Stretch(dim.rectTransform);
            dim.gameObject.AddComponent<ModalTag>();
            var win = UIK.Panel(dim.transform, "Window", Pal.PanelBg);
            UIK.Place(win.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 560));
            var t = UIK.Label(win.transform, "RIFT GATE — FORGOTTEN CRYPT", 28, Pal.Azure, TextAnchor.UpperCenter, FontStyle.Bold);
            UIK.Place(t.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(780, 40));
            int maxTier = Mathf.Min(10, c.highestTierCleared + 1);
            c.corruptionTier = Mathf.Clamp(c.corruptionTier, 0, maxTier);
            var info = UIK.Label(win.transform, "", 18, Color.white, TextAnchor.UpperLeft);
            UIK.Stretch(info.rectTransform, 34, 34, 70, 170);
            System.Action refresh = () =>
            {
                int z = Mathf.Clamp(c.Level, 1, 20) + c.corruptionTier * 2;
                int n = g.server.party.Count;
                var sb = new StringBuilder();
                sb.AppendLine("Instanced PvE dungeon · 5 pacing zones · Boss: <color=#D91E36>Warden Malakor</color>\n");
                sb.AppendLine("Corruption Tier: <color=#FF6B1A><b>" + c.corruptionTier + "</b></color>  (unlocked up to " + maxTier + ")");
                sb.AppendLine("Zone Level Z = " + z + "   ·   Players N = " + n + (n > 1 ? " (party)" : " (solo)"));
                sb.AppendLine("Monster HP ×" + (Mathf.Pow(1.14f, z - 1) * (1 + 0.65f * (n - 1))).ToString("0.00") + "  ·  Monster DMG ×" + Mathf.Pow(1.10f, z - 1).ToString("0.00") + "  <color=#A8A9B4>(Eq. 3.6)</color>");
                sb.AppendLine("\nWin: defeat the Dungeon Boss within the 15-minute Rift stability timer.");
                sb.AppendLine("Lose: all players at 0 HP or the timer expires — you keep mob drops but forfeit the Boss Chest.");
                if (n > 1) sb.AppendLine("\n<color=#5A8DFF>Your party will enter a synchronized private instance with you.</color>");
                info.text = sb.ToString();
            };
            refresh();
            var minus = UIK.Button(win.transform, "Tier −", () => { c.corruptionTier = Mathf.Max(0, c.corruptionTier - 1); refresh(); }, 18);
            UIK.Place((RectTransform)minus.transform, new Vector2(0.5f, 0), new Vector2(-250, 96), new Vector2(150, 44));
            var plus = UIK.Button(win.transform, "Tier +", () => { c.corruptionTier = Mathf.Min(maxTier, c.corruptionTier + 1); refresh(); }, 18);
            UIK.Place((RectTransform)plus.transform, new Vector2(0.5f, 0), new Vector2(-80, 96), new Vector2(150, 44));
            var enter = UIK.Button(win.transform, "ENTER RIFT", () => { ui.CloseModal(); Game.I.LoadZone(ZoneId.ForgottenCrypt); }, 22);
            UIK.Place((RectTransform)enter.transform, new Vector2(0.5f, 0), new Vector2(0, 24), new Vector2(400, 54));
            enter.GetComponent<Image>().color = Pal.Hex("1E3A55");
            var cancel = UIK.Button(win.transform, "Cancel", ui.CloseModal, 18);
            UIK.Place((RectTransform)cancel.transform, new Vector2(0.5f, 0), new Vector2(200, 96), new Vector2(150, 44));
            return dim.rectTransform;
        }
    }

    // =====================================================================
    //  Title & Server Login
    // =====================================================================

    public class TitleScreen : MonoBehaviour
    {
        UIRoot ui;
        Text status;
        InputField account;
        string realm = "Cinderfall-01";
        Button[] realmButtons = new Button[2];
        bool connecting;

        public static RectTransform Build(UIRoot ui)
        {
            var bg = UIK.Img(ui.panelLayer.parent, "TitleScreen", Pal.Void, null, true);
            bg.transform.SetSiblingIndex(1);
            UIK.Stretch(bg.rectTransform);
            var ts = bg.gameObject.AddComponent<TitleScreen>();
            ts.ui = ui;
            ts.Construct(bg.rectTransform);
            return bg.rectTransform;
        }

        void Construct(RectTransform rt)
        {
            // decorative ember glow + hero sprites
            var glow = UIK.Img(rt, "Glow", Pal.Ember.WithA(0.12f), Art.SoftCircle);
            UIK.Place(glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(1400, 900));
            glow.preserveAspect = false;
            string[] heroes = { "knight_m_idle_anim", "wizzard_m_idle_anim", "knight_f_idle_anim" };
            for (int i = 0; i < 3; i++)
            {
                var h = UIK.Img(rt, "Hero", Color.white, Art.First(heroes[i]));
                UIK.Place(h.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-180 + i * 180, 210), new Vector2(96, 168));
                var anim = h.gameObject.AddComponent<UIAnim>();
                anim.frames = Art.Anim(heroes[i]);
            }
            var boss = UIK.Img(rt, "Boss", new Color(1, 0.8f, 0.8f, 0.5f), Art.First("demon_big_idle_anim"));
            UIK.Place(boss.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(520, 160), new Vector2(256, 288));
            boss.gameObject.AddComponent<UIAnim>().frames = Art.Anim("demon_big_idle_anim");

            var title = UIK.Label(rt, "ELDORIA", 110, Pal.Ember, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIK.Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -60), new Vector2(1400, 130));
            var o = title.gameObject.AddComponent<Outline>(); o.effectColor = Pal.Red.WithA(0.6f); o.effectDistance = new Vector2(3, -3);
            var sub = UIK.Label(rt, "ASHFALL CHRONICLES", 40, Pal.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIK.Place(sub.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -180), new Vector2(1400, 50));
            var tag = UIK.Label(rt, "An always-online pixel-art Action-RPG · Season " + Game.I.account.season, 20, Pal.TextDim, TextAnchor.MiddleCenter);
            UIK.Place(tag.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -228), new Vector2(1400, 30));

            var box = UIK.Panel(rt, "Login", new Color(0.06f, 0.06f, 0.09f, 0.92f));
            UIK.Place(box.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 120), new Vector2(620, 380));
            var lbl = UIK.Label(box.transform, "SERVER LOGIN", 22, Pal.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIK.Place(lbl.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -12), new Vector2(580, 30));
            var al = UIK.Label(box.transform, "Account name", 16, Pal.TextDim);
            UIK.Place(al.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -50), new Vector2(520, 22));
            account = UIK.Input(box.transform, "Enter your account name", 20);
            UIK.Place((RectTransform)account.transform, new Vector2(0.5f, 1), new Vector2(0, -76), new Vector2(520, 42));
            account.text = Game.I.account.accountName;
            account.characterLimit = 16;
            var rl = UIK.Label(box.transform, "Realm / Channel", 16, Pal.TextDim);
            UIK.Place(rl.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -128), new Vector2(520, 22));
            string[] realms = { "Cinderfall-01", "Emberreach-02" };
            for (int i = 0; i < 2; i++)
            {
                string r = realms[i];
                realmButtons[i] = UIK.Button(box.transform, r + (i == 0 ? "  [Low]" : "  [Medium]"), () => { realm = r; RefreshRealms(); }, 17);
                UIK.Place((RectTransform)realmButtons[i].transform, new Vector2(0.5f, 1), new Vector2(-132 + i * 264, -154), new Vector2(256, 40));
            }
            realm = string.IsNullOrEmpty(Game.I.account.realm) ? realms[0] : Game.I.account.realm;
            RefreshRealms();
            var connect = UIK.Button(box.transform, "CONNECT TO SERVER", Connect, 22);
            UIK.Place((RectTransform)connect.transform, new Vector2(0.5f, 1), new Vector2(0, -212), new Vector2(520, 54));
            connect.GetComponent<Image>().color = Pal.Hex("4A2615");
            status = UIK.Label(box.transform, "", 16, Pal.Azure, TextAnchor.MiddleCenter);
            UIK.Place(status.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -274), new Vector2(560, 26));
            var settings = UIK.Button(box.transform, "Settings", () => ui.TogglePanel("settings"), 17);
            UIK.Place((RectTransform)settings.transform, new Vector2(0.5f, 0), new Vector2(-175, 16), new Vector2(160, 40));
            var credits = UIK.Button(box.transform, "Credits", () => ui.TogglePanel("credits"), 17);
            UIK.Place((RectTransform)credits.transform, new Vector2(0.5f, 0), new Vector2(0, 16), new Vector2(160, 40));
            var quit = UIK.Button(box.transform, "Quit", () => { Game.I.SaveAll(); Application.Quit(); }, 17);
            UIK.Place((RectTransform)quit.transform, new Vector2(0.5f, 0), new Vector2(175, 16), new Vector2(160, 40));

            var foot = UIK.Label(rt, "WASD move · Mouse aim · LMB/RMB attack · Q/E/R skills · Space dodge · F potion · G interact · Enter chat", 16, Pal.TextDim, TextAnchor.MiddleCenter);
            UIK.Place(foot.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(1600, 26));
            var ver = UIK.Label(rt, "MVP build · Assets: 0x72 (CC0), Kenney (CC0), Tanner Helland (CC-BY 4.0)", 13, Pal.TextDim, TextAnchor.MiddleRight);
            UIK.Place(ver.rectTransform, new Vector2(1, 0), new Vector2(-16, 12), new Vector2(800, 20));
        }

        void RefreshRealms()
        {
            string[] realms = { "Cinderfall-01", "Emberreach-02" };
            for (int i = 0; i < 2; i++)
                realmButtons[i].GetComponent<Image>().color = realms[i] == realm ? Pal.Hex("6A3A20") : UIK.Btn;
        }

        void Connect()
        {
            if (connecting) return;
            connecting = true;
            StartCoroutine(ConnectRoutine());
        }

        System.Collections.IEnumerator ConnectRoutine()
        {
            string acc = account.text.Trim();
            if (acc.Length == 0) acc = "Traveler" + Random.Range(100, 999);
            status.text = "Authenticating account '" + acc + "'...";
            yield return new WaitForSecondsRealtime(0.5f);
            status.text = "Connecting to realm " + realm + "...";
            yield return new WaitForSecondsRealtime(0.5f);
            status.text = "Synchronizing shared world state...";
            yield return new WaitForSecondsRealtime(0.4f);
            Game.I.Login(acc, realm);
        }
    }

    /// <summary>Animates a UI Image through sprite frames.</summary>
    public class UIAnim : MonoBehaviour
    {
        public Sprite[] frames;
        public float fps = 6f;
        Image img;
        float t;
        void Start() { img = GetComponent<Image>(); }
        void Update()
        {
            if (img == null || frames == null || frames.Length == 0) return;
            t += Time.unscaledDeltaTime * fps;
            img.sprite = frames[(int)t % frames.Length];
        }
    }

    // =====================================================================
    //  Character Selection
    // =====================================================================

    public class CharacterSelectScreen : MonoBehaviour
    {
        UIRoot ui;
        string cls = "warden";
        Faction faction = Faction.AshesOrder;
        InputField nameField;
        Text clsInfo, facInfo;
        readonly List<Button> clsButtons = new List<Button>();
        readonly List<Button> facButtons = new List<Button>();

        public static RectTransform Build(UIRoot ui)
        {
            var bg = UIK.Img(ui.panelLayer.parent, "CharacterSelect", Pal.Void, null, true);
            bg.transform.SetSiblingIndex(1);
            UIK.Stretch(bg.rectTransform);
            var cs = bg.gameObject.AddComponent<CharacterSelectScreen>();
            cs.ui = ui;
            cs.Construct(bg.rectTransform);
            return bg.rectTransform;
        }

        void Construct(RectTransform rt)
        {
            var g = Game.I;
            var acc = g.account;
            var title = UIK.Label(rt, "CHARACTER SELECTION", 40, Pal.Gold, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIK.Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -30), new Vector2(1200, 50));
            var remain = acc.SeasonEnd - System.DateTime.UtcNow;
            var season = UIK.Label(rt, "Realm " + g.server.Realm + " · Account " + acc.accountName + " · <color=#FF6B1A>Season " + acc.season + "</color> — The Great Ashfall in " + Mathf.Max(0, (int)remain.TotalDays) + " days · <color=#F4C430>" + acc.emberSparks + " Ember Sparks</color> · Legacy nodes: " + acc.legacyNodes.Count + (acc.titles.Count > 0 ? " · Titles: " + string.Join(", ", acc.titles.ToArray()) : ""), 17, Color.white, TextAnchor.MiddleCenter);
            UIK.Place(season.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -84), new Vector2(1700, 28));

            // ---- existing character ----
            var left = UIK.Panel(rt, "Existing", Pal.PanelBg);
            UIK.Place(left.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(-560, -30), new Vector2(560, 760));
            var lt = UIK.Label(left.transform, "SEASONAL CHARACTER", 22, Pal.Gold, TextAnchor.UpperCenter, FontStyle.Bold);
            UIK.Place(lt.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(520, 30));
            var c = g.character;
            if (c != null && c.exists)
            {
                var ccls = Classes.Get(c.classId);
                var img = UIK.Img(left.transform, "Portrait", Color.white, Art.First(ccls.sprite + "_idle_anim"));
                UIK.Place(img.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -70), new Vector2(120, 210));
                img.gameObject.AddComponent<UIAnim>().frames = Art.Anim(ccls.sprite + "_idle_anim");
                img.color = ccls.tint;
                var info = UIK.Label(left.transform,
                    "<b><size=26>" + c.name + "</size></b>\nLv. " + c.Level + " " + ccls.name + "\n" + HUD.FactionName(c.faction) +
                    "\n\nAsh Shards: " + c.ashShards + "   Unstable Ember: " + (c.unstableEmber + c.carriedEmber) +
                    "\nRifts cleared: " + c.dungeonClears + "   Bosses: " + c.bossKills + "\nHighest corruption tier: " + (c.highestTierCleared < 0 ? "—" : c.highestTierCleared.ToString()),
                    18, Color.white, TextAnchor.UpperCenter);
                UIK.Place(info.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -300), new Vector2(520, 260));
                var enter = UIK.Button(left.transform, "ENTER WORLD", () => Game.I.EnterWorld(), 24);
                UIK.Place((RectTransform)enter.transform, new Vector2(0.5f, 0), new Vector2(0, 90), new Vector2(460, 60));
                enter.GetComponent<Image>().color = Pal.Hex("4A2615");
                var del = UIK.Button(left.transform, "Delete character", () => ui.Confirm("Delete " + c.name + "?", "This seasonal character and all its gear will be lost.\nYour account Legacy (Ember Sparks, titles, cosmetics) is kept.", () =>
                {
                    CharacterData.Delete();
                    Game.I.character = new CharacterData();
                    Game.I.ShowCharacterSelect();
                }), 16);
                UIK.Place((RectTransform)del.transform, new Vector2(0.5f, 0), new Vector2(0, 28), new Vector2(260, 40));
            }
            else
            {
                var none = UIK.Label(left.transform, "No character this season.\n\nThe Great Ashfall consumed all who came before.\nCreate a new hero on the right — your Legacy Mastery carries over.", 18, Pal.TextDim, TextAnchor.MiddleCenter);
                UIK.Stretch(none.rectTransform, 20, 20, 60, 60);
            }

            // ---- new character ----
            var right = UIK.Panel(rt, "Create", Pal.PanelBg);
            UIK.Place(right.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(300, -30), new Vector2(940, 760));
            var rtl = UIK.Label(right.transform, c != null && c.exists ? "CREATE NEW CHARACTER (replaces current)" : "CREATE NEW CHARACTER", 22, Pal.Gold, TextAnchor.UpperCenter, FontStyle.Bold);
            UIK.Place(rtl.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(900, 30));
            var nl = UIK.Label(right.transform, "Name", 16, Pal.TextDim);
            UIK.Place(nl.rectTransform, new Vector2(0, 1), new Vector2(30, -58), new Vector2(200, 24));
            nameField = UIK.Input(right.transform, "Character name", 20);
            nameField.characterLimit = 14;
            UIK.Place((RectTransform)nameField.transform, new Vector2(0, 1), new Vector2(30, -84), new Vector2(420, 42));

            var cl = UIK.Label(right.transform, "Base Archetype", 16, Pal.TextDim);
            UIK.Place(cl.rectTransform, new Vector2(0, 1), new Vector2(30, -140), new Vector2(300, 24));
            string[] ids = { "warden", "weaver", "stalker" };
            for (int i = 0; i < 3; i++)
            {
                var def = Classes.Get(ids[i]);
                string id = ids[i];
                var b = UIK.Button(right.transform, "", () => { if (Classes.Get(id).playableInMVP) { cls = id; RefreshInfo(); } else EventBus.ShowToast("Shadow-Stalker arrives after the MVP (Full Vision).", Pal.TextDim); }, 17);
                UIK.Place((RectTransform)b.transform, new Vector2(0, 1), new Vector2(30 + i * 290, -168), new Vector2(280, 180));
                var icon = UIK.Img(b.transform, "Icon", def.playableInMVP ? Color.white : new Color(0.3f, 0.3f, 0.3f), Art.First(def.sprite + "_idle_anim"));
                UIK.Place(icon.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -10), new Vector2(64, 112));
                icon.gameObject.AddComponent<UIAnim>().frames = def.playableInMVP ? Art.Anim(def.sprite + "_idle_anim") : null;
                var t = b.GetComponentInChildren<Text>();
                t.alignment = TextAnchor.LowerCenter;
                t.text = "<b>" + def.name + "</b>\n<size=14>" + def.role + (def.playableInMVP ? "" : " · Post-MVP") + "</size>";
                clsButtons.Add(b);
            }
            clsInfo = UIK.Label(right.transform, "", 16, Color.white, TextAnchor.UpperLeft);
            UIK.Place(clsInfo.rectTransform, new Vector2(0, 1), new Vector2(30, -360), new Vector2(880, 140));

            var fl = UIK.Label(right.transform, "Faction", 16, Pal.TextDim);
            UIK.Place(fl.rectTransform, new Vector2(0, 1), new Vector2(30, -500), new Vector2(300, 24));
            Faction[] facs = { Faction.AshesOrder, Faction.EmberVanguard };
            for (int i = 0; i < 2; i++)
            {
                Faction f = facs[i];
                var b = UIK.Button(right.transform, f == Faction.AshesOrder ? "The Ashes Order" : "The Ember Vanguard", () => { faction = f; RefreshInfo(); }, 18);
                UIK.Place((RectTransform)b.transform, new Vector2(0, 1), new Vector2(30 + i * 440, -528), new Vector2(430, 44));
                facButtons.Add(b);
            }
            facInfo = UIK.Label(right.transform, "", 15, Pal.TextDim, TextAnchor.UpperLeft);
            UIK.Place(facInfo.rectTransform, new Vector2(0, 1), new Vector2(30, -580), new Vector2(880, 60));

            var create = UIK.Button(right.transform, "CREATE & ENTER WORLD", () =>
            {
                string n = nameField.text.Trim();
                if (n.Length < 2) { EventBus.ShowToast("Choose a name of at least 2 characters.", Pal.Red); return; }
                string cleaned = Game.I.server.filter.Sanitize(n);
                if (cleaned != n) { EventBus.ShowToast("That name contains prohibited words.", Pal.Red); return; }
                Game.I.CreateCharacter(n, cls, faction);
            }, 22);
            UIK.Place((RectTransform)create.transform, new Vector2(0.5f, 0), new Vector2(0, 24), new Vector2(480, 58));
            create.GetComponent<Image>().color = Pal.Hex("4A2615");

            var back = UIK.Button(rt, "< Log out", () => Game.I.ShowTitle(), 18);
            UIK.Place((RectTransform)back.transform, new Vector2(0, 1), new Vector2(20, -20), new Vector2(160, 42));
            RefreshInfo();
        }

        void RefreshInfo()
        {
            var def = Classes.Get(cls);
            string[] ids = { "warden", "weaver", "stalker" };
            for (int i = 0; i < clsButtons.Count; i++)
                clsButtons[i].GetComponent<Image>().color = ids[i] == cls ? Pal.Hex("6A3A20") : UIK.Btn;
            for (int i = 0; i < facButtons.Count; i++)
                facButtons[i].GetComponent<Image>().color = (i == 0 ? Faction.AshesOrder : Faction.EmberVanguard) == faction ? Pal.Hex("6A3A20") : UIK.Btn;
            clsInfo.text = "<b><color=#F4C430>" + def.name + "</color></b> — " + def.lore +
                "\nHP " + def.hp + " (+" + def.hpG + "/lv) · Ember " + def.ember + " · ATK " + def.atk + " (+" + def.atkG + ") · Armor " + def.armor + " (+" + def.armorG + ") · Speed " + def.speed + " m/s" +
                "\n<color=#FF6B1A>Signature — " + def.signature + ":</color> " + def.signatureDesc +
                "\n<color=#00A8E8>At Level 15, bind a second soul to become a Hybrid (Warden + Weaver = Hellblade).</color>";
            facInfo.text = faction == Faction.AshesOrder
                ? "The Ashes Order believes the seasonal reset is a necessary natural law that purges the world of corruption."
                : "The Ember Vanguard rebels against the cycle, attempting to harness Ember energy to preserve civilization indefinitely.";
        }
    }

    // =====================================================================
    //  Settings (does not pause the online world)
    // =====================================================================

    public static class SettingsPanel
    {
        public static bool Rebinding;
        static int tab;

        public static RectTransform Build(UIRoot ui)
        {
            RectTransform body;
            var w = Frame.Window(ui.panelLayer, "SETTINGS  <size=16><color=#A8A9B4>(the online world keeps running)</color></size>", new Vector2(1120, 780), out body, ui.CloseAllPanels);
            string[] tabs = { "Controls", "Audio & Visual", "Chat", "System" };
            for (int i = 0; i < tabs.Length; i++)
            {
                int idx = i;
                var b = UIK.Button(body, tabs[i], () => { tab = idx; ui.RefreshPanel(); }, 18);
                UIK.Place((RectTransform)b.transform, new Vector2(0, 1), new Vector2(i * 210, 0), new Vector2(200, 40));
                if (i == tab) b.GetComponent<Image>().color = Pal.Hex("6A3A20");
            }
            var content = UIK.Node(body, "Content");
            UIK.Stretch(content, 0, 0, 52, 0);
            var s = Game.I.settings;
            switch (tab)
            {
                case 0: Controls(ui, content, s); break;
                case 1: AudioVisual(content, s); break;
                case 2: Chat(ui, content, s); break;
                default: SystemTab(ui, content); break;
            }
            return w;
        }

        static void SliderRow(Transform parent, string label, float min, float max, float value, string fmt, System.Action<float> set)
        {
            var row = UIK.HRow(parent, label, 40, 12);
            var l = UIK.Label(row.transform, label, 17, Color.white);
            UIK.Size(l, 36, 36, 360);
            var val = UIK.Label(row.transform, "", 17, Pal.Gold, TextAnchor.MiddleRight);
            System.Func<float, string> f = v => fmt == "x" ? v.ToString("0.0") + "x" : fmt == "%" ? Mathf.RoundToInt(v * 100) + "%" : v.ToString("0.00");
            val.text = f(value);
            var sl = UIK.Slider(row.transform, min, max, value, v => { set(v); val.text = f(v); Game.I.settings.Save(); });
            UIK.Size(sl, 36, 36, 460);
            UIK.Size(val, 36, 36, 90);
            val.transform.SetAsLastSibling();
        }

        static VerticalLayoutGroup Column(Transform parent)
        {
            var vl = parent.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 8; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            return vl;
        }

        static void Controls(UIRoot ui, RectTransform content, GameSettings s)
        {
            var left = UIK.Node(content, "Binds");
            left.anchorMin = new Vector2(0, 0); left.anchorMax = new Vector2(0.55f, 1); left.offsetMin = Vector2.zero; left.offsetMax = new Vector2(-12, 0);
            ScrollRect sr;
            var list = UIK.Scroll(left, "List", out sr, 4);
            UIK.Stretch((RectTransform)sr.transform);
            foreach (GameAction a in System.Enum.GetValues(typeof(GameAction)))
            {
                var row = UIK.HRow(list, a.ToString(), 36, 8);
                UIK.Size(UIK.Label(row.transform, InputMap.ActionLabel(a), 16, Color.white), 32, 32, 300);
                var act = a;
                Button b = null;
                b = UIK.Button(row.transform, (a == GameAction.PvPToggle ? "Alt + " : "") + InputMap.CodeName(s.GetBinding(a)), () =>
                {
                    if (act == GameAction.Settings) { EventBus.ShowToast("ESC is reserved for the Settings menu.", Pal.TextDim); return; }
                    UIK.SetButtonText(b, "Press a key... (ESC cancels)");
                    var rl = b.gameObject.AddComponent<RebindListener>();
                    rl.action = act;
                    rl.ui = ui;
                    Rebinding = true;
                }, 16);
                UIK.Size(b, 32, 32, 220);
            }
            var right = UIK.Node(content, "Sens");
            right.anchorMin = new Vector2(0.55f, 0); right.anchorMax = new Vector2(1, 1); right.offsetMin = Vector2.zero; right.offsetMax = Vector2.zero;
            Column(right);
            Frame.Para(right, "<b>Aim & Camera</b>", 18);
            SliderRow(right, "Aim Sensitivity", 0.1f, 3f, s.aimSensitivity, "x", v => s.aimSensitivity = v);
            SliderRow(right, "Gamepad Deadzone", 0.05f, 0.25f, s.deadzone, "%", v => s.deadzone = v);
            SliderRow(right, "Camera Follow Smoothing", 0f, 1f, s.cameraSmoothing, "%", v => s.cameraSmoothing = v);
            Frame.Para(right, "\n<color=#A8A9B4>Click a binding then press a key or mouse button. Conflicts are detected automatically and the two actions are swapped.\nGamepad: Left Stick move · Right Stick aim · RT primary · LT core · X/Y/B skills · A dodge · D-Pad Up potion · D-Pad Down interact · Select (hold) PvP.</color>", 15);
            UIK.Size(UIK.Button(right, "Reset all bindings to default", () => { s.ResetBindings(); s.Save(); ui.RefreshPanel(); }, 16), 40);
        }

        static void AudioVisual(RectTransform content, GameSettings s)
        {
            Column(content);
            Frame.Para(content, "<b>Audio Mix</b>", 18);
            SliderRow(content, "Master Volume", 0f, 1f, s.master, "%", v => s.master = v);
            SliderRow(content, "Music (BGM)", 0f, 1f, s.bgm, "%", v => s.bgm = v);
            SliderRow(content, "Combat SFX", 0f, 1f, s.sfx, "%", v => s.sfx = v);
            SliderRow(content, "Boss Alerts", 0f, 1f, s.bossAlerts, "%", v => s.bossAlerts = v);
            Frame.Para(content, "\n<b>Visual Clutter</b>", 18);
            SliderRow(content, "Ally Spell Opacity", 0.25f, 1f, s.allySpellOpacity, "%", v => s.allySpellOpacity = v);
            var t1 = UIK.Toggle(content, "Screen shake", s.screenShake, v => { s.screenShake = v; s.Save(); });
            UIK.Size(t1, 30);
            var t2 = UIK.Toggle(content, "Floating damage numbers on enemies", s.damageNumbers, v => { s.damageNumbers = v; s.Save(); });
            UIK.Size(t2, 30);
            Frame.Para(content, "\n<color=#A8A9B4>Boss telegraphs always combine color with shape (rings, cones, fill animation) and are paired with an audio chime and -4 dB music ducking.</color>", 15);
        }

        static void Chat(UIRoot ui, RectTransform content, GameSettings s)
        {
            Column(content);
            var t = UIK.Toggle(content, "Automated profanity & sensitive word filter (***)", s.profanityFilter, v => { s.profanityFilter = v; s.Save(); });
            UIK.Size(t, 32);
            Frame.Para(content, "\nMuted / blocked players: " + (s.mutedPlayers.Count == 0 ? "<color=#A8A9B4>none</color>" : string.Join(", ", s.mutedPlayers.ToArray())), 17);
            foreach (var m in s.mutedPlayers.ToArray())
            {
                string name = m;
                UIK.Size(UIK.Button(content, "Unmute " + m, () => { s.mutedPlayers.Remove(name); s.Save(); ui.RefreshPanel(); }, 16), 36);
            }
            Frame.Para(content, "\n<b>Channels</b>\n[World] /all — every online player on the realm\n[Zone] /z — players in the same map instance, with 3s chat bubbles\n[Party] /p — your optional co-op party (1–4 players)\n[Whisper] /w Name message — private 1-to-1, /r to reply\n\nOther: /invite Name · /kick Name · /leave · /mute Name · /unmute Name · /who · /help", 16);
        }

        static void SystemTab(UIRoot ui, RectTransform content)
        {
            Column(content);
            var g = Game.I;
            bool inWorld = g.screen == GameScreen.InWorld;
            if (inWorld)
            {
                bool inHub = ZoneController.Current != null && ZoneController.Current.id == ZoneId.Sanctuary;
                if (!inHub) UIK.Size(UIK.Button(content, "Return to Sanctuary of Cinders (abandon instance)", () => ui.Confirm("Leave this zone?", "Return to the Sanctuary now? In a dungeon you will forfeit the Boss Chest.", () => { ui.CloseAllPanels(); g.ReturnToHub(); }), 17), 42);
                UIK.Size(UIK.Button(content, "Character Selection", () => { g.SaveAll(); ui.CloseAllPanels(); g.ShowCharacterSelect(); }, 17), 42);
                UIK.Size(UIK.Button(content, "Log out to Title Screen", () => { g.SaveAll(); ui.CloseAllPanels(); g.ShowTitle(); }, 17), 42);
            }
            UIK.Size(UIK.Button(content, "Credits & Asset Licenses", () => ui.TogglePanel("credits"), 17), 42);
            UIK.Size(UIK.Button(content, "Quit Game", () => { g.SaveAll(); Application.Quit(); }, 17), 42);
            if (inWorld && g.character != null && g.character.exists)
            {
                Frame.Para(content, "\n<b><color=#FF6B1A>Debug / Demo tools</color></b> <color=#A8A9B4>(for MVP acceptance testing)</color>", 17);
                var row = UIK.HRow(content, "Debug1", 40);
                UIK.Button(row.transform, "+2000 XP", () => g.GrantXP(2000), 16);
                UIK.Button(row.transform, "Jump to Lv.15", () => { if (g.character.Level < 15) g.GrantXP(CombatMath.XPRequired(15) - g.character.xp); }, 16);
                UIK.Button(row.transform, "+500 Ash Shards", () => { g.character.ashShards += 500; EventBus.FireCurrency(); }, 16);
                UIK.Button(row.transform, "+100 Unstable Ember", () => { g.character.unstableEmber += 100; g.character.emberEarned += 100; EventBus.FireCurrency(); }, 16);
                var row2 = UIK.HRow(content, "Debug2", 40);
                UIK.Button(row2.transform, "Spawn random loot", () => { if (g.player != null) LootDrop.Create(ItemDB.Generate(g.character.Level, 3f), g.player.Pos + Vector2.right * 1.5f); }, 16);
                UIK.Button(row2.transform, "Spawn World Boss now", () =>
                {
                    var fz = ZoneController.Current as FrontierZone;
                    if (fz == null) { EventBus.ShowToast("Travel to the Contested Frontier first.", Pal.TextDim); return; }
                    fz.bossTimer = 0.1f;
                }, 16);
                UIK.Button(row2.transform, "Trigger Ashfall Reset", () => { ui.CloseAllPanels(); ui.TogglePanel("season"); }, 16);
            }
        }
    }

    /// <summary>Waits for the next key / mouse press and assigns it, with conflict detection.</summary>
    public class RebindListener : MonoBehaviour
    {
        public GameAction action;
        public UIRoot ui;
        int frames;

        void Update()
        {
            if (++frames < 3) return; // ignore the click that started listening
            int code = InputMap.PollAnyCode();
            if (code < 0) return;
            SettingsPanel.Rebinding = false;
            if (code == (int)UnityEngine.InputSystem.Key.Escape) { ui.RefreshPanel(); Destroy(this); return; }
            var conflict = Game.I.settings.SetBinding(action, code);
            Game.I.settings.Save();
            if (conflict.HasValue)
                EventBus.ShowToast("Key conflict: " + InputMap.ActionLabel(conflict.Value) + " used " + InputMap.CodeName(code) + " — the bindings were swapped.", Pal.Gold);
            else
                EventBus.ShowToast(InputMap.ActionLabel(action) + " bound to " + InputMap.CodeName(code), Pal.Heal);
            ui.RefreshPanel();
            Destroy(this);
        }
    }

    // =====================================================================
    //  Credits
    // =====================================================================

    public static class CreditsPanel
    {
        public static RectTransform Build(UIRoot ui)
        {
            RectTransform body;
            var w = Frame.Window(ui.panelLayer, "CREDITS & ASSET LICENSES", new Vector2(1100, 760), out body, ui.CloseAllPanels);
            var text =
                "<b><size=22><color=#FF6B1A>ELDORIA: ASHFALL CHRONICLES</color></size></b>\n" +
                "Game Programming — Assignment (HCMUT, Faculty of Computer Science and Engineering)\n" +
                "Team: Nguyen Hoang Thong · Pham Minh Triet · Nguyen Le Duc Phu   ·   Advisor: Dr. Phan Tran Minh Khue\n\n" +
                "<b><color=#F4C430>Art</color></b>\n" +
                "· \"16x16 DungeonTileset II\" by Robert Norenberg (0x72) — CC0 1.0 — https://0x72.itch.io/dungeontileset-ii\n" +
                "· \"Explosion Animations Pack\" by Luis Zuno (ansimuz) — CC0 1.0 — https://ansimuz.itch.io/explosion-animations-pack\n" +
                "· Procedural telegraphs, glows, shield/amulet icons — generated in code by the team\n\n" +
                "<b><color=#F4C430>Audio</color></b>\n" +
                "· Kenney \"RPG Audio\", \"Impact Sounds\", \"Digital Audio\", \"Music Jingles\", \"Voiceover Pack: Fighter\" — CC0 1.0 — https://kenney.nl\n" +
                "· Music by Tanner Helland — \"Familiar Roads\", \"Deeper\", \"Retribution\", \"Dark Knight\", \"A Memory Away\" —\n   CC BY 4.0 — https://github.com/tannerhelland/free-music\n\n" +
                "<b><color=#F4C430>Code</color></b>\n" +
                "· All gameplay, physics, AI (HFSM, A*, Boids, squad blackboard), combat formulas, loot, networking simulation and UI written for this project.\n" +
                "· Built with Unity 6 (URP 2D, Input System, Tilemap).\n\n" +
                "<color=#A8A9B4>Full license details: Assets/Eldoria/CREDITS.md</color>";
            var t = UIK.Label(body, text, 16, Color.white, TextAnchor.UpperLeft);
            UIK.Stretch(t.rectTransform);
            return w;
        }
    }
}
