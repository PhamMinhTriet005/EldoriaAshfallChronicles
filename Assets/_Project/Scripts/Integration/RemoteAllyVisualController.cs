using System;
using System.Collections.Generic;
using Eldoria.AI;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.Gameplay;
using Eldoria.Network;
using Eldoria.PhysicsSystems;
using UnityEngine;
#if ELDORIA_NGO
using Unity.Netcode;
#endif

namespace Eldoria.Integration
{
    /// <summary>
    /// Renders connected NGO teammates on the 2D Tilemap with 4-dir class Animator controllers,
    /// mirrors remote skill VFX / visual projectiles / dodge trails, attaches RemoteAllyHitboxProxy
    /// for M2 enemy targeting &amp; PvP, and keeps OptionalPartyManager (N/4) + DifficultyScaler in sync.
    /// </summary>
    public sealed class RemoteAllyVisualController : MonoBehaviour
    {
        public const byte DodgeSlotSentinel = 255;

        [SerializeField] private OptionalPartyManager partyManager;
        [SerializeField] private ZoneRouter zoneRouter;
        [SerializeField] private Sprite[] classIdleSprites;                   // [0]=AshWarden, [1]=FlameWeaver, [2]=Hellblade
        [SerializeField] private RuntimeAnimatorController[] classAnimators;  // [0]=AshWarden, [1]=FlameWeaver, [2]=Hellblade
        [SerializeField] private ClassDefinition[] classDefinitions;          // [0]=AshWarden, [1]=FlameWeaver, [2]=Hellblade
        [SerializeField] private SkillVfxSet[] classVfxSets;                  // [0]=AshWarden, [1]=FlameWeaver, [2]=Hellblade

        private sealed class AllyRig
        {
            public SpriteRenderer Renderer;
            public SpriteRenderer GreenGlowRenderer;
            public SpriteRenderer GroundRingRenderer;
            public Animator Animator;
            public RemoteAllyHitboxProxy Hitbox;
            public CharacterClassType AppliedClass;
            public bool HasMoveParams;
            public Vector3 LastPos;
            public bool HasLastPos;
            public Vector2 LastMoveDir = Vector2.down;
            public float AttackFlashTimer;
        }

        private static readonly int InputXHash = Animator.StringToHash("InputX");
        private static readonly int InputYHash = Animator.StringToHash("InputY");
        private static readonly int LastInputXHash = Animator.StringToHash("LastInputX");
        private static readonly int LastInputYHash = Animator.StringToHash("LastInputY");
        private static readonly int IsWalkingHash = Animator.StringToHash("isWalking");

        private readonly List<NetworkPlayerAvatar> spawnedAvatars = new List<NetworkPlayerAvatar>(8);
        private readonly List<PartyMemberInfo> desiredRoster = new List<PartyMemberInfo>(OptionalPartyManager.MaxPartySize);
        private readonly Dictionary<ulong, AllyRig> allyRigs = new Dictionary<ulong, AllyRig>();
        private readonly Dictionary<CharacterClassType, ClassDefinition> runtimeClassCache = new Dictionary<CharacterClassType, ClassDefinition>();
        private readonly List<ulong> staleClients = new List<ulong>();

        private SpriteRenderer localPlayerBodySprite;
        private Vector3 localPlayerPosition;
        private bool worldVisible = true;
        private bool wasNetworkPartySynced;
        private int lastScaledPlayerCount = -1;

        private GUIStyle nameplateStyle;
        private GUIStyle teammateNameplateStyle;
        private GUIStyle hostileNameplateStyle;
        private GUIStyle offscreenPillStyle;
        private Texture2D darkBarTex;
        private Texture2D fillGreenTex;
        private Texture2D fillNeutralBlueTex;
        private Texture2D fillGoldTex;
        private Texture2D emeraldBorderTex;
        private static Sprite radialGlowSprite;
        private static Sprite groundRingSprite;

        public IReadOnlyList<NetworkPlayerAvatar> SpawnedAvatars => spawnedAvatars;

        public void Configure(
            OptionalPartyManager party,
            ZoneRouter router,
            Sprite[] idleSprites,
            RuntimeAnimatorController[] animators = null,
            ClassDefinition[] definitions = null,
            SkillVfxSet[] vfxSets = null)
        {
            partyManager = party;
            zoneRouter = router;
            classIdleSprites = idleSprites;
            if (animators != null && animators.Length > 0)
                classAnimators = animators;
            if (definitions != null && definitions.Length > 0)
                classDefinitions = definitions;
            if (vfxSets != null && vfxSets.Length > 0)
                classVfxSets = vfxSets;

            runtimeClassCache.Clear();
        }

        public void UpdateContext(SpriteRenderer localBodySprite, Vector3 localPos, bool isWorldVisible)
        {
            localPlayerBodySprite = localBodySprite;
            localPlayerPosition = localPos;
            worldVisible = isWorldVisible;
        }

        private void OnEnable()
        {
            NetworkPlayerAvatar.NetworkSkillCastReceived += HandleRemoteSkillCast;
        }

        private void OnDisable()
        {
            NetworkPlayerAvatar.NetworkSkillCastReceived -= HandleRemoteSkillCast;
        }

        public static bool IsTeammateAvatar(NetworkPlayerAvatar remote, NetworkPlayerAvatar local)
        {
            if (remote == null || local == null || remote == local)
                return false;
            return local.PartyId != 0UL && remote.PartyId == local.PartyId;
        }

