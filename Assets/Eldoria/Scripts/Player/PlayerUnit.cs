using System.Collections.Generic;
using UnityEngine;

namespace Eldoria
{
    /// <summary>
    /// The local player character: WASD 8-directional movement decoupled from mouse aim, skill slots,
    /// dodge (0.25 s impulse dash, 0.2 s i-frames, ignores unit collision), potions, PvP flag channel and interaction.
    /// </summary>
    public class PlayerUnit : Unit
    {
        public CharacterData data;
        public ClassDef cls;
        public Skill[] skills = new Skill[5];

        [Header("Resources")]
        public float ember, maxEmber = 100f, emberRegen = 1f;
        public int maxPotions = 3;

        [Header("Derived")]
        public float weaponMin = 6, weaponMax = 9, baseAttackSpeed = 1.2f, flatFire, damagePct, attackSpeedPct, emberOnHitBonus;
        public float attributeScore;
        public float cooldownMult = 1f, igniteMult = 1f, barrierBonus, moveSpeedPct, partyAura = 1f;
        public readonly HashSet<string> uniques = new HashSet<string>();

        [Header("State")]
        public Vector2 aimDir = Vector2.right;
        public Vector2 aimPoint;
        public float dodgeCooldown = 1.1f;
        public float dodgeCd;
        public float pvpChannel;
        public Interactable focus;
        public float respawnTimer;

        Transform weaponPivot;
        SpriteRenderer weaponSr;
        float swingT;
        int swingSign = 1;
        float dashTime;
        Vector2 dashVel;
        System.Action dashTick;
        float potionHealLeft, potionTime;
        float stepT;
        float combatTimer;

        public float AttackSpeed { get { return baseAttackSpeed * (1f + attackSpeedPct) * AttackSpeedMultiplier; } }
        public float AttackPower { get { return ((weaponMin + weaponMax) * 0.5f + flatFire) * (1f + 0.02f * attributeScore); } }
        public float IgniteStackDps { get { return 0.04f * AttackPower * igniteMult * (1f + damagePct); } }
        public Vector2 CastOrigin { get { return Center + aimDir * 0.5f; } }
        public bool Dashing { get { return dashTime > 0f; } }
        public bool InCombat { get { return combatTimer > 0f; } }

        public override float Attribute { get { return attributeScore; } }

        public static PlayerUnit Create(CharacterData data, Vector2 pos)
        {
            var cls = Classes.Get(data.classId);
            var go = Util.Spawn("Player_" + data.name, pos);
            var p = go.AddComponent<PlayerUnit>();
            p.data = data;
            p.cls = cls;
            p.team = Team.Players;
            p.faction = data.faction;
            p.isPlayerControlled = true;
            p.displayName = data.name;
            p.nameColor = Pal.Gold;
            p.SetupPhysics(Layers.Player, 0.3f, 1f);
            Color tint = cls.tint;
            if (Game.I != null && Game.I.account.activeCosmetic == "veteran_cloak") tint = tint * new Color(0.8f, 0.85f, 1.15f);
            p.SetupBody(cls.sprite, tint, 1f);
            p.skills = cls.makeSkills();
            p.SetupWeapon(cls.weapon);
            p.RecalculateStats();
            p.hp = p.maxHP;
            p.ember = p.maxEmber * 0.5f;
            p.aimPoint = pos + Vector2.right;
            return p;
        }

        void SetupWeapon(string sprite)
        {
            weaponPivot = new GameObject("WeaponPivot").transform;
            weaponPivot.SetParent(visualRoot, false);
            weaponPivot.localPosition = new Vector3(0, 0.45f, 0);
            weaponSr = Util.AddChildSprite(weaponPivot, "Weapon", Art.Get(sprite), new Vector3(0.22f, 0, 0));
            weaponSr.transform.localRotation = Quaternion.Euler(0, 0, -90f);
            weaponSr.transform.localScale = Vector3.one * 0.6f;
            sorter.Add(weaponSr, 1);
        }

        public void RefreshWeaponSprite()
        {
            if (weaponSr == null) return;
            string s = cls.weapon;
            if (data.weapon != null && !string.IsNullOrEmpty(data.weapon.icon) && data.weapon.icon.StartsWith("weapon_")) s = data.weapon.icon;
            var sp = Art.Get(s);
            if (sp != null) weaponSr.sprite = sp;
        }

        // ------------------------------------------------------------------
        //  Stats (Table 3.2 + gear affixes + talents + legacy + party aura)
        // ------------------------------------------------------------------

