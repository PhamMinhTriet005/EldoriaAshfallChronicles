using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using UnityEngine;
#if ELDORIA_NGO
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
#endif
#if ELDORIA_UGS_MULTIPLAYER
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
#endif

namespace Eldoria.Network
{
    /// <summary>
    /// Manages co-op multiplayer sessions via Unity Relay (Multiplayer Services SDK 6-char JoinCode)
    /// with automatic LAN/IP fallback and Offline Sandbox support.
    /// </summary>
    public sealed class NetworkSessionController : MonoBehaviour, INetworkSessionService
    {
        public const ushort DefaultPort = 7777;
        public const string DefaultAddress = "127.0.0.1";
        public const string OfficialDedicatedAddress = "54.251.70.63";
        public const ushort OfficialDedicatedPort = 7777;
        public const int MaxRelayPlayers = 4;
        private const string LastServerIpPrefKey = "Eldoria_LastServerIp";
        private const string CustomServerIpPrefKey = "Eldoria_CustomServerIp";
        private const string CustomServerPortPrefKey = "Eldoria_CustomServerPort";

        [SerializeField] private string currentAddress = DefaultAddress;
        [SerializeField] private ushort currentPort = DefaultPort;
        [SerializeField] private string officialDedicatedAddress = OfficialDedicatedAddress;
        [SerializeField] private ushort officialDedicatedPort = OfficialDedicatedPort;
        [SerializeField] private bool forceDedicatedServerScene;
        [SerializeField] private GameObject serverWorldRelayPrefab;

        private bool isOfflineSandbox;
        private bool isUsingRelay;
        private bool allowOfflineOpenMap;
        private bool isBusy;
        private string activeJoinCode = string.Empty;
        private string cachedLanIp = string.Empty;
        private string authenticatedUsername = string.Empty;
        private string authenticatedPlayerId = string.Empty;

#if ELDORIA_UGS_MULTIPLAYER
        private ISession activeSession;
        private Task servicesInitTask;
#endif

        public event Action<string> SessionStateChanged;
        public event Action AccountAuthChanged;

        public bool IsOfflineSandbox => isOfflineSandbox;
        public bool IsUsingRelay => isUsingRelay;
        public bool AllowOfflineOpenMap => allowOfflineOpenMap;
        public bool IsBusy => isBusy;
        public string ActiveJoinCode => activeJoinCode;
        public string CurrentAddress => currentAddress;
        public ushort CurrentPort => currentPort;
        public string AuthenticatedUsername => authenticatedUsername;
        public string AuthenticatedPlayerId => ResolveAuthenticatedPlayerId();
        public bool IsAccountSignedIn => ResolveIsAccountSignedIn();
        public bool IsOnlineSessionActive => IsConnected && !isOfflineSandbox;
        public bool IsP2POrRelaySession => IsOnlineSessionActive && !IsConnectedToOfficialDedicatedServer;
        public string OfficialServerAddress => string.IsNullOrWhiteSpace(officialDedicatedAddress) ? OfficialDedicatedAddress : officialDedicatedAddress.Trim();
        public ushort OfficialServerPort => officialDedicatedPort == 0 ? OfficialDedicatedPort : officialDedicatedPort;
        public bool ForceDedicatedServerScene => forceDedicatedServerScene;
        public bool IsConnectedToOfficialDedicatedServer =>
            IsOnlineSessionActive
            && !IsServer
            && !isUsingRelay
            && string.Equals(currentAddress, OfficialServerAddress, StringComparison.OrdinalIgnoreCase)
            && currentPort == OfficialServerPort;
        public bool IsConnectedToCustomDedicatedServer =>
            IsOnlineSessionActive
            && !IsServer
            && !isUsingRelay
            && !IsConnectedToOfficialDedicatedServer;
        public static string SavedLastServerAddress => PlayerPrefs.GetString(LastServerIpPrefKey, string.Empty);
        public static string SavedCustomServerIp => PlayerPrefs.GetString(CustomServerIpPrefKey, DefaultAddress);
        public static ushort SavedCustomServerPort => (ushort)Mathf.Clamp(PlayerPrefs.GetInt(CustomServerPortPrefKey, DefaultPort), 1, 65535);

        public static bool IsDedicatedServerEnvironment
        {
            get
            {
                ParseDedicatedServerArgs(Environment.GetCommandLineArgs(), out bool serverMode, out _, out _);
                return serverMode;
            }
        }

        public bool IsDedicatedServerMode => forceDedicatedServerScene || IsDedicatedServerEnvironment;

        public bool IsDedicatedServerRunning
        {
            get
            {
#if ELDORIA_NGO
                NetworkManager nm = NetworkManager.Singleton;
                return nm != null && nm.IsListening && nm.IsServer && !nm.IsClient;
#else
                return false;
#endif
            }
        }