        public static bool IsHostilePvpAvatar(NetworkPlayerAvatar remote, NetworkPlayerAvatar local)
        {
            if (remote == null || local == null || remote == local)
                return false;
            if (IsTeammateAvatar(remote, local))
                return false;
            return local.PvPEnabled && remote.PvPEnabled && remote.Faction != local.Faction;
        }

        public void RefreshRemoteVisualsForTest(GameObject explicitLocalGo = null)
        {
            CollectSpawnedAvatarsForTest();
            NetworkPlayerAvatar local = explicitLocalGo != null ? explicitLocalGo.GetComponent<NetworkPlayerAvatar>() : null;
            UpdateRemoteVisuals(local, allowOfflineProxies: true);
        }

        public static void ConfigureAvatarForTest(
            GameObject avatarGo,
            string displayName,
            CharacterClassType classType,
            FactionType faction,
            ZoneId zone,
            ulong partyId,
            bool pvpEnabled)
        {
            if (avatarGo == null || !avatarGo.TryGetComponent<NetworkPlayerAvatar>(out var av))
                return;
            av.ApplyLocalSelection(displayName, classType, faction);
            av.SetZoneAndPvP(zone, pvpEnabled);
            av.SetPartyIdForTest(partyId);
        }

        public static bool IsTeammateAvatarGoForTest(GameObject remoteGo, GameObject localGo)
        {
            NetworkPlayerAvatar remote = remoteGo != null ? remoteGo.GetComponent<NetworkPlayerAvatar>() : null;
            NetworkPlayerAvatar local = localGo != null ? localGo.GetComponent<NetworkPlayerAvatar>() : null;
            return IsTeammateAvatar(remote, local);
        }

        public static ulong ResolveSpawnPartyIdForTest(
            bool isPlayerHostCoop,
            ulong existingPartyId,
            ulong hostClientId,
            int existingHostPartyCount) =>
            NetworkPlayerAvatar.ResolveSpawnPartyId(isPlayerHostCoop, existingPartyId, hostClientId, existingHostPartyCount);

