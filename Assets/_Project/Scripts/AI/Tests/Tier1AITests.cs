using System.Collections.Generic;
using Eldoria.AI;
using NUnit.Framework;
using UnityEngine;

namespace Eldoria.AI.Tests
{
    public class Tier1AITests
    {
        private class DummyState : AIStateBase
        {
            public bool Entered;
            public bool Exited;
            public int Ticks;
            public override string Name { get; }
            public DummyState(string name) { Name = name; }
            public override void Enter() { Entered = true; }
            public override void Tick(float dt) { Ticks++; }
            public override void Exit() { Exited = true; }
        }

        [Test]
        public void BoidsSteering_SeparatesFromCloseNeighborsWhileSeekingTarget()
        {
            Vector2 self = Vector2.zero;
            Vector2 target = new Vector2(10f, 0f);
            var neighbors = new List<Vector2> { new Vector2(0f, 0.3f) };

            Vector2 dir = BoidsSteering2D.ComputeSteering(self, target, neighbors, 1.25f, 2.0f, 1.0f);
            Assert.Greater(dir.x, 0f);
            Assert.Less(dir.y, 0f); // pushed downward away from neighbor at +0.3y
            Assert.AreEqual(1f, dir.magnitude, 1e-4f);
        }

        [Test]
        public void AIStateMachine_HandlesHierarchicalStatesAndTransitions()
        {
            var fsm = new AIStateMachine();
            var idle = new DummyState("Idle");
            var chase = new DummyState("Chase");
            var sub = new DummyState("Strafe");

            fsm.SetState(idle);
            Assert.IsTrue(idle.Entered);
            fsm.SetSubState(sub);
            fsm.Tick(0.016f);
            Assert.AreEqual(1, idle.Ticks);
            Assert.AreEqual(1, sub.Ticks);

            fsm.SetState(chase);
            Assert.IsTrue(idle.Exited);
            Assert.IsTrue(sub.Exited);
            Assert.IsTrue(chase.Entered);
            Assert.AreEqual("None", fsm.CurrentSubStateName);
        }

        [Test]
        public void Tier1EnemyCatalog_MatchesGddTable42Numbers()
        {
            EnemyData husk = EnemyCatalogFactory.AshHusk();
            Assert.AreEqual(80f, husk.BaseHP);
            Assert.AreEqual(12f, husk.BaseATK);
            Assert.AreEqual(0.6f, AshHuskAI.DeathCloudDelay);
            Assert.AreEqual(1.5f, AshHuskAI.DeathCloudRadius);

            EnemyData skitterer = EnemyCatalogFactory.CryptSkitterer();
            Assert.AreEqual(50f, skitterer.BaseHP);
            Assert.AreEqual(15f, skitterer.BaseATK);
            Assert.AreEqual(5.2f, skitterer.MoveSpeed);

            EnemyData slime = EnemyCatalogFactory.EmberSlime();
            Assert.AreEqual(100f, slime.BaseHP);
            Assert.AreEqual(14f, slime.BaseATK);
            Assert.AreEqual(2.0f, EmberSlimeAI.LavaPuddleRadius);
            Assert.AreEqual(3.0f, EmberSlimeAI.LavaPuddleDuration);
        }
    }
}