        public ushort DedicatedServerPort
        {
            get
            {
                ParseDedicatedServerArgs(Environment.GetCommandLineArgs(), out _, out ushort port, out _);
                return port;
            }
        }

        public ZoneId DedicatedServerZone
        {
            get
            {
                ParseDedicatedServerArgs(Environment.GetCommandLineArgs(), out _, out _, out ZoneId zone, out _);
                return zone;
            }
        }

        public bool HasExplicitDedicatedZoneArg
        {
            get
            {
                ParseDedicatedServerArgs(Environment.GetCommandLineArgs(), out _, out _, out _, out bool explicitZone);
                return explicitZone;
            }
        }

        public void ConfigureServerRelayPrefab(GameObject prefab)
        {
            serverWorldRelayPrefab = prefab;
        }

        public void ConfigureDedicatedServerScene(
            bool forceDedicated,
            string officialAddress = OfficialDedicatedAddress,
            ushort officialPort = OfficialDedicatedPort)
        {
            forceDedicatedServerScene = forceDedicated;
            officialDedicatedAddress = string.IsNullOrWhiteSpace(officialAddress) ? OfficialDedicatedAddress : officialAddress.Trim();
            officialDedicatedPort = officialPort == 0 ? OfficialDedicatedPort : officialPort;
        }

        public bool ConnectToOfficialDedicatedServer()
        {
            string host = OfficialServerAddress;
            ushort port = OfficialServerPort;
            bool ok = StartClient(host, port);
            if (ok)
                SessionStateChanged?.Invoke($"Connecting to Official Server ({host}:{port})...");
            return ok;
        }

        public bool ConnectToCustomDedicatedServer(string rawAddress, ushort port = DefaultPort)
        {
            if (string.IsNullOrWhiteSpace(rawAddress))
                return false;

            string host = rawAddress.Trim();
            ushort resolvedPort = port == 0 ? DefaultPort : port;

            int colon = host.IndexOf(':');
            if (colon > 0 && host.IndexOf(':', colon + 1) < 0 && !host.StartsWith("[", StringComparison.Ordinal))
            {
                string portPart = host.Substring(colon + 1).Trim();
                host = host.Substring(0, colon).Trim();
                if (ushort.TryParse(portPart, out ushort parsed) && parsed > 0)
                    resolvedPort = parsed;
            }

            if (string.IsNullOrWhiteSpace(host))
                return false;

            PlayerPrefs.SetString(CustomServerIpPrefKey, host);
            PlayerPrefs.SetInt(CustomServerPortPrefKey, resolvedPort);
            PlayerPrefs.Save();

            bool ok = StartClient(host, resolvedPort);
            if (ok)
                SessionStateChanged?.Invoke($"Connecting to Custom Server ({host}:{resolvedPort})...");
            return ok;
        }

        public static void ParseDedicatedServerArgs(
            string[] args,
            out bool dedicatedMode,
            out ushort port,
            out ZoneId initialZone)
        {
            ParseDedicatedServerArgs(args, out dedicatedMode, out port, out initialZone, out _);
        }

        public static void ParseDedicatedServerArgs(
            string[] args,
            out bool dedicatedMode,
            out ushort port,
            out ZoneId initialZone,
            out bool hasExplicitZoneArg)
        {
#if UNITY_SERVER && !UNITY_EDITOR
            dedicatedMode = true;
#else
            dedicatedMode = false;
#endif
            port = DefaultPort;
            initialZone = ZoneId.SanctuaryOfCinders;
            hasExplicitZoneArg = false;

            if (args == null)
                return;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.IsNullOrWhiteSpace(arg))
                    continue;

                if (string.Equals(arg, "--server", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "-server", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(arg, "--dedicated", StringComparison.OrdinalIgnoreCase))
                {
                    dedicatedMode = true;
                }
                else if (arg.StartsWith("--port=", StringComparison.OrdinalIgnoreCase) &&
                         ushort.TryParse(arg.Substring(7), out ushort inlinePort) && inlinePort > 0)
                {
                    port = inlinePort;
                }
                else if (string.Equals(arg, "--port", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length &&
                         ushort.TryParse(args[i + 1], out ushort nextPort) && nextPort > 0)
                {
                    port = nextPort;
                    i++;
                }
                else if (arg.StartsWith("--zone=", StringComparison.OrdinalIgnoreCase))
                {
                    initialZone = ParseZoneArg(arg.Substring(7), initialZone);
                    hasExplicitZoneArg = true;
                }
                else if (string.Equals(arg, "--zone", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    initialZone = ParseZoneArg(args[i + 1], initialZone);
                    hasExplicitZoneArg = true;
                    i++;
                }
            }
        }

        private static ZoneId ParseZoneArg(string raw, ZoneId fallback)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return fallback;

            string key = raw.Trim().ToLowerInvariant();
            return key switch
            {
                "crypt" or "forgottencrypt" or "dungeon" => ZoneId.ForgottenCrypt,
                "sanctuary" or "hub" or "sanctuaryofcinders" => ZoneId.SanctuaryOfCinders,
                "frontier" or "contestedfrontier" or "openmap" => ZoneId.ContestedFrontier,
                "stormveil" or "stormveilsanctum" or "sanctum" => ZoneId.StormveilSanctum,
                _ => fallback
            };
        }

