using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Eldoria
{
    public static class Frame
    {
        /// <summary>Standard titled window with a close button. Returns the window; body is the inner content area.</summary>
        public static RectTransform Window(Transform parent, string title, Vector2 size, out RectTransform body, System.Action onClose)
        {
            var dim = UIK.Img(parent, "Dim", new Color(0, 0, 0, 0.35f), null, true);
            UIK.Stretch(dim.rectTransform);
            var win = UIK.Panel(dim.transform, "Window", Pal.PanelBg);
            UIK.Place(win.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            var bar = UIK.Img(win.transform, "TitleBar", Pal.Hex("1E1F29"));
            UIK.Place(bar.rectTransform, new Vector2(0.5f, 1), Vector2.zero, new Vector2(size.x, 46));
            var accent = UIK.Img(bar.transform, "Accent", Pal.Ember);
            UIK.Place(accent.rectTransform, new Vector2(0.5f, 0), Vector2.zero, new Vector2(size.x, 2));
            var t = UIK.Label(bar.transform, title, 24, Pal.Gold, TextAnchor.MiddleLeft, FontStyle.Bold);
            UIK.Stretch(t.rectTransform, 18, 60, 0, 0);
            if (onClose != null)
            {
                var x = UIK.Button(bar.transform, "X", onClose, 18);
                UIK.Place((RectTransform)x.transform, new Vector2(1, 0.5f), new Vector2(-8, 0), new Vector2(36, 32));
            }
            body = UIK.Node(win.transform, "Body");
            UIK.Stretch(body, 16, 16, 58, 16);
            return dim.rectTransform;
        }

        public static Text Para(Transform parent, string text, int size = 17, float height = -1)
        {
            var t = UIK.Label(parent, text, size, Color.white, TextAnchor.UpperLeft);
            var fit = t.gameObject.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            if (height > 0) UIK.Size(t, height);
            return t;
        }
    }

    // =====================================================================
    //  Inventory / Ember Forge
    // =====================================================================

    public static class InventoryPanel
    {
        public static RectTransform Build(UIRoot ui, bool forge)
        {
            var g = Game.I;
            RectTransform body;
            var w = Frame.Window(ui.panelLayer, forge ? "EMBER FORGE — Forgemaster Brann" : "INVENTORY & CHARACTER", new Vector2(1280, 780), out body, ui.CloseAllPanels);
            var state = w.gameObject.AddComponent<InventoryState>();
            state.ui = ui;
            state.forge = forge;
            state.body = body;
            state.Rebuild();
            return w;
        }
    }

    public class InventoryState : MonoBehaviour
    {
        public UIRoot ui;
        public bool forge;
        public RectTransform body;
        Item selected;

        void OnEnable() { EventBus.InventoryChanged += Rebuild; }
        void OnDisable() { EventBus.InventoryChanged -= Rebuild; }

        public void Rebuild()
        {
            if (body == null) return;
            UIK.Clear(body);
            var g = Game.I;
            var c = g.character;
            var p = g.player;

            // --- left: equipment + stats ---
            var left = UIK.Node(body, "Left");
            left.anchorMin = new Vector2(0, 0); left.anchorMax = new Vector2(0.3f, 1); left.offsetMin = Vector2.zero; left.offsetMax = new Vector2(-10, 0);
            var eqTitle = UIK.Label(left, "EQUIPMENT", 18, Pal.Gold, TextAnchor.UpperLeft, FontStyle.Bold);
            UIK.Place(eqTitle.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(360, 24));
            var slots = new[] { ItemSlot.Weapon, ItemSlot.Armor, ItemSlot.Amulet };
            for (int i = 0; i < 3; i++)
            {
                var slot = slots[i];
                Item it = slot == ItemSlot.Weapon ? c.weapon : slot == ItemSlot.Armor ? c.armor : c.amulet;
                if (it != null && string.IsNullOrEmpty(it.baseName)) it = null;
                var btn = UIK.Button(left, "", () => { selected = it; Rebuild(); }, 15);
                UIK.Place((RectTransform)btn.transform, new Vector2(0, 1), new Vector2(0, -30 - i * 70), new Vector2(370, 62));
                var icon = UIK.Img(btn.transform, "Icon", Color.white, it != null ? ItemDB.Icon(it) : null);
                UIK.Place(icon.rectTransform, new Vector2(0, 0.5f), new Vector2(8, 0), new Vector2(48, 48));
                if (it == null) icon.color = new Color(1, 1, 1, 0.08f);
                var lbl = btn.GetComponentInChildren<Text>();
                lbl.alignment = TextAnchor.MiddleLeft;
                lbl.rectTransform.offsetMin = new Vector2(66, 0);
                lbl.text = slot + ": " + (it != null ? UIK.Col(it.DisplayName, it.RarityColor) : "<color=#A8A9B4>(empty)</color>");
            }
            if (p != null)
            {
                float mit = CombatMath.Mitigation(p.armor, p.level);
                var sb = new StringBuilder();
                sb.AppendLine("<b><color=#F4C430>" + p.cls.name + "</color></b>  Lv. " + c.Level + (c.IsHybrid ? "  <color=#00A8E8>(Soul-Bound)</color>" : ""));
                sb.AppendLine("Max HP: " + Mathf.RoundToInt(p.maxHP));
                sb.AppendLine("Armor: " + Mathf.RoundToInt(p.armor) + "  (Mitigation " + Mathf.RoundToInt(mit * 100) + "% vs Lv." + p.level + ")");
                sb.AppendLine("Effective HP: " + Mathf.RoundToInt(CombatMath.EffectiveHP(p.maxHP, p.armor, p.level)));
                sb.AppendLine("Attack attribute: " + Mathf.RoundToInt(p.attributeScore) + "  (+" + Mathf.RoundToInt(p.attributeScore * 2) + "% dmg)");
                sb.AppendLine("Weapon damage: " + Mathf.RoundToInt(p.weaponMin) + "–" + Mathf.RoundToInt(p.weaponMax) + (p.flatFire > 0 ? " +" + Mathf.RoundToInt(p.flatFire) + " fire" : ""));
                sb.AppendLine("Attack speed: " + p.AttackSpeed.ToString("0.00") + " hits/s");
                sb.AppendLine("Critical: " + Mathf.RoundToInt(p.critChance * 100) + "% chance, x" + (1.5f + p.critBonus).ToString("0.00"));
                sb.AppendLine("Damage bonus: +" + Mathf.RoundToInt(p.damagePct * 100) + "%   Move: " + p.moveSpeed.ToString("0.0") + " m/s");
                sb.AppendLine("Max Ember: " + Mathf.RoundToInt(p.maxEmber) + "   Cooldowns: x" + p.cooldownMult.ToString("0.00"));
                if (p.uniques.Count > 0) sb.AppendLine("<color=#FF6B1A>Unique effects: " + p.uniques.Count + "</color>");
                var st = UIK.Label(left, sb.ToString(), 15, Color.white, TextAnchor.UpperLeft);
                UIK.Place(st.rectTransform, new Vector2(0, 1), new Vector2(0, -250), new Vector2(370, 300));
            }
            var cur = UIK.Label(left, "Ash Shards: " + c.ashShards + "\nUnstable Ember: " + c.unstableEmber + (c.carriedEmber > 0 ? " (+" + c.carriedEmber + " unbanked)" : "") + "\nInventory: " + c.inventory.Count + " / " + c.InventoryCapacity(Game.I.account), 16, Pal.Gold, TextAnchor.LowerLeft);
            UIK.Place(cur.rectTransform, new Vector2(0, 0), Vector2.zero, new Vector2(370, 70));

            // --- middle: item grid ---
            var mid = UIK.Node(body, "Grid");
            mid.anchorMin = new Vector2(0.3f, 0); mid.anchorMax = new Vector2(0.64f, 1); mid.offsetMin = Vector2.zero; mid.offsetMax = new Vector2(-10, 0);
            var gl = mid.gameObject.AddComponent<GridLayoutGroup>();
            gl.cellSize = new Vector2(64, 64);
            gl.spacing = new Vector2(6, 6);
            int cap = c.InventoryCapacity(Game.I.account);
            for (int i = 0; i < cap; i++)
            {
                Item it = i < c.inventory.Count ? c.inventory[i] : null;
                var cell = UIK.Button(mid, "", it != null ? (System.Action)(() => { selected = it; Rebuild(); }) : null, 12);
                var img = cell.GetComponent<Image>();
                if (it != null)
                {
                    img.color = Color.Lerp(UIK.Btn, it.RarityColor, 0.25f);
                    if (it == selected) img.color = Color.Lerp(UIK.Btn, Pal.Ember, 0.6f);
                    var icon = UIK.Img(cell.transform, "Icon", Color.white, ItemDB.Icon(it));
                    UIK.Stretch(icon.rectTransform, 8, 8, 8, 8);
                    var o = cell.GetComponent<Outline>();
                    if (o != null) o.effectColor = it.RarityColor;
                    if (!it.identified)
                    {
                        var q = UIK.Label(cell.transform, "?", 22, Pal.Red, TextAnchor.LowerRight, FontStyle.Bold);
                        UIK.Stretch(q.rectTransform, 2, 4, 2, 2);
                    }
                }
                else img.color = new Color(0.1f, 0.1f, 0.13f, 0.9f);
            }

            // --- right: details & actions ---
            var right = UIK.Node(body, "Details");
            right.anchorMin = new Vector2(0.64f, 0); right.anchorMax = new Vector2(1, 1); right.offsetMin = Vector2.zero; right.offsetMax = Vector2.zero;
            var bg = UIK.Img(right, "bg", new Color(0, 0, 0, 0.3f));
            UIK.Stretch(bg.rectTransform);
            if (selected == null)
            {
                var hint = UIK.Label(right, forge
                    ? "Select an item to Identify, Reroll affixes, Upgrade to Ember-Forged, or Salvage it into Ash Shards.\n\nCosts:\n· Identify: 10 Ash Shards\n· Reroll Magic: 25 Ash Shards\n· Reroll Rare: 60 Shards + 5 Unstable Ember\n· Upgrade Rare → Ember-Forged: 100 Shards + 50 Unstable Ember\n· Salvage: converts gear into Ash Shards"
                    : "Select an item to see its affixes.\n\nRare and Ember-Forged items drop unidentified — visit the Ember Forge in the Sanctuary to identify, craft and salvage.", 16, Pal.TextDim, TextAnchor.UpperLeft);
                UIK.Stretch(hint.rectTransform, 12, 12, 12, 12);
                return;
            }
            bool equipped = selected == c.weapon || selected == c.armor || selected == c.amulet;
            var tip = UIK.Label(right, selected.Tooltip(), 16, Color.white, TextAnchor.UpperLeft);
            UIK.Place(tip.rectTransform, new Vector2(0, 1), new Vector2(12, -10), new Vector2(420, 260));
            // comparison with equipped item
            Item eq = selected.slot == ItemSlot.Weapon ? c.weapon : selected.slot == ItemSlot.Armor ? c.armor : c.amulet;
            if (!equipped && eq != null && !string.IsNullOrEmpty(eq.baseName))
            {
                var cmp = UIK.Label(right, "<color=#A8A9B4>— Currently equipped —</color>\n" + eq.Tooltip(), 13, Pal.TextDim, TextAnchor.UpperLeft);
                UIK.Place(cmp.rectTransform, new Vector2(0, 1), new Vector2(12, -280), new Vector2(420, 200));
            }
            var actions = UIK.Node(right, "Actions");
            UIK.Place(actions, new Vector2(0.5f, 0), new Vector2(0, 10), new Vector2(420, 200));
            var vl = actions.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 6; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false; vl.childAlignment = TextAnchor.LowerCenter;
            var it2 = selected;
            if (!equipped) UIK.Size(UIK.Button(actions, "Equip", () => { Game.I.Equip(it2); selected = it2; }), 38);
            else UIK.Size(UIK.Button(actions, "Unequip", () => { Game.I.Unequip(it2.slot); }), 38);
            bool canCraft = forge || (ZoneController.Current != null && ZoneController.Current.safeZone);
            if (!it2.identified)
                UIK.Size(UIK.Button(actions, canCraft ? "Identify (10 Ash Shards)" : "Identify (visit the Sanctuary)", () => { if (canCraft) Identify(it2); }), 38);
            if (forge && it2.identified)
            {
                if (it2.rarity == Rarity.Magic) UIK.Size(UIK.Button(actions, "Reroll Affixes (25 Ash Shards)", () => Reroll(it2, 25, 0)), 38);
                if (it2.rarity == Rarity.Rare)
                {
                    UIK.Size(UIK.Button(actions, "Reroll Affixes (60 Shards + 5 Ember)", () => Reroll(it2, 60, 5)), 38);
                    UIK.Size(UIK.Button(actions, "Upgrade to Ember-Forged (100 Shards + 50 Ember)", () => Upgrade(it2)), 38);
                }
            }
            if (!equipped && canCraft)
            {
                UIK.Size(UIK.Button(actions, "Salvage (+" + it2.SalvageShards() + " Shards" + (it2.SalvageEmber() > 0 ? ", +" + it2.SalvageEmber() + " Ember" : "") + ")", () =>
                {
                    if (it2.rarity >= Rarity.Rare)
                        ui.Confirm("Salvage " + ItemDB.RarityName(it2.rarity) + " item?", "This will permanently destroy\n" + UIK.Col(it2.DisplayName, it2.RarityColor) + ".\nThis cannot be undone.", () => { Game.I.Salvage(it2); selected = null; Rebuild(); });
                    else { Game.I.Salvage(it2); selected = null; }
                }), 38);
            }
        }

        bool Pay(int shards, int ember)
        {
            var c = Game.I.character;
            if (c.ashShards < shards || c.unstableEmber < ember)
            {
                EventBus.ShowToast("Not enough resources (" + shards + " Ash Shards" + (ember > 0 ? ", " + ember + " Unstable Ember" : "") + ").", Pal.Red);
                return false;
            }
            c.ashShards -= shards;
            c.unstableEmber -= ember;
            EventBus.FireCurrency();
            return true;
        }

        void Identify(Item it)
        {
            if (!Pay(10, 0)) return;
            it.identified = true;
            Game.I.audio.Play(it.rarity == Rarity.EmberForged ? "sfx_drop_legendary" : "sfx_ui_forge", 0.8f);
            EventBus.ShowToast("Identified: " + UIK.Col(it.DisplayName, it.RarityColor), Color.white);
            if (Game.I.player != null) Game.I.player.RecalculateStats();
            EventBus.FireInventory();
        }

        void Reroll(Item it, int shards, int ember)
        {
            System.Action doIt = () =>
            {
                if (!Pay(shards, ember)) return;
                ItemDB.RollAffixes(it);
                Game.I.audio.Play("sfx_ui_forge", 0.9f);
                CameraRig.Shake(0.05f, 0.05f);
                if (Game.I.player != null) Game.I.player.RecalculateStats();
                EventBus.FireInventory();
            };
            if (ember > 0) ui.Confirm("Spend Unstable Ember?", "Reroll all affixes on " + it.DisplayName + " for " + shards + " Ash Shards and " + ember + " Unstable Ember?", doIt);
            else doIt();
        }

        void Upgrade(Item it)
        {
            ui.Confirm("Ember-Forge this item?", "Upgrade " + UIK.Col(it.DisplayName, it.RarityColor) + " to Ember-Forged?\nCost: 100 Ash Shards + 50 Unstable Ember.\nA build-defining Unique modifier will be added.", () =>
            {
                if (!Pay(100, 50)) return;
                ItemDB.ForgeUpgrade(it);
                Game.I.audio.Play("sfx_drop_legendary", 1f);
                EventBus.ShowToast("Ember-Forged: " + UIK.Col(it.DisplayName, it.RarityColor) + " — " + it.uniqueText, Pal.Ember);
                if (Game.I.player != null) Game.I.player.RecalculateStats();
                EventBus.FireInventory();
            });
        }
    }

    // =====================================================================
    //  Merchant
    // =====================================================================

    public static class MerchantPanel
    {
        public static RectTransform Build(UIRoot ui)
        {
            RectTransform body;
            var w = Frame.Window(ui.panelLayer, "SUPPLIES — Quartermaster Ressa", new Vector2(640, 420), out body, ui.CloseAllPanels);
            var g = Game.I;
            var vl = body.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 10; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            Frame.Para(body, "\"Ash Shards keep you alive out there, traveler. Spend them wisely — the Ashfall takes everything.\"\n\nYou have <color=#F4C430>" + g.character.ashShards + "</color> Ash Shards.", 17);
            UIK.Size(UIK.Button(body, "Refill Health Potions to 3/3 (20 Ash Shards)", () =>
            {
                var c = Game.I.character;
                if (c.potions >= 3) { EventBus.ShowToast("Your potions are already full.", Pal.TextDim); return; }
                if (c.ashShards < 20) { EventBus.ShowToast("Not enough Ash Shards.", Pal.Red); return; }
                c.ashShards -= 20; c.potions = 3;
                Game.I.audio.Play("sfx_potion", 0.8f);
                ui.RefreshPanel();
            }), 44);
            UIK.Size(UIK.Button(body, "Buy a sealed Magic item (60 Ash Shards)", () =>
            {
                var c = Game.I.character;
                if (c.ashShards < 60) { EventBus.ShowToast("Not enough Ash Shards.", Pal.Red); return; }
                var it = ItemDB.Generate(Mathf.Max(1, c.Level), 1f, Rarity.Magic);
                if (!Game.I.AddToInventory(it)) return;
                c.ashShards -= 60;
                EventBus.ShowToast("Purchased: " + UIK.Col(it.DisplayName, it.RarityColor), Color.white);
                ui.RefreshPanel();
            }), 44);
            UIK.Size(UIK.Button(body, "Close", ui.CloseAllPanels), 40);
            return w;
        }
    }

    // =====================================================================
    //  Soul-Binding Hybrid Altar
    // =====================================================================

    public static class SoulAltarPanel
    {
        public static RectTransform Build(UIRoot ui)
        {
            RectTransform body;
            var w = Frame.Window(ui.panelLayer, "SOUL ALTAR — Seer Ilyra", new Vector2(980, 640), out body, ui.CloseAllPanels);
            var g = Game.I;
            var c = g.character;
            var baseCls = Classes.Get(c.baseClass);
            var sb = new StringBuilder();
            sb.AppendLine("\"At the fifteenth trial, a second soul may be channeled. Two disciplines become one.\"\n");
            sb.AppendLine("Your base archetype: <color=#F4C430>" + baseCls.name + "</color> — " + baseCls.role);
            sb.AppendLine("Current level: " + c.Level + " / required: " + CombatMath.SoulBindLevel);
            if (c.IsHybrid) sb.AppendLine("\n<color=#00A8E8>You are Soul-Bound as " + Classes.Get(c.classId).name + ". The bond lasts until The Great Ashfall.</color>");
            var t = UIK.Label(body, sb.ToString(), 17, Color.white, TextAnchor.UpperLeft);
            UIK.Place(t.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(940, 140));

            string[] souls = { "warden", "weaver", "stalker" };
            int col = 0;
            foreach (var s in souls)
            {
                if (s == c.baseClass) continue;
                var hy = Classes.HybridOf(c.baseClass, s);
                var soul = Classes.Get(s);
                var card = UIK.Panel(body, "Card", new Color(0.1f, 0.1f, 0.14f, 0.95f));
                UIK.Place(card.rectTransform, new Vector2(0, 1), new Vector2(col * 470, -150), new Vector2(460, 410));
                var info = new StringBuilder();
                info.AppendLine("<b><size=20><color=#00A8E8>" + baseCls.name + " + " + soul.name + "</color></size></b>");
                info.AppendLine("<b><size=22><color=#FF6B1A>= " + (hy != null ? hy.name : "?") + "</color></size></b>\n");
                if (hy != null)
                {
                    info.AppendLine("HP " + hy.hp + " (+" + hy.hpG + ")   Ember " + hy.ember);
                    info.AppendLine("ATK " + hy.atk + " (+" + hy.atkG + ")   Armor " + hy.armor + " (+" + hy.armorG + ")");
                    info.AppendLine("Speed " + hy.speed + " m/s\n");
                    info.AppendLine("<color=#F4C430>Signature: " + hy.signature + "</color>\n" + hy.signatureDesc + "\n");
                    info.AppendLine("<color=#A8A9B4>" + hy.lore + "</color>");
                }
                var it = UIK.Label(card.transform, info.ToString(), 16, Color.white, TextAnchor.UpperLeft);
                UIK.Stretch(it.rectTransform, 14, 14, 12, 60);
                bool available = hy != null && hy.playableInMVP;
                string label = c.IsHybrid ? "Already Soul-Bound" : !available ? "Locked (Post-MVP)" : c.Level < CombatMath.SoulBindLevel ? "Requires Level 15" : "Bind " + soul.name + " Soul";
                string sid = s;
                var b = UIK.Button(card.transform, label, () =>
                {
                    if (c.IsHybrid || !available) return;
                    if (c.Level < CombatMath.SoulBindLevel) { EventBus.ShowToast("You must reach Level 15 to Soul-Bind.", Pal.Red); return; }
                    ui.Confirm("Bind a secondary soul?", "Become a " + hy.name + " for the rest of this season?\nYour talent points will be refunded into the Hybrid tree.\nThis choice is reset only by The Great Ashfall.", () =>
                    {
                        ui.CloseAllPanels();
                        Game.I.SoulBind(sid);
                    });
                }, 18);
                UIK.Place((RectTransform)b.transform, new Vector2(0.5f, 0), new Vector2(0, 12), new Vector2(420, 42));
                b.interactable = !c.IsHybrid && available && c.Level >= CombatMath.SoulBindLevel;
                col++;
            }
            return w;
        }
    }

    // =====================================================================
    //  Legacy Mastery (account-wide, permanent)
    // =====================================================================

    public static class LegacyPanel
    {
        class Node { public string id, name, desc; public int cost; public string kind; }

        static readonly Node[] nodes =
        {
            new Node { id = "hub_speed", name = "Cinderstride", desc = "+5% Movement Speed in the Sanctuary hub.", cost = 5, kind = "mastery" },
            new Node { id = "stash_tab", name = "Deep Pockets", desc = "+1 Stash Tab (+10 inventory slots).", cost = 8, kind = "mastery" },
            new Node { id = "gilded_beam", name = "Gilded Loot Beams", desc = "Cosmetic: all loot beams shine gold.", cost = 4, kind = "cosmetic" },
            new Node { id = "veteran_cloak", name = "Veteran's Ashen Cloak", desc = "Cosmetic: a cold ashen tint for your character.", cost = 6, kind = "cosmetic" },
            new Node { id = "title_ashborn", name = "Title: Ash-Born", desc = "Display the title «Ash-Born» next to your name.", cost = 3, kind = "title" },
            new Node { id = "title_cyclebreaker", name = "Title: Cyclebreaker", desc = "Display the title «Cyclebreaker».", cost = 10, kind = "title" },
        };

        public static RectTransform Build(UIRoot ui)
        {
            RectTransform body;
            var w = Frame.Window(ui.panelLayer, "LEGACY MASTERY — Archivist Vel", new Vector2(960, 700), out body, ui.CloseAllPanels);
            var acc = Game.I.account;
            var head = UIK.Label(body, "Ember Sparks: <color=#F4C430><b>" + acc.emberSparks + "</b></color>   ·   Seasons survived: " + acc.totalAshfalls +
                "\n<color=#A8A9B4>Your soul and martial knowledge persist across The Great Ashfall as Ember Sparks. Legacy perks are cosmetic or utility only — never game-breaking.</color>", 17, Color.white, TextAnchor.UpperLeft);
            UIK.Place(head.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(920, 70));
            ScrollRect sr;
            var list = UIK.Scroll(body, "List", out sr, 8);
            UIK.Place((RectTransform)sr.transform, new Vector2(0.5f, 0), new Vector2(0, 0), new Vector2(920, 520));
            foreach (var n in nodes)
            {
                var row = UIK.HRow(list, "Row", 60);
                var lbl = UIK.Label(row.transform, "<b>" + n.name + "</b>  <color=#A8A9B4>[" + n.kind + "]</color>\n<color=#A8A9B4>" + n.desc + "</color>", 16, Color.white);
                UIK.Size(lbl, 56, 56, 600);
                bool owned = acc.HasNode(n.id) || acc.titles.Contains(TitleName(n)) && n.kind == "title";
                string btn;
                if (!owned) btn = "Unlock (" + n.cost + " Sparks)";
                else if (n.kind == "cosmetic") btn = acc.activeCosmetic == n.id ? "Unequip" : "Equip";
                else if (n.kind == "title") btn = acc.activeTitle == TitleName(n) ? "Hide title" : "Show title";
                else btn = "Unlocked";
                var node = n;
                var b = UIK.Button(row.transform, btn, () => Click(ui, node), 16);
                UIK.Size(b, 50, 50, 260);
            }
            // existing seasonal titles
            foreach (var t in acc.titles)
            {
                if (t == "Ash-Born" || t == "Cyclebreaker") continue;
                var row = UIK.HRow(list, "Title", 44);
                UIK.Size(UIK.Label(row.transform, "<b>Title: " + t + "</b>  <color=#A8A9B4>(seasonal achievement)</color>", 16, Color.white), 40, 40, 600);
                string tt = t;
                UIK.Size(UIK.Button(row.transform, acc.activeTitle == t ? "Hide title" : "Show title", () => { acc.activeTitle = acc.activeTitle == tt ? "" : tt; acc.Save(); ui.RefreshPanel(); }, 16), 40, 40, 260);
            }
            return w;
        }

        static string TitleName(Node n) { return n.id == "title_ashborn" ? "Ash-Born" : n.id == "title_cyclebreaker" ? "Cyclebreaker" : n.name; }

        static void Click(UIRoot ui, Node n)
        {
            var acc = Game.I.account;
            bool owned = acc.HasNode(n.id);
            if (!owned)
            {
                if (acc.emberSparks < n.cost) { EventBus.ShowToast("Not enough Ember Sparks. Earn them from seasonal milestones, World Boss kills and The Great Ashfall.", Pal.Red); return; }
                acc.emberSparks -= n.cost;
                acc.legacyNodes.Add(n.id);
                if (n.kind == "title") acc.titles.Add(TitleName(n));
                if (n.kind == "cosmetic") acc.cosmetics.Add(n.id);
                Game.I.audio.Play("sfx_level_up", 0.7f);
                EventBus.ShowToast("Legacy unlocked: " + n.name, Pal.Gold);
            }
            else if (n.kind == "cosmetic") acc.activeCosmetic = acc.activeCosmetic == n.id ? "" : n.id;
            else if (n.kind == "title") acc.activeTitle = acc.activeTitle == TitleName(n) ? "" : TitleName(n);
            acc.Save();
            if (Game.I.player != null) Game.I.player.RecalculateStats();
            ui.RefreshPanel();
        }
    }

    // =====================================================================
    //  Faction & Season
    // =====================================================================

    public static class SeasonPanel
    {
        public static RectTransform Build(UIRoot ui)
        {
            RectTransform body;
            var w = Frame.Window(ui.panelLayer, "FACTION & SEASON", new Vector2(1180, 740), out body, ui.CloseAllPanels);
            var g = Game.I;
            var c = g.character;
            var acc = g.account;
            var left = new StringBuilder();
            left.AppendLine("<b><size=20>Faction Alignment</size></b>");
            left.AppendLine(HUD.FactionName(c.faction));
            left.AppendLine(c.faction == Faction.AshesOrder
                ? "<color=#A8A9B4>Believes the seasonal reset is a natural law that purges the world of corruption.</color>"
                : "<color=#A8A9B4>Rebels against the cycle, harnessing Ember to preserve civilization indefinitely.</color>");
            left.AppendLine();
            float ash = g.server.territoryAshes;
            left.AppendLine("<b>Contested Frontier — Territory Control</b>");
            left.AppendLine("<color=#C9C2B0>Ashes Order " + Mathf.RoundToInt(ash * 100) + "%</color>  vs  <color=#FF8A3D>Ember Vanguard " + Mathf.RoundToInt((1 - ash) * 100) + "%</color>");
            var fz = ZoneController.Current as FrontierZone;
            left.AppendLine("World Boss Ignis-Vahl: " + (fz != null ? (fz.worldBoss != null && !fz.worldBoss.isDead ? "<color=#FF6B1A>ACTIVE at the Ember Nexus</color>" : "spawns in " + Util.FormatTime(fz.bossTimer)) : "scheduled in the Contested Frontier (first spawn 60s after arrival, then every 5 min)"));
            if (acc.regionalBuffUntilTicks > System.DateTime.UtcNow.Ticks)
            {
                var left24 = new System.DateTime(acc.regionalBuffUntilTicks) - System.DateTime.UtcNow;
                left.AppendLine("Regional dominance: " + (acc.regionalBuffFaction == Faction.AshesOrder ? "Ashes Order" : "Ember Vanguard") + " (+15% drops, " + (int)left24.TotalHours + "h left)");
            }
            left.AppendLine();
            left.AppendLine("<b>Party matchmaking</b>: " + (g.server.party.Count > 1 ? "In party (" + g.server.party.Count + "/4)" : "Solo — use /invite Name in chat"));
            left.AppendLine("<b>Corruption tier</b>: " + c.corruptionTier + " (highest cleared: " + (c.highestTierCleared < 0 ? "none" : c.highestTierCleared.ToString()) + ")");
            left.AppendLine("Seasonal record: " + c.dungeonClears + " rifts · " + c.bossKills + " bosses · " + c.worldBossKills + " world bosses · " + c.pvpKills + " PvP kills");
            var lt = UIK.Label(body, left.ToString(), 16, Color.white, TextAnchor.UpperLeft);
            UIK.Place(lt.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(560, 470));

            // leaderboard
            var lb = new List<KeyValuePair<string, int>>();
            foreach (var p in g.server.roster) lb.Add(new KeyValuePair<string, int>(p.name + " <color=#A8A9B4>(" + (p.faction == Faction.AshesOrder ? "Order" : "Vanguard") + ")</color>", p.score));
            int myScore = c.xp / 4 + c.bossKills * 300 + c.worldBossKills * 800 + c.pvpKills * 120;
            lb.Add(new KeyValuePair<string, int>("<color=#F4C430>" + c.name + " (you)</color>", myScore));
            lb.Sort((a, b) => b.Value.CompareTo(a.Value));
            var right = new StringBuilder("<b><size=20>Seasonal Leaderboard</size></b>\n");
            int rank = 1, myRank = 0;
            foreach (var e in lb) { if (e.Key.Contains("(you)")) myRank = rank; rank++; }
            for (int i = 0; i < Mathf.Min(10, lb.Count); i++) right.AppendLine((i + 1) + ". " + lb[i].Key + " — " + lb[i].Value.ToString("N0"));
            if (myRank > 10) right.AppendLine("...\n" + myRank + ". " + c.name + " (you) — " + myScore.ToString("N0"));
            var rt = UIK.Label(body, right.ToString(), 16, Color.white, TextAnchor.UpperLeft);
            UIK.Place(rt.rectTransform, new Vector2(1, 1), Vector2.zero, new Vector2(560, 380));

            // season box
            var end = acc.SeasonEnd;
            var remain = end - System.DateTime.UtcNow;
            int emberTotal = c.unstableEmber + c.carriedEmber;
            var box = UIK.Panel(body, "Season", new Color(0.12f, 0.07f, 0.05f, 0.95f));
            UIK.Place(box.rectTransform, new Vector2(0.5f, 0), Vector2.zero, new Vector2(1140, 180));
            var st = UIK.Label(box.transform,
                "<b><size=20><color=#FF6B1A>Season " + acc.season + " — The Great Ashfall in " + Mathf.Max(0, (int)remain.TotalDays) + "d " + Mathf.Max(0, remain.Hours) + "h</color></size></b>\n" +
                "Projected conversion: " + emberTotal + " Unstable Ember → <color=#F4C430>" + (emberTotal / 100) + " Ember Sparks</color> (100 : 1) + seasonal milestone sparks.\n" +
                "Legacy: " + acc.emberSparks + " Sparks banked · " + acc.legacyNodes.Count + " Legacy nodes · " + acc.titles.Count + " titles.\n" +
                "<color=#A8A9B4>At season end, levels, gear and Ash Shards are wiped. Cosmetics, titles and Legacy Mastery persist.</color>",
                16, Color.white, TextAnchor.UpperLeft);
            UIK.Stretch(st.rectTransform, 14, 340, 10, 10);
            var b = UIK.Button(box.transform, "Trigger Ashfall Reset (Debug)", () =>
            {
                ui.Confirm("Trigger The Great Ashfall?", "SIMULATION: this ends the season now.\nYour character level, gear, Ash Shards and Unstable Ember will be wiped.\nEmber converts 100:1 into permanent Ember Sparks.\n\nContinue?", () =>
                {
                    string summary = Game.I.TriggerAshfall();
                    ui.CloseAllPanels();
                    Game.I.ShowCharacterSelect();
                    Game.I.ui.ShowModal(Modals.Message(Game.I.ui, "THE GREAT ASHFALL", summary, "Begin a new season", Game.I.ui.CloseModal, Pal.Ember));
                });
            }, 17);
            UIK.Place((RectTransform)b.transform, new Vector2(1, 0.5f), new Vector2(-16, 0), new Vector2(310, 52));
            return w;
        }
    }

    // =====================================================================
    //  Skill tree / talents
    // =====================================================================

    public static class TalentPanel
    {
        public static RectTransform Build(UIRoot ui)
        {
            RectTransform body;
            var w = Frame.Window(ui.panelLayer, "SKILL TREE & ABILITIES", new Vector2(1180, 760), out body, ui.CloseAllPanels);
            var g = Game.I;
            var c = g.character;
            var p = g.player;
            var cls = Classes.Get(c.classId);
            int points = (c.Level - 1) - c.TalentPointsSpent();
            var head = UIK.Label(body, "<b>" + cls.name + "</b> — " + cls.role + "   ·   Skill points available: <color=#F4C430><b>" + points + "</b></color>  <color=#A8A9B4>(1 per level)</color>", 18, Color.white, TextAnchor.UpperLeft);
            UIK.Place(head.rectTransform, new Vector2(0, 1), Vector2.zero, new Vector2(1140, 30));

            // talents (left)
            var left = UIK.Node(body, "Talents");
            left.anchorMin = new Vector2(0, 0); left.anchorMax = new Vector2(0.5f, 1); left.offsetMin = Vector2.zero; left.offsetMax = new Vector2(-10, -40);
            var vl = left.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 8; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
            foreach (var t in cls.talents ?? new TalentDef[0])
            {
                int r = c.TalentRankOf(t.id);
                var row = UIK.HRow(left, "Row", 62);
                UIK.Size(UIK.Label(row.transform, "<b>" + t.name + "</b>  " + r + "/" + t.maxRank + (t.requiresLevel > 1 ? "  <color=#A8A9B4>(Lv." + t.requiresLevel + ")</color>" : "") + "\n<color=#A8A9B4>" + t.desc + "</color>", 16, Color.white), 58, 58, 400);
                var td = t;
                bool can = points > 0 && r < t.maxRank && c.Level >= t.requiresLevel;
                var b = UIK.Button(row.transform, r >= t.maxRank ? "MAX" : "+1", () =>
                {
                    if (!can) return;
                    c.AddTalent(td.id);
                    if (p != null) p.RecalculateStats();
                    Game.I.audio.Play("sfx_ui_forge", 0.5f);
                    ui.RefreshPanel();
                }, 18);
                b.interactable = can;
                UIK.Size(b, 50, 50, 110);
            }

            // abilities (right)
            var sb = new StringBuilder("<b><size=19>Active Abilities</size></b>\n\n");
            string[] keys = { "LMB", "RMB", "Q", "E", "R" };
            if (p != null)
                for (int i = 0; i < p.skills.Length; i++)
                {
                    var s = p.skills[i];
                    if (s == null) continue;
                    sb.AppendLine("<color=#F4C430>[" + keys[i] + "] " + s.name + "</color>" + (s.emberCost > 0 ? " <color=#FF6B1A>(" + s.emberCost + " Ember)</color>" : "") + (s.cooldown > 1 && !s.isPrimary ? " <color=#A8A9B4>CD " + s.cooldown + "s</color>" : ""));
                    sb.AppendLine("<color=#C8C8D0>" + s.desc + "</color>\n");
                }
            sb.AppendLine("<color=#00A8E8>[Space] Dodge Roll</color> — 0.25s impulse dash with 0.2s i-frames; passes through enemies.");
            sb.AppendLine("<color=#F4C430>Signature — " + cls.signature + ":</color> " + cls.signatureDesc);
            var rt = UIK.Label(body, sb.ToString(), 15, Color.white, TextAnchor.UpperLeft);
            rt.rectTransform.anchorMin = new Vector2(0.5f, 0); rt.rectTransform.anchorMax = new Vector2(1, 1);
            rt.rectTransform.offsetMin = new Vector2(10, 0); rt.rectTransform.offsetMax = new Vector2(0, -40);
            return w;
        }
    }

    // =====================================================================
    //  Map
    // =====================================================================

    public static class MapPanel
    {
        public static RectTransform Build(UIRoot ui)
        {
            var z = ZoneController.Current;
            if (z == null || z.level == null || z.level.minimap == null) return null;
            RectTransform body;
            var w = Frame.Window(ui.panelLayer, "MAP — " + z.zoneName, new Vector2(1240, 760), out body, ui.CloseAllPanels);
            var holder = UIK.Node(body, "Map");
            UIK.Stretch(holder);
            var raw = holder.gameObject.AddComponent<RawImage>();
            raw.texture = z.level.minimap;
            raw.raycastTarget = false;
            var fit = holder.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = (float)z.level.width / z.level.height;
            var m = holder.gameObject.AddComponent<MapMarkers>();
            m.holder = holder;
            m.level = z.level;
            return w;
        }
    }

    public class MapMarkers : MonoBehaviour
    {
        public RectTransform holder;
        public LevelBuilder level;
        readonly List<Image> dots = new List<Image>();

        void Update()
        {
            if (Game.I == null || Game.I.player == null || level == null) return;
            int i = 0;
            Vector2 size = holder.rect.size;
            foreach (var u in Unit.All)
            {
                if (u == null || u.isDead) continue;
                Color c;
                float s = 8;
                if (u == Game.I.player) { c = Pal.Gold; s = 14; }
                else if (u.team == Team.Monsters) { c = u.isBoss ? Pal.Ember : Pal.Red; s = u.isBoss ? 16 : 6; }
                else if (u.team == Team.Players) c = Game.I.player != null && Game.I.player.IsHostileTo(u) ? Pal.Red : (u.partyId != 0 && u.partyId == Game.I.player.partyId ? Pal.Magic : Pal.Heal);
                else c = Pal.Azure;
                Image d;
                if (i < dots.Count) d = dots[i];
                else { d = UIK.Img(holder, "Dot", c); dots.Add(d); }
                d.gameObject.SetActive(true);
                d.color = c;
                d.rectTransform.anchorMin = d.rectTransform.anchorMax = Vector2.zero;
                d.rectTransform.sizeDelta = new Vector2(s, s);
                d.rectTransform.anchoredPosition = new Vector2(u.Pos.x / level.width * size.x, u.Pos.y / level.height * size.y);
                i++;
            }
            for (; i < dots.Count; i++) dots[i].gameObject.SetActive(false);
        }
    }
}
