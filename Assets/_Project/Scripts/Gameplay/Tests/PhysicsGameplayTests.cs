using System.Collections;
using System.Collections.Generic;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.Gameplay.Sandbox;
using Eldoria.PhysicsSystems;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Eldoria.Tests
{
    /// <summary>
    /// PlayMode verification of the Gameplay &amp; Physics module against the GDD numbers
    /// (Eq. 2.1, Eq. 2.2, Eq. 3.2/3.3, μd = 12, dodge 0.25s / 0.2s i-frames).
    /// </summary>
    public class PhysicsGameplayTests
    {
        private readonly List<GameObject> spawned = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in spawned)
            {
                if (go != null) Object.Destroy(go);
            }
            spawned.Clear();
            Time.timeScale = 1f;
        }

        private T Track<T>(T component) where T : Component
        {
            spawned.Add(component.gameObject);
            return component;
        }

        private GameObject Wall(Vector2 center, Vector2 size)
        {
            GameObject go = PhysicsSandbox.CreateWall(center, size);
            spawned.Add(go);
            return go;
        }

        private TrainingDummy Dummy(Vector2 position, float mass = KinematicMotor2D.MassStandard, bool immune = false, float tenacity = 0f)
        {
            return Track(PhysicsSandbox.CreateDummy("TestDummy", position, mass, immune, tenacity, 100000, 0f, 0f, Color.white));
        }

        private static IEnumerator Fixed(int steps)
        {
            for (int i = 0; i < steps; i++) yield return new WaitForFixedUpdate();
        }

        private static HitRequest Request(LayerMask targets, float damage = 10f)
        {
            return new HitRequest
            {
                Payload = new DamagePayload { WeaponDamage = damage, SkillMultiplier = 1f, AttackerLevel = 1, Type = DamageType.TrueDamage },
                TargetMask = targets,
                ObstacleMask = PhysicsLayers.ObstacleMask,
                RequireLineOfSight = true
            };
        }

        // ------------------------------------------------------------------ pure math

        [Test]
        public void Layers_AreConfigured()
        {
            Assert.GreaterOrEqual(PhysicsLayers.PlayerLayer, 0);
            Assert.GreaterOrEqual(PhysicsLayers.EnemyLayer, 0);
            Assert.GreaterOrEqual(PhysicsLayers.ObstacleLayer, 0);
            Assert.GreaterOrEqual(PhysicsLayers.ProjectileLayer, 0);
        }

        [Test]
        public void Knockback_FollowsEquation21()
        {
            Vector2 standard = KinematicMotor2D.ComputeKnockbackVelocity(Vector2.zero, new Vector2(2f, 0f), 10f, 1f, 0f);
            Assert.AreEqual(10f, standard.x, 1e-4f);
            Assert.AreEqual(0f, standard.y, 1e-4f);

            Vector2 elite = KinematicMotor2D.ComputeKnockbackVelocity(Vector2.zero, new Vector2(0f, -3f), 10f, 2.5f, 0.2f);
            Assert.AreEqual(-3.2f, elite.y, 1e-4f); // 10 / 2.5 · (1 − 0.2)

            Assert.AreEqual(Vector2.zero, KinematicMotor2D.ComputeKnockbackVelocity(Vector2.zero, Vector2.right, 10f, float.PositiveInfinity, 0f));
            Assert.AreEqual(Vector2.zero, KinematicMotor2D.ComputeKnockbackVelocity(Vector2.zero, Vector2.right, 10f, 1f, 1f));
            Assert.AreEqual(Vector2.zero, KinematicMotor2D.ComputeKnockbackVelocity(Vector2.one, Vector2.one, 10f, 1f, 0f));
        }

        [Test]
        public void Reflection_FollowsEquation22()
        {
            Vector2 r = Projectile2D.Reflect(new Vector2(3f, -4f), Vector2.up);
            Assert.AreEqual(3f, r.x, 1e-4f);
            Assert.AreEqual(4f, r.y, 1e-4f);

            Vector2 diag = Projectile2D.Reflect(new Vector2(5f, 0f), new Vector2(-1f, 1f) * 7f); // non-unit normal
            Assert.AreEqual(0f, diag.x, 1e-4f);
            Assert.AreEqual(5f, diag.y, 1e-4f);
        }

        [Test]
        public void DamageFormulas_FollowEquations32And33()
        {
            Assert.AreEqual(100f / 550f, DamageResolver.Mitigation(100f, 1), 1e-5f);
            Assert.AreEqual(0.8f, DamageResolver.Mitigation(1e6f, 1), 1e-5f);

            var p = new DamagePayload { WeaponDamage = 20f, PrimaryAttribute = 10f, SkillMultiplier = 2f, CritChance = 1f, AttackerLevel = 1, Type = DamageType.Physical };
            // 20 · 1.2 · 2 · 1.5 · (1 − 100/550) = 58.9
            Assert.AreEqual(59, DamageResolver.Resolve(p, 100f, 0f, false, 0f, out bool crit));
            Assert.IsTrue(crit);

            p.IsPvP = true;
            p.CritChance = 0f;
            // 48 · (1 − 0.1818) · 0.6 = 23.6
            Assert.AreEqual(24, DamageResolver.Resolve(p, 100f, 0f, false, 0.5f, out crit));
            Assert.IsFalse(crit);
        }

        // ------------------------------------------------------------------ locomotion

        [UnityTest]
        public IEnumerator Motor_ReachesMaxSpeed_AndStopsWithoutDrift()
        {
            KinematicMotor2D motor = Dummy(Vector2.zero).GetComponent<KinematicMotor2D>();
            motor.Configure(4.5f, 1f, 0f);
            Assert.AreEqual(12f, motor.Body.linearDamping, 1e-4f);
            Assert.AreEqual(0f, motor.Body.gravityScale);

            motor.SetMoveInput(new Vector2(1f, 1f)); // diagonal must not exceed vmove
            yield return Fixed(25);
            Assert.That(motor.Velocity.magnitude, Is.InRange(4.5f * 0.93f, 4.5f * 1.07f), "steady speed");

            motor.SetMoveInput(Vector2.zero);
            yield return Fixed(10); // 0.2 s
            Assert.Less(motor.Velocity.magnitude, 0.05f, "crisp stop, no ice-skating");
        }

        [UnityTest]
        public IEnumerator Knockback_DisplacementScalesWithMassTier()
        {
            KinematicMotor2D standard = Dummy(new Vector2(0f, 4f)).GetComponent<KinematicMotor2D>();
            KinematicMotor2D elite = Dummy(new Vector2(0f, 0f), KinematicMotor2D.MassElite, false, 0.2f).GetComponent<KinematicMotor2D>();
            KinematicMotor2D boss = Dummy(new Vector2(0f, -4f), KinematicMotor2D.MassImmune, true).GetComponent<KinematicMotor2D>();
            yield return Fixed(1);

            standard.ApplyKnockbackServer(standard.Position + Vector2.left, 10f);
            elite.ApplyKnockbackServer(elite.Position + Vector2.left, 10f);
            boss.ApplyKnockbackServer(boss.Position + Vector2.left, 10f);
            Assert.AreEqual(10f, standard.Velocity.x, 1e-3f, "Δv = J/m");
            Assert.AreEqual(3.2f, elite.Velocity.x, 1e-3f, "Δv = J/m · (1 − T)");

            Vector2 s0 = new Vector2(0f, 4f), e0 = Vector2.zero, b0 = new Vector2(0f, -4f);
            yield return Fixed(40);

            float ds = standard.Position.x - s0.x, de = elite.Position.x - e0.x, db = Mathf.Abs(boss.Position.x - b0.x);
            Assert.Greater(ds, 0.5f);
            Assert.Greater(ds, de * 2f, "standard flies further than elite");
            Assert.Greater(de, 0.1f);
            Assert.Less(db, 1e-3f, "boss is immune to displacement");
            Assert.Less(standard.Velocity.magnitude, 0.05f, "knockback settles");
        }

        // ------------------------------------------------------------------ projectiles

        [UnityTest]
        public IEnumerator Projectile_RicochetsOffWall_PreservingSpeed()
        {
            Wall(new Vector2(3f, 0f), new Vector2(0.5f, 10f));
            yield return Fixed(1);

            var spec = new ProjectileSpec { Speed = 10f, Radius = 0.1f, MaxRange = 30f, RicochetCount = 1 };
            Projectile2D p = Projectile2D.Spawn(null, Vector2.zero, new Vector2(1f, 0.5f), spec, Request(PhysicsLayers.EnemyMask));
            spawned.Add(p.gameObject);

            yield return Fixed(20); // 0.4 s → 4 m, wall at ~2.65 m along x
            Assert.IsTrue(p.IsAlive);
            Assert.Less(p.Velocity.x, 0f, "x reflected");
            Assert.Greater(p.Velocity.y, 0f, "y preserved");
            Assert.AreEqual(10f, p.Velocity.magnitude, 1e-3f);
            Assert.Less(p.Position.x, 2.75f, "never ends up inside / behind the wall");
            Assert.AreEqual(0, p.RicochetLeft);

            yield return Fixed(40);
            // second contact with nothing — it keeps flying until range; then a fresh shot with no ricochet dies on the wall
            Projectile2D q = Projectile2D.Spawn(null, Vector2.zero, Vector2.right, spec.WithRicochet(0), Request(PhysicsLayers.EnemyMask));
            spawned.Add(q.gameObject);
            yield return Fixed(20);
            Assert.IsFalse(q.IsAlive, "single-target projectile despawns on walls");
        }

        [UnityTest]
        public IEnumerator Projectile_PierceDecrementsPerUnit()
        {
            TrainingDummy a = Dummy(new Vector2(2f, 0f));
            TrainingDummy b = Dummy(new Vector2(4f, 0f));
            TrainingDummy c = Dummy(new Vector2(6f, 0f));
            yield return Fixed(1);

            var spec = new ProjectileSpec { Speed = 15f, Radius = 0.1f, MaxRange = 20f, PierceCount = 1 };
            Projectile2D p = Projectile2D.Spawn(null, Vector2.zero, Vector2.right, spec, Request(PhysicsLayers.EnemyMask));
            spawned.Add(p.gameObject);
            yield return Fixed(40);

            Assert.AreEqual(1, a.HitCount);
            Assert.AreEqual(1, b.HitCount);
            Assert.AreEqual(0, c.HitCount, "pierce 1 = hits 2 units then stops");
            Assert.IsFalse(p.IsAlive);
        }

        [UnityTest]
        public IEnumerator Projectile_DoesNotTunnelThroughThinWall()
        {
            Wall(new Vector2(5f, 0f), new Vector2(0.1f, 6f));
            TrainingDummy behind = Dummy(new Vector2(8f, 0f));
            yield return Fixed(1);

            var spec = new ProjectileSpec { Speed = 250f, Radius = 0.05f, MaxRange = 30f }; // 5 m per physics step
            Projectile2D p = Projectile2D.Spawn(null, Vector2.zero, Vector2.right, spec, Request(PhysicsLayers.EnemyMask));
            spawned.Add(p.gameObject);
            yield return Fixed(5);

            Assert.IsFalse(p.IsAlive);
            Assert.AreEqual(0, behind.HitCount, "CCD sweep stops at the wall");
        }

        [UnityTest]
        public IEnumerator Projectile_ExplosionRespectsLineOfSight()
        {
            Wall(new Vector2(4f, 0f), new Vector2(0.5f, 6f));
            TrainingDummy exposed = Dummy(new Vector2(3f, 1.2f));
            TrainingDummy shielded = Dummy(new Vector2(5f, 0.5f));
            yield return Fixed(1);

            var spec = new ProjectileSpec { Speed = 20f, Radius = 0.1f, MaxRange = 20f, ExplosionRadius = 2.5f, ExplosionDamageScale = 1f };
            Projectile2D p = Projectile2D.Spawn(null, new Vector2(0f, -1f), Vector2.right, spec, Request(PhysicsLayers.EnemyMask));
            spawned.Add(p.gameObject);
            yield return Fixed(15);

            Assert.AreEqual(1, exposed.HitCount, "blast reaches the unit on the same side");
            Assert.AreEqual(0, shielded.HitCount, "blast cannot go through the wall");
        }

        // ------------------------------------------------------------------ hit queries

        [UnityTest]
        public IEnumerator CircleAoE_IsBlockedByObstacles()
        {
            Wall(new Vector2(0f, 1.5f), new Vector2(4f, 0.5f));
            TrainingDummy visible = Dummy(new Vector2(3f, 0f));
            TrainingDummy hidden = Dummy(new Vector2(0f, 3f));
            yield return Fixed(1);

            int hits = HitQuery2D.Circle(Vector2.zero, 5f, Request(PhysicsLayers.EnemyMask));
            Assert.AreEqual(1, hits);
            Assert.AreEqual(1, visible.HitCount);
            Assert.AreEqual(0, hidden.HitCount);
        }

        [UnityTest]
        public IEnumerator Cone_OnlyHitsTargetsInFront()
        {
            TrainingDummy front = Dummy(new Vector2(1.2f, 0.3f));
            TrainingDummy behind = Dummy(new Vector2(-1.2f, 0f));
            TrainingDummy side = Dummy(new Vector2(0f, 1.5f));
            yield return Fixed(1);

            HitQuery2D.Cone(Vector2.zero, Vector2.right, 2f, 100f, Request(PhysicsLayers.EnemyMask));
            Assert.AreEqual(1, front.HitCount);
            Assert.AreEqual(0, behind.HitCount);
            Assert.AreEqual(0, side.HitCount);
        }

        // ------------------------------------------------------------------ player

        [Test]
        public void Stun_IsReducedByTenacity_BossesImmune()
        {
            Assert.AreEqual(1f, KinematicMotor2D.ComputeStunDuration(1f, 0f), 1e-5f);
            Assert.AreEqual(0.8f, KinematicMotor2D.ComputeStunDuration(1f, 0.2f), 1e-5f, "elite Tenacity 0.2");
            Assert.AreEqual(0f, KinematicMotor2D.ComputeStunDuration(1f, 1f), 1e-5f, "boss Tenacity 1");
        }

        [UnityTest]
        public IEnumerator WardenCharge_DamagesStart_StunsLanding_AndDoublesArmor()
        {
            PlayerCombatant player = Track(PhysicsSandbox.CreatePlayer(Vector2.zero, CharacterClassType.AshWarden, 1));
            player.GetComponent<PlayerController>().ReadLocalInput = false;
            var caster = player.GetComponent<SkillCaster>();
            TrainingDummy behind = Dummy(new Vector2(-1.5f, 0f));             // near the start point only
            TrainingDummy landing = Dummy(new Vector2(5.5f, 1.2f));           // near the landing point (dash 4.5 m) only
            TrainingDummy boss = Dummy(new Vector2(4.5f, -1.5f), KinematicMotor2D.MassImmune, true, 1f);
            TrainingDummy far = Dummy(new Vector2(0f, -6f));
            yield return Fixed(1);

            float baseArmor = player.Armor;
            Assert.IsTrue(caster.TryCast(SkillSlot.Skill1, Vector2.right));
            yield return new WaitForSeconds(0.15f);

            Assert.Greater(behind.TotalDamage, 0f, "start slam hits around the caster");
            Assert.IsFalse(behind.GetComponent<KinematicMotor2D>().IsStunned, "start slam does not stun");
            Assert.AreEqual(baseArmor * 2f, player.Armor, 0.01f, "+100% Armor");

            yield return new WaitForSeconds(0.4f); // dash (0.3 s) has landed
            Assert.Greater(player.transform.position.x, 3.5f, "charged forward");
            Assert.Greater(landing.TotalDamage, 0f, "landing slam hits");
            Assert.IsTrue(landing.GetComponent<KinematicMotor2D>().IsStunned, "landing slam stuns");
            Assert.Greater(boss.TotalDamage, 0f);
            Assert.IsFalse(boss.GetComponent<KinematicMotor2D>().IsStunned, "Tenacity 1 bosses are immune");
            Assert.IsFalse(behind.GetComponent<KinematicMotor2D>().IsStunned, "start target still not stunned");
            Assert.AreEqual(0f, far.TotalDamage);

            yield return new WaitForSeconds(1.2f);
            Assert.IsFalse(landing.GetComponent<KinematicMotor2D>().IsStunned, "1s stun expired");
            yield return new WaitForSeconds(2.5f);
            Assert.AreEqual(baseArmor, player.Armor, 0.01f, "armor buff expired after 4s");
        }

        [UnityTest]
        public IEnumerator WardenTremorWave_StunsEveryUnitItPasses()
        {
            PlayerCombatant player = Track(PhysicsSandbox.CreatePlayer(Vector2.zero, CharacterClassType.AshWarden, 1));
            player.GetComponent<PlayerController>().ReadLocalInput = false;
            TrainingDummy a = Dummy(new Vector2(2.5f, 0f));
            TrainingDummy b = Dummy(new Vector2(4.5f, 0f));
            yield return Fixed(1);

            Assert.IsTrue(player.GetComponent<SkillCaster>().TryCast(SkillSlot.Skill2, Vector2.right));
            yield return new WaitForSeconds(0.75f);
            Assert.Greater(a.TotalDamage, 0f);
            Assert.Greater(b.TotalDamage, 0f, "the wave pierces");
            Assert.IsTrue(b.GetComponent<KinematicMotor2D>().IsStunned, "every unit hit is stunned");
        }

        [UnityTest]
        public IEnumerator HellbladeRush_GrantsShieldScaledByMaxHp()
        {
            PlayerCombatant player = Track(PhysicsSandbox.CreatePlayer(Vector2.zero, CharacterClassType.Hellblade, 15));
            player.GetComponent<PlayerController>().ReadLocalInput = false;
            yield return Fixed(1);

            Assert.IsTrue(player.GetComponent<SkillCaster>().TryCast(SkillSlot.Skill1, Vector2.right));
            yield return new WaitForSeconds(0.15f);
            Assert.AreEqual(player.MaxHP * 0.1f, player.Shield, 0.5f, "10% Max HP shield");
            yield return new WaitForSeconds(4.1f);
            Assert.AreEqual(0f, player.Shield, 1e-3f, "shield lasts 4s");
        }

        [UnityTest]
        public IEnumerator StunnedPlayer_CannotCastOrDodge()
        {
            PlayerCombatant player = Track(PhysicsSandbox.CreatePlayer(Vector2.zero, CharacterClassType.AshWarden, 1));
            var controller = player.GetComponent<PlayerController>();
            controller.ReadLocalInput = false;
            yield return Fixed(1);

            player.GetComponent<KinematicMotor2D>().ApplyStunServer(0.5f);
            Assert.IsFalse(player.GetComponent<SkillCaster>().TryCast(SkillSlot.Primary, Vector2.right));
            Assert.IsFalse(controller.TryDodge(Vector2.right));
            yield return new WaitForSeconds(0.6f);
            Assert.IsTrue(player.GetComponent<SkillCaster>().TryCast(SkillSlot.Primary, Vector2.right));
        }

        [UnityTest]
        public IEnumerator Dodge_GrantsIFrames_AndPassesThroughUnits()
        {
            PlayerCombatant player = Track(PhysicsSandbox.CreatePlayer(Vector2.zero, CharacterClassType.AshWarden, 1));
            var controller = player.GetComponent<PlayerController>();
            controller.ReadLocalInput = false;
            Dummy(new Vector2(1.5f, 0f), KinematicMotor2D.MassElite);
            yield return Fixed(1);

            var hit = new DamagePayload { WeaponDamage = 50f, SkillMultiplier = 1f, AttackerLevel = 1, Type = DamageType.TrueDamage };
            Assert.IsTrue(controller.TryDodge(Vector2.right));
            player.ReceiveDamageServer(hit, out int dmg, out _);
            Assert.AreEqual(0, dmg, "i-frames");
            Assert.IsFalse(controller.TryDodge(Vector2.right), "dodge cooldown");

            yield return Fixed(14); // 0.28 s
            Assert.Greater(player.transform.position.x, 2.6f, "dashed through the elite");
            Assert.IsFalse(player.IsInvulnerable);

            player.ReceiveDamageServer(hit, out dmg, out _);
            Assert.AreEqual(50, dmg);
        }

        [UnityTest]
        public IEnumerator Skills_PrimaryGeneratesEmber_CoreSpendsIt_AndGrantsAshBarrier()
        {
            PlayerCombatant player = Track(PhysicsSandbox.CreatePlayer(Vector2.zero, CharacterClassType.AshWarden, 1));
            player.GetComponent<PlayerController>().ReadLocalInput = false;
            var caster = player.GetComponent<SkillCaster>();
            TrainingDummy dummy = Dummy(new Vector2(1.2f, 0f));
            yield return Fixed(1);

            Assert.IsTrue(caster.TryCast(SkillSlot.Primary, Vector2.right));
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(1, dummy.HitCount);
            Assert.AreEqual(5f, player.Ember, 1e-3f, "Primary generates 5 Ember per hit");

            Assert.IsFalse(caster.TryCast(SkillSlot.Core, Vector2.right), "Core needs 35 Ember");
            player.AddEmber(30f);
            yield return new WaitForSeconds(0.6f);
            Assert.IsTrue(caster.TryCast(SkillSlot.Core, Vector2.right));
            Assert.AreEqual(0f, player.Ember, 1e-3f);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(player.MaxHP * 0.15f, player.Shield, 0.5f, "Ash Barrier = 15% Max HP");
            Assert.AreEqual(2, dummy.HitCount);
        }

        [UnityTest]
        public IEnumerator Hellblade_HybridSlotRequiresSoulBinding()
        {
            PlayerCombatant player = Track(PhysicsSandbox.CreatePlayer(Vector2.zero, CharacterClassType.Hellblade, 1));
            player.GetComponent<PlayerController>().ReadLocalInput = false;
            var caster = player.GetComponent<SkillCaster>();
            yield return null;

            player.AddEmber(200f);
            Assert.IsFalse(caster.TryCast(SkillSlot.Hybrid, Vector2.right), "locked below Lv 15");

            player.ApplyClass(CharacterClassType.Hellblade, 15);
            player.AddEmber(200f);
            Assert.IsTrue(caster.TryCast(SkillSlot.Hybrid, Vector2.right));
        }

        [UnityTest]
        public IEnumerator Potion_Restores35PercentOverTwoSeconds()
        {
            PlayerCombatant player = Track(PhysicsSandbox.CreatePlayer(Vector2.zero, CharacterClassType.FlameWeaver, 1));
            player.GetComponent<PlayerController>().ReadLocalInput = false;
            yield return null;

            var hit = new DamagePayload { WeaponDamage = 100f, SkillMultiplier = 1f, AttackerLevel = 1, Type = DamageType.TrueDamage };
            player.ReceiveDamageServer(hit, out _, out _); // 130 → 30
            Assert.IsTrue(player.TryDrinkPotion());
            Assert.AreEqual(2, player.PotionCharges);

            yield return new WaitForSeconds(2.2f);
            Assert.AreEqual(30 + Mathf.RoundToInt(130 * 0.35f), player.CurrentHP, 1);
        }

        [UnityTest]
        public IEnumerator HitStop_WorksWithoutCameraRig()
        {
            // Production scenes use Cinemachine instead of CameraRig2D.
            Assert.IsNull(Object.FindAnyObjectByType<CameraRig2D>());
            GameFeel.Shake(0.5f); // must not throw without a rig or Cinemachine camera
            GameFeel.HitStop(0.1f);
            Assert.Less(Time.timeScale, 0.05f);
            yield return new WaitForSecondsRealtime(0.25f);
            Assert.AreEqual(1f, Time.timeScale, 1e-4f);
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator Controller_DrivesTeammateAnimatorParameters()
        {
            var controllerAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/_Project/Art/Animations/Player.controller");
            if (controllerAsset == null) Assert.Ignore("Player.controller not found");

            var go = new GameObject("AnimatedPlayer");
            go.SetActive(false);
            spawned.Add(go);
            go.AddComponent<CircleCollider2D>().radius = 0.4f;
            go.AddComponent<SpriteRenderer>();
            go.AddComponent<Animator>().runtimeAnimatorController = controllerAsset;
            go.AddComponent<KinematicMotor2D>();
            go.AddComponent<PlayerCombatant>();
            go.AddComponent<SkillCaster>();
            var controller = go.AddComponent<PlayerController>();
            controller.ReadLocalInput = false;
            go.SetActive(true);
            yield return null;

            controller.SetMoveInput(Vector2.left);
            yield return null;
            var animator = go.GetComponent<Animator>();
            Assert.IsTrue(animator.GetBool("isWalking"));
            Assert.AreEqual(-1f, animator.GetFloat("InputX"), 1e-3f);

            controller.SetMoveInput(Vector2.zero);
            yield return null;
            Assert.IsFalse(animator.GetBool("isWalking"));
            Assert.AreEqual(-1f, animator.GetFloat("LastInputX"), 1e-3f);
        }

        [UnityTest]
        public IEnumerator FlameWeaverVfxSet_FillsEverySkillAndPlays()
        {
            var set = UnityEditor.AssetDatabase.LoadAssetAtPath<SkillVfxSet>("Assets/_Project/Art/VFX/Skills/FlameWeaver/FlameWeaver_SkillVfx.asset");
            Assert.NotNull(set, "FlameWeaver_SkillVfx.asset missing");
            Assert.AreEqual(CharacterClassType.FlameWeaver, set.ClassType);

            ClassDefinition weaver = ClassDefinition.CreateDefault(CharacterClassType.FlameWeaver);
            set.ApplyTo(weaver);
            foreach (SkillSlot slot in new[] { SkillSlot.Primary, SkillSlot.Core, SkillSlot.Skill1, SkillSlot.Skill2 })
            {
                SkillDefinition skill = weaver.GetSkill(slot);
                Assert.IsTrue(skill.Projectile.HasFrames, $"{skill.DisplayName} has no projectile frames");
                foreach (Sprite frame in skill.Projectile.Frames) Assert.NotNull(frame, $"{skill.DisplayName}: broken sprite reference");
            }
            Assert.IsTrue(weaver.GetSkill(SkillSlot.Core).DetonateVfx.IsValid, "Fireball explosion missing");

            Projectile2D shot = Projectile2D.Spawn(null, new Vector2(0f, 20f), Vector2.right, weaver.GetSkill(SkillSlot.Core).Projectile, Request(PhysicsLayers.EnemyMask));
            Assert.AreSame(weaver.GetSkill(SkillSlot.Core).Projectile.Frames[0], shot.GetComponent<SpriteRenderer>().sprite);
            SpriteVfx.Play(weaver.GetSkill(SkillSlot.Core).DetonateVfx, Vector2.zero, Vector2.right);
            yield return new WaitForSecondsRealtime(0.6f); // explosion (6 frames @ 14 fps) finishes without errors
        }

        [UnityTest]
        public IEnumerator SharedVfx_StunHaloAndArmorGrowthKeepHitbox()
        {
            var set = UnityEditor.AssetDatabase.LoadAssetAtPath<SharedVfxSet>("Assets/_Project/Art/VFX/Skills/Shared/SharedVfx.asset");
            Assert.NotNull(set, "SharedVfx.asset missing");
            foreach (VfxClip clip in new[] { set.DodgeTrail, set.HealBurst, set.HealTick, set.ShieldGain })
            {
                Assert.IsTrue(clip.IsValid);
                foreach (Sprite f in clip.Frames) Assert.NotNull(f, "broken sprite reference");
            }
            foreach (LoopVfx loop in new[] { set.ShieldLoop, set.StunLoop, set.BurnLoop })
            {
                Assert.IsTrue(loop.IsValid);
                foreach (Sprite f in loop.Frames) Assert.NotNull(f, "broken sprite reference");
            }

            SharedVfxSet previous = SharedVfxSet.Active;
            SharedVfxSet.Active = set;
            try
            {
                TrainingDummy dummy = Dummy(new Vector2(3f, 0f));
                StatusVfxDriver.Ensure(dummy.gameObject);
                dummy.GetComponent<KinematicMotor2D>().ApplyStunServer(1f);
                yield return null;
                yield return null;
                Transform halo = dummy.transform.Find("StatusVfx");
                Assert.NotNull(halo, "stun halo spawned");
                Assert.IsTrue(halo.gameObject.activeSelf);
                Assert.Greater(halo.position.y, dummy.transform.position.y + 0.4f, "halo above the head");

                PlayerCombatant player = Track(PhysicsSandbox.CreatePlayer(Vector2.zero, CharacterClassType.AshWarden, 1));
                player.GetComponent<PlayerController>().ReadLocalInput = false;
                var col = player.GetComponent<CircleCollider2D>();
                yield return null;
                float worldRadius = col.radius * player.transform.lossyScale.x;
                float baseScale = player.transform.localScale.x;

                player.AddArmorBuff(50f, 2f);
                yield return new WaitForSeconds(0.5f);
                Assert.AreEqual(baseScale * set.ArmorBuffVisualScale, player.transform.localScale.x, 1e-3f, "grows while buffed");
                Assert.AreEqual(worldRadius, col.radius * player.transform.lossyScale.x, 1e-4f, "hitbox unchanged");
                yield return new WaitForSeconds(2f);
                Assert.AreEqual(baseScale, player.transform.localScale.x, 1e-3f, "shrinks back");
            }
            finally
            {
                SharedVfxSet.Active = previous;
            }
        }

        [UnityTest]
        public IEnumerator PlayerPrefab_IsFullyWired_AndNeverWritesIntoClassAssets()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Project/Prefabs/Player/Player.prefab");
            if (prefab == null) Assert.Ignore("Player.prefab not built yet (Eldoria > Player > Build Player Prefab + Class Data)");

            Assert.AreEqual(PhysicsLayers.PlayerLayer, prefab.layer, "layer Player");
            Assert.NotNull(prefab.GetComponent<SpriteRenderer>().sprite);
            Assert.NotNull(prefab.GetComponent<Animator>().runtimeAnimatorController);
            Assert.NotNull(prefab.GetComponent<CircleCollider2D>());
            Assert.NotNull(prefab.GetComponent<StatusVfxDriver>());

            var weaverAsset = UnityEditor.AssetDatabase.LoadAssetAtPath<ClassDefinition>("Assets/_Project/Prefabs/Player/Classes/Class_FlameWeaver.asset");
            Assert.NotNull(weaverAsset, "class asset");
            Assert.IsFalse(weaverAsset.GetSkill(SkillSlot.Core).Projectile.HasFrames, "asset starts without runtime VFX");

            GameObject player = Object.Instantiate(prefab, new Vector3(0f, -30f, 0f), Quaternion.identity);
            spawned.Add(player);
            player.GetComponent<PlayerController>().ReadLocalInput = false;
            yield return null;

            var combatant = player.GetComponent<PlayerCombatant>();
            combatant.ApplyClass(CharacterClassType.FlameWeaver, 1);
            Assert.AreEqual(weaverAsset.GetSkill(SkillSlot.Core).DisplayName, combatant.Class.GetSkill(SkillSlot.Core).DisplayName, "uses the class asset");
            Assert.IsTrue(combatant.Class.GetSkill(SkillSlot.Core).Projectile.HasFrames, "VFX applied to the runtime copy");
            Assert.IsFalse(weaverAsset.GetSkill(SkillSlot.Core).Projectile.HasFrames, "asset on disk untouched");
            Assert.NotNull(SharedVfxSet.Active, "prefab activates the shared VFX on its own");
        }

        [UnityTest]
        public IEnumerator SwitchingClass_SwapsToThatClassAnimator()
        {
            const string root = "Assets/_Project/Art/Animations/";
            var visuals = new[]
            {
                new ClassVisual { ClassType = CharacterClassType.AshWarden, Animator = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(root + "AshWarden/AshWarden.controller") },
                new ClassVisual { ClassType = CharacterClassType.FlameWeaver, Animator = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(root + "FlameWeaver/Flame Weaver.controller") },
                new ClassVisual { ClassType = CharacterClassType.Hellblade, Animator = UnityEditor.AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(root + "HellBlade/HellBlade.controller") },
            };
            foreach (ClassVisual v in visuals) Assert.NotNull(v.Animator, $"{v.ClassType} controller missing");

            PlayerCombatant player = Track(PhysicsSandbox.CreatePlayer(new Vector2(0f, -30f), CharacterClassType.AshWarden, 1));
            var controller = player.GetComponent<PlayerController>();
            controller.ReadLocalInput = false;
            controller.SetClassVisuals(visuals);
            Assert.AreSame(visuals[0].Animator, controller.CurrentAnimatorController, "starting class art");

            player.ApplyClass(CharacterClassType.FlameWeaver, 1);
            Assert.AreSame(visuals[1].Animator, controller.CurrentAnimatorController);
            player.ApplyClass(CharacterClassType.Hellblade, 15);
            Assert.AreSame(visuals[2].Animator, controller.CurrentAnimatorController);

            controller.SetMoveInput(Vector2.left);
            yield return null;
            yield return null;
            Animator animator = player.GetComponentInChildren<Animator>();
            Assert.IsTrue(animator.GetBool("isWalking"), "new controller is driven");
            Assert.Less(animator.GetFloat("InputX"), 0f);

            // Idle clips animate the Transform; they must only move the Visual child, never the physics body.
            Assert.AreNotSame(player.gameObject, animator.gameObject, "animator lives on a child");
            Vector2 start = player.transform.position;
            float rootScale = player.transform.localScale.y;
            yield return new WaitForSeconds(0.5f);
            Assert.Less(player.transform.position.x, start.x - 0.5f, "player can still walk");
            controller.SetMoveInput(Vector2.zero);
            yield return new WaitForSeconds(0.6f); // idle bob plays
            Assert.AreEqual(rootScale, player.transform.localScale.y, 1e-4f, "idle bob does not scale the hitbox");
        }

        [UnityTest]
        public IEnumerator PlayerSfx_PlaysOnDodgePotionLevelUpAndWardenLmb()
        {
            var set = UnityEditor.AssetDatabase.LoadAssetAtPath<PlayerSfxSet>("Assets/_Project/Prefabs/Player/PlayerSfx.asset");
            Assert.NotNull(set, "PlayerSfx.asset missing");
            Assert.IsTrue(set.Dodge.IsValid && set.DrinkPotion.IsValid && set.LevelUp.IsValid, "shared clips wired");
            Assert.IsTrue(set.TryGetSkill(CharacterClassType.AshWarden, SkillSlot.Primary, out SfxClip lmb), "Warden LMB wired");

            PlayerSfxSet previous = PlayerSfxSet.Active;
            PlayerSfxSet.Active = set;
            try
            {
                PlayerCombatant player = Track(PhysicsSandbox.CreatePlayer(new Vector2(0f, -30f), CharacterClassType.AshWarden, 1));
                var controller = player.GetComponent<PlayerController>();
                controller.ReadLocalInput = false;
                Assert.NotNull(player.GetComponent<PlayerAudio>());
                yield return null;

                Assert.IsTrue(controller.TryDodge(Vector2.right));
                Assert.AreSame(set.Dodge.Clip, SfxPlayer.LastClip, "dodge");

                player.ReceiveDamageServer(new DamagePayload { WeaponDamage = 50f, SkillMultiplier = 1f, Type = DamageType.TrueDamage }, out _, out _);
                Assert.IsTrue(player.TryDrinkPotion());
                Assert.AreSame(set.DrinkPotion.Clip, SfxPlayer.LastClip, "potion");

                int maxBefore = player.MaxHP;
                Assert.IsTrue(player.LevelUp());
                Assert.AreEqual(2, player.Level);
                Assert.Greater(player.MaxHP, maxBefore, "level up raises Max HP");
                Assert.AreSame(set.LevelUp.Clip, SfxPlayer.LastClip, "level up");

                yield return new WaitForSeconds(0.5f); // dodge finished
                Assert.IsTrue(player.GetComponent<SkillCaster>().TryCast(SkillSlot.Primary, Vector2.right));
                yield return new WaitForSeconds(0.2f); // past the windup
                Assert.AreSame(lmb.Clip, SfxPlayer.LastClip, "Warden LMB");
            }
            finally
            {
                PlayerSfxSet.Active = previous;
            }
        }

        [TestCase("AshWarden/AshWarden_SkillVfx.asset", CharacterClassType.AshWarden)]
        [TestCase("FlameWeaver/FlameWeaver_SkillVfx.asset", CharacterClassType.FlameWeaver)]
        [TestCase("Hellblade/Hellblade_SkillVfx.asset", CharacterClassType.Hellblade)]
        public void ClassVfxSet_GivesEverySkillAVisual(string path, CharacterClassType classType)
        {
            var set = UnityEditor.AssetDatabase.LoadAssetAtPath<SkillVfxSet>("Assets/_Project/Art/VFX/Skills/" + path);
            Assert.NotNull(set, path + " missing");
            Assert.AreEqual(classType, set.ClassType);

            ClassDefinition definition = ClassDefinition.CreateDefault(classType);
            set.ApplyTo(definition);
            foreach (SkillDefinition skill in definition.Skills)
            {
                if (skill == null) continue;
                bool hasVisual = skill.Projectile.HasFrames || skill.CastVfx.IsValid;
                Assert.IsTrue(hasVisual, $"{skill.DisplayName} has no cast or projectile effect");
                if (skill.Delivery == SkillDelivery.Projectile) Assert.IsTrue(skill.Projectile.HasFrames, $"{skill.DisplayName} projectile has no frames");
                foreach (VfxClip clip in new[] { skill.CastVfx, skill.ImpactVfx, skill.DetonateVfx })
                    if (clip.IsValid) foreach (Sprite f in clip.Frames) Assert.NotNull(f, $"{skill.DisplayName}: broken sprite reference");
                if (skill.Projectile.HasFrames) foreach (Sprite f in skill.Projectile.Frames) Assert.NotNull(f, $"{skill.DisplayName}: broken sprite reference");
            }
        }