        public static void SaveLastJoinedAddress(string rawInput)
        {
            if (string.IsNullOrWhiteSpace(rawInput) || !IsLikelyIpAddress(rawInput))
                return;

            PlayerPrefs.SetString(LastServerIpPrefKey, rawInput.Trim());
            PlayerPrefs.Save();
        }

        public void SetAllowOfflineOpenMap(bool allow)
        {
            allowOfflineOpenMap = allow;
        }

        public static bool IsOnlineOpenWorldZone(ZoneId zone)
        {
            return zone == ZoneId.ContestedFrontier || zone == ZoneId.StormveilSanctum;
        }

        public static bool CanEnterZoneForMode(ZoneId zone, bool isOnlineSessionActive, bool allowOfflineOpenMap)
        {
            return !IsOnlineOpenWorldZone(zone) || isOnlineSessionActive || allowOfflineOpenMap;
        }

        public static bool CanEnterZoneForMode(ZoneId zone, bool isOnlineSessionActive)
        {
            return CanEnterZoneForMode(zone, isOnlineSessionActive, allowOfflineOpenMap: false);
        }

        public bool CanEnterZone(ZoneId zone)
        {
            return CanEnterZoneForMode(zone, IsOnlineSessionActive, allowOfflineOpenMap);
        }

        public string ActiveRoomCode
        {
            get
            {
                if (isUsingRelay && !string.IsNullOrEmpty(activeJoinCode))
                    return activeJoinCode;
                if (string.IsNullOrEmpty(cachedLanIp))
                    cachedLanIp = GetLocalLanIPv4();
                return cachedLanIp;
            }
        }

        public bool IsConnected
        {
            get
            {
                if (isOfflineSandbox) return true;
#if ELDORIA_NGO
                return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
#else
                return false;
#endif
            }
        }

        public bool IsServer
        {
            get
            {
                if (isOfflineSandbox) return true;
#if ELDORIA_NGO
                return NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
#else
                return false;
#endif
            }
        }

        public bool IsClient
        {
            get
            {
                if (isOfflineSandbox) return true;
#if ELDORIA_NGO
                return NetworkManager.Singleton != null && NetworkManager.Singleton.IsClient;
#else
                return false;
#endif
            }
        }

        public ulong LocalClientId => CoreInterfaceBridge.GetLocalClientIdOrDefault();

        public int ConnectedClientCount
        {
            get
            {
#if ELDORIA_NGO
                if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                    return NetworkManager.Singleton.ConnectedClientsIds.Count;
#endif
                return IsConnected ? 1 : 0;
            }
        }

        private void OnEnable()
        {
#if ELDORIA_NGO
            HookNetworkManagerCallbacks();
#endif
        }

        private void OnDisable()
        {
#if ELDORIA_NGO
            UnhookNetworkManagerCallbacks();
#endif
        }

        private void OnDestroy()
        {
            CleanupRelaySessionFireAndForget();
        }

        public static bool ValidateAccountCredentials(string username, string password, out string errorMessage)
        {
            string u = username != null ? username.Trim() : string.Empty;
            if (u.Length < 3 || u.Length > 20)
            {
                errorMessage = "Username must be 3-20 characters.";
                return false;
            }

            for (int i = 0; i < u.Length; i++)
            {
                char c = u[i];
                bool valid = char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_' || c == '@';
                if (!valid)
                {
                    errorMessage = "Username can only contain letters, digits, ., -, _, or @.";
                    return false;
                }
            }

            string p = password ?? string.Empty;
            if (p.Length < 8 || p.Length > 30)
            {
                errorMessage = "Password must be 8-30 characters (Unity requirement).";
                return false;
            }

            bool hasUpper = false, hasLower = false, hasDigit = false, hasSymbol = false;
            for (int i = 0; i < p.Length; i++)
            {
                char c = p[i];
                if (char.IsUpper(c)) hasUpper = true;
                else if (char.IsLower(c)) hasLower = true;
                else if (char.IsDigit(c)) hasDigit = true;
                else hasSymbol = true;
            }

            if (!hasUpper || !hasLower || !hasDigit || !hasSymbol)
            {
                errorMessage = "Password requires uppercase, lowercase, number, and symbol.";
                return false;
            }

            errorMessage = string.Empty;
            return true;
        }

