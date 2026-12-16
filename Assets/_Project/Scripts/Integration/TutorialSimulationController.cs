using System;
using System.Collections.Generic;
using Eldoria.AI;
using Eldoria.AI.Dungeon;
using Eldoria.Combat;
using Eldoria.Combat.Inventory;
using Eldoria.Combat.Loot;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.Gameplay.Sandbox;
using Eldoria.Network;
using Eldoria.PhysicsSystems;
using Eldoria.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Eldoria.Integration
{
    public enum TutorialStage
    {
        MoveAndAim = 0,
        PrimaryAttackAndEmber = 1,
        CoreAndActiveSkills = 2,
        DodgeRedTelegraph = 3,
        PotionAndEmberShrine = 4,
        LiveCombatAshHusks = 5,
        LootAndEquipGear = 6,
        ExtractionPortal = 7,
        Completed = 8
    }

    /// <summary>
    /// Interactive 8-stage playable Tutorial Simulation ("Proving Grounds of Ash"):
    /// teaches WASD/Aim, Primary/Ember, Core/Q/E skills, dodging Red Telegraphs, Potions &amp; Ember Shrine,
    /// live Ash Husk combat, Loot &amp; Equipping [G]/[I], and Portal extraction without touching real saves.
    /// </summary>
    public sealed class TutorialSimulationController : MonoBehaviour
    {
        public const int TotalStages = 8;

        private static readonly Color PanelBg = new Color(0.06f, 0.07f, 0.11f, 0.96f);
        private static readonly Color WellBg = new Color(0.04f, 0.05f, 0.08f, 0.94f);
        private static readonly Color GoldTrim = new Color(0.90f, 0.71f, 0.30f, 1f);
        private static readonly Color BronzeTrim = new Color(0.62f, 0.46f, 0.22f, 0.92f);
        private static readonly Color BtnPrimary = new Color(0.70f, 0.26f, 0.12f, 1f);
        private static readonly Color BtnSecondary = new Color(0.14f, 0.16f, 0.22f, 1f);
        private static readonly Color BtnGreen = new Color(0.16f, 0.42f, 0.26f, 1f);
        private static readonly Color TextLight = new Color(0.94f, 0.93f, 0.90f, 1f);
        private static readonly Color TextMuted = new Color(0.72f, 0.75f, 0.80f, 1f);

        [SerializeField] private ScreenFlowController screenFlow;
        [SerializeField] private M2DungeonBootstrap m2Bootstrap;
        [SerializeField] private M2MapModeController mapModeController;
        [SerializeField] private PlayerProgressSyncController progressSync;
        [SerializeField] private TutorialOverlayUI guideOverlay;
        [SerializeField] private InventoryBagOverlayUI bagOverlay;

        private PlayerCombatant combatant;
        private PlayerController controller;
        private SkillCaster caster;
        private PlayerInventory inventory;
        private PlayerWallet wallet;
        private PlayerProgression progression;

        private bool isRunning;
        private bool eventsBound;
        private TutorialStage currentStage = TutorialStage.MoveAndAim;

        // Stage runtime actors (all parented under actorsRoot for 1-call cleanup)
        private GameObject actorsRoot;
        private GameObject markerArrowGo;
        private GameObject waypointRingGo;
        private TrainingDummy activeDummy;
        private GroundTelegraph2D activeTelegraph;
        private EmberShrineCheckpoint activeShrine;
        private readonly List<EnemyBase> spawnedHusks = new List<EnemyBase>(4);
        private WorldLootDrop activeGearDrop;
        private WorldLootDrop activeShardDrop;
        private ItemInstance tutorialWeaponItem;
        private ItemInstance initialEquippedInSlot;
        private ExtractionPortal activePortal;

        // Stage progress tracking
        private int waypointSubStep;
        private Vector2 activeWaypointPos;
        private int primaryHits;
        private bool usedCoreSkill;
        private bool usedActiveSkill;
        private int telegraphsDodged;
        private bool telegraphInFlight;
        private bool dodgedDuringCurrentTelegraph;
        private float telegraphCooldownTimer;
        private bool drunkPotion;
        private bool shrineActivated;
        private int husksKilled;
        private bool weaponLooted;
        private bool weaponEquipped;

        // Runtime HUD elements
        private GameObject hudRoot;
        private GameObject directiveCard;
        private GameObject graduationModal;
        private Image progressFill;
        private Text stageTitleText;
        private Text instructionText;
        private Text checklistText;
        private Button skipButton;
        private readonly Button[] classButtons = new Button[3];
        private readonly Image[] classBtnBgs = new Image[3];
        private readonly Outline[] classBtnOutlines = new Outline[3];

        private static Sprite ringSprite;
        private static Sprite arrowSprite;
        private static Sprite whiteSprite;

        public bool IsRunning => isRunning;
        public TutorialStage CurrentStage => currentStage;
        public int CompletedStepCount => Mathf.Clamp((int)currentStage, 0, TotalStages);
        public bool IsBlockingInput =>
            (graduationModal != null && graduationModal.activeSelf) ||
            (guideOverlay != null && guideOverlay.IsOpen);

        public event Action<TutorialStage> StageChanged;

        public void Configure(
            ScreenFlowController flow,
            M2DungeonBootstrap bootstrap,
            M2MapModeController mapMode,
            PlayerProgressSyncController progress,
            TutorialOverlayUI guide,
            InventoryBagOverlayUI bag)
        {
            screenFlow = flow;
            m2Bootstrap = bootstrap;
            mapModeController = mapMode;
            progressSync = progress;
            guideOverlay = guide;
            bagOverlay = bag;
        }

        public void BeginSimulation()
        {
            ResolveDependencies();

            if (progressSync != null)
            {
                progressSync.SuppressPersistence = true;
                progressSync.ResetRestoreState();
            }

            if (m2Bootstrap != null && m2Bootstrap.PlayerCombatant != null)
                BindPlayer(m2Bootstrap.PlayerCombatant);

            if (mapModeController != null)
                mapModeController.SwitchToTutorialArena();

            ResetSandboxPlayerState(CharacterClassType.AshWarden);
            if (guideOverlay != null && guideOverlay.IsOpen)
                guideOverlay.Close();
            EnsureHudBuilt();
            SetHudVisible(true);
            if (graduationModal != null)
                graduationModal.SetActive(false);

            isRunning = true;
            EnterStage(TutorialStage.MoveAndAim);
            CombatEvents.RaiseStatusBanner("Welcome to the Proving Grounds! Follow each step to master Eldoria.");
        }

        public void RestartSimulation()
        {
            if (!isRunning && (screenFlow == null || !screenFlow.IsTutorialSimulationActive))
                return;

            BeginSimulation();
        }

        public void EndSimulation()
        {
            if (!isRunning && hudRoot == null && actorsRoot == null)
                return;

            isRunning = false;
            UnhookPlayerEvents();
            ClearStageActors();
            ResetTutorialInventoryAndWallet();

            if (progressSync != null)
            {
                progressSync.SuppressPersistence = false;
                progressSync.ResetRestoreState();
            }

            if (guideOverlay != null && guideOverlay.IsOpen)
                guideOverlay.Close();

            if (graduationModal != null)
                graduationModal.SetActive(false);
            SetHudVisible(false);
        }

        public void AdvanceStep()
        {
            if (!isRunning)
                return;

            if (currentStage >= TutorialStage.Completed)
                return;

            EnterStage(currentStage + 1);
        }

        public void SelectTutorialClass(CharacterClassType classType)
        {
            if (combatant == null)
                return;

            const int lvl = 15;
            combatant.ApplyClass(classType, lvl);
            if (currentStage == TutorialStage.CoreAndActiveSkills)
                combatant.AddEmber(60f);
            else if (currentStage == TutorialStage.PotionAndEmberShrine)
                PrepareDamagedStateForPotionLesson();

            RefreshClassButtonHighlights(classType);
            CombatEvents.RaiseStatusBanner($"Switched to {FormatClassLabel(classType)} (Lv.{lvl})!");
        }

        // Deterministic test hooks for EditMode verification
        public void BindPlayerForTest(PlayerCombatant pc)
        {
            BindPlayer(pc);
        }

        public void BeginStageMachineForTest(TutorialStage startStage = TutorialStage.MoveAndAim)
        {
            if (progressSync != null)
                progressSync.SuppressPersistence = true;
            if (combatant != null)
                combatant.ApplyClass(combatant.ClassType, 15);
            isRunning = true;
            EnterStage(startStage);
        }

        public void NotifyWaypointReachedForTest()
        {
            if (!isRunning || currentStage != TutorialStage.MoveAndAim) return;
            HandleWaypointReached();
        }

        public void NotifySkillHitForTest(SkillSlot slot) => HandleSkillHit(null, slot);
        public void NotifySkillReleasedForTest(SkillSlot slot) => HandleSkillReleased(slot);
        public void NotifyTelegraphDodgedForTest()
        {
            if (!isRunning || currentStage != TutorialStage.DodgeRedTelegraph) return;
            RecordTelegraphDodgeSuccess();
        }
        public void NotifyPotionDrunkForTest() => HandlePotionDrunk();
        public void NotifyShrineActivatedForTest()
        {
            if (!isRunning || currentStage != TutorialStage.PotionAndEmberShrine) return;
            shrineActivated = true;
            EvaluatePotionAndShrineStage();
        }
        public void NotifyEnemyKilledForTest() => HandleEnemyKilled(default);
        public void NotifyLootPickedUpForTest()
        {
            if (!isRunning || currentStage != TutorialStage.LootAndEquipGear) return;
            weaponLooted = true;
            EvaluateLootStage();
        }
        public void NotifyGearEquippedForTest()
        {
            if (!isRunning || currentStage != TutorialStage.LootAndEquipGear) return;
            weaponEquipped = true;
            EvaluateLootStage();
        }
        public void NotifyPortalActivatedForTest() => HandlePortalActivated();

        private void OnDisable()
        {
            UnhookPlayerEvents();
        }

        private void OnDestroy()
        {
            UnhookPlayerEvents();
            ClearStageActors();
        }

        private void Update()
        {
            if (!isRunning)
                return;

            if (actorsRoot != null && markerArrowGo != null)
            {
                Vector3 basePos = ResolveMarkerAnchorPosition();
                markerArrowGo.transform.position = basePos + new Vector3(0f, 1.35f + Mathf.Sin(Time.time * 4.5f) * 0.14f, 0f);
            }

            if (waypointRingGo != null)
            {
                float s = 2.4f + Mathf.Sin(Time.time * 4f) * 0.2f;
                waypointRingGo.transform.localScale = new Vector3(s, s, 1f);
            }

            switch (currentStage)
            {
                case TutorialStage.MoveAndAim:
                    TickMoveAndAim();
                    break;
                case TutorialStage.PrimaryAttackAndEmber:
                    TickDummyKeepAlive();
                    break;
                case TutorialStage.CoreAndActiveSkills:
                    TickDummyKeepAlive();
                    if (combatant != null && combatant.Ember < 40f)
                        combatant.AddEmber(25f * Time.deltaTime);
                    break;
                case TutorialStage.DodgeRedTelegraph:
                    TickDodgeTelegraphStage();
                    break;
                case TutorialStage.PotionAndEmberShrine:
                    if (!shrineActivated && activeShrine != null && activeShrine.IsActivated)
                    {
                        shrineActivated = true;
                        EvaluatePotionAndShrineStage();
                    }
                    break;
                case TutorialStage.LiveCombatAshHusks:
                    TickLiveCombatStage();
                    break;
                case TutorialStage.LootAndEquipGear:
                    TickLootAndEquipStage();
                    break;
            }
        }

        private void EnterStage(TutorialStage next)
        {
            ClearStageActors();
            currentStage = next;

            if (combatant != null && combatant.IsDead)
                combatant.Revive(1f);

            switch (next)
            {
                case TutorialStage.MoveAndAim:
                    waypointSubStep = 0;
                    SpawnWaypointAt(new Vector2(-4.5f, 0f));
                    break;

                case TutorialStage.PrimaryAttackAndEmber:
                    primaryHits = 0;
                    if (combatant != null)
                    {
                        combatant.Revive(1f);
                        combatant.TrySpendEmber(combatant.Ember);
                    }
                    SpawnTrainingDummyAt(new Vector2(0f, 3.0f));
                    break;

                case TutorialStage.CoreAndActiveSkills:
                    usedCoreSkill = false;
                    usedActiveSkill = false;
                    if (combatant != null && combatant.Ember < 50f)
                        combatant.AddEmber(50f);
                    caster?.ResetCooldowns();
                    SpawnTrainingDummyAt(new Vector2(0f, 3.0f));
                    break;

                case TutorialStage.DodgeRedTelegraph:
                    telegraphsDodged = 0;
                    telegraphInFlight = false;
                    dodgedDuringCurrentTelegraph = false;
                    telegraphCooldownTimer = 0.55f;
                    if (combatant != null)
                        combatant.Revive(1f);
                    break;

                case TutorialStage.PotionAndEmberShrine:
                    drunkPotion = false;
                    shrineActivated = false;
                    PrepareDamagedStateForPotionLesson();
                    SpawnShrineAt(new Vector2(0f, -3.5f));
                    break;

                case TutorialStage.LiveCombatAshHusks:
                    husksKilled = 0;
                    if (combatant != null)
                        combatant.Revive(1f);
                    SpawnTutorialHusks();
                    break;

                case TutorialStage.LootAndEquipGear:
                    weaponLooted = false;
                    weaponEquipped = false;
                    SpawnTutorialGearAndShards();
                    break;

                case TutorialStage.ExtractionPortal:
                    SpawnGraduationPortal();
                    break;

                case TutorialStage.Completed:
                    ShowGraduationModal();
                    break;
            }

            RefreshHudText();
            StageChanged?.Invoke(currentStage);
        }

        private void TickMoveAndAim()
        {
            if (combatant == null)
                return;

            if (Vector2.Distance(combatant.transform.position, activeWaypointPos) <= 1.45f)
                HandleWaypointReached();
        }

        private void HandleWaypointReached()
        {
            if (waypointSubStep == 0)
            {
                waypointSubStep = 1;
                SpawnWaypointAt(new Vector2(4.5f, 0f));
                M2VfxHelper.PlayGreenHeal(combatant != null ? (Vector2)combatant.transform.position : Vector2.zero, 1f);
                CombatEvents.RaiseStatusBanner("Waypoint 1 reached! Move to the Right Waypoint.");
                RefreshHudText();
            }
            else
            {
                M2VfxHelper.PlayGreenHeal(combatant != null ? (Vector2)combatant.transform.position : Vector2.zero, 1.2f);
                EnterStage(TutorialStage.PrimaryAttackAndEmber);
            }
        }

        private void TickDummyKeepAlive()
        {
            if (activeDummy != null && activeDummy.IsDead)
                activeDummy.ResetDummy();
        }

        private void TickDodgeTelegraphStage()
        {
            if (combatant == null)
                return;

            if (combatant.IsDead || combatant.CurrentHP < 35)
                combatant.Revive(0.8f);

            if (telegraphInFlight)
                return;

            telegraphCooldownTimer -= Time.deltaTime;
            if (telegraphCooldownTimer <= 0f)
                SpawnPracticeTelegraph();
        }

        private void SpawnPracticeTelegraph()
        {
            if (combatant == null)
                return;

            Vector2 center = combatant.transform.position;
            const float radius = 2.35f;
            const float fillDuration = 1.35f;

            telegraphInFlight = true;
            dodgedDuringCurrentTelegraph = false;
            CombatEvents.RaiseStatusBanner("Red Telegraph incoming! Press [Space] to Dodge clear!");

            activeTelegraph = GroundTelegraph2D.SpawnCircle(
                center,
                radius,
                fillDuration,
                GroundTelegraph2D.WarningRed,
                () =>
                {
                    telegraphInFlight = false;
                    activeTelegraph = null;
                    if (!isRunning || currentStage != TutorialStage.DodgeRedTelegraph)
                        return;

                    bool outside = combatant == null || Vector2.Distance(combatant.transform.position, center) > radius;
                    bool invuln = combatant != null && (combatant.IsInvulnerable || (controller != null && controller.IsDodging));
                    if (outside || invuln || dodgedDuringCurrentTelegraph)
                    {
                        M2VfxHelper.PlayFlameBurst(center, 1.1f);
                        RecordTelegraphDodgeSuccess();
                    }
                    else
                    {
                        M2VfxHelper.PlayExplosion(center, 1.2f);
                        ApplyGentlePracticeHit(20);
                        CombatEvents.RaiseStatusBanner("Hit by the blast! Press [Space] to dash outside the red ring.");
                        telegraphCooldownTimer = 1.0f;
                    }
                });
        }

        private void RecordTelegraphDodgeSuccess()
        {
            telegraphsDodged++;
            CombatEvents.RaiseStatusBanner($"Clean Dodge! ({telegraphsDodged}/2)");
            if (telegraphsDodged >= 2)
                EnterStage(TutorialStage.PotionAndEmberShrine);
            else
            {
                telegraphCooldownTimer = 0.85f;
                RefreshHudText();
            }
        }

        private void TickLiveCombatStage()
        {
            if (combatant != null && (combatant.IsDead || combatant.CurrentHP <= 25))
            {
                combatant.Revive(0.70f);
                CombatEvents.RaiseStatusBanner("Tutorial Safety Net: Watch out for Ash Husk death bursts!");
            }

            int deadCount = 0;
            for (int i = 0; i < spawnedHusks.Count; i++)
            {
                if (spawnedHusks[i] == null || spawnedHusks[i].IsDead)
                    deadCount++;
            }

            if (spawnedHusks.Count > 0 && deadCount > husksKilled)
            {
                husksKilled = deadCount;
                RefreshHudText();
            }

            if (husksKilled >= 2)
                EnterStage(TutorialStage.LootAndEquipGear);
        }

        private void TickLootAndEquipStage()
        {
            if (!weaponLooted)
            {
                if (activeGearDrop == null || activeGearDrop.IsConsumed || DoesInventoryContainTutorialWeapon())
                {
                    weaponLooted = true;
                    CombatEvents.RaiseStatusBanner("Weapon Looted! Press [I] to open Bag and Equip it.");
                    RefreshHudText();
                }
            }

            if (!weaponEquipped && DoesInventoryHaveTutorialWeaponEquipped())
            {
                weaponEquipped = true;
                EvaluateLootStage();
            }
        }

        private void HandleSkillHit(SkillDefinition skill, HitResult hit)
        {
            if (!isRunning || currentStage != TutorialStage.PrimaryAttackAndEmber)
                return;

            SkillSlot slot = skill != null ? skill.Slot : SkillSlot.Primary;
            if (slot != SkillSlot.Primary)
                return;

            primaryHits++;
            combatant?.AddEmber(12f);
            if (primaryHits >= 3)
                EnterStage(TutorialStage.CoreAndActiveSkills);
            else
                RefreshHudText();
        }

        private void HandleSkillHit(SkillDefinition skill, SkillSlot slotOverride)
        {
            if (!isRunning || currentStage != TutorialStage.PrimaryAttackAndEmber)
                return;

            if (slotOverride != SkillSlot.Primary)
                return;

            primaryHits++;
            combatant?.AddEmber(12f);
            if (primaryHits >= 3)
                EnterStage(TutorialStage.CoreAndActiveSkills);
            else
                RefreshHudText();
        }

        private void HandleSkillReleased(SkillDefinition skill)
        {
            if (skill == null) return;
            HandleSkillReleased(skill.Slot);
        }

        private void HandleSkillReleased(SkillSlot slot)
        {
            if (!isRunning || currentStage != TutorialStage.CoreAndActiveSkills)
                return;

            if (slot == SkillSlot.Core)
                usedCoreSkill = true;
            else if (slot == SkillSlot.Skill1 || slot == SkillSlot.Skill2 || slot == SkillSlot.Hybrid)
                usedActiveSkill = true;

            if (usedCoreSkill && usedActiveSkill)
                EnterStage(TutorialStage.DodgeRedTelegraph);
            else
                RefreshHudText();
        }

        private void HandlePlayerDodged()
        {
            if (!isRunning || currentStage != TutorialStage.DodgeRedTelegraph)
                return;

            if (telegraphInFlight)
                dodgedDuringCurrentTelegraph = true;
        }

        private void HandlePotionDrunk()
        {
            if (!isRunning || currentStage != TutorialStage.PotionAndEmberShrine)
                return;

            drunkPotion = true;
            EvaluatePotionAndShrineStage();
        }

        private void EvaluatePotionAndShrineStage()
        {
            if (drunkPotion && shrineActivated)
                EnterStage(TutorialStage.LiveCombatAshHusks);
            else
                RefreshHudText();
        }

        private void HandleEnemyKilled(EnemyKilledInfo _)
        {
            if (!isRunning || currentStage != TutorialStage.LiveCombatAshHusks)
                return;

            husksKilled++;
            if (husksKilled >= 2)
                EnterStage(TutorialStage.LootAndEquipGear);
            else
                RefreshHudText();
        }

        private void HandleInventoryChanged()
        {
            if (!isRunning || currentStage != TutorialStage.LootAndEquipGear)
                return;

            if (!weaponLooted && DoesInventoryContainTutorialWeapon())
                weaponLooted = true;

            if (DoesInventoryHaveTutorialWeaponEquipped())
                weaponEquipped = true;

            EvaluateLootStage();
        }

        private void EvaluateLootStage()
        {
            if (weaponLooted && weaponEquipped)
            {
                bagOverlay?.SetOpen(false);
                CombatEvents.RaiseStatusBanner("Gear Equipped! Walk to the Golden Portal and press [G]!");
                EnterStage(TutorialStage.ExtractionPortal);
            }
            else
            {
                RefreshHudText();
            }
        }

        private void HandlePortalActivated()
        {
            if (!isRunning || currentStage != TutorialStage.ExtractionPortal)
                return;

            if (combatant != null)
            {
                M2VfxHelper.PlayGreenHeal(combatant.transform.position, 1.5f);
                M2VfxHelper.PlayPriestAura(combatant.transform.position, 1.5f);
            }
            EnterStage(TutorialStage.Completed);
        }

        private void SpawnWaypointAt(Vector2 pos)
        {
            EnsureActorsRoot();
            activeWaypointPos = pos;

            if (waypointRingGo == null)
            {
                waypointRingGo = new GameObject("TutorialWaypointRing");
                waypointRingGo.transform.SetParent(actorsRoot.transform, false);
                var sr = waypointRingGo.AddComponent<SpriteRenderer>();
                sr.sprite = GetRingSprite();
                sr.color = new Color32(0x00, 0xD8, 0xFF, 0xD8);
                M2VisualHelper.ApplySpriteSorting(sr, 3);
            }
            waypointRingGo.transform.position = pos;
            waypointRingGo.transform.localScale = new Vector3(2.5f, 2.5f, 1f);
            EnsureTargetArrowAt(pos);
        }

        private void SpawnTrainingDummyAt(Vector2 pos)
        {
            EnsureActorsRoot();
            var go = new GameObject("TutorialTrainingDummy");
            go.transform.SetParent(actorsRoot.transform, false);
            go.transform.position = pos;

            var col = go.AddComponent<CircleCollider2D>();
            col.radius = 0.5f;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = ResolveDummySprite();
            sr.color = new Color(0.95f, 0.85f, 0.65f, 1f);
            M2VisualHelper.ApplySpriteSorting(sr, 6);

            go.AddComponent<KinematicMotor2D>();
            activeDummy = go.AddComponent<TrainingDummy>();
            activeDummy.Configure(2000, 15f, 100f);

            BuildDummyHealthBar(go.transform, activeDummy);
            EnsureTargetArrowAt(pos);
        }

        private void SpawnShrineAt(Vector2 pos)
        {
            EnsureActorsRoot();
            var shrineGo = new GameObject("TutorialEmberShrine");
            shrineGo.transform.SetParent(actorsRoot.transform, false);
            shrineGo.transform.position = pos;
            activeShrine = shrineGo.AddComponent<EmberShrineCheckpoint>();
            activeShrine.Configure(useStatue: false);
            EnsureTargetArrowAt(pos);
        }

        private void SpawnTutorialHusks()
        {
            EnsureActorsRoot();
            spawnedHusks.Clear();

            Vector2[] positions = { new Vector2(-4.0f, 3.0f), new Vector2(4.0f, 3.0f) };
            for (int i = 0; i < positions.Length; i++)
            {
                EnemyBase husk = ZoneEncounterController.CreateEnemy(ZoneEnemyArchetype.AshHusk, positions[i], 1);
                if (husk != null)
                {
                    husk.transform.SetParent(actorsRoot.transform, true);
                    spawnedHusks.Add(husk);
                }
            }
            EnsureTargetArrowAt(positions[0]);
        }

        private void SpawnTutorialGearAndShards()
        {
            EnsureActorsRoot();
            var gen = new LootGenerator(seed: 2026);
            tutorialWeaponItem = gen.GenerateByBaseId("cinderforged_greatsword", 3, ItemRarity.Rare, identifiedOverride: true);
            initialEquippedInSlot = inventory != null && tutorialWeaponItem != null
                ? inventory.Container.GetEquipped(tutorialWeaponItem.Slot)
                : null;

            Vector2 dropPos = new Vector2(0f, 1.5f);
            activeGearDrop = WorldLootDrop.SpawnGear(tutorialWeaponItem, dropPos);
            if (activeGearDrop != null)
            {
                activeGearDrop.SetLifetime(0f);
                activeGearDrop.transform.SetParent(actorsRoot.transform, true);
            }

            activeShardDrop = WorldLootDrop.SpawnCurrency(CurrencyType.AshShards, 50, new Vector2(1.1f, 1.5f));
            if (activeShardDrop != null)
            {
                activeShardDrop.SetLifetime(0f);
                activeShardDrop.transform.SetParent(actorsRoot.transform, true);
            }

            EnsureTargetArrowAt(dropPos);
        }

        private void SpawnGraduationPortal()
        {
            EnsureActorsRoot();
            Vector2 pos = new Vector2(0f, 4.5f);
            var portalGo = new GameObject("TutorialGraduationPortal");
            portalGo.transform.SetParent(actorsRoot.transform, false);
            portalGo.transform.position = pos;
            activePortal = portalGo.AddComponent<ExtractionPortal>();
            activePortal.Configure("[G] Complete Training & Graduate", openSummaryModal: false, overrideTint: new Color32(0xF4, 0xC4, 0x30, 0xFF));
            activePortal.Activated += HandlePortalActivated;

            if (M2VisualAssets.Active != null && M2VisualAssets.Active.HubBlueFlagFrames != null &&
                M2VisualAssets.Active.HubBlueFlagFrames.Length > 0)
            {
                float[] xs = { -1.35f, 1.35f };
                for (int i = 0; i < xs.Length; i++)
                {
                    var flagGo = new GameObject($"TutorialPortalFlag_{i}");
                    flagGo.transform.SetParent(actorsRoot.transform, false);
                    flagGo.transform.position = pos + new Vector2(xs[i], 0.1f);
                    var sr = flagGo.AddComponent<SpriteRenderer>();
                    sr.sprite = M2VisualAssets.Active.HubBlueFlagFrames[0];
                    M2VisualHelper.ApplySpriteSorting(sr, 5);
                    var anim = flagGo.AddComponent<M2SpriteAnimator2D>();
                    anim.Bind(sr);
                    anim.PlayLoop(M2VisualAssets.Active.HubBlueFlagFrames, 7f);
                }
            }

            EnsureTargetArrowAt(pos);
        }

        private void EnsureTargetArrowAt(Vector2 pos)
        {
            EnsureActorsRoot();
            if (markerArrowGo == null)
            {
                markerArrowGo = new GameObject("TutorialTargetArrow");
                markerArrowGo.transform.SetParent(actorsRoot.transform, false);
                var sr = markerArrowGo.AddComponent<SpriteRenderer>();
                sr.sprite = GetArrowSprite();
                sr.color = new Color32(0xF4, 0xC4, 0x30, 0xFF);
                M2VisualHelper.ApplySpriteSorting(sr, 25);
            }
            markerArrowGo.transform.position = pos + Vector2.up * 1.35f;
        }

        private Vector3 ResolveMarkerAnchorPosition()
        {
            switch (currentStage)
            {
                case TutorialStage.MoveAndAim:
                    return activeWaypointPos;
                case TutorialStage.PrimaryAttackAndEmber:
                case TutorialStage.CoreAndActiveSkills:
                    return activeDummy != null ? activeDummy.transform.position : new Vector3(0f, 3.0f, 0f);
                case TutorialStage.PotionAndEmberShrine:
                    return activeShrine != null ? activeShrine.transform.position : new Vector3(0f, -3.5f, 0f);
                case TutorialStage.LiveCombatAshHusks:
                    for (int i = 0; i < spawnedHusks.Count; i++)
                    {
                        if (spawnedHusks[i] != null && !spawnedHusks[i].IsDead)
                            return spawnedHusks[i].transform.position;
                    }
                    return new Vector3(0f, 3.0f, 0f);
                case TutorialStage.LootAndEquipGear:
                    return activeGearDrop != null ? activeGearDrop.transform.position : new Vector3(0f, 1.5f, 0f);
                case TutorialStage.ExtractionPortal:
                    return activePortal != null ? activePortal.transform.position : new Vector3(0f, 4.5f, 0f);
                default:
                    return Vector3.zero;
            }
        }

        private void PrepareDamagedStateForPotionLesson()
        {
            if (combatant == null) return;
            combatant.Revive(1f);
            if (combatant.PotionCharges <= 0)
                combatant.RefillPotion(PlayerCombatant.MaxPotionCharges);

            int targetHp = Mathf.Max(25, Mathf.RoundToInt(combatant.MaxHP * 0.52f));
            if (combatant.CurrentHP > targetHp)
            {
                int damageNeeded = combatant.CurrentHP - targetHp;
                combatant.ReceiveDamageServer(new DamagePayload
                {
                    AttackerLevel = 1,
                    WeaponDamage = damageNeeded,
                    SkillMultiplier = 1f,
                    Type = DamageType.TrueDamage,
                    HitOrigin = combatant.transform.position
                }, out _, out _);
            }
        }

        private void ApplyGentlePracticeHit(int amount)
        {
            if (combatant == null || combatant.IsDead) return;
            int clamped = Mathf.Min(amount, Mathf.Max(0, combatant.CurrentHP - 20));
            if (clamped <= 0) return;
            combatant.ReceiveDamageServer(new DamagePayload
            {
                AttackerLevel = 1,
                WeaponDamage = clamped,
                SkillMultiplier = 1f,
                Type = DamageType.TrueDamage,
                HitOrigin = combatant.transform.position
            }, out _, out _);
        }

        private bool DoesInventoryContainTutorialWeapon()
        {
            if (inventory == null || tutorialWeaponItem == null) return false;
            var bag = inventory.Container.Bag;
            for (int i = 0; i < bag.Count; i++)
            {
                if (bag[i] == tutorialWeaponItem) return true;
            }
            return DoesInventoryHaveTutorialWeaponEquipped();
        }

        private bool DoesInventoryHaveTutorialWeaponEquipped()
        {
            if (inventory == null || tutorialWeaponItem == null) return false;
            ItemInstance eq = inventory.Container.GetEquipped(tutorialWeaponItem.Slot);
            return eq != null && (eq == tutorialWeaponItem || eq != initialEquippedInSlot);
        }

        private void ResetSandboxPlayerState(CharacterClassType classType)
        {
            if (combatant == null) return;
            ResetTutorialInventoryAndWallet();
            combatant.ApplyClass(classType, 15);
            combatant.Revive(1f);
            combatant.RefillPotion(PlayerCombatant.MaxPotionCharges);
            caster?.ResetCooldowns();

            RefreshClassButtonHighlights(classType);
        }

        private void ResetTutorialInventoryAndWallet()
        {
            if (inventory != null)
                inventory.Container.ClearSeasonalGear();

            if (wallet != null)
            {
                if (wallet.AshShards > 0) wallet.TrySpend(CurrencyType.AshShards, wallet.AshShards);
                if (wallet.UnstableEmber > 0) wallet.TrySpend(CurrencyType.UnstableEmber, wallet.UnstableEmber);
            }

            bagOverlay?.SetOpen(false);
        }

        private void EnsureActorsRoot()
        {
            if (actorsRoot == null)
                actorsRoot = new GameObject("TutorialSim_Actors");
        }

        private void ClearStageActors()
        {
            if (activeTelegraph != null)
            {
                activeTelegraph.Cancel();
                activeTelegraph = null;
            }
            telegraphInFlight = false;

            if (activePortal != null)
                activePortal.Activated -= HandlePortalActivated;

            if (actorsRoot != null)
            {
                if (Application.isPlaying) Destroy(actorsRoot);
                else DestroyImmediate(actorsRoot);
                actorsRoot = null;
            }

            markerArrowGo = null;
            waypointRingGo = null;
            activeDummy = null;
            activeShrine = null;
            activeGearDrop = null;
            activeShardDrop = null;
            activePortal = null;
            spawnedHusks.Clear();
        }

        private void ResolveDependencies()
        {
            if (screenFlow == null)
                screenFlow = FindFirstObjectByType<ScreenFlowController>(FindObjectsInactive.Include);
            if (m2Bootstrap == null)
                m2Bootstrap = FindFirstObjectByType<M2DungeonBootstrap>(FindObjectsInactive.Include);
            if (mapModeController == null && m2Bootstrap != null)
                mapModeController = m2Bootstrap.GetComponent<M2MapModeController>();
            if (progressSync == null)
                progressSync = GetComponent<PlayerProgressSyncController>();
            if (guideOverlay == null)
                guideOverlay = FindFirstObjectByType<TutorialOverlayUI>(FindObjectsInactive.Include);
            if (bagOverlay == null)
                bagOverlay = GetComponent<InventoryBagOverlayUI>();
        }

        private void BindPlayer(PlayerCombatant pc)
        {
            if (pc == null) return;
            if (combatant == pc && eventsBound) return;

            UnhookPlayerEvents();
            combatant = pc;
            controller = pc.GetComponent<PlayerController>();
            caster = pc.GetComponent<SkillCaster>();
            inventory = pc.GetComponent<PlayerInventory>();
            wallet = pc.GetComponent<PlayerWallet>();
            progression = pc.GetComponent<PlayerProgression>();

            if (caster != null)
            {
                caster.SkillHit += HandleSkillHit;
                caster.SkillReleased += HandleSkillReleased;
            }
            if (controller != null)
                controller.Dodged += HandlePlayerDodged;
            if (combatant != null)
                combatant.PotionDrunk += HandlePotionDrunk;
            if (inventory != null)
                inventory.Changed += HandleInventoryChanged;
            CombatEvents.EnemyKilled += HandleEnemyKilled;
            eventsBound = true;
        }

        private void UnhookPlayerEvents()
        {
            if (!eventsBound) return;
            if (caster != null)
            {
                caster.SkillHit -= HandleSkillHit;
                caster.SkillReleased -= HandleSkillReleased;
            }
            if (controller != null)
                controller.Dodged -= HandlePlayerDodged;
            if (combatant != null)
                combatant.PotionDrunk -= HandlePotionDrunk;
            if (inventory != null)
                inventory.Changed -= HandleInventoryChanged;
            CombatEvents.EnemyKilled -= HandleEnemyKilled;
            eventsBound = false;
        }

        private void ShowGraduationModal()
        {
            if (graduationModal != null)
                graduationModal.SetActive(true);
            CombatEvents.RaiseStatusBanner("Training Complete! You are ready for Forgotten Crypt & Contested Frontier!");
        }

        private void SetHudVisible(bool visible)
        {
            if (hudRoot != null && hudRoot.activeSelf != visible)
                hudRoot.SetActive(visible);
        }

        private void EnsureHudBuilt()
        {
            if (hudRoot != null)
                return;

            GameObject canvasGo = GameObject.Find("M3_Canvas");
            if (canvasGo == null)
            {
                Canvas anyCanvas = FindFirstObjectByType<Canvas>(FindObjectsInactive.Include);
                if (anyCanvas != null) canvasGo = anyCanvas.gameObject;
            }
            if (canvasGo == null)
                return;

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", 14);
            Sprite solid = GetWhiteSprite();

            hudRoot = new GameObject("Overlay_TutorialSimHud", typeof(RectTransform));
            hudRoot.transform.SetParent(canvasGo.transform, false);
            var rootRt = hudRoot.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            // Top-center Directive Card below TopBar
            directiveCard = CreatePanel(hudRoot, "TutorialDirectiveCard", PanelBg, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -76f), new Vector2(740f, 174f));
            var cardRt = directiveCard.GetComponent<RectTransform>();
            cardRt.pivot = new Vector2(0.5f, 1f);
            AddOutline(directiveCard, GoldTrim, 1.6f);

            // Progress bar along top of card
            GameObject progBg = CreatePanel(directiveCard, "ProgressBg", WellBg, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(704f, 8f));
            progBg.GetComponent<RectTransform>().pivot = new Vector2(0.5f, 1f);
            var progFillGo = CreatePanel(progBg, "ProgressFill", GoldTrim, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(352f, 0f), new Vector2(704f, 8f));
            progressFill = progFillGo.GetComponent<Image>();
            progressFill.sprite = solid;
            progressFill.type = Image.Type.Filled;
            progressFill.fillMethod = Image.FillMethod.Horizontal;
            progressFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            progressFill.raycastTarget = false;

            stageTitleText = CreateText(directiveCard, "StageTitle", "STEP 1 / 8", 15, GoldTrim, font, FontStyle.Bold, new Vector2(0f, 52f), new Vector2(704f, 24f), TextAnchor.MiddleLeft);
            instructionText = CreateText(directiveCard, "Instruction", "", 13, TextLight, font, FontStyle.Normal, new Vector2(0f, 24f), new Vector2(704f, 34f), TextAnchor.MiddleLeft);
            checklistText = CreateText(directiveCard, "Checklist", "", 13, TextMuted, font, FontStyle.Bold, new Vector2(0f, -8f), new Vector2(704f, 24f), TextAnchor.MiddleLeft);
            checklistText.supportRichText = true;

            // Bottom row inside card: 3 Class Switchers + Skip / Guide / Restart / Exit
            CharacterClassType[] classes = { CharacterClassType.AshWarden, CharacterClassType.FlameWeaver, CharacterClassType.Hellblade };
            string[] classLabels = { "Ash-Warden", "Flame-Weaver", "Hellblade" };
            for (int i = 0; i < 3; i++)
            {
                CharacterClassType cls = classes[i];
                float cx = -298f + i * 96f;
                Button cBtn = CreateButton(directiveCard, $"Btn_TutClass_{cls}", classLabels[i], BtnSecondary, font, 11, new Vector2(cx, -54f), new Vector2(92f, 32f));
                classButtons[i] = cBtn;
                classBtnBgs[i] = cBtn.GetComponent<Image>();
                classBtnOutlines[i] = AddOutline(cBtn.gameObject, BronzeTrim, 1.1f);
                cBtn.onClick.AddListener(() => SelectTutorialClass(cls));
            }

            skipButton = CreateButton(directiveCard, "Btn_TutSkip", "Skip Step", BtnSecondary, font, 11, new Vector2(30f, -54f), new Vector2(92f, 32f));
            AddOutline(skipButton.gameObject, BronzeTrim, 1.1f);
            skipButton.onClick.AddListener(AdvanceStep);

            Button guideBtn = CreateButton(directiveCard, "Btn_TutGuide", "Guide", BtnSecondary, font, 11, new Vector2(126f, -54f), new Vector2(82f, 32f));
            AddOutline(guideBtn.gameObject, BronzeTrim, 1.1f);
            guideBtn.onClick.AddListener(() =>
            {
                if (guideOverlay == null)
                    guideOverlay = FindFirstObjectByType<TutorialOverlayUI>(FindObjectsInactive.Include);
                guideOverlay?.Open();
            });

            Button restartBtn = CreateButton(directiveCard, "Btn_TutRestart", "Restart", BtnSecondary, font, 11, new Vector2(214f, -54f), new Vector2(82f, 32f));
            AddOutline(restartBtn.gameObject, BronzeTrim, 1.1f);
            restartBtn.onClick.AddListener(RestartSimulation);

            Button exitBtn = CreateButton(directiveCard, "Btn_TutExit", "Exit", new Color(0.36f, 0.12f, 0.13f, 1f), font, 11, new Vector2(306f, -54f), new Vector2(88f, 32f));
            AddOutline(exitBtn.gameObject, new Color(0.76f, 0.30f, 0.30f, 0.95f), 1.2f);
            exitBtn.onClick.AddListener(() => screenFlow?.ExitTutorialSimulationClicked());

            // Graduation Modal
            graduationModal = CreatePanel(hudRoot, "Panel_TutorialComplete", new Color(0f, 0f, 0f, 0.78f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            GameObject modalCard = CreatePanel(graduationModal, "CompleteCard", PanelBg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(540f, 280f));
            AddOutline(modalCard, GoldTrim, 1.8f);

            CreateText(modalCard, "Title", "TRAINING COMPLETE!", 24, GoldTrim, font, FontStyle.Bold, new Vector2(0f, 88f), new Vector2(480f, 36f), TextAnchor.MiddleCenter);
            CreateText(
                modalCard,
                "Body",
                "You mastered movement, Ember & skills, dodging Red Telegraphs,\n" +
                "Potions & Shrines, live combat, gear equipping [I], and extraction!\n\n" +
                "Choose PLAY or OFFLINE & SELF-HOST (P2P / RELAY) from the Title screen to begin.",
                13,
                TextLight,
                font,
                FontStyle.Normal,
                new Vector2(0f, 8f),
                new Vector2(480f, 96f),
                TextAnchor.MiddleCenter);

            Button replayBtn = CreateButton(modalCard, "Btn_ReplayTutorial", "Replay Training", BtnSecondary, font, 13, new Vector2(-118f, -86f), new Vector2(204f, 44f));
            AddOutline(replayBtn.gameObject, BronzeTrim, 1.3f);
            replayBtn.onClick.AddListener(RestartSimulation);

            Button returnTitleBtn = CreateButton(modalCard, "Btn_ReturnToTitle", "Return to Title", BtnPrimary, font, 14, new Vector2(118f, -86f), new Vector2(204f, 44f));
            AddOutline(returnTitleBtn.gameObject, GoldTrim, 1.5f);
            returnTitleBtn.onClick.AddListener(() => screenFlow?.ExitTutorialSimulationClicked());

            graduationModal.SetActive(false);
            RefreshClassButtonHighlights(combatant != null ? combatant.ClassType : CharacterClassType.AshWarden);
        }

        private void RefreshClassButtonHighlights(CharacterClassType activeClass)
        {
            CharacterClassType[] classes = { CharacterClassType.AshWarden, CharacterClassType.FlameWeaver, CharacterClassType.Hellblade };
            for (int i = 0; i < classes.Length; i++)
            {
                bool active = classes[i] == activeClass;
                if (classBtnBgs[i] != null)
                    classBtnBgs[i].color = active ? new Color(0.20f, 0.16f, 0.10f, 1f) : BtnSecondary;
                if (classBtnOutlines[i] != null)
                {
                    classBtnOutlines[i].effectColor = active ? GoldTrim : BronzeTrim;
                    classBtnOutlines[i].effectDistance = active ? new Vector2(1.8f, -1.8f) : new Vector2(1.1f, -1.1f);
                }
            }
        }

        private void RefreshHudText()
        {
            if (hudRoot == null)
                return;

            float progress = Mathf.Clamp01((float)CompletedStepCount / TotalStages);
            if (progressFill != null)
                progressFill.fillAmount = progress;

            if (skipButton != null)
                skipButton.interactable = currentStage < TutorialStage.Completed;

            string title;
            string instr;
            string check;

            switch (currentStage)
            {
                case TutorialStage.MoveAndAim:
                    title = "STEP 1 / 8 — MOVEMENT & AIM";
                    instr = "Use [W A S D] to move into the glowing cyan Waypoints. Move your Mouse cursor to aim.";
                    check = $"{CheckMark(waypointSubStep >= 1)} Reach West Waypoint   {CheckMark(false)} Reach East Waypoint";
                    break;
                case TutorialStage.PrimaryAttackAndEmber:
                    title = "STEP 2 / 8 — PRIMARY ATTACK & EMBER";
                    instr = "Aim at the Training Dummy and press [Left Click (LMB)] 3 times to build Ember.";
                    check = $"{CheckMark(primaryHits >= 3)} Primary Hits on Dummy ({Mathf.Min(primaryHits, 3)} / 3)";
                    break;
                case TutorialStage.CoreAndActiveSkills:
                    title = "STEP 3 / 8 — CORE & ACTIVE SKILLS";
                    instr = "Spend Ember with [Right Click (RMB)] Core Skill, and cast [Q] or [E] (try [R] with Hellblade!).";
                    check = $"{CheckMark(usedCoreSkill)} Cast Core Skill [RMB]   {CheckMark(usedActiveSkill)} Cast Active Skill [Q / E / R]";
                    break;
                case TutorialStage.DodgeRedTelegraph:
                    title = "STEP 4 / 8 — DODGE RED TELEGRAPHS";
                    instr = "Watch the Warning Red circle fill beneath you — press [Space] to dash clear with i-frames!";
                    check = $"{CheckMark(telegraphsDodged >= 2)} Dodged Red Telegraphs ({Mathf.Min(telegraphsDodged, 2)} / 2)";
                    break;
                case TutorialStage.PotionAndEmberShrine:
                    title = "STEP 5 / 8 — HEALTH POTION & EMBER SHRINE";
                    instr = "Press [1] or [F] to drink a Health Potion, then walk to the South Ember Shrine and press [G].";
                    check = $"{CheckMark(drunkPotion)} Drink Potion [1 / F]   {CheckMark(shrineActivated)} Activate Ember Shrine [G]";
                    break;
                case TutorialStage.LiveCombatAshHusks:
                    title = "STEP 6 / 8 — LIVE COMBAT: ASH HUSKS";
                    instr = "Defeat both Ash Husks! Step away after they fall so their 0.6s ash burst doesn't hit you.";
                    check = $"{CheckMark(husksKilled >= 2)} Ash Husks Defeated ({Mathf.Min(husksKilled, 2)} / 2)";
                    break;
                case TutorialStage.LootAndEquipGear:
                    title = "STEP 7 / 8 — LOOT & EQUIP GEAR";
                    instr = "Walk to the Rare weapon drop, press [G] to pick it up, then press [I] to open Bag and Equip it.";
                    check = $"{CheckMark(weaponLooted)} Loot Rare Weapon [G]   {CheckMark(weaponEquipped)} Equip Weapon in Bag [I]";
                    break;
                case TutorialStage.ExtractionPortal:
                    title = "STEP 8 / 8 — EXTRACTION PORTAL";
                    instr = "Walk up to the Golden Extraction Portal in the north and press [G] to complete training!";
                    check = $"{CheckMark(false)} Enter Golden Portal [G]";
                    break;
                default:
                    title = "TRAINING COMPLETE (8 / 8)";
                    instr = "All combat, looting, and survival fundamentals mastered!";
                    check = "<color=#72F29B>[✓] Ready for Forgotten Crypt & Contested Frontier</color>";
                    break;
            }

            if (stageTitleText != null) stageTitleText.text = title;
            if (instructionText != null) instructionText.text = instr;
            if (checklistText != null) checklistText.text = check;
        }

        private static string CheckMark(bool done) => done ? "<color=#72F29B>[✓]</color>" : "<color=#F4C430>[ ]</color>";

        private static string FormatClassLabel(CharacterClassType cls) => cls switch
        {
            CharacterClassType.FlameWeaver => "Flame-Weaver",
            CharacterClassType.Hellblade => "Hellblade",
            _ => "Ash-Warden"
        };

        private static Sprite ResolveDummySprite()
        {
            if (M2VisualAssets.Active != null && M2VisualAssets.Active.EnemyWalkAnims != null)
            {
                for (int i = 0; i < M2VisualAssets.Active.EnemyWalkAnims.Length; i++)
                {
                    var anim = M2VisualAssets.Active.EnemyWalkAnims[i];
                    if (anim.ArchetypeIndex == (int)ZoneEnemyArchetype.IronBoundSentinel &&
                        anim.Walk.Down != null && anim.Walk.Down.Length > 0 && anim.Walk.Down[0] != null)
                    {
                        return anim.Walk.Down[0];
                    }
                }
            }
            return GetWhiteSprite();
        }

        private static void BuildDummyHealthBar(Transform parent, TrainingDummy dummy)
        {
            var barGo = new GameObject("DummyBar");
            barGo.transform.SetParent(parent, false);
            barGo.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            var bg = barGo.AddComponent<SpriteRenderer>();
            bg.sprite = GetWhiteSprite();
            bg.color = new Color(0.1f, 0.1f, 0.12f, 0.9f);
            barGo.transform.localScale = new Vector3(1.1f, 0.12f, 1f);
            M2VisualHelper.ApplySpriteSorting(bg, 20);

            var fillGo = new GameObject("DummyFill");
            fillGo.transform.SetParent(barGo.transform, false);
            var fillSr = fillGo.AddComponent<SpriteRenderer>();
            fillSr.sprite = GetWhiteSprite();
            fillSr.color = new Color32(0xD9, 0x1E, 0x36, 0xFF);
            fillGo.transform.localScale = new Vector3(0.95f, 0.72f, 1f);
            M2VisualHelper.ApplySpriteSorting(fillSr, 21);

            var tracker = barGo.AddComponent<DummyBarDriver>();
            tracker.Bind(dummy, fillGo.transform);
        }

        private sealed class DummyBarDriver : MonoBehaviour
        {
            private TrainingDummy dummy;
            private Transform fillTr;

            public void Bind(TrainingDummy d, Transform fill)
            {
                dummy = d;
                fillTr = fill;
            }

            private void LateUpdate()
            {
                if (dummy == null || fillTr == null) return;
                float r = dummy.MaxHP > 0 ? Mathf.Clamp01((float)dummy.CurrentHP / dummy.MaxHP) : 0f;
                fillTr.localScale = new Vector3(0.95f * r, 0.72f, 1f);
                fillTr.localPosition = new Vector3(-0.475f * (1f - r), 0f, 0f);
            }
        }

        private static GameObject CreatePanel(GameObject parent, string name, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent.transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            if (anchorMin == Vector2.zero && anchorMax == Vector2.one)
            {
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }
            var img = go.GetComponent<Image>();
            img.color = color;
            return go;
        }

        private static Text CreateText(GameObject parent, string name, string text, int size, Color color, Font font, FontStyle style, Vector2 pos, Vector2 box, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent.transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = pos;
            rt.sizeDelta = box;
            var t = go.GetComponent<Text>();
            t.text = text;
            t.font = font;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        private static Button CreateButton(GameObject parent, string name, string label, Color bg, Font font, int fontSize, Vector2 pos, Vector2 size)
        {
            var go = CreatePanel(parent, name, bg, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, size);
            var btn = go.AddComponent<Button>();
            CreateText(go, "Text", label, fontSize, TextLight, font, FontStyle.Bold, Vector2.zero, size - new Vector2(8f, 4f), TextAnchor.MiddleCenter);
            return btn;
        }

        private static Outline AddOutline(GameObject go, Color color, float thickness)
        {
            var o = go.AddComponent<Outline>();
            o.effectColor = color;
            o.effectDistance = new Vector2(thickness, -thickness);
            return o;
        }

        private static Sprite GetWhiteSprite()
        {
            if (whiteSprite != null) return whiteSprite;
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color[16];
            for (int i = 0; i < px.Length; i++) px[i] = Color.white;
            tex.SetPixels(px);
            tex.Apply();
            whiteSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            return whiteSprite;
        }

        private static Sprite GetRingSprite()
        {
            if (ringSprite != null) return ringSprite;
            const int size = 48;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f - half) / half;
                float dy = (y + 0.5f - half) / half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d > 1f) tex.SetPixel(x, y, Color.clear);
                else if (d >= 0.80f) tex.SetPixel(x, y, Color.white);
                else tex.SetPixel(x, y, new Color(1f, 1f, 1f, 0.22f));
            }
            tex.Apply();
            ringSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            return ringSprite;
        }

        private static Sprite GetArrowSprite()
        {
            if (arrowSprite != null) return arrowSprite;
            const int w = 16;
            const int h = 16;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool stem = y >= 7 && x >= 6 && x <= 9;
                bool head = y < 7 && Mathf.Abs(x - 7.5f) <= y;
                tex.SetPixel(x, y, (stem || head) ? Color.white : Color.clear);
            }
            tex.Apply();
            arrowSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 16f);
            return arrowSprite;
        }
    }
}
