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
        private Texture2D darkBarTex;
        private Texture2D fillGreenTex;
        private Texture2D fillGoldTex;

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

        private void UpdateRemoteVisuals()
        {
            ZoneId activeZone = zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders;
            var seen = new HashSet<ulong>();
            float dt = Mathf.Max(0.0001f, Time.deltaTime);

            for (int i = 0; i < spawnedAvatars.Count; i++)
            {
                NetworkPlayerAvatar av = spawnedAvatars[i];
                if (!av.IsRemoteProxy)
                    continue;

                ulong id = av.NetworkOwnerClientId;
                seen.Add(id);

                AllyRig rig = EnsureRigForAlly(id, av);
                bool show = worldVisible && av.CurrentZone == activeZone;
                rig.Renderer.enabled = show;
                if (rig.Animator != null)
                    rig.Animator.enabled = show && rig.Animator.runtimeAnimatorController != null;
                if (rig.Hitbox != null)
                    rig.Hitbox.SetActiveInWorld(show);

                if (!show)
                {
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
                rig.Renderer.sortingOrder = YSortRenderer2D.ComputeSortOrder(curPos.y, -0.35f);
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
                Animator = anim,
                Hitbox = hitbox,
                AppliedClass = (CharacterClassType)(-1)
            };
            allyRigs[clientId] = rig;
            return rig;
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

            for (int i = 0; i < spawnedAvatars.Count; i++)
            {
                NetworkPlayerAvatar av = spawnedAvatars[i];
                if (av == null || !av.IsRemoteProxy || av.CurrentZone != activeZone)
                    continue;

                Vector3 sp = cam.WorldToScreenPoint(av.transform.position + new Vector3(0f, 1.05f, 0f));
                if (sp.z <= 0f)
                    continue;

                float guiY = Screen.height - sp.y;
                float x = sp.x - 56f;
                Rect nameRect = new Rect(x, guiY - 22f, 112f, 16f);
                string deadTag = av.IsDead ? " [DEAD]" : string.Empty;
                GUI.Label(nameRect, $"{av.DisplayName} · Lv.{av.Level}{deadTag}", nameplateStyle);

                Rect barBg = new Rect(sp.x - 28f, guiY - 5f, 56f, 6f);
                GUI.DrawTexture(barBg, darkBarTex);
                float norm = av.MaxHP > 0 ? Mathf.Clamp01((float)av.CurrentHP / av.MaxHP) : 0f;
                GUI.DrawTexture(new Rect(barBg.x + 1f, barBg.y + 1f, (barBg.width - 2f) * norm, barBg.height - 2f), av.PvPEnabled ? fillGoldTex : fillGreenTex);
            }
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
                nameplateStyle.normal.textColor = new Color(0.92f, 0.96f, 1f, 1f);
            }
            if (darkBarTex == null) darkBarTex = MakeSolid(new Color(0.06f, 0.07f, 0.10f, 0.92f));
            if (fillGreenTex == null) fillGreenTex = MakeSolid(new Color(0.28f, 0.82f, 0.44f, 1f));
            if (fillGoldTex == null) fillGoldTex = MakeSolid(new Color(0.94f, 0.45f, 0.25f, 1f));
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