        private const string RememberLoginPrefKey = "Eldoria_RememberLogin";
        private const string RememberUsernamePrefKey = "Eldoria_RememberUsername";

        public static string SavedUsername => PlayerPrefs.GetString(RememberUsernamePrefKey, string.Empty);
        public static bool HasRememberedLogin => PlayerPrefs.GetInt(RememberLoginPrefKey, 0) == 1 && !string.IsNullOrEmpty(SavedUsername);

        private static void SaveRememberedAccount(string cleanUser)
        {
            PlayerPrefs.SetInt(RememberLoginPrefKey, 1);
            PlayerPrefs.SetString(RememberUsernamePrefKey, cleanUser ?? string.Empty);
            PlayerPrefs.Save();
        }

        private static void ClearRememberedAccountFlag()
        {
            PlayerPrefs.SetInt(RememberLoginPrefKey, 0);
            PlayerPrefs.Save();
        }

        public async Task<bool> TryAutoSignInRememberedAccountAsync()
        {
            if (isBusy || !HasRememberedLogin)
                return false;

            string rememberedUser = SavedUsername;
#if ELDORIA_UGS_MULTIPLAYER
            isBusy = true;
            try
            {
                SessionStateChanged?.Invoke($"Restoring session for {rememberedUser}...");
                await EnsureServicesInitializedOnlyAsync();

                if (!AuthenticationService.Instance.IsSignedIn && !AuthenticationService.Instance.SessionTokenExists)
                {
                    ClearRememberedAccountFlag();
                    SessionStateChanged?.Invoke("Please sign in.");
                    return false;
                }

                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();

                authenticatedUsername = rememberedUser;
                authenticatedPlayerId = AuthenticationService.Instance.PlayerId;
                SessionStateChanged?.Invoke($"Signed in as {authenticatedUsername}");
                AccountAuthChanged?.Invoke();
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NetworkSessionController] Auto sign-in failed ({ex.Message})");
                ClearRememberedAccountFlag();
                SessionStateChanged?.Invoke("Saved session expired — please sign in.");
                return false;
            }
            finally
            {
                isBusy = false;
            }
#else
            await Task.CompletedTask;
            authenticatedUsername = rememberedUser;
            authenticatedPlayerId = "local_" + rememberedUser.ToLowerInvariant();
            SessionStateChanged?.Invoke($"Signed in offline as {rememberedUser}");
            AccountAuthChanged?.Invoke();
            return true;
#endif
        }

        public async Task<(bool success, string message)> SignInWithAccountAsync(string username, string password)
        {
            if (isBusy)
                return (false, "Another request is in progress.");

            if (!ValidateAccountCredentials(username, password, out string validationError))
            {
                SessionStateChanged?.Invoke(validationError);
                return (false, validationError);
            }

            string cleanUser = username.Trim();
#if ELDORIA_UGS_MULTIPLAYER
            isBusy = true;
            try
            {
                SessionStateChanged?.Invoke("Signing in to Unity Account...");
                await EnsureServicesInitializedOnlyAsync();

                if (AuthenticationService.Instance.IsSignedIn)
                    AuthenticationService.Instance.SignOut(clearCredentials: true);

                await AuthenticationService.Instance.SignInWithUsernamePasswordAsync(cleanUser, password);
                authenticatedUsername = cleanUser;
                authenticatedPlayerId = AuthenticationService.Instance.PlayerId;
                SaveRememberedAccount(cleanUser);
                SessionStateChanged?.Invoke($"Signed in as {cleanUser}");
                AccountAuthChanged?.Invoke();
                return (true, $"Signed in as {cleanUser}");
            }
            catch (Exception ex)
            {
                string friendly = FormatUnityAuthError(ex, isRegister: false);
                SessionStateChanged?.Invoke(friendly);
                return (false, friendly);
            }
            finally
            {
                isBusy = false;
            }
#else
            await Task.CompletedTask;
            authenticatedUsername = cleanUser;
            authenticatedPlayerId = "local_" + cleanUser.ToLowerInvariant();
            SaveRememberedAccount(cleanUser);
            SessionStateChanged?.Invoke($"Signed in offline as {cleanUser}");
            AccountAuthChanged?.Invoke();
            return (true, $"Signed in offline as {cleanUser}");
#endif
        }