        public void RecalculateStats()
        {
            float hpFrac = maxHP > 0 ? hp / maxHP : 1f;
            int L = data.Level;
            level = L;
            float hpBase = cls.HPAt(L), atk = cls.ATKAt(L), arm = cls.ArmorAt(L);
            weaponMin = 6; weaponMax = 9; baseAttackSpeed = 1.2f;
            float hpFlat = 0, hpPct = 0, armFlat = 0, armPct = 0, attrFlat = 0, crit = 0, critDmg = 0, ms = 0, aspd = 0, fire = 0, dmg = 0, eoh = 0;
            float cdr = 0, regen = 1f, maxEm = 0, ign = 0, barrier = 0;
            uniques.Clear();
            backstabCrit = 0f;

            foreach (var it in new[] { data.weapon, data.armor, data.amulet })
            {
                if (it == null || string.IsNullOrEmpty(it.baseName)) continue;
                if (it.slot == ItemSlot.Weapon)
                {
                    weaponMin = it.minDmg; weaponMax = it.maxDmg; baseAttackSpeed = it.attackSpeed;
                }
                armFlat += it.baseArmor;
                hpFlat += it.baseHP;
                crit += it.baseCrit;
                dmg += it.baseFirePct;
                if (!string.IsNullOrEmpty(it.uniqueId) && it.identified) uniques.Add(it.uniqueId);
                if (!it.identified) continue;
                foreach (var a in it.affixes)
                {
                    switch (a.stat)
                    {
                        case AffixStat.FireDamage: fire += a.value; break;
                        case AffixStat.DamagePct: dmg += a.value; break;
                        case AffixStat.Armor: armFlat += a.value; break;
                        case AffixStat.HP: hpFlat += a.value; break;
                        case AffixStat.AttackSpeed: aspd += a.value; break;
                        case AffixStat.CritChance: crit += a.value; break;
                        case AffixStat.CritDamage: critDmg += a.value; break;
                        case AffixStat.Attribute: attrFlat += a.value; break;
                        case AffixStat.MoveSpeed: ms += a.value; break;
                        case AffixStat.EmberOnHit: eoh += a.value; break;
                    }
                }
            }

            foreach (var t in cls.talents ?? new TalentDef[0])
            {
                int r = data.TalentRankOf(t.id);
                if (r <= 0) continue;
                float v = t.perRank * r;
                switch (t.stat)
                {
                    case TalentStat.HPPct: hpPct += v; break;
                    case TalentStat.Attribute: attrFlat += v; break;
                    case TalentStat.CritChance: crit += v; break;
                    case TalentStat.ArmorPct: armPct += v; break;
                    case TalentStat.CooldownReduction: cdr += v; break;
                    case TalentStat.EmberRegen: regen += v; break;
                    case TalentStat.MaxEmber: maxEm += v; break;
                    case TalentStat.DamagePct: dmg += v; break;
                    case TalentStat.IgnitePct: ign += v; break;
                    case TalentStat.BarrierPct: barrier += v; break;
                    case TalentStat.MoveSpeedPct: ms += v; break;
                }
            }

            if (uniques.Contains("twin_fangs")) backstabCrit = 0.25f;

            // Legacy Mastery: +5% Hub move speed (utility only, non-game-breaking).
            if (Game.I != null && Game.I.account.HasNode("hub_speed") && ZoneController.Current != null && ZoneController.Current.safeZone) ms += 0.05f;

            // Optional party shared aura buff: +4% damage & armor per additional member.
            int partySize = Game.I != null && Game.I.server != null ? Game.I.server.party.Count : 1;
            partyAura = 1f + 0.04f * Mathf.Max(0, partySize - 1);

            maxHP = (hpBase + hpFlat) * (1f + hpPct);
            armor = (arm + armFlat) * (1f + armPct) * partyAura;
            fireResist = armor * 0.25f;
            attributeScore = atk + attrFlat;
            critChance = 0.05f + crit;
            critBonus = critDmg;
            moveSpeed = cls.speed * (1f + ms);
            attackSpeedPct = aspd;
            flatFire = fire;
            damagePct = dmg;
            emberOnHitBonus = eoh;
            cooldownMult = Mathf.Max(0.5f, 1f - cdr);
            emberRegen = regen;
            maxEmber = cls.ember + maxEm;
            igniteMult = 1f + ign;
            barrierBonus = barrier;
            maxPotions = 3;
            hp = Mathf.Clamp(maxHP * hpFrac, 1f, maxHP);
            ember = Mathf.Min(ember, maxEmber);
            EventBus.FireStats();
        }

        public override float WeaponDamageRoll(Element el) { return Random.Range(weaponMin, weaponMax) + flatFire; }

        protected override float ExtraDamageMult() { return (1f + damagePct) * partyAura; }

        public bool HasUnique(string id) { return uniques.Contains(id); }

        public void GainEmber(float amt) { ember = Mathf.Min(maxEmber, ember + amt + (amt > 0 ? emberOnHitBonus : 0)); }

