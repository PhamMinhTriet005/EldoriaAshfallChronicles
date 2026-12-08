using System;
using System.Collections.Generic;
using Eldoria.AI;
using Eldoria.Combat;
using Eldoria.Core;
using Eldoria.Network;
using UnityEngine;
#if ELDORIA_NGO
using Unity.Netcode;
#endif

namespace Eldoria.Integration
{
    /// <summary>
    /// Renders connected NGO teammates on the 2D Tilemap with matching class sprites and overhead
    /// name/HP plates, while keeping OptionalPartyManager (N/4) and Eq. 3.6 DifficultyScaler in sync.
    /// </summary>
    public sealed class RemoteAllyVisualController : MonoBehaviour
    {
        [SerializeField] private OptionalPartyManager partyManager;
        [SerializeField] private ZoneRouter zoneRouter;
        [SerializeField] private Sprite[] classIdleSprites; // [0]=AshWarden, [1]=FlameWeaver, [2]=Hellblade

        private readonly List<NetworkPlayerAvatar> spawnedAvatars = new List<NetworkPlayerAvatar>(8);
        private readonly List<PartyMemberInfo> desiredRoster = new List<PartyMemberInfo>(OptionalPartyManager.MaxPartySize);
        private readonly Dictionary<ulong, SpriteRenderer> allyRenderers = new Dictionary<ulong, SpriteRenderer>();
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

        public void Configure(OptionalPartyManager party, ZoneRouter router, Sprite[] idleSprites)
        {
            partyManager = party;
            zoneRouter = router;
            classIdleSprites = idleSprites;
        }

        public void UpdateContext(SpriteRenderer localBodySprite, Vector3 localPos, bool isWorldVisible)
        {
            localPlayerBodySprite = localBodySprite;
            localPlayerPosition = localPos;
            worldVisible = isWorldVisible;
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
#if ELDORIA_NGO
            ngoListening = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
#endif
            if (!ngoListening || spawnedAvatars.Count < 2)
            {
                if (wasNetworkPartySynced && partyManager != null)
                {
                    partyManager.ClearParty();
                    wasNetworkPartySynced = false;
                }

                if (wasNetworkPartySynced && DifficultyScaler.Active != null)
                {
                    ApplyPlayerCountScaling(1, 0);
                    wasNetworkPartySynced = false;
                }
                return;
            }

            if (partyManager != null)
            {
                desiredRoster.Clear();
                for (int i = 0; i < spawnedAvatars.Count && desiredRoster.Count < OptionalPartyManager.MaxPartySize; i++)
                {
                    NetworkPlayerAvatar av = spawnedAvatars[i];
                    desiredRoster.Add(new PartyMemberInfo
                    {
                        ClientId = av.NetworkOwnerClientId,
                        DisplayName = av.DisplayName,
                        ClassType = av.ClassType,
                        Faction = av.Faction,
                        CurrentHP = av.CurrentHP,
                        MaxHP = av.MaxHP,
                        IsLeader = i == 0,
                        Zone = av.CurrentZone
                    });
                }

                if (!RosterEquals(partyManager.Members, desiredRoster))
                    partyManager.SyncRoster(desiredRoster);
                wasNetworkPartySynced = true;
            }

            ZoneId activeZone = zoneRouter != null ? zoneRouter.CurrentZone : ZoneId.SanctuaryOfCinders;
            int sameZoneCount = 0;
            int nearbyRemoteCount = 0;
            for (int i = 0; i < spawnedAvatars.Count; i++)
            {
                NetworkPlayerAvatar av = spawnedAvatars[i];
                if (av.CurrentZone != activeZone)
                    continue;
                sameZoneCount++;
                if (av.IsRemoteProxy && Vector2.Distance(localPlayerPosition, av.transform.position) <= DifficultyScaler.OpenWorldProximityRadius)
                    nearbyRemoteCount++;
            }

            ApplyPlayerCountScaling(Mathf.Clamp(sameZoneCount, 1, 4), Mathf.Clamp(nearbyRemoteCount, 0, 3));
        }

        private void ApplyPlayerCountScaling(int instanceCount, int nearbyRemoteCount)
        {
            if (DifficultyScaler.Active == null)
                return;

            DifficultyScaler.Active.InstancePlayerCount = instanceCount;
            DifficultyScaler.Active.SimulatedExtraOpenWorldPlayers = nearbyRemoteCount;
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
            HashSet<ulong> seen = new HashSet<ulong>();

            for (int i = 0; i < spawnedAvatars.Count; i++)
            {
                NetworkPlayerAvatar av = spawnedAvatars[i];
                if (!av.IsRemoteProxy)
                    continue;

                ulong id = av.NetworkOwnerClientId;
                seen.Add(id);

                SpriteRenderer sr = EnsureRendererForAlly(id, av.transform);
                bool show = worldVisible && av.CurrentZone == activeZone;
                sr.enabled = show;
                if (!show)
                    continue;

                sr.sprite = ResolveClassSprite(av.ClassType);
                sr.flipX = av.FacingLeft;

                if (localPlayerBodySprite != null)
                {
                    sr.sortingLayerID = localPlayerBodySprite.sortingLayerID;
                    sr.sortingOrder = localPlayerBodySprite.sortingOrder;
                    sr.transform.localScale = localPlayerBodySprite.transform.lossyScale;
                }
            }

            staleClients.Clear();
            foreach (KeyValuePair<ulong, SpriteRenderer> pair in allyRenderers)
            {
                if (!seen.Contains(pair.Key) || pair.Value == null)
                    staleClients.Add(pair.Key);
            }
            for (int i = 0; i < staleClients.Count; i++)
                allyRenderers.Remove(staleClients[i]);
        }

        private SpriteRenderer EnsureRendererForAlly(ulong clientId, Transform parent)
        {
            if (allyRenderers.TryGetValue(clientId, out SpriteRenderer existing) && existing != null)
                return existing;

            Transform existingChild = parent.Find("RemoteAllyVisual");
            GameObject visualGo = existingChild != null ? existingChild.gameObject : new GameObject("RemoteAllyVisual");
            visualGo.transform.SetParent(parent, false);
            visualGo.transform.localPosition = Vector3.zero;
            SpriteRenderer sr = visualGo.GetComponent<SpriteRenderer>();
            if (sr == null)
                sr = visualGo.AddComponent<SpriteRenderer>();
            sr.color = new Color(0.95f, 0.98f, 1f, 0.96f);
            allyRenderers[clientId] = sr;
            return sr;
        }

        private Sprite ResolveClassSprite(CharacterClassType classType)
        {
            if (classIdleSprites == null || classIdleSprites.Length == 0)
                return null;

            int idx = classType switch
            {
                CharacterClassType.FlameWeaver => 1,
                CharacterClassType.Hellblade => 2,
                _ => 0
            };
            if (idx < classIdleSprites.Length && classIdleSprites[idx] != null)
                return classIdleSprites[idx];
            return classIdleSprites[0];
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
                GUI.Label(nameRect, $"{av.DisplayName} · Lv.{av.Level}", nameplateStyle);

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