        public async Task<(bool success, string message)> RegisterWithAccountAsync(string username, string password)
        {
            if (isBusy)
                return (false, "Another request is in progress.");

            if (!ValidateAccountCredentials(username, password, out string validationError))
            {
                SessionStateChanged?.Invoke(validationError);
                return (false, validationError);
            }

            string cleanUser = username.Trim();
#if ELDORIA_UGS_MULTIPLAYER
            isBusy = true;
            try
            {
                SessionStateChanged?.Invoke("Creating Unity Account...");
                await EnsureServicesInitializedOnlyAsync();

                if (AuthenticationService.Instance.IsSignedIn)
                    AuthenticationService.Instance.SignOut(clearCredentials: true);

                await AuthenticationService.Instance.SignUpWithUsernamePasswordAsync(cleanUser, password);
                authenticatedUsername = cleanUser;
                authenticatedPlayerId = AuthenticationService.Instance.PlayerId;
                SaveRememberedAccount(cleanUser);
                SessionStateChanged?.Invoke($"Account created: {cleanUser}");
                AccountAuthChanged?.Invoke();
                return (true, $"Account created: {cleanUser}");
            }
            catch (Exception ex)
            {
                string friendly = FormatUnityAuthError(ex, isRegister: true);
                SessionStateChanged?.Invoke(friendly);
                return (false, friendly);
            }
            finally
            {
                isBusy = false;
            }
#else
            await Task.CompletedTask;
            authenticatedUsername = cleanUser;
            authenticatedPlayerId = "local_" + cleanUser.ToLowerInvariant();
            SaveRememberedAccount(cleanUser);
            SessionStateChanged?.Invoke($"Registered offline as {cleanUser}");
            AccountAuthChanged?.Invoke();
            return (true, $"Registered offline as {cleanUser}");
#endif
        }

        public void SignOutAccount()
        {
            ClearRememberedAccountFlag();
            allowOfflineOpenMap = false;
            Shutdown();
            authenticatedUsername = string.Empty;
            authenticatedPlayerId = string.Empty;
#if ELDORIA_UGS_MULTIPLAYER
            try
            {
                if (UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn)
                    AuthenticationService.Instance.SignOut(clearCredentials: true);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NetworkSessionController] SignOut warning: {ex.Message}");
            }
#endif
            AccountSaveRepository.ClearActiveProfile();
            SessionStateChanged?.Invoke("Signed out.");
            AccountAuthChanged?.Invoke();
        }

        public async Task<bool> StartRelayHostAsync(string fallbackAddress = DefaultAddress, ushort port = DefaultPort)
        {
            if (isBusy)
                return false;

#if ELDORIA_NGO && ELDORIA_UGS_MULTIPLAYER
            if (NetworkManager.Singleton == null)
                return StartHost(fallbackAddress, port);

            isBusy = true;
            try
            {
                await CleanupRelaySessionAsync();
                ShutdownNgoIfListening();
                HookNetworkManagerCallbacks();
                EnsureTransportComponent();

                SessionStateChanged?.Invoke("Connecting to Unity Relay...");
                await EnsureServicesSignedInAsync();

                var options = new SessionOptions
                {
                    MaxPlayers = MaxRelayPlayers,
                    IsPrivate = false,
                    IsLocked = false
                }.WithRelayNetwork();

                activeSession = await MultiplayerService.Instance.CreateSessionAsync(options);
                isOfflineSandbox = false;
                isUsingRelay = true;
                activeJoinCode = NormalizeJoinCode(activeSession != null ? activeSession.Code : string.Empty);

                SessionStateChanged?.Invoke(
                    string.IsNullOrEmpty(activeJoinCode)
                        ? "Hosting via Unity Relay"
                        : $"Hosting via Relay · Code: {activeJoinCode}");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NetworkSessionController] Relay host unavailable ({ex.Message}); falling back to LAN host.");
                await CleanupRelaySessionAsync();
                bool lanOk = StartHost(fallbackAddress, port);
                if (lanOk && !isOfflineSandbox)
                    SessionStateChanged?.Invoke($"Relay unavailable · Hosting LAN ({ActiveRoomCode})");
                return lanOk;
            }
            finally
            {
                isBusy = false;
            }
#else
            await Task.CompletedTask;
            return StartHost(fallbackAddress, port);
