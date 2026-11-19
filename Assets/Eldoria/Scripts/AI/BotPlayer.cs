using UnityEngine;

namespace Eldoria
{
    /// <summary>
    /// A remote online player as replicated by the (simulated) server. In the hub they wander and chat; party members
    /// follow and fight alongside you; in the Contested Frontier they farm, raid the World Boss and fight rival factions.
    /// </summary>
    public class BotPlayer : Unit
    {
        public enum Mode { Wander, Follow, Frontier }

        public OnlinePlayer profile;
        public Mode mode;
        public Unit leader;
        public Vector2 respawnPoint;
        public bool ranged;
        readonly Navigator nav = new Navigator();
        Vector2 wanderGoal;
        float wanderTimer;
        float atkCd;
        float respawn;
        float weaponMin, weaponMax, attr;
        Unit foe;
        SpriteRenderer weaponSr;
        Transform weaponPivot;
        float swingT;

        public override float Attribute { get { return attr; } }
        public override float WeaponDamageRoll(Element el) { return Random.Range(weaponMin, weaponMax); }

        public static BotPlayer Create(OnlinePlayer prof, Vector2 pos, Mode mode)
        {
            var go = Util.Spawn("Online_" + prof.name, pos);
            var b = go.AddComponent<BotPlayer>();
            b.profile = prof;
            b.mode = mode;
            b.team = Team.Players;
            b.faction = prof.faction;
            b.partyId = prof.partyId;
            b.displayName = prof.name;
            b.level = prof.level;
            b.respawnPoint = pos;
            var cls = Classes.Get(prof.classId);
            b.ranged = prof.classId == "weaver" || prof.classId == "pyrephantom";
            b.SetupPhysics(Layers.Player, 0.3f, 1f);
            b.SetupBody(prof.sprite, Color.white, 1f);
            b.maxHP = cls.HPAt(prof.level) * 1.2f;
            b.hp = b.maxHP;
            b.armor = cls.ArmorAt(prof.level);
            b.attr = cls.ATKAt(prof.level);
            b.weaponMin = 8 + prof.level * 1.6f;
            b.weaponMax = 12 + prof.level * 2f;
            b.moveSpeed = cls.speed;
            b.critChance = 0.08f;
            b.nameColor = prof.faction == Faction.EmberVanguard ? Pal.EmberVanguard : Pal.AshesOrder;
            b.subtitle = "Lv." + prof.level + " " + cls.name + (string.IsNullOrEmpty(prof.title) ? "" : " · " + prof.title);
            b.wanderGoal = pos;
            b.weaponPivot = new GameObject("WeaponPivot").transform;
            b.weaponPivot.SetParent(b.visualRoot, false);
            b.weaponPivot.localPosition = new Vector3(0, 0.45f, 0);
            b.weaponSr = Util.AddChildSprite(b.weaponPivot, "Weapon", Art.Get(b.ranged ? "weapon_red_magic_staff" : prof.weapon), new Vector3(0.25f, 0, 0));
            b.weaponSr.transform.localRotation = Quaternion.Euler(0, 0, -90f);
            b.weaponSr.transform.localScale = Vector3.one * 0.6f;
            b.sorter.Add(b.weaponSr, 1);
            return b;
        }

        protected override void Update()
        {
            base.Update();
            float dt = Time.deltaTime;
            if (isDead)
            {
                respawn -= dt;
                if (respawn <= 0f)
                {
                    Vector2 p = respawnPoint;
                    if (mode == Mode.Follow && leader != null && !leader.isDead) p = leader.Pos + Random.insideUnitCircle;
                    if (rb != null) rb.position = p;
                    transform.position = p;
                    Revive(1f);
                    if (body != null) body.color = Color.white;
                    if (weaponSr != null) weaponSr.enabled = true;
                    iframes = 2f;
                }
                return;
            }
            if (atkCd > 0) atkCd -= dt;
            if (profile != null) pvpFlagged = profile.pvpFlagged;
            if (hp < maxHP && foe == null) Heal(maxHP * 0.02f * dt, false);

            switch (mode)
            {
                case Mode.Wander: WanderTick(dt); break;
                case Mode.Follow: FollowTick(dt); break;
                case Mode.Frontier: FrontierTick(dt); break;
            }

            if (weaponPivot != null)
            {
                float swing = 0f;
                if (swingT > 0) { swingT -= dt; swing = Mathf.Lerp(70f, -70f, 1f - swingT / 0.16f); }
                weaponPivot.localRotation = Quaternion.Euler(0, 0, Util.Angle(facing) + swing);
            }
        }

