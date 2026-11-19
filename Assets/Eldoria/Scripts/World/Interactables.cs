using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    /// <summary>Anything the player can use with [G]: loot, NPCs, shrines, portals, chests, ember nodes.</summary>
    public abstract class Interactable : MonoBehaviour
    {
        public static readonly List<Interactable> All = new List<Interactable>();
        public float range = 1.4f;
        public string prompt = "Interact";
        public bool available = true;

        protected virtual void OnEnable() { All.Add(this); }
        protected virtual void OnDisable() { All.Remove(this); }

        public abstract void Interact(PlayerUnit p);

        public virtual Vector2 Anchor { get { return transform.position; } }

        public static Interactable Nearest(Vector2 pos, PlayerUnit p)
        {
            Interactable best = null;
            float bd = float.MaxValue;
            foreach (var i in All)
            {
                if (i == null || !i.available) continue;
                float d = Vector2.Distance(pos, i.Anchor);
                if (d <= i.range && d < bd) { bd = d; best = i; }
            }
            return best;
        }
    }

    /// <summary>Dropped equipment with a rarity-colored vertical loot beam.</summary>
    public class LootDrop : Interactable
    {
        public Item item;
        SpriteRenderer icon, beam;
        float bob;

        public static LootDrop Create(Item item, Vector2 pos)
        {
            var go = Util.Spawn("Loot_" + item.baseName, pos);
            var l = go.AddComponent<LootDrop>();
            l.item = item;
            l.range = 1.2f;
            l.prompt = "Pick up " + item.DisplayName;
            Color c = item.RarityColor;
            l.beam = Util.AddChildSprite(go.transform, "Beam", Art.Beam, Vector3.zero, -200, true);
            l.beam.color = c.WithA(item.rarity >= Rarity.Rare ? 0.9f : 0.5f);
            l.beam.transform.localScale = new Vector3(1.5f, item.rarity >= Rarity.Rare ? 1.4f : 0.7f, 1);
            if (Game.I != null && Game.I.account.activeCosmetic == "gilded_beam") l.beam.color = Pal.Gold.WithA(0.9f);
            l.icon = Util.AddChildSprite(go.transform, "Icon", ItemDB.Icon(item), new Vector3(0, 0.3f, 0), -150);
            l.icon.transform.localRotation = Quaternion.Euler(0, 0, 45f);
            l.icon.transform.localScale = Vector3.one * 0.8f;
            Fx.AttachGlow(go.transform, c, 1.4f, new Vector3(0, 0.2f, 0));
            if (Game.I != null) Game.I.audio.Play(item.rarity == Rarity.EmberForged ? "sfx_drop_legendary" : "sfx_drop_item", item.rarity == Rarity.EmberForged ? 0.9f : 0.5f);
            return l;
        }

        void Update()
        {
            bob += Time.deltaTime * 3f;
            if (icon != null) icon.transform.localPosition = new Vector3(0, 0.35f + Mathf.Sin(bob) * 0.08f, 0);
        }

        public override void Interact(PlayerUnit p)
        {
            if (Game.I == null) return;
            if (Game.I.AddToInventory(item))
            {
                EventBus.ShowToast("Picked up: <color=" + Pal.Tag(item.RarityColor) + ">" + item.DisplayName + "</color>", Color.white);
                Game.I.audio.Play("sfx_drop_item", 0.6f);
                if (ZoneController.Current != null) ZoneController.Current.runLoot.Add(item.DisplayName);
                Destroy(gameObject);
            }
        }
    }

    public enum OrbKind { AshShards, UnstableEmber, PotionCharge, Health }

    /// <summary>Currency / combat orb that is vacuumed toward the player automatically.</summary>
    public class CurrencyOrb : MonoBehaviour
    {
        public OrbKind kind;
        public int amount;
        float t;
        Vector2 vel;
        SpriteRenderer sr;

        public static CurrencyOrb Create(OrbKind kind, int amount, Vector2 pos)
        {
            var go = Util.Spawn("Orb_" + kind, pos);
            var o = go.AddComponent<CurrencyOrb>();
            o.kind = kind;
            o.amount = amount;
            Sprite s;
            Color c = Color.white;
            switch (kind)
            {
                case OrbKind.AshShards: s = Art.First("coin_anim"); c = new Color(0.85f, 0.85f, 0.9f); break;
                case OrbKind.UnstableEmber: s = Art.SoftCircle; c = Pal.Ember; break;
                case OrbKind.PotionCharge: s = Art.Get("flask_small_red"); break;
                default: s = Art.SoftCircle; c = Pal.Heal; break;
            }
            o.sr = Util.AddSprite(go, s, -100);
            o.sr.color = c;
            if (kind == OrbKind.UnstableEmber || kind == OrbKind.Health) go.transform.localScale = Vector3.one * 0.5f;
            if (kind == OrbKind.AshShards)
            {
                var a = go.AddComponent<SpriteAnimator>();
                a.target = o.sr;
                a.PlayFrames(Art.Anim("coin_anim"), 10f, true);
            }
            if (kind == OrbKind.UnstableEmber) Fx.AttachGlow(go.transform, Pal.Ember, 2.5f, Vector3.zero);
            o.vel = Random.insideUnitCircle.normalized * Random.Range(1.5f, 3.5f);
            return o;
        }

        void Update()
        {
            t += Time.deltaTime;
            var p = Game.I != null ? Game.I.player : null;
            if (t < 0.4f || p == null || p.isDead)
            {
                transform.position += (Vector3)(vel * Time.deltaTime);
                vel *= 0.9f;
                return;
            }
            float d = Vector2.Distance(p.Center, transform.position);
            if (d < 4.5f)
            {
                transform.position = Vector2.MoveTowards(transform.position, p.Center, (6f + (4.5f - d) * 4f) * Time.deltaTime);
                if (d < 0.4f) Collect(p);
            }
            if (t > 60f) Destroy(gameObject);
        }

        void Collect(PlayerUnit p)
        {
            var g = Game.I;
            switch (kind)
            {
                case OrbKind.AshShards:
                    g.character.ashShards += amount;
                    g.audio.Play("sfx_drop_ash", 0.35f);
                    if (ZoneController.Current != null) ZoneController.Current.runShards += amount;
                    break;
                case OrbKind.UnstableEmber:
                    var z = ZoneController.Current;
                    if (z != null && z.pvpZone) g.character.carriedEmber += amount; else g.character.unstableEmber += amount;
                    g.character.emberEarned += amount;
                    if (z != null) z.runEmber += amount;
                    EventBus.ShowNumber(p.Center + Vector2.up, "+" + amount + " Unstable Ember", Pal.Ember, false);
                    g.audio.Play("sfx_ignite", 0.4f);
                    break;
                case OrbKind.PotionCharge:
                    if (g.character.potions < p.maxPotions)
                    {
                        g.character.potions++;
                        EventBus.ShowNumber(p.Center + Vector2.up, "+1 Potion", Pal.Heal, false);
                    }
                    g.audio.Play("sfx_heal", 0.4f);
                    break;
                case OrbKind.Health:
                    p.Heal(p.maxHP * 0.08f);
                    break;
            }
            EventBus.FireCurrency();
            Destroy(gameObject);
        }
    }

    public enum NPCRole { Forge, SoulAltar, Legacy, Faction, Merchant }

    /// <summary>Hub NPC that opens a management panel.</summary>
    public class NPC : Interactable
    {
        public NPCRole role;
        public string npcName;
        public Unit unit;

        public static NPC Create(NPCRole role, Vector2 pos)
        {
            string name, sprite, title;
            Color tint = Color.white;
            switch (role)
            {
                case NPCRole.Forge: name = "Forgemaster Brann"; sprite = "knight_m"; title = "Ember Forge"; tint = new Color(1f, 0.8f, 0.65f); break;
                case NPCRole.SoulAltar: name = "Seer Ilyra"; sprite = "wizzard_f"; title = "Soul Altar"; break;
                case NPCRole.Legacy: name = "Archivist Vel"; sprite = "elf_f"; title = "Legacy Mastery"; break;
                case NPCRole.Faction: name = "Herald Korvan"; sprite = "lizard_m"; title = "Faction & Season"; break;
                default: name = "Quartermaster Ressa"; sprite = "lizard_f"; title = "Supplies"; break;
            }
            var go = Util.Spawn("NPC_" + name, pos);
            var u = go.AddComponent<NeutralUnit>();
            u.team = Team.Neutral;
            u.displayName = name;
            u.subtitle = "<" + title + ">";
            u.nameColor = Pal.Heal;
            u.showHpBar = false;
            u.SetupBody(sprite, tint, 1f);
            var n = go.AddComponent<NPC>();
            n.role = role;
            n.npcName = name;
            n.unit = u;
            n.range = 1.8f;
            n.prompt = "Talk to " + name;
            if (role == NPCRole.Forge)
            {
                var anvil = Util.AddChildSprite(go.transform, "Anvil", Art.Get("crate") ?? Art.Square, new Vector3(1.1f, 0.3f, 0));
                Fx.AttachGlow(go.transform, Pal.Ember, 3f, new Vector3(1.1f, 0.4f, 0));
                u.sorter.Add(anvil, 0);
            }
            if (role == NPCRole.SoulAltar) Fx.AttachGlow(go.transform, Pal.Azure, 3.5f, new Vector3(0, 0.5f, 0));
            return n;
        }

        public override void Interact(PlayerUnit p)
        {
            if (Game.I == null || Game.I.ui == null) return;
            Game.I.audio.Play("sfx_ui_open", 0.6f);
            Game.I.ui.OpenNPC(role, this);
            if (unit != null) unit.Face(p.Pos - unit.Pos);
        }
    }

    /// <summary>Non-combat unit (hub NPCs).</summary>
    public class NeutralUnit : Unit
    {
        public override float TakeDamage(DamageInfo d) { return 0f; }
    }

    /// <summary>Portal / rift gate between scenes.</summary>
    public class Portal : Interactable
    {
        public System.Action<PlayerUnit> onUse;
        SpriteRenderer ring;

        public static Portal Create(Vector2 pos, string label, Color c, System.Action<PlayerUnit> onUse)
        {
            var go = Util.Spawn("Portal_" + label, pos);
            var p = go.AddComponent<Portal>();
            p.prompt = label;
            p.onUse = onUse;
            p.range = 1.6f;
            p.ring = Util.AddChildSprite(go.transform, "Ring", Art.Ring, new Vector3(0, 0.6f, 0), -300);
            p.ring.color = c;
            p.ring.transform.localScale = new Vector3(1.4f, 2f, 1f);
            var inner = Util.AddChildSprite(go.transform, "Inner", Art.SoftCircle, new Vector3(0, 0.6f, 0), -301, true);
            inner.color = c.WithA(0.7f);
            inner.transform.localScale = new Vector3(1.3f, 1.9f, 1f);
            Fx.AttachGlow(go.transform, c, 4f, new Vector3(0, 0.6f, 0));
            return p;
        }

        void Update()
        {
            if (ring != null) ring.transform.localRotation = Quaternion.Euler(0, 0, Time.time * 40f);
        }

        public override void Interact(PlayerUnit p)
        {
            if (Game.I != null) Game.I.audio.Play("sfx_portal", 0.8f);
            if (onUse != null) onUse(p);
        }
    }

    /// <summary>Ember Shrine checkpoint (dungeon Zone 3): sets respawn point and refills potions.</summary>
    public class EmberShrine : Interactable
    {
        public bool activated;
        SpriteRenderer glow;

        public static EmberShrine Create(Vector2 pos)
        {
            var go = Util.Spawn("EmberShrine", pos);
            var s = go.AddComponent<EmberShrine>();
            s.prompt = "Activate Ember Shrine";
            var sr = Util.AddChildSprite(go.transform, "Base", Art.Get("column_mid") ?? Art.Square, new Vector3(0, 0.5f, 0), 0);
            sr.color = new Color(0.9f, 0.85f, 0.7f);
            var sorter = go.AddComponent<SortByY>();
            sorter.Add(sr, 0);
            s.glow = Fx.AttachGlow(go.transform, Pal.Gold, 2.5f, new Vector3(0, 1f, 0));
            return s;
        }

        public override void Interact(PlayerUnit p)
        {
            if (activated) { prompt = "Shrine already active"; return; }
            activated = true;
            prompt = "Ember Shrine (active)";
            if (glow != null) { glow.color = Pal.Ember.WithA(0.6f); glow.transform.localScale = Vector3.one * 4f; }
            if (Game.I != null)
            {
                Game.I.character.potions = p.maxPotions;
                Game.I.audio.Play("sfx_heal", 0.9f);
            }
            p.Heal(p.maxHP);
            Fx.RingPulse(transform.position, 3f, Pal.Gold);
            if (ZoneController.Current != null) ZoneController.Current.respawnPoint = (Vector2)transform.position + Vector2.down;
            EventBus.ShowToast("Ember Shrine activated: checkpoint set, potions refilled.", Pal.Gold);
        }
    }

    /// <summary>Boss Ember Chest (dungeon Zone 5).</summary>
    public class EmberChest : Interactable
    {
        public bool opened;
        public bool locked = true;
        SpriteRenderer sr;
        public System.Action<PlayerUnit> onOpen;

        public static EmberChest Create(Vector2 pos)
        {
            var go = Util.Spawn("EmberChest", pos);
            var c = go.AddComponent<EmberChest>();
            c.prompt = "Open Ember Chest";
            c.range = 1.5f;
            c.sr = Util.AddChildSprite(go.transform, "Chest", Art.First("chest_full_open_anim"), Vector3.zero, 0);
            c.sr.transform.localScale = Vector3.one * 1.6f;
            c.sr.color = new Color(1f, 0.85f, 0.6f);
            var sorter = go.AddComponent<SortByY>();
            sorter.Add(c.sr, 0);
            Fx.AttachGlow(go.transform, Pal.Gold, 3f, Vector3.zero);
            return c;
        }

        public override void Interact(PlayerUnit p)
        {
            if (opened) return;
            if (locked) { EventBus.ShowToast("The Ember Chest is sealed. Defeat the Dungeon Boss first.", Pal.TextDim); return; }
            opened = true;
            available = false;
            var a = sr.gameObject.AddComponent<SpriteAnimator>();
            a.target = sr;
            a.PlayFrames(Art.Anim("chest_full_open_anim"), 8f, false);
            if (Game.I != null) Game.I.audio.Play("sfx_chest", 0.9f);
            if (onOpen != null) onOpen(p);
        }
    }

    /// <summary>Unstable Ember node in the Contested Frontier — channel to harvest.</summary>
    public class EmberNode : Interactable
    {
        public int amount = 6;
        float respawn;
        float channel;
        SpriteRenderer core, glow;
        PlayerUnit harvester;

        public static EmberNode Create(Vector2 pos)
        {
            var go = Util.Spawn("EmberNode", pos);
            var n = go.AddComponent<EmberNode>();
            n.prompt = "Harvest Unstable Ember";
            n.range = 1.4f;
            n.core = Util.AddChildSprite(go.transform, "Core", Art.Get("wall_fountain_basin_red") ?? Art.Circle, new Vector3(0, 0.2f, 0), -300);
            n.core.color = Pal.Ember;
            n.glow = Fx.AttachGlow(go.transform, Pal.Ember, 3f, new Vector3(0, 0.4f, 0));
            return n;
        }

        void Update()
        {
            if (respawn > 0f)
            {
                respawn -= Time.deltaTime;
                if (respawn <= 0f) { available = true; core.enabled = true; glow.enabled = true; }
                return;
            }
            if (harvester != null)
            {
                if (harvester.isDead || Vector2.Distance(harvester.Pos, transform.position) > range + 0.6f || harvester.desiredVelocity.sqrMagnitude > 0.1f)
                {
                    harvester = null; channel = 0f;
                    EventBus.ShowToast("Harvest interrupted.", Pal.TextDim);
                    return;
                }
                channel += Time.deltaTime;
                prompt = "Harvesting... " + Mathf.RoundToInt(channel / 2f * 100f) + "%";
                if (channel >= 2f)
                {
                    int amt = amount;
                    if (Game.I != null && Game.I.account.RegionalBuffActive(Game.I.character.faction)) amt = Mathf.RoundToInt(amt * 1.15f);
                    for (int i = 0; i < amt; i++) CurrencyOrb.Create(OrbKind.UnstableEmber, 1, (Vector2)transform.position + Vector2.up * 0.5f);
                    harvester = null;
                    channel = 0f;
                    prompt = "Harvest Unstable Ember";
                    available = false;
                    core.enabled = false;
                    glow.enabled = false;
                    respawn = 45f;
                    if (ZoneController.Current != null) ZoneController.Current.OnEventProgress("ember_node");
                }
            }
        }

        public override void Interact(PlayerUnit p)
        {
            if (harvester != null) return;
            harvester = p;
            channel = 0f;
            if (Game.I != null) Game.I.audio.Play("sfx_ember_cast", 0.6f);
        }
    }

    /// <summary>Faction outpost altar where carried (unbanked) Unstable Ember is banked.</summary>
    public class ExtractionAltar : Interactable
    {
        public Faction faction;

        public static ExtractionAltar Create(Vector2 pos, Faction f)
        {
            var go = Util.Spawn("ExtractionAltar", pos);
            var a = go.AddComponent<ExtractionAltar>();
            a.faction = f;
            a.prompt = "Bank Unstable Ember";
            a.range = 1.8f;
            var sr = Util.AddChildSprite(go.transform, "Altar", Art.Get("wall_fountain_basin_blue") ?? Art.Circle, Vector3.zero, -300);
            sr.transform.localScale = Vector3.one * 1.5f;
            Fx.AttachGlow(go.transform, f == Faction.AshesOrder ? Pal.AshesOrder : Pal.EmberVanguard, 3.5f, Vector3.zero);
            return a;
        }

        public override void Interact(PlayerUnit p)
        {
            var g = Game.I;
            if (g == null) return;
            if (g.character.faction != faction) { EventBus.ShowToast("This altar belongs to the rival faction.", Pal.Red); return; }
            int amt = g.character.carriedEmber;
            if (amt <= 0) { EventBus.ShowToast("You carry no unbanked Unstable Ember.", Pal.TextDim); return; }
            g.character.unstableEmber += amt;
            g.character.carriedEmber = 0;
            g.audio.Play("sfx_ui_forge", 0.8f);
            EventBus.ShowToast("Banked " + amt + " Unstable Ember. It is now safe from death drops.", Pal.Ember);
            EventBus.FireCurrency();
            g.SaveAll();
        }
    }

    /// <summary>Dungeon stage gate: blocks progress until its stage's monsters are defeated.</summary>
    public class Gate : MonoBehaviour
    {
        public int stage;
        public bool open;
        BoxCollider2D box;
        SpriteRenderer sr;

        public static Gate Create(Vector2 cellCenter, int stage)
        {
            var go = Util.Spawn("Gate_" + stage, cellCenter);
            go.layer = Layers.Obstacle;
            var g = go.AddComponent<Gate>();
            g.stage = stage;
            g.box = go.AddComponent<BoxCollider2D>();
            g.box.size = new Vector2(1f, 1f);
            g.sr = Util.AddSprite(go, Art.Get("wall_grate_1") ?? Art.Square, -18000);
            g.sr.color = new Color(0.9f, 0.6f, 0.45f);
            var glow = Fx.AttachGlow(go.transform, Pal.Red, 1.2f, Vector3.zero);
            glow.sortingOrder = -17999;
            return g;
        }

        public void SetOpen(bool o)
        {
            if (open == o) return;
            open = o;
            if (box != null) box.enabled = !o;
            gameObject.SetActive(!o);
        }
    }
}