#endif
        }

        public async Task<bool> JoinSmartAsync(string targetInput, ushort defaultPort = DefaultPort)
        {
            if (isBusy)
                return false;

            if (IsLikelyIpAddress(targetInput))
            {
                TryParseAddressAndPort(targetInput, defaultPort, out string host, out ushort port);
                return StartClient(host, port);
            }

            string code = NormalizeJoinCode(targetInput);
            if (string.IsNullOrEmpty(code))
            {
                SessionStateChanged?.Invoke("Enter a Join Code or Host IP");
                return false;
            }

#if ELDORIA_NGO && ELDORIA_UGS_MULTIPLAYER
            if (NetworkManager.Singleton == null)
            {
                SessionStateChanged?.Invoke("Unable to connect");
                return false;
            }

            isBusy = true;
            try
            {
                await CleanupRelaySessionAsync();
                ShutdownNgoIfListening();
                HookNetworkManagerCallbacks();
                EnsureTransportComponent();

                SessionStateChanged?.Invoke("Signing in to Unity Relay...");
                await EnsureServicesSignedInAsync();

                SessionStateChanged?.Invoke($"Joining room {code}...");
                activeSession = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
                isOfflineSandbox = false;
                isUsingRelay = true;
                activeJoinCode = code;
                SessionStateChanged?.Invoke($"Connected via Relay ({code})");
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NetworkSessionController] Relay join failed for '{code}': {ex.Message}");
                await CleanupRelaySessionAsync();
                isUsingRelay = false;
                activeJoinCode = string.Empty;
                SessionStateChanged?.Invoke($"No room found for code {code}");
                return false;
            }
            finally
            {
                isBusy = false;
            }
#else
            await Task.CompletedTask;
            SessionStateChanged?.Invoke("Unity Relay package unavailable; enter Host IP");
            return false;
#endif
        }

        public bool StartHost(string address = DefaultAddress, ushort port = DefaultPort)
        {
            currentAddress = string.IsNullOrWhiteSpace(address) ? DefaultAddress : address.Trim();
            currentPort = port == 0 ? DefaultPort : port;
            isOfflineSandbox = false;
            isUsingRelay = false;
            activeJoinCode = string.Empty;
            cachedLanIp = GetLocalLanIPv4();

#if ELDORIA_NGO
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null)
            {
                if (nm.IsListening)
                    nm.Shutdown();

                HookNetworkManagerCallbacks();
                ConfigureTransport(currentAddress, currentPort, listenAllInterfaces: true);
                if (nm.StartHost())
                {
                    SessionStateChanged?.Invoke($"Hosting LAN ({cachedLanIp})");
                    return true;
                }
            }
#endif
            // Fallback seamlessly to Offline Sandbox when no NetworkManager is active.
            isOfflineSandbox = true;
            SessionStateChanged?.Invoke("Playing solo");
            return true;
        }

        public bool StartDedicatedServer(ushort port = 0)
        {
            CleanupRelaySessionFireAndForget();
            ushort listenPort = port > 0 ? port : DedicatedServerPort;
            currentAddress = "0.0.0.0";
            currentPort = listenPort;
            isOfflineSandbox = false;
            isUsingRelay = false;
            activeJoinCode = string.Empty;
            cachedLanIp = GetLocalLanIPv4();

#if ELDORIA_NGO
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null)
            {
                if (nm.IsListening)
                    nm.Shutdown();

                HookNetworkManagerCallbacks();
                ConfigureTransport("0.0.0.0", listenPort, listenAllInterfaces: true);
                if (nm.StartServer())
                {
                    SpawnServerWorldRelayIfNeeded();
                    Debug.Log($"[DedicatedServer] Listening on UDP {listenPort} ({cachedLanIp}) · Zone={DedicatedServerZone}");
                    SessionStateChanged?.Invoke($"Dedicated Server listening on UDP {listenPort}");
                    return true;
                }
            }
#endif
            Debug.LogError("[DedicatedServer] Failed to start NGO NetworkManager.StartServer().");
            SessionStateChanged?.Invoke("Failed to start Dedicated Server.");
            return false;
        }

        public bool StartClient(string address = DefaultAddress, ushort port = DefaultPort)
        {
            currentAddress = string.IsNullOrWhiteSpace(address) ? DefaultAddress : address.Trim();
            currentPort = port == 0 ? DefaultPort : port;
            isOfflineSandbox = false;
            isUsingRelay = false;
            activeJoinCode = string.Empty;

#if ELDORIA_NGO
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null)
            {
                if (nm.IsListening)
                    nm.Shutdown();

                ConfigureTransport(currentAddress, currentPort, listenAllInterfaces: false);
                if (nm.StartClient())
                {
                    SaveLastJoinedAddress(currentPort == DefaultPort ? currentAddress : $"{currentAddress}:{currentPort}");
                    SessionStateChanged?.Invoke($"Connecting to {currentAddress}...");
                    return true;
                }
            }
