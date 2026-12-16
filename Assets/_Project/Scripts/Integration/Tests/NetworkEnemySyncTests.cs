using Eldoria.AI;
using Eldoria.AI.Dungeon;
using Eldoria.Core;
using Eldoria.Network;
using NUnit.Framework;
using UnityEngine;

namespace Eldoria.Integration.Tests
{
    public sealed class NetworkEnemySyncTests
    {
        private GameObject rootGo;
        private ZoneRouter router;
        private NetworkEnemySyncController syncController;

        [SetUp]
        public void SetUp()
        {
            rootGo = new GameObject("EnemySyncTestRoot");
            router = rootGo.AddComponent<ZoneRouter>();
            router.TravelToZone(ZoneId.ForgottenCrypt);
            syncController = rootGo.AddComponent<NetworkEnemySyncController>();
            syncController.Configure(router);
        }

        [TearDown]
        public void TearDown()
        {
            if (rootGo != null)
                Object.DestroyImmediate(rootGo);
            foreach (NetworkEnemyProxy proxy in Object.FindObjectsByType<NetworkEnemyProxy>(FindObjectsInactive.Include))
            {
                if (proxy != null)
                    Object.DestroyImmediate(proxy.gameObject);
            }
            foreach (NetworkPillarProxy pillar in Object.FindObjectsByType<NetworkPillarProxy>(FindObjectsInactive.Include))
            {
                if (pillar != null)
                    Object.DestroyImmediate(pillar.gameObject);
            }
        }

        [Test]
        public void ApplySnapshotBatch_SpawnsUpdatesAndRemovesProxiesByZone()
        {
            syncController.ApplySnapshotBatch(new NetworkEnemySnapshotBatch
            {
                ClearedZoneMask = 0,
                Enemies = new[]
                {
                    new NetworkEnemyState
                    {
                        EnemyId = 101,
                        ArchetypeByte = (byte)ZoneEnemyArchetype.AshHusk,
                        ZoneByte = (byte)ZoneId.ForgottenCrypt,
                        Position = new Vector2(2f, 10f),
                        CurrentHp = 80,
                        MaxHp = 80
                    },
                    new NetworkEnemyState
                    {
                        EnemyId = 102,
                        ArchetypeByte = (byte)ZoneEnemyArchetype.WardenMalakor,
                        ZoneByte = (byte)ZoneId.ForgottenCrypt,
                        Position = new Vector2(0f, 80f),
                        CurrentHp = 2400,
                        MaxHp = 2800,
                        CurrentPoise = 50f,
                        MaxPoise = 100f,
                        Phase = 2
                    },
                    new NetworkEnemyState
                    {
                        EnemyId = 103,
                        ArchetypeByte = (byte)ZoneEnemyArchetype.IgnisVahl,
                        ZoneByte = (byte)ZoneId.ContestedFrontier,
                        Position = new Vector2(40f, 0f),
                        CurrentHp = 12000,
                        MaxHp = 12000
                    }
                }
            });

            NetworkEnemyProxy[] spawned = Object.FindObjectsByType<NetworkEnemyProxy>(FindObjectsInactive.Exclude);
            Assert.That(spawned.Length, Is.EqualTo(2));

            IBossHudSource boss = syncController.FindBestBossProxy(new Vector2(0f, 75f));
            Assert.IsNotNull(boss);
            Assert.That(boss.BossName, Is.EqualTo("Warden Malakor"));
            Assert.That(boss.CurrentHP, Is.EqualTo(2400));
            Assert.That(boss.Phase, Is.EqualTo(2));

            // Remove enemy 101 (killed on Host) -> proxy is destroyed.
            syncController.ApplySnapshotBatch(new NetworkEnemySnapshotBatch
            {
                ClearedZoneMask = 0,
                Enemies = new[]
                {
                    new NetworkEnemyState
                    {
                        EnemyId = 102,
                        ArchetypeByte = (byte)ZoneEnemyArchetype.WardenMalakor,
                        ZoneByte = (byte)ZoneId.ForgottenCrypt,
                        Position = new Vector2(0f, 80f),
                        CurrentHp = 2000,
                        MaxHp = 2800,
                        Phase = 2
                    }
                }
            });

            NetworkEnemyProxy[] remaining = Object.FindObjectsByType<NetworkEnemyProxy>(FindObjectsInactive.Exclude);
            Assert.That(remaining.Length, Is.EqualTo(1));
            Assert.That(remaining[0].EnemyId, Is.EqualTo(102));
            Assert.That(remaining[0].CurrentHP, Is.EqualTo(2000));
        }