        private void CollectSpawnedAvatarsForTest()
        {
            spawnedAvatars.Clear();
            NetworkPlayerAvatar[] all = FindObjectsByType<NetworkPlayerAvatar>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null)
                    spawnedAvatars.Add(all[i]);
            }
            spawnedAvatars.Sort((a, b) => a.NetworkOwnerClientId.CompareTo(b.NetworkOwnerClientId));
        }

        private void LateUpdate()
        {
            CollectSpawnedAvatars();
            SyncPartyAndScaling();
            UpdateRemoteVisuals();
        }

        private void CollectSpawnedAvatars()
        {
            spawnedAvatars.Clear();
            NetworkPlayerAvatar[] all = FindObjectsByType<NetworkPlayerAvatar>(FindObjectsInactive.Exclude);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].IsNetworkSpawned)
                    spawnedAvatars.Add(all[i]);
            }

            spawnedAvatars.Sort((a, b) => a.NetworkOwnerClientId.CompareTo(b.NetworkOwnerClientId));
        }

        private void SyncPartyAndScaling()
        {
            bool ngoListening = false;
            bool isDedicatedServer = false;
#if ELDORIA_NGO
            ngoListening = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            isDedicatedServer = ngoListening && NetworkManager.Singleton.IsServer && !NetworkManager.Singleton.IsClient;
#endif
            if (!ngoListening || (!isDedicatedServer && spawnedAvatars.Count < 2) || (isDedicatedServer && spawnedAvatars.Count == 0))
            {
                if (wasNetworkPartySynced)
                {
                    partyManager?.ClearParty();
                    ApplyPlayerCountScaling(1, 0);
                    wasNetworkPartySynced = false;
                }
                return;
            }

            // Players join Solo by default (PartyId == 0) and only share a party after accepting an explicit invite.
            SyncPartyRosterFromAvatars(partyManager, spawnedAvatars, NetworkPlayerAvatar.LocalInstance, desiredRoster);
            wasNetworkPartySynced = true;

            ZoneId activeZone = zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders;
            int sameZoneCount = 0;
            for (int i = 0; i < spawnedAvatars.Count; i++)
            {
                NetworkPlayerAvatar av = spawnedAvatars[i];
                if (av.CurrentZone != activeZone)
                    continue;
                sameZoneCount++;
            }

            // RemoteAllyHitboxProxy colliders live on PlayerLayer, so DifficultyScaler's 25m OverlapCircle
            // already counts nearby remote teammates accurately without SimulatedExtraOpenWorldPlayers.
            ApplyPlayerCountScaling(Mathf.Clamp(sameZoneCount, 1, 4), 0);
        }

        public static void SyncPartyRosterFromAvatars(
            OptionalPartyManager partyManager,
            IReadOnlyList<NetworkPlayerAvatar> avatars,
            NetworkPlayerAvatar localAvatar,
            List<PartyMemberInfo> scratchRoster = null)
        {
            if (partyManager == null)
                return;

            ulong localPartyId = localAvatar != null ? localAvatar.PartyId : 0UL;
            if (localPartyId == 0UL || avatars == null || avatars.Count < 2)
            {
                if (partyManager.Members.Count > 0)
                    partyManager.ClearParty();
                return;
            }

            List<PartyMemberInfo> roster = scratchRoster ?? new List<PartyMemberInfo>(OptionalPartyManager.MaxPartySize);
            roster.Clear();
            bool hasLeader = false;
            for (int i = 0; i < avatars.Count && roster.Count < OptionalPartyManager.MaxPartySize; i++)
            {
                NetworkPlayerAvatar av = avatars[i];
                if (av == null || av.PartyId != localPartyId)
                    continue;

                bool isLeader = av.NetworkOwnerClientId + 1UL == localPartyId;
                if (isLeader)
                    hasLeader = true;

                roster.Add(new PartyMemberInfo
                {
                    ClientId = av.NetworkOwnerClientId,
                    DisplayName = av.DisplayName,
                    ClassType = av.ClassType,
                    Faction = av.Faction,
                    CurrentHP = av.CurrentHP,
                    MaxHP = av.MaxHP,
                    IsLeader = isLeader,
                    Zone = av.CurrentZone
                });
            }

            if (roster.Count < 2)
            {
                if (partyManager.Members.Count > 0)
                    partyManager.ClearParty();
                return;
            }

            if (!hasLeader && roster.Count > 0)
            {
                PartyMemberInfo first = roster[0];
                first.IsLeader = true;
                roster[0] = first;
            }

            if (!RosterEquals(partyManager.Members, roster))
                partyManager.SyncRoster(roster);
        }

        public static void SetPartyIdOnAvatarGoForTest(GameObject avatarGo, ulong partyId)
        {
            if (avatarGo != null && avatarGo.TryGetComponent<NetworkPlayerAvatar>(out var av))
                av.SetPartyIdForTest(partyId);
        }

        public static void SyncPartyRosterFromAvatarGameObjectsForTest(
            OptionalPartyManager partyManager,
            GameObject[] avatarObjects,
            GameObject localAvatarGo)
        {
            var avatars = new List<NetworkPlayerAvatar>(avatarObjects != null ? avatarObjects.Length : 0);
            if (avatarObjects != null)
            {
                for (int i = 0; i < avatarObjects.Length; i++)
                {
                    if (avatarObjects[i] != null && avatarObjects[i].TryGetComponent<NetworkPlayerAvatar>(out var av))
                        avatars.Add(av);
                }
            }
            NetworkPlayerAvatar local = localAvatarGo != null ? localAvatarGo.GetComponent<NetworkPlayerAvatar>() : null;
            SyncPartyRosterFromAvatars(partyManager, avatars, local);
        }

        public void ApplyPlayerCountScalingForTest(int sameZoneCount, bool resetAsDisconnected = false)
        {
            if (resetAsDisconnected)
            {
                wasNetworkPartySynced = true;
                SyncPartyAndScaling();
                return;
            }
            wasNetworkPartySynced = true;
            ApplyPlayerCountScaling(Mathf.Clamp(sameZoneCount, 1, 4), 0);
        }

        private void ApplyPlayerCountScaling(int instanceCount, int nearbyRemoteCount)
        {
            DifficultyScaler scaler = DifficultyScaler.Active != null
                ? DifficultyScaler.Active
                : FindFirstObjectByType<DifficultyScaler>(FindObjectsInactive.Include);
            if (scaler == null)
                return;

            scaler.InstancePlayerCount = instanceCount;
            scaler.SimulatedExtraOpenWorldPlayers = nearbyRemoteCount;
            if (instanceCount != lastScaledPlayerCount)
            {
                lastScaledPlayerCount = instanceCount;
                EnemyBase[] enemies = FindObjectsByType<EnemyBase>(FindObjectsInactive.Exclude);
                for (int i = 0; i < enemies.Length; i++)
                    enemies[i]?.RefreshPlayerScalingNow();
            }
        }

        private void UpdateRemoteVisuals(NetworkPlayerAvatar explicitLocal = null, bool allowOfflineProxies = false)
        {
            ZoneId activeZone = zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders;
            NetworkPlayerAvatar localAvatar = ResolveLocalAvatar(explicitLocal);
            var seen = new HashSet<ulong>();
            float dt = Mathf.Max(0.0001f, Time.deltaTime);

            for (int i = 0; i < spawnedAvatars.Count; i++)
            {
                NetworkPlayerAvatar av = spawnedAvatars[i];
                bool isRemote = allowOfflineProxies ? (av != null && av != localAvatar) : (av != null && av.IsRemoteProxy);
                if (!isRemote)
                    continue;

                ulong id = av.NetworkOwnerClientId;
                if (allowOfflineProxies && seen.Contains(id))
                    id = 100000UL + (ulong)i;
                seen.Add(id);

                AllyRig rig = EnsureRigForAlly(id, av);
                bool show = worldVisible && av.CurrentZone == activeZone;
                bool isTeammate = IsTeammateAvatar(av, localAvatar);
                rig.Renderer.enabled = show;
                if (rig.Animator != null)
                    rig.Animator.enabled = show && rig.Animator.runtimeAnimatorController != null;
                if (rig.Hitbox != null)
                    rig.Hitbox.SetActiveInWorld(show);

                if (!show)
                {
                    if (rig.GreenGlowRenderer != null) rig.GreenGlowRenderer.enabled = false;
                    if (rig.GroundRingRenderer != null) rig.GroundRingRenderer.enabled = false;
                    rig.HasLastPos = false;
                    continue;
                }

                ApplyClassArtIfChanged(rig, av.ClassType);

                Vector3 curPos = av.transform.position;
                Vector2 move = Vector2.zero;
                if (rig.HasLastPos)
                {
                    Vector2 delta = curPos - rig.LastPos;
                    Vector2 vel = delta / dt;
                    if (vel.sqrMagnitude > 0.08f)
                        move = vel.normalized;
                }
                rig.LastPos = curPos;
                rig.HasLastPos = true;

                bool walking = move.sqrMagnitude > 0.01f;
                if (walking)
                    rig.LastMoveDir = move;
                else if (rig.AttackFlashTimer <= 0f)
                {
                    float fallbackX = av.FacingLeft ? -1f : 1f;
                    if (Mathf.Abs(rig.LastMoveDir.x) < 0.05f && Mathf.Abs(rig.LastMoveDir.y) < 0.05f)
                        rig.LastMoveDir = new Vector2(fallbackX, 0f);
                }

                if (rig.Animator != null && rig.Animator.runtimeAnimatorController != null && rig.HasMoveParams)
                {
                    rig.Renderer.flipX = false;
                    rig.Animator.SetBool(IsWalkingHash, walking);
                    rig.Animator.SetFloat(InputXHash, move.x);
                    rig.Animator.SetFloat(InputYHash, move.y);
                    rig.Animator.SetFloat(LastInputXHash, rig.LastMoveDir.x);
                    rig.Animator.SetFloat(LastInputYHash, rig.LastMoveDir.y);
                }
                else
                {
                    rig.Renderer.sprite = ResolveClassSprite(av.ClassType);
                    rig.Renderer.flipX = av.FacingLeft;
                }

                if (rig.AttackFlashTimer > 0f)
                {
                    rig.AttackFlashTimer -= Time.deltaTime;
                    rig.Renderer.color = rig.AttackFlashTimer > 0f
                        ? new Color(1f, 0.92f, 0.65f, 1f)
                        : (av.IsDead ? new Color(0.65f, 0.65f, 0.72f, 0.45f) : new Color(0.95f, 0.98f, 1f, 0.96f));
                }
                else
                {
                    rig.Renderer.color = av.IsDead
                        ? new Color(0.65f, 0.65f, 0.72f, 0.45f)
                        : new Color(0.95f, 0.98f, 1f, 0.96f);
                }

                if (localPlayerBodySprite != null)
                {
                    rig.Renderer.transform.localScale = localPlayerBodySprite.transform.lossyScale;
                }
                int allyLayerId = M2VisualHelper.EntitySortingLayerId;
                if (allyLayerId != 0) rig.Renderer.sortingLayerID = allyLayerId;
                int bodyOrder = YSortRenderer2D.ComputeSortOrder(curPos.y, -0.35f);
                rig.Renderer.sortingOrder = bodyOrder;

                UpdateTeammateHighlightVisuals(rig, isTeammate, av.IsDead, id, allyLayerId, bodyOrder);
            }

            staleClients.Clear();
            foreach (KeyValuePair<ulong, AllyRig> pair in allyRigs)
            {
                if (!seen.Contains(pair.Key) || pair.Value == null || pair.Value.Renderer == null)
                    staleClients.Add(pair.Key);
            }
            for (int i = 0; i < staleClients.Count; i++)
                allyRigs.Remove(staleClients[i]);

            if (allyRigs.Count > 0)
                Physics2D.SyncTransforms();
        }

        private NetworkPlayerAvatar ResolveLocalAvatar(NetworkPlayerAvatar explicitLocal)
        {
            if (explicitLocal != null)
                return explicitLocal;
            if (NetworkPlayerAvatar.LocalInstance != null)
                return NetworkPlayerAvatar.LocalInstance;
            for (int i = 0; i < spawnedAvatars.Count; i++)
            {
                NetworkPlayerAvatar av = spawnedAvatars[i];
                if (av != null && !av.IsRemoteProxy)
                    return av;
            }
            return null;
        }

        private static void UpdateTeammateHighlightVisuals(
            AllyRig rig,
            bool isTeammate,
            bool isDead,
            ulong clientId,
            int sortingLayerId,
            int bodySortOrder)
        {
            if (rig.GreenGlowRenderer != null)
            {
                rig.GreenGlowRenderer.enabled = isTeammate;
                if (isTeammate)
                {
                    if (sortingLayerId != 0) rig.GreenGlowRenderer.sortingLayerID = sortingLayerId;
                    rig.GreenGlowRenderer.sortingOrder = bodySortOrder - 1;
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3.2f + (clientId % 7UL));
                    rig.GreenGlowRenderer.color = isDead
                        ? new Color(0.20f, 0.85f, 0.48f, 0.16f)
                        : new Color(0.18f, 0.98f, 0.54f, Mathf.Lerp(0.28f, 0.44f, pulse));
                    rig.GreenGlowRenderer.transform.localScale = isDead
                        ? new Vector3(1.55f, 1.55f, 1f)
                        : Vector3.one * Mathf.Lerp(1.85f, 2.08f, pulse);
                }
            }

            if (rig.GroundRingRenderer != null)
            {
                rig.GroundRingRenderer.enabled = isTeammate;
                if (isTeammate)
                {
                    if (sortingLayerId != 0) rig.GroundRingRenderer.sortingLayerID = sortingLayerId;
                    rig.GroundRingRenderer.sortingOrder = bodySortOrder - 2;
                    float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3.2f + (clientId % 7UL));
                    rig.GroundRingRenderer.color = isDead
                        ? new Color(0.28f, 0.86f, 0.52f, 0.42f)
                        : new Color(0.32f, 1.00f, 0.60f, Mathf.Lerp(0.72f, 0.96f, pulse));
                    float ringScale = isDead ? 0.95f : Mathf.Lerp(0.96f, 1.05f, pulse);
                    rig.GroundRingRenderer.transform.localScale = new Vector3(1.25f * ringScale, 0.68f * ringScale, 1f);
                }
            }
        }

        private void HandleRemoteSkillCast(NetworkSkillCastEvent evt)
        {
            if (!worldVisible)
                return;

            ZoneId activeZone = zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders;
            if ((ZoneId)evt.ZoneByte != activeZone)
                return;

            NetworkPlayerAvatar casterAvatar = FindAvatarByClientId(evt.CasterClientId);
            if (casterAvatar == null || !casterAvatar.IsRemoteProxy || casterAvatar.CurrentZone != activeZone)
                return;

            Vector2 aim = evt.AimDirection.sqrMagnitude > 1e-6f ? evt.AimDirection.normalized : Vector2.right;
            if (allyRigs.TryGetValue(evt.CasterClientId, out AllyRig rig) && rig != null)
            {
                rig.LastMoveDir = aim;
                rig.AttackFlashTimer = 0.12f;
            }

            CharacterClassType classType = (CharacterClassType)Mathf.Clamp(evt.ClassByte, 0, (int)CharacterClassType.PyrePhantom);
            ClassDefinition classDef = ResolveRuntimeClassDefinition(classType);
            if (classDef == null)
                return;

            if (evt.SlotIndex == DodgeSlotSentinel)
            {
                SkillDefinition dashRef = classDef.GetSkill(SkillSlot.Skill1);
                if (dashRef != null && dashRef.CastVfx.IsValid)
                    SpriteVfx.Play(dashRef.CastVfx, evt.Origin, -aim);
                return;
            }

            if (evt.SlotIndex > (byte)SkillSlot.Hybrid)
                return;

            SkillDefinition skill = classDef.GetSkill((SkillSlot)evt.SlotIndex);
            if (skill == null)
                return;

            PlayRemoteSkillVisual(skill, casterAvatar.transform, evt.Origin, aim);
        }

        private static void PlayRemoteSkillVisual(SkillDefinition skill, Transform casterRoot, Vector2 origin, Vector2 aim)
        {
            Vector2 vfxPosition = origin + aim * 0.4f;
            LayerMask obstacleMask = PhysicsLayers.ObstacleMask;

            switch (skill.Delivery)
            {
                case SkillDelivery.MeleeCone:
                    vfxPosition = origin + aim * (skill.Radius * 0.6f);
                    SpriteVfx.Play(skill.CastVfx, vfxPosition, aim);
                    break;

                case SkillDelivery.CircleAoE:
                    Vector2 center = origin + aim * skill.ForwardOffset;
                    if (skill.ForwardOffset > 0f && !HitQuery2D.HasLineOfSight(origin, center, obstacleMask))
                    {
                        RaycastHit2D wall = Physics2D.Linecast(origin, center, obstacleMask.value);
                        if (wall.collider != null)
                            center = wall.point - aim * 0.05f;
                    }
                    SpriteVfx.Play(skill.CastVfx, center, aim);
                    break;

                case SkillDelivery.Projectile:
                    SpriteVfx.Play(skill.CastVfx, vfxPosition, aim);
                    SpawnVisualProjectiles(skill, casterRoot, origin, aim, obstacleMask);
                    break;

                case SkillDelivery.DashStrike:
                    SpriteVfx.Play(skill.CastVfx, origin, aim);
                    break;
            }
        }

        private static void SpawnVisualProjectiles(
            SkillDefinition skill, Transform casterRoot, Vector2 origin, Vector2 aim, LayerMask obstacleMask)
        {
            int count = Mathf.Max(1, skill.ProjectileCount);
            float startAngle = count > 1 ? -skill.SpreadAngle * 0.5f : 0f;
            float step = count > 1 ? skill.SpreadAngle / (count - 1) : 0f;
            Vector2 spawnPos = origin + aim * 0.4f;
            if (!HitQuery2D.HasLineOfSight(origin, spawnPos, obstacleMask))
                spawnPos = origin;

            // TargetMask = 0 ensures observer projectiles are purely visual and never double-deal damage.
            var visualRequest = new HitRequest
            {
                TargetMask = 0,
                ObstacleMask = obstacleMask,
                RequireLineOfSight = true,
                IgnoreRoot = casterRoot
            };

            for (int i = 0; i < count; i++)
            {
                Vector2 dir = Quaternion.Euler(0f, 0f, startAngle + step * i) * aim;
                Projectile2D projectile = Projectile2D.Spawn(skill.ProjectilePrefab, spawnPos, dir, skill.Projectile, visualRequest);
                if (projectile != null && skill.DetonateVfx.IsValid)
                {
                    VfxClip detonate = skill.DetonateVfx;
                    Action<Projectile2D> onDespawn = null;
                    onDespawn = p =>
                    {
                        if (p != null)
                            p.Despawned -= onDespawn;
                        if (p != null)
                            SpriteVfx.Play(detonate, p.Position, p.Velocity);
                    };
                    projectile.Despawned += onDespawn;
                }
            }
        }

        private AllyRig EnsureRigForAlly(ulong clientId, NetworkPlayerAvatar avatar)
        {
            if (allyRigs.TryGetValue(clientId, out AllyRig existing) && existing != null && existing.Renderer != null)
                return existing;

            Transform parent = avatar.transform;
            Transform existingChild = parent.Find("RemoteAllyVisual");
            GameObject visualGo = existingChild != null ? existingChild.gameObject : new GameObject("RemoteAllyVisual");
            visualGo.transform.SetParent(parent, false);
            visualGo.transform.localPosition = Vector3.zero;

            SpriteRenderer sr = visualGo.GetComponent<SpriteRenderer>();
            if (sr == null)
                sr = visualGo.AddComponent<SpriteRenderer>();
            sr.color = new Color(0.95f, 0.98f, 1f, 0.96f);
            M2VisualHelper.ApplySpriteSorting(sr, 0);

            EnsureTeammateOverlaySprites();

            Transform glowChild = parent.Find("AllyGreenGlow");
            GameObject glowGo = glowChild != null ? glowChild.gameObject : new GameObject("AllyGreenGlow");
            glowGo.transform.SetParent(parent, false);
            glowGo.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            glowGo.transform.localScale = new Vector3(1.95f, 1.95f, 1f);
            SpriteRenderer glowSr = glowGo.GetComponent<SpriteRenderer>();
            if (glowSr == null) glowSr = glowGo.AddComponent<SpriteRenderer>();
            glowSr.sprite = radialGlowSprite;
            glowSr.color = new Color(0.18f, 0.98f, 0.54f, 0.36f);
            M2VisualHelper.ApplySpriteSorting(glowSr, -1);
            glowSr.enabled = false;

            Transform ringChild = parent.Find("AllyGroundRing");
            GameObject ringGo = ringChild != null ? ringChild.gameObject : new GameObject("AllyGroundRing");
            ringGo.transform.SetParent(parent, false);
            ringGo.transform.localPosition = new Vector3(0f, -0.34f, 0f);
            ringGo.transform.localScale = new Vector3(1.25f, 0.68f, 1f);
            SpriteRenderer ringSr = ringGo.GetComponent<SpriteRenderer>();
            if (ringSr == null) ringSr = ringGo.AddComponent<SpriteRenderer>();
            ringSr.sprite = groundRingSprite;
            ringSr.color = new Color(0.32f, 1.00f, 0.60f, 0.84f);
            M2VisualHelper.ApplySpriteSorting(ringSr, -2);
            ringSr.enabled = false;

            Animator anim = visualGo.GetComponent<Animator>();
            if (anim == null)
                anim = visualGo.AddComponent<Animator>();

            Transform hitboxChild = parent.Find("RemoteAllyHitbox");
            GameObject hitboxGo = hitboxChild != null ? hitboxChild.gameObject : new GameObject("RemoteAllyHitbox");
            hitboxGo.transform.SetParent(parent, false);
            hitboxGo.transform.localPosition = Vector3.zero;
            RemoteAllyHitboxProxy hitbox = hitboxGo.GetComponent<RemoteAllyHitboxProxy>();
            if (hitbox == null)
                hitbox = hitboxGo.AddComponent<RemoteAllyHitboxProxy>();
            hitbox.Bind(avatar, sr);

            var rig = new AllyRig
            {
                Renderer = sr,
                GreenGlowRenderer = glowSr,
                GroundRingRenderer = ringSr,
                Animator = anim,
                Hitbox = hitbox,
                AppliedClass = (CharacterClassType)(-1)
            };
            allyRigs[clientId] = rig;
            return rig;
        }

        private static void EnsureTeammateOverlaySprites()
        {
            if (radialGlowSprite == null)
            {
                const int size = 64;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.filterMode = FilterMode.Bilinear;
                tex.wrapMode = TextureWrapMode.Clamp;
                float center = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - center) / center;
                        float dy = (y - center) / center;
                        float dist = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                        float alpha = Mathf.Pow(1f - dist, 2.2f);
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                    }
                }
                tex.Apply();
                radialGlowSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            }

            if (groundRingSprite == null)
            {
                const int size = 64;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                tex.filterMode = FilterMode.Bilinear;
                tex.wrapMode = TextureWrapMode.Clamp;
                float center = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = (x - center) / center;
                        float dy = (y - center) / center;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float ringBand = 1f - Mathf.Clamp01(Mathf.Abs(r - 0.78f) / 0.14f);
                        float innerSoft = r < 0.78f ? Mathf.Clamp01(r / 0.78f) * 0.14f : 0f;
                        float alpha = Mathf.Clamp01(Mathf.Pow(ringBand, 1.3f) + innerSoft);
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                    }
                }
                tex.Apply();
                groundRingSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            }
        }

        private void ApplyClassArtIfChanged(AllyRig rig, CharacterClassType classType)
        {
            if (rig.AppliedClass == classType)
                return;

            rig.AppliedClass = classType;
            RuntimeAnimatorController ctrl = ResolveClassAnimator(classType);
            if (rig.Animator != null && ctrl != null)
            {
                if (rig.Animator.runtimeAnimatorController != ctrl)
                    rig.Animator.runtimeAnimatorController = ctrl;
                rig.HasMoveParams = HasAnimatorParam(rig.Animator, IsWalkingHash);
            }
            else
            {
                rig.HasMoveParams = false;
            }

            Sprite idle = ResolveClassSprite(classType);
            if (idle != null && rig.Renderer != null)
                rig.Renderer.sprite = idle;
        }

        private static bool HasAnimatorParam(Animator anim, int hash)
        {
            if (anim == null || anim.runtimeAnimatorController == null)
                return false;
            AnimatorControllerParameter[] parameters = anim.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].nameHash == hash)
                    return true;
            }
            return false;
        }

        private ClassDefinition ResolveRuntimeClassDefinition(CharacterClassType classType)
        {
            if (runtimeClassCache.TryGetValue(classType, out ClassDefinition cached) && cached != null)
                return cached;

            ClassDefinition source = null;
            if (classDefinitions != null)
            {
                for (int i = 0; i < classDefinitions.Length; i++)
                {
                    if (classDefinitions[i] != null && classDefinitions[i].ClassType == classType)
                    {
                        source = classDefinitions[i];
                        break;
                    }
                }
            }

            ClassDefinition clone = source != null ? source.CloneForRuntime() : ClassDefinition.CreateDefault(classType);
            SkillVfxSet vfx = ResolveClassVfxSet(classType);
            if (vfx != null)
                vfx.ApplyTo(clone);

            runtimeClassCache[classType] = clone;
            return clone;
        }

        private SkillVfxSet ResolveClassVfxSet(CharacterClassType classType)
        {
            if (classVfxSets == null)
                return null;

            for (int i = 0; i < classVfxSets.Length; i++)
            {
                if (classVfxSets[i] != null && classVfxSets[i].ClassType == classType)
                    return classVfxSets[i];
            }
            return null;
        }

        private RuntimeAnimatorController ResolveClassAnimator(CharacterClassType classType)
        {
            if (classAnimators == null || classAnimators.Length == 0)
                return null;

            int idx = ClassToIndex(classType);
            return idx < classAnimators.Length ? classAnimators[idx] : null;
        }

        private Sprite ResolveClassSprite(CharacterClassType classType)
        {
            if (classIdleSprites == null || classIdleSprites.Length == 0)
                return null;

            int idx = ClassToIndex(classType);
            if (idx < classIdleSprites.Length && classIdleSprites[idx] != null)
                return classIdleSprites[idx];
            return classIdleSprites[0];
        }

        private static int ClassToIndex(CharacterClassType classType) => classType switch
        {
            CharacterClassType.FlameWeaver => 1,
            CharacterClassType.Hellblade => 2,
            _ => 0
        };

        public Transform FindAllyHitboxTransform(ulong clientId)
        {
            if (allyRigs.TryGetValue(clientId, out AllyRig rig) && rig != null && rig.Hitbox != null)
                return rig.Hitbox.Transform;

            NetworkPlayerAvatar av = FindAvatarByClientId(clientId);
            return av != null ? av.transform : null;
        }

        private NetworkPlayerAvatar FindAvatarByClientId(ulong clientId)
        {
            for (int i = 0; i < spawnedAvatars.Count; i++)
            {
                NetworkPlayerAvatar av = spawnedAvatars[i];
                if (av != null && av.NetworkOwnerClientId == clientId)
                    return av;
            }
            return null;
        }

        private static bool RosterEquals(IReadOnlyList<PartyMemberInfo> current, List<PartyMemberInfo> next)
        {
            if (current == null || current.Count != next.Count)
                return false;

            for (int i = 0; i < current.Count; i++)
            {
                PartyMemberInfo a = current[i];
                PartyMemberInfo b = next[i];
                if (a.ClientId != b.ClientId ||
                    a.CurrentHP != b.CurrentHP ||
                    a.MaxHP != b.MaxHP ||
                    a.ClassType != b.ClassType ||
                    a.Faction != b.Faction ||
                    a.IsLeader != b.IsLeader ||
                    a.Zone != b.Zone ||
                    !string.Equals(a.DisplayName, b.DisplayName, StringComparison.Ordinal))
                {
                    return false;
                }
            }
            return true;
        }

        private void OnGUI()
        {
            if (!worldVisible || spawnedAvatars.Count == 0)
                return;

            Camera cam = Camera.main;
            if (cam == null)
                return;

            EnsureGuiResources();
            ZoneId activeZone = zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders;
            NetworkPlayerAvatar localAvatar = ResolveLocalAvatar(null);

            for (int i = 0; i < spawnedAvatars.Count; i++)
            {
                NetworkPlayerAvatar av = spawnedAvatars[i];
                if (av == null || !av.IsRemoteProxy || av.CurrentZone != activeZone)
                    continue;

                bool isTeammate = IsTeammateAvatar(av, localAvatar);
                bool isHostile = IsHostilePvpAvatar(av, localAvatar);

                Vector3 sp = cam.WorldToScreenPoint(av.transform.position + new Vector3(0f, 1.05f, 0f));
                bool onScreen = sp.z > 0f && sp.x >= 0f && sp.x <= Screen.width && sp.y >= 0f && sp.y <= Screen.height;

                if (onScreen)
                {
                    float guiY = Screen.height - sp.y;
                    string prefix = isTeammate
                        ? (av.NetworkOwnerClientId + 1UL == av.PartyId ? "★ " : "♦ ")
                        : (isHostile ? "[PvP] " : string.Empty);
                    string deadTag = av.IsDead ? " [DEAD]" : string.Empty;
                    GUIStyle labelStyle = isTeammate ? teammateNameplateStyle : (isHostile ? hostileNameplateStyle : nameplateStyle);

                    if (isTeammate)
                        GUI.Label(new Rect(sp.x - 16f, guiY - 36f, 32f, 16f), "♦", teammateNameplateStyle);

                    Rect nameRect = new Rect(sp.x - 76f, guiY - 22f, 152f, 16f);
                    GUI.Label(nameRect, $"{prefix}{av.DisplayName} · Lv.{av.Level}{deadTag}", labelStyle);

                    Rect barBg = new Rect(sp.x - 30f, guiY - 5f, 60f, 7f);
                    if (isTeammate)
                        GUI.DrawTexture(new Rect(barBg.x - 1f, barBg.y - 1f, barBg.width + 2f, barBg.height + 2f), emeraldBorderTex);
                    GUI.DrawTexture(barBg, darkBarTex);
                    float norm = av.MaxHP > 0 ? Mathf.Clamp01((float)av.CurrentHP / av.MaxHP) : 0f;
                    Texture2D fill = isTeammate ? fillGreenTex : (isHostile ? fillGoldTex : fillNeutralBlueTex);
                    GUI.DrawTexture(new Rect(barBg.x + 1f, barBg.y + 1f, (barBg.width - 2f) * norm, barBg.height - 2f), fill);
                }
                else if (isTeammate)
                {
                    DrawOffscreenTeammatePointer(av, cam);
                }
            }
        }

        private void DrawOffscreenTeammatePointer(NetworkPlayerAvatar teammate, Camera cam)
        {
            Vector3 sp = cam.WorldToScreenPoint(teammate.transform.position);
            Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Vector2 rawGui = new Vector2(sp.x, Screen.height - sp.y);
            if (sp.z < 0f)
                rawGui = screenCenter - (rawGui - screenCenter);

            Vector2 dir = rawGui - screenCenter;
            if (dir.sqrMagnitude < 1e-4f)
                dir = Vector2.right;
            dir.Normalize();

            float maxX = Mathf.Max(40f, screenCenter.x - 86f);
            float maxY = Mathf.Max(40f, screenCenter.y - 54f);
            float scale = Mathf.Min(
                Mathf.Abs(dir.x) > 1e-4f ? maxX / Mathf.Abs(dir.x) : float.MaxValue,
                Mathf.Abs(dir.y) > 1e-4f ? maxY / Mathf.Abs(dir.y) : float.MaxValue);
            Vector2 edgePos = screenCenter + dir * scale;

            string arrow = ResolveCompassArrow(dir);
            int distMeters = Mathf.Max(1, Mathf.RoundToInt(Vector2.Distance(localPlayerPosition, teammate.transform.position)));
            string label = teammate.IsDead
                ? $"{arrow} {teammate.DisplayName} [DEAD] · {distMeters}m"
                : $"{arrow} {teammate.DisplayName} · {distMeters}m";

            const float pillW = 148f;
            const float pillH = 22f;
            float x = Mathf.Clamp(edgePos.x - pillW * 0.5f, 12f, Mathf.Max(12f, Screen.width - pillW - 12f));
            float y = Mathf.Clamp(edgePos.y - pillH * 0.5f, 48f, Mathf.Max(48f, Screen.height - pillH - 48f));
            Rect pill = new Rect(x, y, pillW, pillH);

            GUI.DrawTexture(pill, darkBarTex);
            GUI.DrawTexture(new Rect(pill.x, pill.y, pill.width, 1.5f), emeraldBorderTex);
            GUI.DrawTexture(new Rect(pill.x, pill.yMax - 1.5f, pill.width, 1.5f), emeraldBorderTex);
            GUI.DrawTexture(new Rect(pill.x, pill.y, 2.5f, pill.height), emeraldBorderTex);
            GUI.DrawTexture(new Rect(pill.xMax - 1.5f, pill.y, 1.5f, pill.height), emeraldBorderTex);
            GUI.Label(pill, label, offscreenPillStyle);
        }

        private static string ResolveCompassArrow(Vector2 guiDir)
        {
            // GUI Y grows downward: flip Y when measuring standard math angle
            float deg = Mathf.Atan2(-guiDir.y, guiDir.x) * Mathf.Rad2Deg;
            if (deg >= -22.5f && deg < 22.5f) return "▶";
            if (deg >= 22.5f && deg < 67.5f) return "◥";
            if (deg >= 67.5f && deg < 112.5f) return "▲";
            if (deg >= 112.5f && deg < 157.5f) return "◤";
            if (deg >= -67.5f && deg < -22.5f) return "◢";
            if (deg >= -112.5f && deg < -67.5f) return "▼";
            if (deg >= -157.5f && deg < -112.5f) return "◣";
            return "◀";
        }

        private void EnsureGuiResources()
        {
            if (nameplateStyle == null)
            {
                nameplateStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                nameplateStyle.normal.textColor = new Color(0.86f, 0.90f, 0.96f, 1f);
            }
            if (teammateNameplateStyle == null)
            {
                teammateNameplateStyle = new GUIStyle(nameplateStyle);
                teammateNameplateStyle.normal.textColor = new Color(0.41f, 1.00f, 0.62f, 1f);
            }
            if (hostileNameplateStyle == null)
            {
                hostileNameplateStyle = new GUIStyle(nameplateStyle);
                hostileNameplateStyle.normal.textColor = new Color(1.00f, 0.47f, 0.30f, 1f);
            }
            if (offscreenPillStyle == null)
            {
                offscreenPillStyle = new GUIStyle(nameplateStyle)
                {
                    fontSize = 10,
                    alignment = TextAnchor.MiddleCenter
                };
                offscreenPillStyle.normal.textColor = new Color(0.45f, 1.00f, 0.66f, 1f);
            }
            if (darkBarTex == null) darkBarTex = MakeSolid(new Color(0.06f, 0.08f, 0.11f, 0.92f));
            if (fillGreenTex == null) fillGreenTex = MakeSolid(new Color(0.22f, 0.92f, 0.52f, 1f));
            if (fillNeutralBlueTex == null) fillNeutralBlueTex = MakeSolid(new Color(0.40f, 0.70f, 0.85f, 1f));
            if (fillGoldTex == null) fillGoldTex = MakeSolid(new Color(0.94f, 0.45f, 0.25f, 1f));
            if (emeraldBorderTex == null) emeraldBorderTex = MakeSolid(new Color(0.22f, 0.96f, 0.56f, 0.95f));
        }

        private static Texture2D MakeSolid(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }
    }
}