#endif
    }

#if UNITY_EDITOR
    /// <summary>Smoke test of the real M1 sandbox scene: every skill of every MVP class, no errors logged.</summary>
    public class SandboxSceneTests
    {
        private const string ScenePath = "Assets/Scenes/Sandboxes/Sandbox_M1_Physics.unity";

        [TearDown]
        public void TearDown() => Time.timeScale = 1f;

        [UnityTest]
        public IEnumerator SandboxScene_BootstrapsAndEverySkillLands()
        {
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode(
                ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            var sandbox = Object.FindAnyObjectByType<PhysicsSandbox>();
            Assert.NotNull(sandbox, "PhysicsSandbox object missing from the scene");
            float timeout = Time.realtimeSinceStartup + 60f;
            while (!sandbox.IsReady && Time.realtimeSinceStartup < timeout) yield return null;
            Assert.IsTrue(sandbox.IsReady, "sandbox did not finish loading");
            Debug.Log($"[SandboxSceneTests] open map loaded: {sandbox.UsingOpenMap}");
            Assert.NotNull(sandbox.Player, "player was not spawned");
            Assert.AreEqual(8, sandbox.Dummies.Count);
            Assert.NotNull(Camera.main.GetComponent<CameraRig2D>(), "camera rig attached");

            PlayerCombatant player = sandbox.Player;
            var caster = player.GetComponent<SkillCaster>();
            var motor = player.GetComponent<KinematicMotor2D>();

            foreach (CharacterClassType type in new[] { CharacterClassType.AshWarden, CharacterClassType.FlameWeaver, CharacterClassType.Hellblade })
            {
                player.ApplyClass(type, 15);
                for (int slot = 0; slot < 5; slot++)
                {
                    if (player.Class.GetSkill((SkillSlot)slot) == null) continue;
                    sandbox.ResetDummies();
                    motor.Halt();
                    motor.Body.position = sandbox.Dummies[1].HomePosition - new Vector2(1.5f, 0f); // elite dummy 1.5 m to the right
                    yield return new WaitForFixedUpdate();

                    player.AddEmber(player.MaxEmber);
                    Assert.IsTrue(caster.TryCast((SkillSlot)slot, Vector2.right), $"{type} {(SkillSlot)slot} could not be cast");
                    yield return new WaitForSecondsRealtime(0.9f);

                    float damage = 0f;
                    foreach (TrainingDummy d in sandbox.Dummies) damage += d.TotalDamage;
                    Assert.Greater(damage, 0f, $"{type} {player.Class.GetSkill((SkillSlot)slot).DisplayName} hit nothing");
                }
            }

        }
    }
#endif

    internal static class ProjectileSpecTestExtensions
    {
        public static ProjectileSpec WithRicochet(this ProjectileSpec spec, int count)
        {
            spec.RicochetCount = count;
            return spec;
        }
    }
}