        [Test]
        public void NetworkEnemyProxy_ComputesImmediateDamagePreviewForClientHits()
        {
            var go = new GameObject("ProxyDamageTest");
            try
            {
                var proxy = go.AddComponent<NetworkEnemyProxy>();
                proxy.Initialize(new NetworkEnemyState
                {
                    EnemyId = 55,
                    ArchetypeByte = (byte)ZoneEnemyArchetype.AshHusk,
                    ZoneByte = (byte)ZoneId.ForgottenCrypt,
                    Position = Vector2.zero,
                    CurrentHp = 80,
                    MaxHp = 80
                });

                proxy.ReceiveDamageServer(new DamagePayload
                {
                    AttackerClientId = 1,
                    AttackerLevel = 1,
                    WeaponDamage = 30f,
                    SkillMultiplier = 1f,
                    Type = DamageType.Physical
                }, out int finalDamage, out _);

                Assert.Greater(finalDamage, 0);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void NetworkEnemyProxy_ScalesBossesAndElitesProperlyAndNormalizesHpBar()
        {
            var malGo = new GameObject("ProxyMalakor");
            var ignisGo = new GameObject("ProxyIgnis");
            try
            {
                var mal = malGo.AddComponent<NetworkEnemyProxy>();
                mal.Initialize(new NetworkEnemyState
                {
                    EnemyId = 701,
                    ArchetypeByte = (byte)ZoneEnemyArchetype.WardenMalakor,
                    ZoneByte = (byte)ZoneId.ForgottenCrypt,
                    Position = Vector2.zero,
                    CurrentHp = 2800,
                    MaxHp = 2800,
                    MaxPoise = 120f
                });
                Assert.That(mal.transform.localScale.x, Is.EqualTo(2.45f).Within(0.01f));

                mal.ApplySnapshot(new NetworkEnemyState
                {
                    EnemyId = 701,
                    ArchetypeByte = (byte)ZoneEnemyArchetype.WardenMalakor,
                    ZoneByte = (byte)ZoneId.ForgottenCrypt,
                    Position = new Vector2(1f, 0f),
                    CurrentHp = 2200,
                    MaxHp = 2800,
                    MaxPoise = 120f,
                    Phase = 2
                });
                Assert.That(mal.transform.localScale.x, Is.EqualTo(2.45f).Within(0.01f));
                Transform malBar = mal.transform.Find("ProxyHealthBar");
                Assert.IsNotNull(malBar);
                Assert.That(malBar.localScale.x, Is.EqualTo(1f / 2.45f).Within(0.01f));

                var ignis = ignisGo.AddComponent<NetworkEnemyProxy>();
                ignis.Initialize(new NetworkEnemyState
                {
                    EnemyId = 702,
                    ArchetypeByte = (byte)ZoneEnemyArchetype.IgnisVahl,
                    ZoneByte = (byte)ZoneId.ContestedFrontier,
                    Position = Vector2.zero,
                    CurrentHp = 12000,
                    MaxHp = 12000,
                    MaxPoise = 200f
                });
                Assert.That(ignis.transform.localScale.x, Is.EqualTo(2.25f).Within(0.01f));
            }
            finally
            {
                Object.DestroyImmediate(malGo);
                Object.DestroyImmediate(ignisGo);
            }
        }

        [Test]
        public void NetworkEnemyProxy_TracksBossAnimStateAndIgnisShieldAura()
        {
            var malGo = new GameObject("ProxyMalAnim");
            var ignisGo = new GameObject("ProxyIgnisShield");
            try
            {
                var mal = malGo.AddComponent<NetworkEnemyProxy>();
                mal.Initialize(new NetworkEnemyState
                {
                    EnemyId = 801,
                    ArchetypeByte = (byte)ZoneEnemyArchetype.WardenMalakor,
                    ZoneByte = (byte)ZoneId.ForgottenCrypt,
                    Position = Vector2.zero,
                    CurrentHp = 2800,
                    MaxHp = 2800,
                    AnimStateByte = 3
                });
                Assert.That(mal.AnimStateByte, Is.EqualTo(3));

                var ignis = ignisGo.AddComponent<NetworkEnemyProxy>();
                ignis.Initialize(new NetworkEnemyState
                {
                    EnemyId = 802,
                    ArchetypeByte = (byte)ZoneEnemyArchetype.IgnisVahl,
                    ZoneByte = (byte)ZoneId.ContestedFrontier,
                    Position = Vector2.zero,
                    CurrentHp = 7500,
                    MaxHp = 12000,
                    IsShieldActive = true,
                    AnimStateByte = 3
                });

                Assert.IsTrue(ignis.IsShieldActive);
                Assert.That(ignis.AnimStateByte, Is.EqualTo(3));
                Transform aura = ignis.transform.Find("EmberShieldAura");
                Assert.IsNotNull(aura);
                Assert.IsTrue(aura.gameObject.activeSelf);

                ignis.ApplySnapshot(new NetworkEnemyState
                {
                    EnemyId = 802,
                    ArchetypeByte = (byte)ZoneEnemyArchetype.IgnisVahl,
                    ZoneByte = (byte)ZoneId.ContestedFrontier,
                    Position = Vector2.zero,
                    CurrentHp = 7200,
                    MaxHp = 12000,
                    IsShieldActive = false,
                    AnimStateByte = 0
                });
                Assert.IsFalse(ignis.IsShieldActive);
                Assert.IsFalse(aura.gameObject.activeSelf);
            }
            finally
            {
                Object.DestroyImmediate(malGo);
                Object.DestroyImmediate(ignisGo);
            }
        }

        [Test]
        public void ApplyWorldFxBatch_RendersTypedProjectilesPillarsAndNonRebroadcastVfxEvents()
        {
            router.TravelToZone(ZoneId.ContestedFrontier);
            int rebroadcastCount = 0;
            System.Action<M2VfxKind, Vector2, Vector2, float> hook = (_, __, ___, ____) => rebroadcastCount++;
            M2VfxHelper.VfxPlayed += hook;
            try
            {
                syncController.ApplyWorldFxBatch(new NetworkWorldFxBatch
                {
                    ZoneByte = (byte)ZoneId.ContestedFrontier,
                    Projectiles = new[]
                    {
                        new NetworkEnemyProjectileState
                        {
                            ProjectileId = 901,
                            VisualKindByte = 1,
                            Position = new Vector2(5f, 2f),
                            Scale = 1f,
                            Color = new Color32(255, 255, 255, 255)
                        },
                        new NetworkEnemyProjectileState
                        {
                            ProjectileId = 902,
                            VisualKindByte = 2,
                            Position = new Vector2(8f, 3f),
                            Scale = 1.1f,
                            Color = new Color32(255, 140, 40, 255)
                        }
                    },
                    Pillars = new[]
                    {
                        new NetworkPillarState
                        {
                            PillarId = 41,
                            Position = new Vector2(12f, 0f),
                            CurrentHp = 400,
                            MaxHp = 400
                        }
                    },
                    VfxEvents = new[]
                    {
                        new NetworkVfxEvent
                        {
                            VfxKindByte = (byte)M2VfxKind.FlameBurst,
                            Position = new Vector2(10f, 1f),
                            Direction = Vector2.right,
                            Scale = 1.4f
                        }
                    }
                });

                GameObject arrowObj = GameObject.Find("NetEnemyProj_901");
                GameObject fireballObj = GameObject.Find("NetEnemyProj_902");
                Assert.IsNotNull(arrowObj);
                Assert.IsNotNull(fireballObj);
                Assert.IsNotNull(arrowObj.GetComponent<SpriteRenderer>());
                Assert.IsNotNull(fireballObj.GetComponent<SpriteRenderer>());
                Assert.That(syncController.ClientPillars.Count, Is.EqualTo(1));

                GameObject pillarObj = GameObject.Find("NetEmberPillar_41");
                Assert.IsNotNull(pillarObj);
                Assert.IsNotNull(pillarObj.transform.Find("EmberCrownFire"));
                Assert.That(rebroadcastCount, Is.EqualTo(0));
            }
            finally
            {
                M2VfxHelper.VfxPlayed -= hook;
                syncController.ApplyWorldFxBatch(new NetworkWorldFxBatch
                {
                    ZoneByte = (byte)ZoneId.ContestedFrontier
                });
            }
        }
    }
}
