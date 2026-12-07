using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TDTS.Networking
{
    public partial class SessionManager
    {
        public const ushort LanPort = 7777;
        private const string LanProfileMessage = "TDTS.Lan.Profile";
        private const string LanRosterMessage = "TDTS.Lan.Roster";
        private const int MaxProfileBytes = 512;
        private const int MaxRosterBytes = 8192;

        [Serializable]
        private class LanRoster
        {
            public List<SeatInfo> players = new List<SeatInfo>();
        }

        private NetworkManager lanNetwork;
        private LanRoster lanRoster = new LanRoster();
        private TaskCompletionSource<bool> lanJoin;
        private SeatInfo lanProfile;
        private string lanAddress;
        private byte[] previousConnectionData;

        public bool InLanSession => lanNetwork != null && lanRoster.players.Count > 0;

        internal static string LanPlayerId(ulong clientId) => $"lan-{clientId}";

        public void HostLan(string playerName)
        {
            string address = FindLanAddress();
            if (!StartLan(playerName, address, host: true)) return;
            Status(string.IsNullOrEmpty(address)
                ? "LAN table open. Share the Wi-Fi IPv4 address shown in your device's network settings."
                : $"LAN table open. Share {address} with players on the same Wi-Fi.");
        }

        public async Task JoinLanAsync(string address, string playerName)
        {
            address = address.Trim();
            if (!IPAddress.TryParse(address, out IPAddress ip) || ip.AddressFamily != AddressFamily.InterNetwork
                || ip.ToString() != address || ip.GetAddressBytes()[0] == 0 || ip.GetAddressBytes()[0] >= 224)
            {
                Status("Enter the host's IPv4 address, for example 192.168.1.25.");
                return;
            }

            var pending = new TaskCompletionSource<bool>();
            if (!StartLan(playerName, address, host: false, pending)) return;
            Status($"Connecting to {address}…");
            await Task.WhenAny(pending.Task, Task.Delay(TimeSpan.FromSeconds(12)));
            if (lanJoin != pending) return;
            if (pending.Task.IsCompletedSuccessfully && pending.Task.Result)
            {
                lanJoin = null;
                Status("Joined the LAN table.");
                return;
            }

            CloseLan();
            Status("The host didn't respond. Check the IP address and that both devices are on the same Wi-Fi.");
        }

        private bool StartLan(string playerName, string address, bool host, TaskCompletionSource<bool> pending = null)
        {
            NetworkManager network = NetworkManager.Singleton;
            if (session != null || opening || leaving != null || recovering ||
                (lateLeave != null && !lateLeave.IsCompleted) || lanNetwork != null ||
                network.IsListening || network.ShutdownInProgress)
            {
                Status("Leave the current connection before opening another table.");
                return false;
            }

            SavedPlayerName = playerName;
            lanAddress = address;
            lanJoin = pending;
            lanProfile = new SeatInfo
            {
                name = CleanName(playerName),
                look = TDTS.UI.PlayerLook.Saved,
                wear = TDTS.UI.Wardrobe.Current.ToString(),
            };

            lanNetwork = network;
            var config = network.NetworkConfig;
            previousConnectionData = config.ConnectionData;
            config.ConnectionData = Encoding.UTF8.GetBytes(JsonUtility.ToJson(lanProfile));
            if (host) network.OnClientConnectedCallback += SendLanRosterToNewPlayer;
            network.OnClientDisconnectCallback += LanPlayerDisconnected;
            network.OnClientStopped += LanNetworkStopped;

            try
            {
                var transport = (UnityTransport)config.NetworkTransport;
                transport.SetConnectionData(host ? "127.0.0.1" : address, LanPort, host ? "0.0.0.0" : null);
                if (host ? network.StartHost() : network.StartClient())
                {
                    if (host)
                    {
                        network.CustomMessagingManager.RegisterNamedMessageHandler(LanProfileMessage, ReceiveLanProfile);
                        OnSessionChanged?.Invoke();
                    }
                    else
                    {
                        network.CustomMessagingManager.RegisterNamedMessageHandler(LanRosterMessage, ReceiveLanRoster);
                    }
                    return true;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Session] LAN connection failed to start: {e.Message}");
            }

            CloseLan();
            Status(host ? $"Couldn't host on UDP port {LanPort}." : "Couldn't start the LAN connection.");
            return false;
        }

        private void ApproveLanPlayer(NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response)
        {
            if (starting || MatchInProgress || lanRoster.players.Count >= MaxPlayers)
            {
                response.Reason = starting || MatchInProgress
                    ? "The LAN match has already started." : "The LAN table is full.";
                return;
            }

            if (request.Payload == null || request.Payload.Length == 0 || request.Payload.Length > MaxProfileBytes)
            {
                response.Reason = "Use the same LAN-enabled version as the host.";
                return;
            }

            SeatInfo profile;
            try { profile = JsonUtility.FromJson<SeatInfo>(Encoding.UTF8.GetString(request.Payload)); }
            catch (ArgumentException)
            {
                response.Reason = "Invalid LAN player profile.";
                return;
            }

            profile.playerId = LanPlayerId(request.ClientNetworkId);
            profile.name = CleanName(profile.name);
            profile.isHost = request.ClientNetworkId == NetworkManager.ServerClientId;
            profile.isYou = false;
            profile.ready = false;
            profile.look = Mathf.Clamp(profile.look, -1, 5);
            profile.wear = TDTS.UI.Wardrobe.Look.Parse(profile.wear).ToString();
            if (!connections.TryBind(request.ClientNetworkId, profile.playerId, Now, inMatch: false)) return;
            lanRoster.players.Add(profile);
            response.Approved = true;
        }

        private void SendLanRosterToNewPlayer(ulong clientId)
        {
            if (clientId != NetworkManager.ServerClientId) BroadcastLanRoster();
        }

        private void SaveLanPlayer(string key, string value)
        {
            if (key == ReadyKey) lanProfile.ready = value == "1";
            if (key == LookKey && int.TryParse(value, out int look)) lanProfile.look = look;
            if (key == WearKey) lanProfile.wear = value;

            if (lanNetwork.IsHost) ApplyLanProfile(NetworkManager.ServerClientId, lanProfile);
            else SendLanMessage(LanProfileMessage, NetworkManager.ServerClientId, JsonUtility.ToJson(lanProfile));
        }

        private void ReceiveLanProfile(ulong sender, FastBufferReader reader)
        {
            if (starting || MatchInProgress || reader.Length > MaxProfileBytes * 2) return;
            try
            {
                reader.ReadValueSafe(out string json);
                ApplyLanProfile(sender, JsonUtility.FromJson<SeatInfo>(json));
            }
            catch (Exception e) when (e is ArgumentException || e is OverflowException)
            {
                Debug.LogWarning("[Session] Ignoring invalid LAN profile update.");
            }
        }

        private void ApplyLanProfile(ulong clientId, SeatInfo profile)
        {
            int index = lanRoster.players.FindIndex(seat => seat.playerId == LanPlayerId(clientId));
            if (index < 0) return;
            SeatInfo seat = lanRoster.players[index];
            seat.ready = profile.ready;
            seat.look = Mathf.Clamp(profile.look, -1, 5);
            seat.wear = TDTS.UI.Wardrobe.Look.Parse(profile.wear).ToString();
            lanRoster.players[index] = seat;
            BroadcastLanRoster();
        }

        private void BroadcastLanRoster()
        {
            string json = JsonUtility.ToJson(lanRoster);
            foreach (ulong clientId in lanNetwork.ConnectedClientsIds)
                if (clientId != NetworkManager.ServerClientId) SendLanMessage(LanRosterMessage, clientId, json);
            OnSessionChanged?.Invoke();
        }

        private void ReceiveLanRoster(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId || reader.Length > MaxRosterBytes) return;
            try
            {
                reader.ReadValueSafe(out string json);
                LanRoster roster = JsonUtility.FromJson<LanRoster>(json);
                if (roster?.players == null || roster.players.Count > MaxPlayers
                    || !roster.players.Exists(seat => seat.playerId == LanPlayerId(lanNetwork.LocalClientId))) return;
                lanRoster = roster;
                lanJoin?.TrySetResult(true);
                OnSessionChanged?.Invoke();
            }
            catch (Exception e) when (e is ArgumentException || e is OverflowException)
            {
                Debug.LogWarning("[Session] Ignoring invalid LAN roster.");
            }
        }

        private void SendLanMessage(string message, ulong recipient, string json)
        {
            using var writer = new FastBufferWriter(FastBufferWriter.GetWriteSize(json), Allocator.Temp);
            writer.WriteValueSafe(json);
            lanNetwork.CustomMessagingManager.SendNamedMessage(message, recipient, writer, NetworkDelivery.ReliableFragmentedSequenced);
        }

        private void LanPlayerDisconnected(ulong clientId)
        {
            if (!lanNetwork.IsHost)
            {
                string reason = lanNetwork.DisconnectReason;
                OnLanConnectionLost(string.IsNullOrEmpty(reason)
                    ? InLanSession ? "The LAN host disconnected." : "Couldn't reach the host. Check the IP address and Wi-Fi."
                    : reason);
                return;
            }

            if (lanNetwork.ShutdownInProgress || clientId == NetworkManager.ServerClientId) return;
            connections.Disconnect(clientId, null);
            lanRoster.players.RemoveAll(seat => seat.playerId == LanPlayerId(clientId));
            if (!MatchInProgress) BroadcastLanRoster();
        }

        private void LanNetworkStopped(bool wasHost)
        {
            OnLanConnectionLost("The LAN connection closed.");
        }

        private void OnLanConnectionLost(string message)
        {
            bool inGame = SceneManager.GetActiveScene().name == gameSceneName;
            CloseLan();
            Status(message);
            if (inGame)
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene("Lobby");
            }
        }

        private void CloseLan()
        {
            NetworkManager network = lanNetwork;
            if (network == null) return;
            lanNetwork = null;
            network.OnClientConnectedCallback -= SendLanRosterToNewPlayer;
            network.OnClientDisconnectCallback -= LanPlayerDisconnected;
            network.OnClientStopped -= LanNetworkStopped;
            network.CustomMessagingManager?.UnregisterNamedMessageHandler(LanProfileMessage);
            network.CustomMessagingManager?.UnregisterNamedMessageHandler(LanRosterMessage);
            if (network.SceneManager != null) network.SceneManager.OnLoadEventCompleted -= HandleLoadEventCompleted;
            if (network.IsListening && !network.ShutdownInProgress) network.Shutdown();
            network.NetworkConfig.ConnectionData = previousConnectionData;
            lanRoster.players.Clear();
            connections.Clear();
            matchSeats = null;
            EveryoneLoadedGame = false;
            TaskCompletionSource<bool> pending = lanJoin;
            lanJoin = null;
            pending?.TrySetResult(false);
            OnSessionChanged?.Invoke();
        }

        private static string FindLanAddress()
        {
            try
            {
                bool windows = Application.platform == RuntimePlatform.WindowsEditor
                    || Application.platform == RuntimePlatform.WindowsPlayer;
                return NetworkInterface.GetAllNetworkInterfaces()
                    .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
                    .OrderByDescending(adapter => adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211
                        || adapter.Name.StartsWith("wlan", StringComparison.OrdinalIgnoreCase))
                    // On Windows, virtual Ethernet adapters can appear before the router-facing interface.
                    .ThenByDescending(adapter => windows && adapter.GetIPProperties().GatewayAddresses.Any(
                        gateway => gateway.Address.AddressFamily == AddressFamily.InterNetwork
                            && !gateway.Address.Equals(IPAddress.Any)))
                    .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                    .Select(entry => entry.Address)
                    .FirstOrDefault(ip => ip.AddressFamily == AddressFamily.InterNetwork
                        && !IPAddress.IsLoopback(ip) && (ip.GetAddressBytes()[0] != 169
                            || ip.GetAddressBytes()[1] != 254))?.ToString() ?? "";
            }
            catch (Exception e) when (e is NetworkInformationException || e is NotSupportedException || e is SocketException)
            {
                return "";
            }
        }
    }
}
