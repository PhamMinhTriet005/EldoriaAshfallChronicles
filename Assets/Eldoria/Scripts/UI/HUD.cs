using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Eldoria
{
    /// <summary>Combat HUD (GDD Fig. 6.1): vitals, zone/party/PvP info, boss + poise bar, skill bar, currencies, buffs.</summary>
    public class HUD : MonoBehaviour
    {
        UIRoot ui;
        Text header, hpText, emberText, xpText, zoneText, objectiveText, timerText, partyText, pvpText, currencyText, buffText, hintText, promptText, centerText, realmText;
        Image hpFill, shieldFill, emberFill, xpFill;
        RectTransform bossRoot;
        Text bossName, bossHpText, poiseText;
        Image bossFill, poiseFill;
        Image channelFill;
        RectTransform channelRoot;
        readonly SkillSlot[] slots = new SkillSlot[8];

        class SkillSlot
        {
            public Image bg, icon, cd;
            public Text key, cost, label;
        }

        public static HUD Build(UIRoot ui)
        {
            var rt = UIK.Stretch(UIK.Node(ui.hudLayer, "HUD"));
            var h = rt.gameObject.AddComponent<HUD>();
            h.ui = ui;
            h.Construct(rt);
            return h;
        }

        void Construct(RectTransform rt)
        {
            // ---- top-left vitals ----
            var vit = UIK.Panel(rt, "Vitals", new Color(0.06f, 0.06f, 0.09f, 0.8f));
            UIK.Place(vit.rectTransform, new Vector2(0, 1), new Vector2(16, -16), new Vector2(470, 132));
            vit.raycastTarget = false;
            header = UIK.Label(vit.transform, "", 20, Pal.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIK.Place(header.rectTransform, new Vector2(0, 1), new Vector2(12, -6), new Vector2(450, 26));
            RectTransform r;
            hpFill = UIK.Bar(vit.transform, "HP", Pal.Hex("3A1218"), Pal.Red, out r);
            UIK.Place(r, new Vector2(0, 1), new Vector2(12, -36), new Vector2(446, 26));
            shieldFill = UIK.Img(r, "Shield", Pal.Shield.WithA(0.55f));
            hpText = UIK.Label(r, "", 16, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIK.Stretch(hpText.rectTransform);
            emberFill = UIK.Bar(vit.transform, "Ember", Pal.Hex("3A2210"), Pal.Ember, out r);
            UIK.Place(r, new Vector2(0, 1), new Vector2(12, -68), new Vector2(446, 20));
            emberText = UIK.Label(r, "", 14, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIK.Stretch(emberText.rectTransform);
            xpFill = UIK.Bar(vit.transform, "XP", Pal.Hex("10283A"), Pal.Azure, out r);
            UIK.Place(r, new Vector2(0, 1), new Vector2(12, -94), new Vector2(446, 10));
            xpText = UIK.Label(vit.transform, "", 13, Pal.TextDim, TextAnchor.MiddleLeft);
            UIK.Place(xpText.rectTransform, new Vector2(0, 1), new Vector2(12, -106), new Vector2(446, 20));

            // ---- zone / party info ----
            zoneText = UIK.Label(rt, "", 19, Color.white, TextAnchor.UpperLeft, FontStyle.Bold);
            UIK.Place(zoneText.rectTransform, new Vector2(0, 1), new Vector2(20, -158), new Vector2(560, 50));
            objectiveText = UIK.Label(rt, "", 15, Pal.TextDim, TextAnchor.UpperLeft);
            UIK.Place(objectiveText.rectTransform, new Vector2(0, 1), new Vector2(20, -208), new Vector2(520, 44));
            timerText = UIK.Label(rt, "", 26, Pal.Azure, TextAnchor.UpperLeft, FontStyle.Bold);
            UIK.Place(timerText.rectTransform, new Vector2(0, 1), new Vector2(20, -252), new Vector2(400, 32));
            pvpText = UIK.Label(rt, "", 16, Pal.Heal, TextAnchor.UpperLeft, FontStyle.Bold);
            UIK.Place(pvpText.rectTransform, new Vector2(0, 1), new Vector2(20, -288), new Vector2(520, 24));
            partyText = UIK.Label(rt, "", 15, Color.white, TextAnchor.UpperLeft);
            UIK.Place(partyText.rectTransform, new Vector2(0, 1), new Vector2(20, -314), new Vector2(420, 110));

            realmText = UIK.Label(rt, "", 14, Pal.TextDim, TextAnchor.UpperRight);
            UIK.Place(realmText.rectTransform, new Vector2(1, 1), new Vector2(-16, -12), new Vector2(600, 22));

            // ---- boss bar ----
            bossRoot = UIK.Node(rt, "Boss");
            UIK.Place(bossRoot, new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(760, 92));
            var bbg = UIK.Img(bossRoot, "bg", new Color(0.05f, 0.03f, 0.04f, 0.75f));
            UIK.Stretch(bbg.rectTransform);
            bossName = UIK.Label(bossRoot, "", 20, Pal.Red, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIK.Place(bossName.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -2), new Vector2(740, 26));
            bossFill = UIK.Bar(bossRoot, "BossHP", Pal.Hex("2A0A10"), Pal.Red, out r);
            UIK.Place(r, new Vector2(0.5f, 1), new Vector2(0, -30), new Vector2(720, 24));
            bossHpText = UIK.Label(r, "", 15, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIK.Stretch(bossHpText.rectTransform);
            poiseFill = UIK.Bar(bossRoot, "Poise", Pal.Hex("2A2410"), Pal.Gold, out r);
            UIK.Place(r, new Vector2(0.5f, 1), new Vector2(0, -60), new Vector2(720, 12));
            poiseText = UIK.Label(bossRoot, "", 13, Pal.Gold, TextAnchor.MiddleCenter);
            UIK.Place(poiseText.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -72), new Vector2(720, 18));
            bossRoot.gameObject.SetActive(false);

            // ---- skill bar ----
            string[] defaults = { "Primary", "Core", "Skill 1", "Skill 2", "Hybrid", "Dodge", "Potion", "Interact" };
            float w = 76, gap = 10;
            float total = 8 * w + 7 * gap;
            for (int i = 0; i < 8; i++)
            {
                var s = new SkillSlot();
                s.bg = UIK.Panel(rt, "Slot" + i, new Color(0.08f, 0.08f, 0.11f, 0.92f));
                s.bg.raycastTarget = false;
                UIK.Place(s.bg.rectTransform, new Vector2(0.5f, 0), new Vector2(-total / 2 + w / 2 + i * (w + gap), 34), new Vector2(w, w));
                s.icon = UIK.Img(s.bg.transform, "Icon", Color.white, null);
                UIK.Stretch(s.icon.rectTransform, 12, 12, 12, 12);
                s.icon.preserveAspect = true;
                s.cd = UIK.Img(s.bg.transform, "CD", new Color(0, 0, 0, 0.7f));
                s.key = UIK.Label(s.bg.transform, "", 14, Pal.Gold, TextAnchor.UpperLeft, FontStyle.Bold);
                UIK.Stretch(s.key.rectTransform, 4, 2, 2, 2);
                s.cost = UIK.Label(s.bg.transform, "", 13, Pal.Ember, TextAnchor.LowerRight, FontStyle.Bold);
                UIK.Stretch(s.cost.rectTransform, 2, 4, 2, 2);
                s.label = UIK.Label(rt, defaults[i], 12, Pal.TextDim, TextAnchor.UpperCenter);
                UIK.Place(s.label.rectTransform, new Vector2(0.5f, 0), new Vector2(-total / 2 + w / 2 + i * (w + gap), 12), new Vector2(w + 10, 20));
                slots[i] = s;
            }

            promptText = UIK.Label(rt, "", 20, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIK.Place(promptText.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 128), new Vector2(900, 30));
            channelRoot = UIK.Node(rt, "Channel");
            UIK.Place(channelRoot, new Vector2(0.5f, 0), new Vector2(0, 164), new Vector2(360, 16));
            channelFill = UIK.Bar(channelRoot, "Fill", Pal.Hex("2A0A10"), Pal.Red, out r);
            UIK.Stretch(r);
            channelRoot.gameObject.SetActive(false);
            centerText = UIK.Label(rt, "", 34, Pal.Red, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIK.Place(centerText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0, 80), new Vector2(1000, 50));

            // ---- bottom-right ----
            currencyText = UIK.Label(rt, "", 18, Color.white, TextAnchor.LowerRight, FontStyle.Bold);
            UIK.Place(currencyText.rectTransform, new Vector2(1, 0), new Vector2(-18, 56), new Vector2(640, 28));
            buffText = UIK.Label(rt, "", 15, Pal.Shield, TextAnchor.LowerRight);
            UIK.Place(buffText.rectTransform, new Vector2(1, 0), new Vector2(-18, 86), new Vector2(640, 48));
            hintText = UIK.Label(rt, "", 14, Pal.TextDim, TextAnchor.LowerRight);
            UIK.Place(hintText.rectTransform, new Vector2(1, 0), new Vector2(-18, 22), new Vector2(760, 26));
        }

        public void OnZone(ZoneController z) { }

        static string K(GameAction a) { return InputMap.CodeName(Game.I.settings.GetBinding(a)); }

        void Update()
        {
            var g = Game.I;
            if (g == null) return;
            var p = g.player;
            var c = g.character;
            var z = ZoneController.Current;
            realmText.text = "Realm " + g.server.Realm + " · ONLINE · " + g.server.OnlineCount.ToString("N0") + " players · Season " + g.account.season;
            if (p == null || c == null) return;

            header.text = "Lv. " + c.Level + " " + p.cls.name + "  <color=#E6E6E6>" + c.name + "</color>" + (string.IsNullOrEmpty(g.account.activeTitle) ? "" : " <color=#A8A9B4>«" + g.account.activeTitle + "»</color>");
            UIK.SetFill(hpFill, p.HPFrac);
            float sh = p.maxHP > 0 ? Mathf.Clamp01(p.shield / p.maxHP) : 0;
            var srt = shieldFill.rectTransform;
            srt.anchorMin = new Vector2(0, 0); srt.anchorMax = new Vector2(sh, 0.35f); srt.offsetMin = srt.offsetMax = Vector2.zero;
            hpText.text = "HP " + Mathf.CeilToInt(p.hp) + " / " + Mathf.CeilToInt(p.maxHP) + (p.shield > 0 ? "  <color=#9FD8FF>(+" + Mathf.CeilToInt(p.shield) + " shield)</color>" : "");
            UIK.SetFill(emberFill, p.maxEmber > 0 ? p.ember / p.maxEmber : 0);
            emberText.text = "Ember " + Mathf.FloorToInt(p.ember) + " / " + Mathf.RoundToInt(p.maxEmber);
            int L = c.Level;
            int cur = CombatMath.XPRequired(L), next = CombatMath.XPRequired(L + 1);
            float xf = L >= CombatMath.MaxLevel ? 1f : (float)(c.xp - cur) / Mathf.Max(1, next - cur);
            UIK.SetFill(xpFill, xf);
            xpText.text = L >= CombatMath.MaxLevel ? "Max level (20)" : "XP " + c.xp + " / " + next + "  (Eq. 3.1: floor(100 x L^1.75))";

            if (z != null)
            {
                zoneText.text = "ZONE: " + z.zoneName + (z.zoneLevel > 1 && !z.safeZone ? " (Zone Lv. " + z.zoneLevel + ")" : "") + "\n<size=15><color=#A8A9B4>" + z.stageText + "</color></size>";
                objectiveText.text = z.objective;
                timerText.text = z.timer >= 0f ? "Rift Stability " + Util.FormatTime(z.timer) : "";
                timerText.color = z.timer >= 0f && z.timer < 120f ? Pal.Red : Pal.Azure;
            }

            // PvP & party
            if (z != null && z.pvpZone)
            {
                pvpText.text = "[Alt+" + K(GameAction.PvPToggle) + "] PvP: " + (p.pvpFlagged ? "<color=#D91E36>ON (Hostile)</color>" : "<color=#6FE36F>OFF</color>") + "   Faction: " + FactionName(c.faction);
            }
            else pvpText.text = "Faction: " + FactionName(c.faction) + "   PvP: " + (z != null && z.safeZone ? "Safe Zone" : "Disabled here");
            var party = g.server.party;
            var sb = new StringBuilder();
            sb.Append("<b>Party: " + party.Count + "/4</b>" + (party.Count > 1 ? "  <color=#A8A9B4>(aura +" + (4 * (party.Count - 1)) + "%)</color>" : "  <color=#A8A9B4>(/invite Name)</color>"));
            if (z != null)
                foreach (var m in party.members)
                {
                    var b = z.FindBot(m.name);
                    string hp = b != null ? (b.isDead ? "<color=#D91E36>DEAD</color>" : Mathf.RoundToInt(b.HPFrac * 100) + "%") : "elsewhere";
                    sb.Append("\n  " + m.name + "  Lv." + m.level + "  " + hp);
                }
            partyText.text = sb.ToString();

            // Boss
            var boss = z != null ? z.ActiveBoss : null;
            bossRoot.gameObject.SetActive(boss != null);
            if (boss != null)
            {
                bossName.text = "BOSS: " + boss.displayName.ToUpper() + " (" + boss.phaseLabel + ")";
                UIK.SetFill(bossFill, boss.HPFrac);
                bossHpText.text = "HP " + Mathf.CeilToInt(boss.hp).ToString("N0") + " / " + Mathf.CeilToInt(boss.maxHP).ToString("N0") + " (" + Mathf.RoundToInt(boss.HPFrac * 100) + "%)" + (boss.invulnerable ? "  <color=#9FD8FF>SHIELDED</color>" : "");
                UIK.SetFill(poiseFill, boss.poise / 100f);
                poiseText.text = boss.staggered ? "STAGGERED! +30% DAMAGE TAKEN" : "POISE / STAGGER: " + Mathf.RoundToInt(boss.poise) + "%";
                poiseText.color = boss.staggered ? Pal.Gold : Pal.Hex("D8C27A");
                if (boss.IgniteStacks > 0) bossName.text += "  <color=#FF6B1A>[Ignite x" + boss.IgniteStacks + "]</color>";
            }

            // Skill slots
            GameAction[] acts = { GameAction.Primary, GameAction.Core, GameAction.Skill1, GameAction.Skill2, GameAction.Skill3, GameAction.Dodge, GameAction.Potion, GameAction.Interact };
            for (int i = 0; i < 8; i++)
            {
                var s = slots[i];
                s.key.text = "[" + K(acts[i]) + "]";
                float frac = 0f;
                if (i < 5 && p.skills[i] != null)
                {
                    var sk = p.skills[i];
                    s.icon.sprite = Art.Get(sk.icon) ?? Art.Square;
                    s.icon.color = sk.locked ? new Color(0.35f, 0.35f, 0.35f) : sk.iconTint;
                    frac = sk.CooldownFrac(p);
                    s.cost.text = sk.emberCost > 0 ? Mathf.RoundToInt(sk.emberCost).ToString() : "";
                    s.label.text = sk.locked ? "Locked" : sk.name;
                    if (!sk.locked && p.ember < sk.emberCost) s.icon.color = new Color(0.6f, 0.45f, 0.4f);
                }
                else if (i == 5)
                {
                    s.icon.sprite = Art.First(p.cls.sprite + "_run_anim"); s.icon.color = Pal.Azure;
                    frac = p.dodgeCd / p.dodgeCooldown; s.cost.text = ""; s.label.text = "Dodge";
                }
                else if (i == 6)
                {
                    s.icon.sprite = Art.Get("flask_big_red"); s.icon.color = c.potions > 0 ? Color.white : new Color(0.4f, 0.4f, 0.4f);
                    s.cost.text = "x" + c.potions; s.label.text = "Potion (1/" + K(GameAction.Potion) + ")";
                }
                else
                {
                    s.icon.sprite = Art.Get("button_blue_off") ?? Art.Square; s.icon.color = p.focus != null ? Color.white : new Color(0.4f, 0.4f, 0.4f);
                    s.cost.text = ""; s.label.text = "Interact";
                }
                var crt = s.cd.rectTransform;
                crt.anchorMin = Vector2.zero; crt.anchorMax = new Vector2(1, Mathf.Clamp01(frac)); crt.offsetMin = crt.offsetMax = Vector2.zero;
            }

            promptText.text = p.focus != null && !p.isDead ? "[" + K(GameAction.Interact) + "] " + p.focus.prompt : "";
            channelRoot.gameObject.SetActive(p.pvpChannel > 0f);
            if (p.pvpChannel > 0f) UIK.SetFill(channelFill, 1f - p.pvpChannel / 10f);
            centerText.text = p.isDead ? "YOU HAVE FALLEN" : (p.pvpChannel > 0 ? "Channeling PvP flag... " + Mathf.CeilToInt(p.pvpChannel) + "s" : "");
            centerText.color = p.isDead ? Pal.Red : Pal.Gold;

            currencyText.text = "Ash Shards: <color=#E6E6E6>" + c.ashShards + "</color>  |  Unstable Ember: <color=#FF6B1A>" + c.unstableEmber + "</color>" +
                (c.carriedEmber > 0 ? " <color=#FF8A3D>(+" + c.carriedEmber + " unbanked)</color>" : "") + "  |  Sparks: <color=#F4C430>" + g.account.emberSparks + "</color>";
            var bs = new StringBuilder("Buffs: ");
            int nb = 0;
            if (p.shield > 0) { bs.Append("[Ash Barrier] "); nb++; }
            foreach (var b in p.buffs) { bs.Append("[" + b.label + "] "); nb++; }
            if (p.IgniteStacks > 0) { bs.Append("<color=#FF6B1A>[Burning x" + p.IgniteStacks + "]</color> "); nb++; }
            if (party.Count > 1) { bs.Append("[Party Aura] "); nb++; }
            if (g.account.RegionalBuffActive(c.faction)) { bs.Append("<color=#F4C430>[Regional Dominance +15% drops]</color> "); nb++; }
            if (p.iframes > 0) { bs.Append("<color=#00A8E8>[i-frames]</color> "); nb++; }
            buffText.text = nb > 0 ? bs.ToString() : "";
            hintText.text = "[" + K(GameAction.Inventory) + "] Inventory  [" + K(GameAction.Talents) + "] Skills  [" + K(GameAction.Map) + "] Map  [" + K(GameAction.Season) + "] Faction/Season  [ESC] Settings  [Enter] Chat";
        }

        public static string FactionName(Faction f)
        {
            return f == Faction.AshesOrder ? "<color=#C9C2B0>The Ashes Order</color>" : f == Faction.EmberVanguard ? "<color=#FF8A3D>The Ember Vanguard</color>" : "None";
        }
    }
}