        void WanderTick(float dt)
        {
            wanderTimer -= dt;
            if (wanderTimer <= 0f || Vector2.Distance(Pos, wanderGoal) < 0.4f)
            {
                wanderTimer = Random.Range(2.5f, 7f);
                var z = ZoneController.Current;
                Vector2 g = Pos + Random.insideUnitCircle * 7f;
                if (z != null && z.level != null)
                {
                    for (int i = 0; i < 6 && !z.level.WalkableWorld(g); i++) g = Pos + Random.insideUnitCircle * 7f;
                    if (!z.level.WalkableWorld(g)) g = Pos;
                }
                wanderGoal = g;
                if (Random.value < 0.35f) wanderGoal = Pos; // idle / chat in place
            }
            Vector2 d = wanderGoal - Pos;
            desiredVelocity = d.magnitude > 0.3f ? nav.DirectionTo(this, wanderGoal, dt) * moveSpeed * 0.6f : Vector2.zero;
            if (desiredVelocity.sqrMagnitude > 0.01f) Face(desiredVelocity);
        }

        void FollowTick(float dt)
        {
            foe = Unit.NearestHostile(this, 9f, true);
            if (foe == null && leader != null)
            {
                // assist the leader's closest enemy
                foe = Unit.NearestHostile(leader, 8f, true);
            }
            if (foe != null) { FightTick(foe, dt); return; }
            if (leader == null) { desiredVelocity = Vector2.zero; return; }
            float d = Vector2.Distance(Pos, leader.Pos);
            if (d > 12f)
            {
                // teleport-catchup like an MMO party member zoning in
                Vector2 p = leader.Pos + Random.insideUnitCircle * 1.5f;
                if (rb != null) rb.position = p;
                transform.position = p;
            }
            else if (d > 2.6f) { desiredVelocity = nav.DirectionTo(this, leader.Pos, dt) * moveSpeed; Face(desiredVelocity); }
            else desiredVelocity = Vector2.zero;
        }

        void FrontierTick(float dt)
        {
            foe = Unit.NearestHostile(this, 10f, true);
            if (foe != null) { FightTick(foe, dt); return; }
            // head toward the World Boss if it's up, otherwise roam the contested map
            var z = ZoneController.Current as FrontierZone;
            if (z != null && z.worldBoss != null && !z.worldBoss.isDead && Vector2.Distance(Pos, z.worldBoss.Pos) < 30f && Random.value < 0.995f)
            {
                desiredVelocity = nav.DirectionTo(this, z.worldBoss.Pos, dt) * moveSpeed;
                Face(desiredVelocity);
                return;
            }
            WanderTick(dt);
        }

        void FightTick(Unit f, float dt)
        {
            float d = Vector2.Distance(Pos, f.Pos);
            Face(f.Pos - Pos);
            float range = ranged ? 6f : 1.4f;
            if (d > range) desiredVelocity = nav.DirectionTo(this, f.Pos, dt) * moveSpeed;
            else if (ranged && d < 3f) desiredVelocity = (Pos - f.Pos).normalized * moveSpeed * 0.7f;
            else desiredVelocity = Vector2.zero;
            if (atkCd > 0f || d > range + 0.3f) return;
            swingT = 0.16f;
            if (ranged)
            {
                atkCd = 0.9f;
                Vector2 dir = (f.Center - Center).normalized;
                var p = Projectile.Fire(this, Center + dir * 0.4f, dir, 12f, Art.SoftCircle, Pal.Ember, 0.4f, true);
                p.skillMult = 0.9f; p.element = Element.Fire; p.life = 0.9f; p.igniteDps = 2f; p.hitSfx = "";
            }
            else
            {
                atkCd = 0.85f;
                Fx.Slash(Pos, facing, 1.6f, 100f, Color.white.WithA(0.6f * (Game.I != null ? Game.I.settings.allySpellOpacity : 1f)));
                foreach (var u in CombatQuery.Cone(this, Pos, facing, 1.6f, 110f)) Combat.Hit(this, u, 1f, Element.Physical, 2f, 6f, Pos);
            }
        }

        protected override void OnDied(Unit killer)
        {
            if (body != null) { body.color = new Color(0.5f, 0.5f, 0.5f, 0.8f); body.transform.localRotation = Quaternion.Euler(0, 0, 90); }
            if (weaponSr != null) weaponSr.enabled = false;
            respawn = 5f;
            if (killer is PlayerUnit && ZoneController.Current != null) ZoneController.Current.OnPvPKill((PlayerUnit)killer, this);
        }
    }
}