#endif
            SessionStateChanged?.Invoke("Unable to connect");
            return false;
        }

        public void StartOfflineSandbox()
        {
            CleanupRelaySessionFireAndForget();
            isUsingRelay = false;
            activeJoinCode = string.Empty;
            ShutdownNgoIfListening();
            isOfflineSandbox = true;
            SessionStateChanged?.Invoke("Playing solo");
        }

        public void Shutdown()
        {
            CleanupRelaySessionFireAndForget();
            isOfflineSandbox = false;
            isUsingRelay = false;
            activeJoinCode = string.Empty;
            ShutdownNgoIfListening();
            SessionStateChanged?.Invoke("");
        }

        public static bool IsLikelyIpAddress(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return true;

            string trimmed = input.Trim();
            if (trimmed.StartsWith("[", StringComparison.Ordinal))
                return true;

            string hostPart = trimmed;
            int colonIndex = trimmed.IndexOf(':');
            if (colonIndex > 0 && trimmed.IndexOf(':', colonIndex + 1) < 0)
                hostPart = trimmed.Substring(0, colonIndex).Trim();

            if (string.Equals(hostPart, "localhost", StringComparison.OrdinalIgnoreCase))
                return true;

            return IPAddress.TryParse(hostPart, out _);
        }

        public static string NormalizeJoinCode(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return string.Empty;

            string trimmed = input.Trim();
            var chars = new char[trimmed.Length];
            int count = 0;
            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (char.IsLetterOrDigit(c))
                    chars[count++] = char.ToUpperInvariant(c);
            }
            return new string(chars, 0, count);
        }

        public static bool TryParseAddressAndPort(string input, ushort defaultPort, out string host, out ushort port)
        {
            port = defaultPort == 0 ? DefaultPort : defaultPort;
            if (string.IsNullOrWhiteSpace(input))
            {
                host = DefaultAddress;
                return false;
            }

            string trimmed = input.Trim();
            int colonIndex = trimmed.LastIndexOf(':');
            if (colonIndex > 0 && trimmed.IndexOf(':') == colonIndex &&
                ushort.TryParse(trimmed.Substring(colonIndex + 1), out ushort parsedPort) &&
                parsedPort > 0)
            {
                host = trimmed.Substring(0, colonIndex).Trim();
                port = parsedPort;
                if (string.IsNullOrEmpty(host))
                    host = DefaultAddress;
                return true;
            }

            host = trimmed;
            return true;
        }

        public static string GetLocalLanIPv4()
        {
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up)
                        continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                        continue;

                    foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily == AddressFamily.InterNetwork &&
                            !IPAddress.IsLoopback(ua.Address))
                        {
                            return ua.Address.ToString();
                        }
                    }
                }
            }
            catch
            {
                // Fallback below
            }

            try
            {
                IPHostEntry host = Dns.GetHostEntry(Dns.GetHostName());
                foreach (IPAddress ip in host.AddressList)
                {
                    if (ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
                        return ip.ToString();
                }
            }
            catch
            {
                // Ignore DNS failures when offline
            }

            return DefaultAddress;
        }

        private static void ShutdownNgoIfListening()
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                NetworkManager.Singleton.Shutdown();
#endif
        }

