using System;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using UnityEngine;
#if ELDORIA_NGO
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
#endif

namespace Eldoria.Network
{
    /// <summary>
    /// Manages LAN/IP multiplayer sessions via Unity NGO + UnityTransport with an Offline Sandbox fallback.
    /// </summary>
    public sealed class NetworkSessionController : MonoBehaviour, INetworkSessionService
    {
        public const ushort DefaultPort = 7777;
        public const string DefaultAddress = "127.0.0.1";

        [SerializeField] private string currentAddress = DefaultAddress;
        [SerializeField] private ushort currentPort = DefaultPort;

        private bool isOfflineSandbox;

        public event Action<string> SessionStateChanged;

        public bool IsOfflineSandbox => isOfflineSandbox;
        public string CurrentAddress => currentAddress;
        public ushort CurrentPort => currentPort;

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

        public bool StartHost(string address = DefaultAddress, ushort port = DefaultPort)
        {
            currentAddress = string.IsNullOrWhiteSpace(address) ? DefaultAddress : address.Trim();
            currentPort = port == 0 ? DefaultPort : port;
            isOfflineSandbox = false;

#if ELDORIA_NGO
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null)
            {
                if (nm.IsListening)
                    nm.Shutdown();

                ConfigureTransport(currentAddress, currentPort, listenAllInterfaces: true);
                if (nm.StartHost())
                {
                    SessionStateChanged?.Invoke("Hosting co-op session");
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

#if ELDORIA_NGO
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null)
            {
                if (nm.IsListening)
                    nm.Shutdown();

                ConfigureTransport(currentAddress, currentPort, listenAllInterfaces: false);
                if (nm.StartClient())
                {
                    SessionStateChanged?.Invoke("Connecting...");
                    return true;
                }
            }
#endif
            SessionStateChanged?.Invoke("Unable to connect");
            return false;
        }

        public void StartOfflineSandbox()
        {
#if ELDORIA_NGO
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                NetworkManager.Singleton.Shutdown();
#endif
            isOfflineSandbox = true;
            SessionStateChanged?.Invoke("Playing solo");
        }

        public void Shutdown()
        {
            isOfflineSandbox = false;
#if ELDORIA_NGO
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                NetworkManager.Singleton.Shutdown();
#endif
            SessionStateChanged?.Invoke("");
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

#if ELDORIA_NGO
        private static void ConfigureTransport(string address, ushort port, bool listenAllInterfaces)
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null) return;

            UnityTransport transport = nm.GetComponent<UnityTransport>();
            if (transport == null)
                transport = nm.gameObject.AddComponent<UnityTransport>();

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