        public override void OnDealtDamage(Unit target, float dealt, bool backstab)
        {
            base.OnDealtDamage(target, dealt, backstab);
            combatTimer = 5f;
            if (backstab && HasUnique("twin_fangs")) dodgeCd *= 0.5f; // refund 50% of dodge cooldown
        }

        protected override float ModifyIncoming(DamageInfo d, float amount)
        {
            combatTimer = 5f;
            if (pvpChannel > 0f && !d.isDot) { pvpChannel = 0f; EventBus.ShowToast("PvP flag channel interrupted.", Pal.Red); }
            if (HasUnique("aegis") && amount > maxHP * 0.25f)
            {
                Fx.RingPulse(Pos, 3.5f, Pal.Gold);
                foreach (var u in CombatQuery.Circle(this, Pos, 3.5f, true)) u.ApplyKnockback(Pos, 10f);
            }
            return amount;
        }

        protected override void AfterDamaged(DamageInfo d, float total)
        {
            if (Game.I != null) Game.I.audio.Play("sfx_player_hurt", 0.6f);
            CameraRig.Shake(0.12f, 0.08f + Mathf.Clamp01(total / maxHP) * 0.3f);
        }

        // ------------------------------------------------------------------
        //  Actions
        // ------------------------------------------------------------------

        public void SwingWeapon()
        {
            swingT = 0.16f;
            swingSign = -swingSign;
        }

        public void StartDash(Vector2 dir, float distance, float duration, float iframeTime, System.Action onTick)
        {
            dir = dir.sqrMagnitude > 0 ? dir.normalized : facing;
            dashTime = duration;
            dashVel = dir * (distance / duration);
            dashTick = onTick;
            iframes = Mathf.Max(iframes, iframeTime);
            gameObject.layer = Layers.Dodging;
            Face(dir);
            Fx.Glow(Center, Pal.Azure, 1.2f, 0.25f);
        }

        void Dodge()
        {
            if (dodgeCd > 0f || Dashing) return;
            Vector2 dir = desiredVelocity.sqrMagnitude > 0.01f ? desiredVelocity.normalized : aimDir;
            dodgeCd = dodgeCooldown;
            if (Game.I != null) Game.I.audio.Play("sfx_dodge", 0.8f);
            StartDash(dir, 3.2f, 0.25f, 0.2f, null); // 0.25s impulse dash, 0.2s i-frames
        }

        void DrinkPotion()
        {
            if (data.potions <= 0) { EventBus.ShowToast("No potion charges. Kill monsters to collect combat orbs.", Pal.TextDim); return; }
            if (potionTime > 0f) return;
            data.potions--;
            potionHealLeft = maxHP * 0.35f;  // restore 35% Max HP over 2s
            potionTime = 2f;
            if (Game.I != null) Game.I.audio.Play("sfx_potion", 0.8f);
            Fx.Glow(Center, Pal.Heal, 2f, 0.6f);
        }

        void TogglePvPChannel()
        {
            var z = ZoneController.Current;
            if (z == null || !z.pvpZone)
            {
                EventBus.ShowToast("Faction PvP can only be toggled in contested zones.", Pal.TextDim);
                return;
            }
            if (pvpChannel > 0f) return;
            if (InCombat) { EventBus.ShowToast("Cannot change PvP state while in combat.", Pal.Red); return; }
            pvpChannel = 10f; // 10s channel in safe state
            EventBus.ShowToast((pvpFlagged ? "Disabling" : "Enabling") + " Faction Hostility... (10s)", Pal.Red);
        }

        public void SetPvP(bool on)
        {
            pvpFlagged = on;
            if (Game.I != null) Game.I.audio.Play("sfx_pvp", 0.7f);
            EventBus.ShowToast(on ? "PvP FLAG: ON — rival faction players can attack you." : "PvP FLAG: OFF", on ? Pal.Red : Pal.Heal);
        }