#if ELDORIA_UGS_MULTIPLAYER
        private async Task EnsureServicesInitializedOnlyAsync()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                if (servicesInitTask == null || servicesInitTask.IsFaulted || servicesInitTask.IsCanceled)
                    servicesInitTask = UnityServices.InitializeAsync();
                await servicesInitTask;
            }
        }

        private async Task EnsureServicesSignedInAsync()
        {
            await EnsureServicesInitializedOnlyAsync();

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            else if (string.IsNullOrEmpty(authenticatedPlayerId))
                authenticatedPlayerId = AuthenticationService.Instance.PlayerId;
        }

        private static string FormatUnityAuthError(Exception ex, bool isRegister)
        {
            if (ex == null)
                return isRegister ? "Registration failed." : "Sign in failed.";

            string msg = ex.Message ?? string.Empty;
            if (msg.IndexOf("USERNAME_ALREADY_EXISTS", StringComparison.OrdinalIgnoreCase) >= 0 ||
                msg.IndexOf("already exists", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Username is already taken.";
            if (msg.IndexOf("WRONG_USERNAME_PASSWORD", StringComparison.OrdinalIgnoreCase) >= 0 ||
                msg.IndexOf("invalid", StringComparison.OrdinalIgnoreCase) >= 0 && !isRegister)
                return "Invalid username or password.";
            if (msg.IndexOf("Password", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Password must be 8-30 chars (upper, lower, number, symbol).";
            return msg;
        }
#endif

        private string ResolveAuthenticatedPlayerId()
        {
#if ELDORIA_UGS_MULTIPLAYER
            if (UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn)
                return AuthenticationService.Instance.PlayerId;
#endif
            return authenticatedPlayerId;
        }

        private bool ResolveIsAccountSignedIn()
        {
#if ELDORIA_UGS_MULTIPLAYER
            if (UnityServices.State == ServicesInitializationState.Initialized &&
                AuthenticationService.Instance.IsSignedIn &&
                !string.IsNullOrEmpty(authenticatedUsername))
                return true;
#endif
            return !string.IsNullOrEmpty(authenticatedUsername) && !string.IsNullOrEmpty(authenticatedPlayerId);
        }

#if ELDORIA_UGS_MULTIPLAYER
        private async Task CleanupRelaySessionAsync()
        {
            ISession session = activeSession;
            activeSession = null;
            if (session == null)
                return;

            try
            {
                if (session.IsHost)
                    await session.AsHost().DeleteAsync();
                else
                    await session.LeaveAsync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[NetworkSessionController] Session cleanup warning: {ex.Message}");
            }
        }
#endif

        private void CleanupRelaySessionFireAndForget()
        {
#if ELDORIA_UGS_MULTIPLAYER
            if (activeSession != null)
                _ = CleanupRelaySessionAsync();
#endif
        }

#if ELDORIA_NGO
        private static UnityTransport EnsureTransportComponent()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null) return null;

            UnityTransport transport = nm.GetComponent<UnityTransport>();
            if (transport == null)
                transport = nm.gameObject.AddComponent<UnityTransport>();
            return transport;
        }

        private static void ConfigureTransport(string address, ushort port, bool listenAllInterfaces)
        {
            UnityTransport transport = EnsureTransportComponent();
            if (transport == null) return;

            if (listenAllInterfaces)
                transport.SetConnectionData(address, port, "0.0.0.0");
            else
                transport.SetConnectionData(address, port);
        }

        private void HookNetworkManagerCallbacks()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null)
                return;

            nm.OnClientConnectedCallback -= HandleClientConnected;
            nm.OnClientConnectedCallback += HandleClientConnected;
            nm.OnClientDisconnectCallback -= HandleClientDisconnected;
            nm.OnClientDisconnectCallback += HandleClientDisconnected;
            nm.OnServerStarted -= HandleServerStarted;
            nm.OnServerStarted += HandleServerStarted;
        }

        private void UnhookNetworkManagerCallbacks()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null)
                return;

            nm.OnClientConnectedCallback -= HandleClientConnected;
            nm.OnClientDisconnectCallback -= HandleClientDisconnected;
            nm.OnServerStarted -= HandleServerStarted;
        }

        private void HandleServerStarted()
        {
            SpawnServerWorldRelayIfNeeded();
        }

        private void SpawnServerWorldRelayIfNeeded()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsListening || !nm.IsServer)
                return;

            if (ServerWorldRelay.Instance != null && ServerWorldRelay.Instance.IsNetworkSpawned)
                return;

            GameObject prefab = ResolveServerWorldRelayPrefab(nm);
            if (prefab == null)
                return;

            GameObject instance = Instantiate(prefab);
            NetworkObject netObj = instance.GetComponent<NetworkObject>();
            if (netObj != null)
                netObj.Spawn(destroyWithScene: true);
        }

        private GameObject ResolveServerWorldRelayPrefab(NetworkManager nm)
        {
            if (serverWorldRelayPrefab != null && serverWorldRelayPrefab.GetComponent<ServerWorldRelay>() != null)
                return serverWorldRelayPrefab;

            if (nm != null && nm.NetworkConfig?.Prefabs != null)
            {
                var prefabs = nm.NetworkConfig.Prefabs.Prefabs;
                for (int i = 0; i < prefabs.Count; i++)
                {
                    GameObject candidate = prefabs[i].Prefab;
                    if (candidate != null && candidate.GetComponent<ServerWorldRelay>() != null)
                        return candidate;
                }

                var lists = nm.NetworkConfig.Prefabs.NetworkPrefabsLists;
                for (int k = 0; k < lists.Count; k++)
                {
                    NetworkPrefabsList list = lists[k];
                    if (list == null) continue;
                    var listPrefabs = list.PrefabList;
                    for (int i = 0; i < listPrefabs.Count; i++)
                    {
                        GameObject candidate = listPrefabs[i].Prefab;
                        if (candidate != null && candidate.GetComponent<ServerWorldRelay>() != null)
                            return candidate;
                    }
                }
            }

            return null;
        }

        private void HandleClientConnected(ulong clientId)
        {
            SessionStateChanged?.Invoke($"Ally joined ({ConnectedClientCount} in realm)");
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            SessionStateChanged?.Invoke("Ally left the realm");
        }
#endif
    }
}
