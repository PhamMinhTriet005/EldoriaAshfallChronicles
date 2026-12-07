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
        public const int MaxRelayPlayers = 4;

        [SerializeField] private string currentAddress = DefaultAddress;
        [SerializeField] private ushort currentPort = DefaultPort;

        private bool isOfflineSandbox;
        private bool isUsingRelay;
        private bool isBusy;
        private string activeJoinCode = string.Empty;
        private string cachedLanIp = string.Empty;

#if ELDORIA_UGS_MULTIPLAYER
        private ISession activeSession;
        private Task servicesInitTask;
#endif

        public event Action<string> SessionStateChanged;

        public bool IsOfflineSandbox => isOfflineSandbox;
        public bool IsUsingRelay => isUsingRelay;
        public bool IsBusy => isBusy;
        public string ActiveJoinCode => activeJoinCode;
        public string CurrentAddress => currentAddress;
        public ushort CurrentPort => currentPort;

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
            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientConnectedCallback += HandleClientConnected;
                NetworkManager.Singleton.OnClientDisconnectCallback += HandleClientDisconnected;
            }
#endif
        }

        private void OnDisable()
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientConnectedCallback -= HandleClientConnected;
                NetworkManager.Singleton.OnClientDisconnectCallback -= HandleClientDisconnected;
            }
#endif
        }

        private void OnDestroy()
        {
            CleanupRelaySessionFireAndForget();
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
        private async Task EnsureServicesSignedInAsync()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                if (servicesInitTask == null || servicesInitTask.IsFaulted || servicesInitTask.IsCanceled)
                    servicesInitTask = UnityServices.InitializeAsync();
                await servicesInitTask;
            }

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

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