        protected override void Update()
        {
            base.Update();
            float dt = Time.deltaTime;
            foreach (var s in skills) if (s != null) s.Tick(dt);
            if (dodgeCd > 0) dodgeCd -= dt;
            if (combatTimer > 0) combatTimer -= dt;
            ember = Mathf.Min(maxEmber, ember + emberRegen * dt);

            if (potionTime > 0f)
            {
                float h = potionHealLeft * Mathf.Min(1f, dt / potionTime);
                potionTime -= dt;
                potionHealLeft -= h;
                Heal(h, false);
            }

            if (pvpChannel > 0f)
            {
                pvpChannel -= dt;
                if (pvpChannel <= 0f) SetPvP(!pvpFlagged);
            }

            if (isDead) { desiredVelocity = Vector2.zero; return; }

            // ----- Aim -----
            Vector2 stick;
            if (InputMap.UsingGamepadAim(out stick))
            {
                float sens = Game.I != null ? Game.I.settings.aimSensitivity : 1f;
                aimPoint = Pos + stick * 6f * Mathf.Clamp(sens, 0.1f, 3f);
            }
            else if (CameraRig.I != null && !InputMap.Blocked)
            {
                aimPoint = CameraRig.I.ScreenToWorld(InputMap.MouseScreen());
            }
            Vector2 ad = aimPoint - Center;
            if (ad.sqrMagnitude > 0.01f) aimDir = ad.normalized;

            // ----- Movement -----
            Vector2 move = InputMap.Move();
            if (!Dashing)
            {
                desiredVelocity = move * moveSpeed;
                Face(move.sqrMagnitude > 0.01f && !InputMap.Held(GameAction.Primary) ? move : aimDir);
            }
            if (move.sqrMagnitude > 0.01f)
            {
                stepT -= dt;
                if (stepT <= 0f) { stepT = 0.32f; if (Game.I != null) Game.I.audio.Play("sfx_step", 0.12f); }
            }

            // ----- Combat input -----
            bool combatAllowed = !InputMap.MenuOpen && !InputMap.Blocked && (ZoneController.Current == null || !ZoneController.Current.safeZone);
            if (combatAllowed && !Dashing)
            {
                if (InputMap.Held(GameAction.Primary) && !UIPointer.OverUI) skills[0].TryUse(this);
                if (InputMap.Down(GameAction.Core) && !UIPointer.OverUI) skills[1].TryUse(this);
                if (InputMap.Down(GameAction.Skill1)) skills[2].TryUse(this);
                if (InputMap.Down(GameAction.Skill2)) skills[3].TryUse(this);
                if (InputMap.Down(GameAction.Skill3)) skills[4].TryUse(this);
            }
            if (!InputMap.MenuOpen && !InputMap.Blocked)
            {
                if (InputMap.Down(GameAction.Dodge)) Dodge();
                if (InputMap.Down(GameAction.Potion)) DrinkPotion();
                if (InputMap.Down(GameAction.PvPToggle)) TogglePvPChannel();
            }

            // ----- Interaction -----
            focus = Interactable.Nearest(Pos, this);
            if (focus != null && !InputMap.MenuOpen && InputMap.Down(GameAction.Interact)) focus.Interact(this);

            UpdateWeaponVisual(dt);
        }

        void UpdateWeaponVisual(float dt)
        {
            if (weaponPivot == null) return;
            float baseAngle = Util.Angle(aimDir);
            float swing = 0f;
            if (swingT > 0f)
            {
                swingT -= dt;
                float k = 1f - Mathf.Clamp01(swingT / 0.16f);
                swing = Mathf.Lerp(70f, -70f, k) * swingSign;
            }
            weaponPivot.localRotation = Quaternion.Euler(0, 0, baseAngle + swing);
            if (weaponSr != null)
                weaponSr.flipY = false;
        }

        protected override void FixedUpdate()
        {
            if (dashTime > 0f && rb != null && !isDead)
            {
                dashTime -= Time.fixedDeltaTime;
                rb.linearVelocity = dashVel * (1f + LinearDamping * Time.fixedDeltaTime);
                if (dashTick != null) dashTick();
                if (Random.value < 0.6f)
                {
                    var ghost = Util.Spawn("afterimage", transform.position);
                    var g = Util.AddSprite(ghost, body.sprite, body.sortingOrder - 1);
                    g.flipX = body.flipX;
                    g.color = Pal.Azure.WithA(0.45f);
                    var f = ghost.AddComponent<FadeAndDie>(); f.life = 0.25f; f.fadeTime = 0.25f;
                }
                if (dashTime <= 0f)
                {
                    gameObject.layer = Layers.Player;
                    dashTick = null;
                }
                return;
            }
            base.FixedUpdate();
        }

        protected override void OnDied(Unit killer)
        {
            if (body != null)
            {
                body.color = new Color(0.5f, 0.5f, 0.5f, 0.9f);
                body.transform.localRotation = Quaternion.Euler(0, 0, 90);
            }
            if (weaponSr != null) weaponSr.enabled = false;
            if (Game.I != null) Game.I.audio.Play("sfx_death", 0.9f);
            if (ZoneController.Current != null) ZoneController.Current.OnPlayerDied(this, killer);
        }

        public override void Revive(float hpFrac)
        {
            base.Revive(hpFrac);
            if (weaponSr != null) weaponSr.enabled = true;
            if (body != null) body.color = cls.tint;
            iframes = 2f;
            gameObject.layer = Layers.Player;
        }
    }
}
