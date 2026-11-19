using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    public enum ZoneId { Sanctuary, ForgottenCrypt, ContestedFrontier }

    /// <summary>Base controller for an online scene instance (hub, dungeon, contested overworld).</summary>
    public abstract class ZoneController : MonoBehaviour
    {
        public static ZoneController Current;
        public static bool PvPAllowed { get { return Current != null && Current.pvpZone; } }

        public ZoneId id;
        public string zoneName = "Zone";
        public int zoneLevel = 1;
        public bool pvpZone;
        public bool safeZone;
        public LevelBuilder level;
        public Vector2 respawnPoint;
        public string stageText = "";
        public string objective = "";
        public float timer = -1f;        // countdown (rift stability), -1 = none
        public string music = "bgm_sanctuary_hub";

        // run tallies for the Reward Summary modal
        public readonly List<string> runLoot = new List<string>();
        public int runShards, runEmber, runXP, runKills;
        public float runTime;

        protected PlayerUnit player { get { return Game.I != null ? Game.I.player : null; } }
        protected readonly List<BotPlayer> bots = new List<BotPlayer>();
        protected float playerRespawn = -1f;

        public abstract void Build();

        protected virtual void Update()
        {
            runTime += Time.deltaTime;
            if (playerRespawn > 0f)
            {
                playerRespawn -= Time.deltaTime;
                if (playerRespawn <= 0f) RespawnPlayer();
            }
        }

        // ---------- spawning ----------

        protected PlayerUnit SpawnPlayer(Vector2 at)
        {
            var g = Game.I;
            var p = PlayerUnit.Create(g.character, at);
            p.partyId = g.server.party.Count > 1 ? g.server.party.id : 0;
            g.player = p;
            g.cam.target = p.transform;
            g.cam.Snap();
            respawnPoint = at;
            p.RefreshWeaponSprite();
            return p;
        }

        protected void SpawnPartyMembers(Vector2 at)
        {
            var g = Game.I;
            foreach (var m in g.server.party.members)
            {
                var b = BotPlayer.Create(m, level.RandomFloor(at, 1.5f), BotPlayer.Mode.Follow);
                b.leader = g.player;
                b.respawnPoint = at;
                bots.Add(b);
            }
        }

        /// <summary>
        /// Eq. 3.6 player-count term N. Overworld: online players within 25m of the monster (party or not).
        /// Dungeons override this with the number of players that entered the instance.
        /// </summary>
        public virtual int ScalingN(Vector2 pos)
        {
            int n = 0;
            foreach (var u in Unit.All)
                if (u != null && !u.isDead && u.team == Team.Players && Vector2.Distance(u.Pos, pos) <= CombatMath.ProximityRadius) n++;
            return Mathf.Clamp(n, 1, 4);
        }

        public EnemyUnit SpawnEnemy(EnemyKind kind, Vector2 pos, float eliteChance, int stage = 0, Squad squad = null)
        {
            bool elite = Random.value < eliteChance;
            var e = EnemyUnit.Spawn(kind, pos, zoneLevel, ScalingN(pos), elite);
            e.stage = stage;
            if (squad != null) squad.Add(e);
            return e;
        }

        // ---------- events ----------

        public virtual void OnEnemyKilled(EnemyUnit e, Unit killer)
        {
            var g = Game.I;
            if (g == null || e.def == null) return;
            runKills++;
            bool playerNear = player != null && Vector2.Distance(player.Pos, e.Pos) < CombatMath.ProximityRadius;
            if (playerNear || killer == player)
            {
                int xp = Mathf.RoundToInt(e.def.xp * (1f + 0.25f * (zoneLevel - 1)) * (e.elite ? 3f : 1f));
                g.GrantXP(xp);
                runXP += xp;
            }
            if (!playerNear && killer != player) return;
            DropLoot(e);
        }

        protected virtual void DropLoot(EnemyUnit e)
        {
            var g = Game.I;
            float luck = g.account.RegionalBuffActive(g.character.faction) ? 1.15f : 1f;
            int shards = Mathf.Max(1, Mathf.RoundToInt(e.def.shards * (1f + 0.15f * zoneLevel) * (e.elite ? 3f : 1f)));
            int orbs = Mathf.Clamp(shards / 3, 1, 8);
            for (int i = 0; i < orbs; i++) CurrencyOrb.Create(OrbKind.AshShards, Mathf.Max(1, shards / orbs), e.Pos);
            if (Random.value < 0.12f) CurrencyOrb.Create(OrbKind.PotionCharge, 1, e.Pos);
            if (Random.value < 0.15f) CurrencyOrb.Create(OrbKind.Health, 1, e.Pos);
            if (pvpZone || e.isBoss)
            {
                int ember = Mathf.Max(1, Mathf.RoundToInt((e.isBoss ? 25 : (e.elite ? 5 : 1)) * luck));
                for (int i = 0; i < Mathf.Min(ember, 12); i++) CurrencyOrb.Create(OrbKind.UnstableEmber, Mathf.Max(1, ember / Mathf.Min(ember, 12)), e.Pos);
            }
            float chance = e.def.itemChance * (e.elite ? 4f : 1f) * luck;
            if (Random.value < chance)
            {
                var it = ItemDB.Generate(zoneLevel, luck * (e.elite ? 1.6f : 1f));
                LootDrop.Create(it, e.Pos + Random.insideUnitCircle * 0.6f);
            }
        }

        public virtual void OnPlayerDied(PlayerUnit p, Unit killer)
        {
            EventBus.ShowToast("You have fallen. Respawning in 5s...", Pal.Red);
            playerRespawn = 5f;
        }

        protected virtual void RespawnPlayer()
        {
            var p = player;
            if (p == null) return;
            if (p.rb != null) p.rb.position = respawnPoint;
            p.transform.position = respawnPoint;
            p.Revive(1f);
            p.ember = p.maxEmber * 0.5f;
            Game.I.cam.Snap();
            Fx.RingPulse(respawnPoint, 2f, Pal.Azure);
        }

        public virtual void OnBossActivated(BossBase boss) { }
        public virtual void OnPvPKill(PlayerUnit killer, Unit victim) { }
        public virtual void OnEventProgress(string id) { }

        public virtual BossBase ActiveBoss { get { return null; } }

        protected void SpawnHubBots(int count, BotPlayer.Mode mode, Vector2 center, float radius)
        {
            foreach (var prof in Game.I.server.PlayersFor(id, count))
            {
                var b = BotPlayer.Create(prof, level.RandomFloor(center, radius), mode);
                bots.Add(b);
            }
        }

        public BotPlayer FindBot(string name)
        {
            foreach (var b in bots) if (b != null && b.profile != null && b.profile.name == name) return b;
            return null;
        }

        void OnDestroy() { if (Current == this) Current = null; }
    }

    /// <summary>Lore journal (environmental storytelling, GDD 5.4).</summary>
    public class LoreNote : Interactable
    {
        public string title, text;

        public static LoreNote Create(Vector2 pos, string title, string text)
        {
            var go = Util.Spawn("Lore", pos);
            var n = go.AddComponent<LoreNote>();
            n.title = title; n.text = text;
            n.prompt = "Read: " + title;
            var sr = Util.AddChildSprite(go.transform, "Skull", Art.Get("skull") ?? Art.Square, Vector3.zero, -400);
            sr.color = new Color(0.9f, 0.88f, 0.8f);
            Fx.AttachGlow(go.transform, Pal.Gold, 1.2f, Vector3.zero);
            return n;
        }

        public override void Interact(PlayerUnit p)
        {
            if (Game.I != null) { Game.I.audio.Play("sfx_ui_open", 0.6f); Game.I.ui.ShowMessage(title, text); }
        }
    }

    // =====================================================================
    //  Sanctuary of Cinders — shared online hub (safe zone)
    // =====================================================================

    public class HubZone : ZoneController
    {
        public override void Build()
        {
            id = ZoneId.Sanctuary;
            zoneName = "Sanctuary of Cinders";
            safeZone = true;
            music = "bgm_sanctuary_hub";
            level = LevelBuilder.Build(transform, Maps.Sanctuary, Pal.Hex("C9BBA8"), Pal.Hex("B8AFA6"), "red");
            Vector2 spawn = level.Marker('P', new Vector2(20, 20));
            SpawnPlayer(spawn);
            NPC.Create(NPCRole.Forge, level.Marker('1', spawn));
            NPC.Create(NPCRole.SoulAltar, level.Marker('2', spawn));
            NPC.Create(NPCRole.Legacy, level.Marker('3', spawn));
            NPC.Create(NPCRole.Faction, level.Marker('4', spawn));
            NPC.Create(NPCRole.Merchant, level.Marker('5', spawn));
            Portal.Create(level.Marker('C', spawn), "Enter Rift: Forgotten Crypt", Pal.Azure, p => Game.I.ui.OpenDungeonPrep());
            Portal.Create(level.Marker('W', spawn), "Travel: Contested Frontier", Pal.Red, p => Game.I.LoadZone(ZoneId.ContestedFrontier));
            // ambient braziers
            foreach (var pt in new[] { spawn + new Vector2(-6, -4), spawn + new Vector2(6, -4), spawn + new Vector2(-6, 6), spawn + new Vector2(6, 6) })
            {
                var go = Util.Spawn("Brazier", pt);
                var sr = Util.AddSprite(go, Art.Get("column_top") ?? Art.Square, 0);
                var srt = go.AddComponent<SortByY>(); srt.Add(sr, 0);
                Fx.AttachGlow(go.transform, Pal.Ember, 3.5f, new Vector3(0, 0.3f, 0));
            }
            LoreNote.Create(spawn + new Vector2(0, 3), "Sanctuary Inscription",
                "\"When the Eternal Ash falls, all that is forged decays to dust. Only the soul remembers.\"\n\n— carved into the Sanctuary's founding stone, Season " + Game.I.account.season);
            SpawnHubBots(10, BotPlayer.Mode.Wander, spawn, 12f);
            SpawnPartyMembers(spawn);
            objective = "Prepare: craft gear, bind souls, then enter the Rift or the Frontier.";
            stageText = "Safe Zone · " + Game.I.server.OnlineCount + " players online";
        }

        protected override void Update()
        {
            base.Update();
            stageText = "Safe Zone · " + Game.I.server.OnlineCount + " players online";
        }
    }

    // =====================================================================
    //  Forgotten Crypt — instanced 5-zone PvE dungeon (solo or optional party)
    // =====================================================================

    public class CryptZone : ZoneController
    {
        public int tier;
        public int partySize = 1;
        readonly List<Gate> gates = new List<Gate>();
        readonly List<float> gateX = new List<float>();
        readonly List<EnemyUnit> enemies = new List<EnemyUnit>();
        BossMalakor boss;
        EmberChest chest;
        Portal exitPortal;
        Vector2 portalPos;
        bool bossDead, failed, finished;
        int currentStage;
        static readonly string[] stageNames = { "Zone 1 — Approach", "Zone 2 — Standard Engagements", "Zone 3 — Gauntlet", "Zone 4 — Boss Arena", "Zone 5 — Rewards & Extraction" };

        public override BossBase ActiveBoss { get { return boss != null && boss.activated && !boss.isDead ? boss : null; } }

        public override int ScalingN(Vector2 pos) { return Mathf.Clamp(partySize, 1, 4); } // N = players who entered the instance

        public override void Build()
        {
            id = ZoneId.ForgottenCrypt;
            zoneName = "Forgotten Crypt";
            music = "bgm_crypt_combat";
            tier = Game.I.character.corruptionTier;
            partySize = Game.I.server.party.Count;
            zoneLevel = Mathf.Clamp(Game.I.character.Level, 1, 20) + tier * 2;
            timer = 15f * 60f; // 15-minute Rift stability timer
            level = LevelBuilder.Build(transform, Maps.ForgottenCrypt, Pal.Hex("8E93A8"), Pal.Hex("9BA0B5"), "blue");

            Vector2 spawn = level.Marker('P', new Vector2(5, 12));
            SpawnPlayer(spawn);
            SpawnPartyMembers(spawn);

            // gates: group 'G' markers by column
            var gm = level.Markers('G');
            var cols = new SortedDictionary<int, List<Vector2>>();
            foreach (var p in gm)
            {
                int x = Mathf.FloorToInt(p.x);
                if (!cols.ContainsKey(x)) cols[x] = new List<Vector2>();
                cols[x].Add(p);
            }
            int stage = 0;
            foreach (var kv in cols)
            {
                gateX.Add(kv.Key + 0.5f);
                foreach (var p in kv.Value)
                {
                    var g = Gate.Create(p, stage);
                    gates.Add(g);
                    level.SetBlocked(p, true);
                }
                stage++;
            }

            // traps & interactables
            int si = 0;
            foreach (var p in level.Markers('S')) SpikeTrap.Create(p, CombatMath.MobDamage(14f, zoneLevel), si++ * 0.7f);
            foreach (var p in level.Markers('R')) EmberShrine.Create(p);
            chest = EmberChest.Create(level.Marker('C', spawn));
            chest.onOpen = OpenChest;
            portalPos = level.Marker('O', spawn);
            var notes = level.Markers('e');
            if (notes.Count > 0) LoreNote.Create(notes[0], "Warden's Journal, Page 12",
                "The Ashfall came again. Malakor swore he would guard the crypt until the cycle broke.\nHe binds the priests to his will now. I fear the Warden no longer remembers what he protects.");
            if (notes.Count > 1) LoreNote.Create(notes[1], "Scorched Letter",
                "To whoever survives the next Ashfall — the Ember Vanguard believes the cycle can be stopped. The Ashes Order calls it heresy. Choose wisely.");

            // monsters
            var squads = new Dictionary<int, Squad>();
            foreach (char c in new[] { 'h', 't', 'a', 'p' })
            {
                foreach (var p in level.Markers(c))
                {
                    int st = StageOf(p.x);
                    float elite = st == 0 ? 0f : st == 1 ? 0.10f : 0.25f;
                    elite += tier * 0.05f;
                    if (c == 'h')
                    {
                        var sq = new Squad();
                        int count = st == 0 ? 2 : 3;
                        for (int i = 0; i < count; i++)
                            enemies.Add(SpawnEnemy(EnemyKind.AshHusk, level.RandomFloor(p, 1.2f), elite * 0.5f, st, sq));
                    }
                    else
                    {
                        // tactical squad mobs share a blackboard per stage region
                        int key = st * 10 + Mathf.FloorToInt(p.x / 12f);
                        Squad sq;
                        if (!squads.TryGetValue(key, out sq)) { sq = new Squad(); squads[key] = sq; }
                        var kind = c == 't' ? EnemyKind.IronSentinel : c == 'a' ? EnemyKind.CinderArcher : EnemyKind.AshPriest;
                        enemies.Add(SpawnEnemy(kind, p, elite, st, sq));
                    }
                }
            }
            Vector2 bp = level.Marker('B', spawn);
            boss = (BossMalakor)EnemyUnit.Spawn(EnemyKind.WardenMalakor, bp, zoneLevel, partySize, false);
            boss.stage = StageOf(bp.x);
            respawnPoint = spawn;
            objective = "Clear each zone to open the sealed gates. Rift tier " + tier + " (Zone Lv. " + zoneLevel + ")";
            if (Game.I != null) Game.I.audio.Play("sfx_portal", 0.8f);
            EventBus.ShowToast("Entered the Forgotten Crypt — Rift stability: 15:00", Pal.Azure);
        }

        int StageOf(float x)
        {
            int s = 0;
            foreach (var gx in gateX) if (x > gx) s++;
            return s;
        }

        protected override void Update()
        {
            base.Update();
            if (finished) return;
            if (!bossDead && !failed)
            {
                timer -= Time.deltaTime;
                if (timer <= 0f) { Fail("The Rift collapsed — stability timer expired."); return; }
            }
            // open gates whose preceding stage is cleared
            for (int i = 0; i < gates.Count; i++)
            {
                var g = gates[i];
                if (g == null || g.open) continue;
                if (g.stage >= 3) continue; // boss gate handled separately
                if (g.stage == 2 && boss != null && boss.activated && !boss.isDead) continue; // arena sealed during the fight
                bool cleared = true;
                foreach (var e in enemies) if (e != null && !e.isDead && e.stage <= g.stage) { cleared = false; break; }
                if (cleared)
                {
                    OpenGateStage(g.stage);
                }
            }
            if (player != null)
            {
                currentStage = Mathf.Clamp(StageOf(player.Pos.x), 0, 4);
                stageText = stageNames[currentStage];
            }
            if (bossDead) timer = Mathf.Max(timer, 0f);
        }

        void OpenGateStage(int st)
        {
            bool any = false;
            foreach (var g in gates)
            {
                if (g != null && g.stage == st && !g.open)
                {
                    g.SetOpen(true);
                    level.SetBlocked(g.transform.position, false);
                    any = true;
                }
            }
            if (any)
            {
                if (Game.I != null) Game.I.audio.Play("sfx_door", 0.8f);
                EventBus.ShowToast(st < 3 ? "A sealed gate grinds open..." : "The way to the Ember Chest is open!", Pal.Gold);
            }
        }

        void SetGateStage(int st, bool open)
        {
            foreach (var g in gates)
            {
                if (g == null || g.stage != st) continue;
                g.SetOpen(open);
                level.SetBlocked(g.transform.position, !open);
            }
        }

        public override void OnBossActivated(BossBase b)
        {
            // seal the arena behind the players
            SetGateStage(2, false);
            EventBus.ShowToast("WARDEN MALAKOR awakens! Read the red telegraphs and break his Poise!", Pal.Red);
        }

        public override void OnEnemyKilled(EnemyUnit e, Unit killer)
        {
            base.OnEnemyKilled(e, killer);
            if (e == boss)
            {
                bossDead = true;
                SetGateStage(2, true);
                SetGateStage(3, true);
                chest.locked = false;
                var c = Game.I.character;
                c.bossKills++;
                c.dungeonClears++;
                if (tier > c.highestTierCleared) c.highestTierCleared = tier;
                EventBus.ShowToast("Warden Malakor defeated! Corruption Tier " + (tier + 1) + " unlocked. Claim the Ember Chest.", Pal.Gold);
                objective = "Open the Ember Chest and take the portal back to the Sanctuary.";
                Game.I.audio.PlayMusic("bgm_crypt_combat");
                exitPortal = Portal.Create(portalPos, "Return to Sanctuary", Pal.Azure, p => Finish(true));
                Game.I.SaveAll();
            }
        }

        protected override void DropLoot(EnemyUnit e)
        {
            base.DropLoot(e);
            if (e == boss)
            {
                for (int i = 0; i < 6; i++) CurrencyOrb.Create(OrbKind.AshShards, 5 + zoneLevel, e.Pos);
            }
        }

        void OpenChest(PlayerUnit p)
        {
            Vector2 at = chest.transform.position;
            float luck = 1.2f + tier * 0.15f;
            // Boss Ember Chest: 3 items, one guaranteed Rare or better, 20% Ember-Forged
            LootDrop.Create(ItemDB.Generate(zoneLevel + 1, luck, Random.value < 0.2f ? Rarity.EmberForged : Rarity.Rare), at + new Vector2(-1.2f, -1f));
            LootDrop.Create(ItemDB.Generate(zoneLevel + 1, luck), at + new Vector2(0f, -1.4f));
            LootDrop.Create(ItemDB.Generate(zoneLevel + 1, luck), at + new Vector2(1.2f, -1f));
            for (int i = 0; i < 10; i++) CurrencyOrb.Create(OrbKind.AshShards, 4 + zoneLevel, at);
            int ember = 10 + tier * 5;
            for (int i = 0; i < ember; i++) CurrencyOrb.Create(OrbKind.UnstableEmber, 1, at);
            CurrencyOrb.Create(OrbKind.PotionCharge, 1, at);
            Fx.RingPulse(at, 3f, Pal.Gold, 0.6f);
            runLoot.Add("Ember Chest (Tier " + tier + ")");
        }

        public override void OnPlayerDied(PlayerUnit p, Unit killer)
        {
            bool anyAlive = false;
            foreach (var b in bots) if (b != null && !b.isDead) anyAlive = true;
            if (!anyAlive)
            {
                Fail("All players in the instance have fallen.");
                return;
            }
            EventBus.ShowToast("You have fallen! Your party fights on — reviving at the last checkpoint in 5s.", Pal.Red);
            playerRespawn = 5f;
        }

        void Fail(string reason)
        {
            if (failed || finished) return;
            failed = true;
            finished = true;
            Game.I.audio.Play("vo_lose", 0.8f);
            Game.I.ShowRewardSummary(false, "Rift Failed", reason + "\nYou keep monster drops but forfeit the Boss Chest.", this);
        }

        void Finish(bool success)
        {
            if (finished) return;
            finished = true;
            if (success) Game.I.character.corruptionTier = Mathf.Max(Game.I.character.corruptionTier, Mathf.Min(Game.I.character.highestTierCleared + 1, 10));
            Game.I.ShowRewardSummary(true, "Rift Cleared", "Warden Malakor has fallen. Time: " + Util.FormatTime(runTime), this);
        }
    }

    // =====================================================================
    //  Contested Frontier — shared PvPvE open instance with World Boss
    // =====================================================================

    public class FrontierZone : ZoneController
    {
        public BossIgnisVahl worldBoss;
        public float bossTimer = 60f;
        public float territoryAshes = 0.5f; // territory control ratio
        Vector2 bossPos, outpostA, outpostV;
        readonly List<Vector2> packPoints = new List<Vector2>();
        readonly Dictionary<int, List<EnemyUnit>> packs = new Dictionary<int, List<EnemyUnit>>();
        readonly Dictionary<int, float> packRespawn = new Dictionary<int, float>();
        int eventHarvests;
        float eventTimer = 180f;
        bool eventDone;

        public override BossBase ActiveBoss { get { return worldBoss != null && worldBoss.activated && !worldBoss.isDead ? worldBoss : null; } }

        public Vector2 OwnOutpost { get { return Game.I.character.faction == Faction.EmberVanguard ? outpostV : outpostA; } }

        public override void Build()
        {
            id = ZoneId.ContestedFrontier;
            zoneName = "Contested Frontier";
            pvpZone = true;
            music = "bgm_frontier";
            zoneLevel = Mathf.Max(Game.I.character.Level, 6);
            level = LevelBuilder.Build(transform, Maps.ContestedFrontier, Pal.Hex("A89C8C"), Pal.Hex("9C9288"), "yellow");
            outpostA = level.Marker('A', new Vector2(8, 30));
            outpostV = level.Marker('V', new Vector2(87, 30));
            bossPos = level.Marker('B', new Vector2(48, 30));
            territoryAshes = Game.I.server.territoryAshes;

            ExtractionAltar.Create(outpostA + new Vector2(0, 2), Faction.AshesOrder);
            ExtractionAltar.Create(outpostV + new Vector2(0, 2), Faction.EmberVanguard);
            Portal.Create(outpostA + new Vector2(-3, 0), "Return to Sanctuary", Pal.Azure, p => Game.I.LoadZone(ZoneId.Sanctuary));
            Portal.Create(outpostV + new Vector2(3, 0), "Return to Sanctuary", Pal.Azure, p => Game.I.LoadZone(ZoneId.Sanctuary));
            Banner(outpostA, Pal.AshesOrder, "The Ashes Order Outpost");
            Banner(outpostV, Pal.EmberVanguard, "Ember Vanguard Outpost");
            foreach (var p in level.Markers('E')) EmberNode.Create(p);

            int idx = 0;
            foreach (var p in level.Markers('m')) { packPoints.Add(p); SpawnPack(idx++); }

            Vector2 spawn = OwnOutpost;
            SpawnPlayer(spawn);
            SpawnPartyMembers(spawn);
            // other online players (both factions)
            foreach (var prof in Game.I.server.PlayersFor(id, 12))
            {
                Vector2 at = prof.faction == Faction.EmberVanguard ? outpostV : outpostA;
                var b = BotPlayer.Create(prof, level.RandomFloor(at + (bossPos - at) * Random.Range(0.1f, 0.8f), 6f), BotPlayer.Mode.Frontier);
                b.respawnPoint = at;
                bots.Add(b);
            }
            objective = "Harvest Unstable Ember, bank it at your outpost altar, and contest the World Boss.";
            EventBus.ShowToast("Entered the Contested Frontier — Alt+P to toggle Faction PvP (10s channel).", Pal.Red);
        }

        void Banner(Vector2 at, Color c, string name)
        {
            var go = Util.Spawn("Outpost", at + new Vector2(0, 3.5f));
            var sr = Util.AddSprite(go, Art.Get(c == Pal.EmberVanguard ? "wall_banner_red" : "wall_banner_blue") ?? Art.Square, 0);
            var s = go.AddComponent<SortByY>(); s.Add(sr, 0);
            Fx.AttachGlow(go.transform, c, 4f, Vector3.zero);
            var n = go.AddComponent<NeutralUnit>();
            n.team = Team.Neutral; n.displayName = name; n.showHpBar = false; n.nameColor = c;
        }

        void SpawnPack(int i)
        {
            Vector2 p = packPoints[i];
            var list = new List<EnemyUnit>();
            var sq = new Squad();
            int husks = Random.Range(3, 6);
            for (int k = 0; k < husks; k++) list.Add(SpawnEnemy(EnemyKind.AshHusk, level.RandomFloor(p, 1.5f), 0.08f, 0, sq));
            if (Random.value < 0.6f) list.Add(SpawnEnemy(EnemyKind.CinderArcher, level.RandomFloor(p, 2f), 0.1f, 0, sq));
            if (Random.value < 0.3f) list.Add(SpawnEnemy(EnemyKind.IronSentinel, level.RandomFloor(p, 1.5f), 0.1f, 0, sq));
            packs[i] = list;
            packRespawn[i] = 0f;
        }

        protected override void Update()
        {
            base.Update();
            float dt = Time.deltaTime;
            // pack respawns
            for (int i = 0; i < packPoints.Count; i++)
            {
                bool alive = false;
                foreach (var e in packs[i]) if (e != null && !e.isDead) { alive = true; break; }
                if (alive) continue;
                packRespawn[i] += dt;
                if (packRespawn[i] > 40f && (player == null || Vector2.Distance(player.Pos, packPoints[i]) > 14f)) SpawnPack(i);
            }
            // World Boss schedule
            if (worldBoss == null || worldBoss.isDead)
            {
                bossTimer -= dt;
                if (bossTimer <= 0f) SpawnWorldBoss();
            }
            // dynamic regional event: Ember Surge
            if (!eventDone)
            {
                eventTimer -= dt;
                if (eventTimer <= 0f) { eventTimer = 180f; eventHarvests = 0; }
            }
            string bossState = worldBoss != null && !worldBoss.isDead ? "World Boss: ACTIVE" : "World Boss in " + Util.FormatTime(bossTimer);
            stageText = bossState + " · Territory: Ashes " + Mathf.RoundToInt(territoryAshes * 100) + "% / Vanguard " + Mathf.RoundToInt((1 - territoryAshes) * 100) + "%";
            objective = eventDone ? "Regional event complete! Contest the World Boss and bank your Ember."
                : "Event — Ember Surge: harvest 3 Ember nodes (" + eventHarvests + "/3) · " + Util.FormatTime(eventTimer);
            Game.I.server.territoryAshes = territoryAshes;
        }

        void SpawnWorldBoss()
        {
            bossTimer = 300f;
            worldBoss = (BossIgnisVahl)EnemyUnit.Spawn(EnemyKind.IgnisVahl, bossPos, zoneLevel + 2, ScalingN(bossPos), false);
            Fx.Explosion(bossPos, 4f, Pal.Ember);
            CameraRig.Shake(0.5f, 0.2f);
            Game.I.audio.Play("sfx_boss_roar", 1f, SfxBus.BossAlert);
            EventBus.ShowToast("WORLD BOSS: Ignis-Vahl has erupted at the Ember Nexus!", Pal.Ember);
            Game.I.server.Broadcast(ChatChannel.World, "Server", "Ignis-Vahl has spawned in the Contested Frontier!");
        }

        public override int ScalingN(Vector2 pos)
        {
            return base.ScalingN(pos);
        }

        public override void OnEnemyKilled(EnemyUnit e, Unit killer)
        {
            base.OnEnemyKilled(e, killer);
            if (e == worldBoss) WorldBossKilled(killer);
            else if (killer != null && killer.team == Team.Players)
                territoryAshes = Mathf.Clamp01(territoryAshes + (killer.faction == Faction.AshesOrder ? 0.002f : -0.002f));
        }

        void WorldBossKilled(Unit killer)
        {
            var g = Game.I;
            Faction winner = killer != null ? killer.faction : Faction.None;
            float total = 0f, mine = 0f;
            foreach (var kv in worldBoss.damageContributors)
            {
                total += kv.Value;
                if (kv.Key == player) mine += kv.Value;
            }
            float share = total > 0 ? mine / total : 0f;
            string winName = winner == Faction.AshesOrder ? "The Ashes Order" : winner == Faction.EmberVanguard ? "The Ember Vanguard" : "Nobody";
            g.server.Broadcast(ChatChannel.World, "Server", "Ignis-Vahl was slain! " + winName + " landed the killing blow.");
            if (winner != Faction.None)
            {
                g.account.regionalBuffFaction = winner;
                g.account.regionalBuffUntilTicks = System.DateTime.UtcNow.AddHours(24).Ticks;
                territoryAshes = Mathf.Clamp01(territoryAshes + (winner == Faction.AshesOrder ? 0.08f : -0.08f));
            }
            if (share >= 0.10f && winner == g.character.faction)
            {
                // Win condition: ≥10% damage while belonging to the faction that landed the killing blow
                g.character.worldBossKills++;
                g.account.emberSparks += 3;
                EventBus.ShowToast("VICTORY! " + Mathf.RoundToInt(share * 100) + "% damage dealt. +15% regional drop buff for 24h, +3 Ember Sparks.", Pal.Gold);
                for (int i = 0; i < 2; i++) LootDrop.Create(ItemDB.Generate(zoneLevel + 2, 1.6f, Rarity.Rare), worldBoss.Pos + Random.insideUnitCircle * 2f);
                if (Random.value < 0.35f) LootDrop.Create(ItemDB.Generate(zoneLevel + 2, 2f, Rarity.EmberForged), worldBoss.Pos);
            }
            else if (share >= 0.10f)
            {
                EventBus.ShowToast("Ignis-Vahl slain by the rival faction. You dealt " + Mathf.RoundToInt(share * 100) + "% damage — consolation loot only.", Pal.TextDim);
            }
            else
            {
                EventBus.ShowToast("Ignis-Vahl slain. You dealt only " + Mathf.RoundToInt(share * 100) + "% damage (10% needed for rewards).", Pal.TextDim);
            }
            g.SaveAll();
        }

        public override void OnEventProgress(string id)
        {
            if (id != "ember_node" || eventDone) return;
            eventHarvests++;
            if (eventHarvests >= 3)
            {
                eventDone = true;
                var g = Game.I;
                g.GrantXP(150 * zoneLevel);
                for (int i = 0; i < 10; i++) CurrencyOrb.Create(OrbKind.UnstableEmber, 1, player.Pos);
                EventBus.ShowToast("Regional event complete: Ember Surge! Bonus XP and Ember awarded.", Pal.Gold);
                territoryAshes = Mathf.Clamp01(territoryAshes + (g.character.faction == Faction.AshesOrder ? 0.03f : -0.03f));
            }
        }

        public override void OnPlayerDied(PlayerUnit p, Unit killer)
        {
            var c = Game.I.character;
            int drop = Mathf.FloorToInt(c.carriedEmber * 0.20f); // drop 20% of unbanked Unstable Ember
            if (drop > 0)
            {
                c.carriedEmber -= drop;
                for (int i = 0; i < Mathf.Min(drop, 15); i++) CurrencyOrb.Create(OrbKind.UnstableEmber, Mathf.Max(1, drop / Mathf.Min(drop, 15)), p.Pos);
                EventBus.ShowToast("You dropped " + drop + " unbanked Unstable Ember!", Pal.Ember);
            }
            EventBus.ShowToast("Slain" + (killer != null ? " by " + killer.displayName : "") + ". Respawning at your Faction Outpost in 5s.", Pal.Red);
            respawnPoint = OwnOutpost;
            playerRespawn = 5f;
            EventBus.FireCurrency();
        }

        public override void OnPvPKill(PlayerUnit killer, Unit victim)
        {
            var g = Game.I;
            g.character.pvpKills++;
            int ember = 4;
            for (int i = 0; i < ember; i++) CurrencyOrb.Create(OrbKind.UnstableEmber, 1, victim.Pos);
            EventBus.ShowToast("PvP kill: " + victim.displayName + " (+Unstable Ember)", Pal.Red);
            territoryAshes = Mathf.Clamp01(territoryAshes + (killer.faction == Faction.AshesOrder ? 0.01f : -0.01f));
            g.server.Broadcast(ChatChannel.Zone, "Server", killer.displayName + " has slain " + victim.displayName + "!");
        }
    }
}
