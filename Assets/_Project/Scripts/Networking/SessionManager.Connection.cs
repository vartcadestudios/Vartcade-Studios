using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using TDTS.Managers;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TDTS.Networking
{
    public partial class SessionManager
    {
        // Increment for incompatible message layouts or match rules.
        internal const ushort ProtocolVersion = 2;
        private const string AdmissionKey = "seatDigestV2";
        private const double RejoinSeconds = 20;
        private const int ProofLength = 32;
        private readonly NetworkSeats connections = new NetworkSeats();
        private List<SeatInfo> matchSeats;
        private string localProofDigest, originalHost;
        private byte[] admissionPayload;
        private bool opening, starting, recovering;
        private Task leaving;
        private Task lateLeave;
        private NetworkManager network;
        private double nextApprovalRefresh;
        private string openingDisconnectReason;

        public string LastStatus { get; private set; }
        internal bool MatchInProgress => matchSeats != null;
        internal IReadOnlyList<SeatInfo> MatchSeats => matchSeats;
        private double Now => Time.realtimeSinceStartupAsDouble;

        private void ConfigureNetwork()
        {
            network = NetworkManager.Singleton;
            network.NetworkConfig.ProtocolVersion = ProtocolVersion;
            network.NetworkConfig.ConnectionApproval = true;
            network.ConnectionApprovalCallback = ApproveConnection;
            network.OnClientConnectedCallback += HandleConnected;
            network.OnClientDisconnectCallback += HandleDisconnected;
        }

        private void BeginAdmission()
        {
            byte[] proof = new byte[24];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(proof);
            string claim = AuthenticationService.Instance.PlayerId + ":" + Convert.ToBase64String(proof);
            admissionPayload = Encoding.ASCII.GetBytes(claim);
            localProofDigest = Digest(admissionPayload);
            openingDisconnectReason = null;
            network.NetworkConfig.ConnectionData = admissionPayload;
        }

        private async void ApproveConnection(NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response)
        {
            response.CreatePlayerObject = false;
            if (lanNetwork != null)
            {
                ApproveLanPlayer(request, response);
                return;
            }
            if (request.ClientNetworkId == Unity.Netcode.NetworkManager.ServerClientId)
            {
                response.Approved = true;
                return;
            }

            response.Reason = "Your seat could not be verified. Check your game version or rejoin the table.";
            if (request.Payload == null || request.Payload.Length <= ProofLength + 1 ||
                request.Payload.Length > ProofLength + 65 || leaving != null)
            {
                Debug.LogWarning("[Session] Connection rejected: missing or incompatible seat proof.");
                return;
            }
            string claim = Encoding.ASCII.GetString(request.Payload);
            int separator = claim.IndexOf(':');
            if (separator < 1 || separator != claim.Length - ProofLength - 1) return;
            string playerId = claim.Substring(0, separator);
            string digest = Digest(request.Payload);
            response.Pending = true;
            ISession room = session;
            // The NGO request and MPS membership event travel separately.
            double deadline = Now + 5;
            try
            {
                while (this != null && network.IsListening && leaving == null && Now < deadline)
                {
                    room ??= session;
                    if (room != null && (room != session || !room.IsHost)) break;
                    if (room != null && HasMatchingProof(room, playerId, digest))
                    {
                        if (playerId == room.Host || (starting && !MatchInProgress)) break;
                        if (MatchInProgress && !matchSeats.Exists(seat => seat.playerId == playerId)) break;
                        response.Approved = connections.TryBind(request.ClientNetworkId, playerId, Now, MatchInProgress);
                        if (response.Approved) response.Reason = "";
                        break;
                    }
                    // Lobby events can arrive after the transport request. Fetch the host's view
                    // while waiting for admission, with one shared refresh per second.
                    if (room != null && Now >= nextApprovalRefresh && Now >= deadline - 4)
                    {
                        nextApprovalRefresh = Now + 1.25;
                        _ = RefreshForApprovalAsync(room);
                    }
                    await Task.Delay(100);
                }
            }
            catch (Exception e) { Debug.LogWarning($"[Session] Seat approval failed ({e.GetType().Name})."); }
            finally
            {
                if (!response.Approved) Debug.LogWarning("[Session] Connection rejected: no available approved seat.");
                response.Pending = false;
            }
        }

        private static async Task RefreshForApprovalAsync(ISession room)
        {
            try { await room.RefreshAsync(); }
            catch (Exception e) { Debug.LogWarning($"[Session] Admission refresh failed ({e.GetType().Name})."); }
        }

        private static string Digest(byte[] payload)
        {
            using var hash = SHA256.Create();
            return Convert.ToBase64String(hash.ComputeHash(payload));
        }

        private static bool HasMatchingProof(ISession room, string playerId, string digest)
        {
            foreach (var player in room.Players)
            {
                if (player.Id == playerId)
                    return string.Equals(Prop(player, AdmissionKey), digest, StringComparison.Ordinal);
            }
            return false;
        }

        internal bool TryGetApprovedClient(string playerId, out ulong client)
        {
            return connections.TryGetClient(playerId, out client) && network != null && network.IsServer &&
                network.ConnectedClients.ContainsKey(client);
        }

        private void HandleConnected(ulong clientId)
        {
            if (IsHost) OnSessionChanged?.Invoke();
        }

        private void HandleDisconnected(ulong clientId)
        {
            if (opening)
            {
                if (network.DisconnectReason?.StartsWith("Your seat could not be verified.", StringComparison.Ordinal) == true)
                    openingDisconnectReason = network.DisconnectReason;
                return;
            }
            if (leaving != null || session == null) return;
            if (IsHost && network.IsServer && clientId != Unity.Netcode.NetworkManager.ServerClientId)
            {
                connections.Disconnect(clientId, MatchInProgress ? Now + RejoinSeconds : (double?)null);
                OnSessionChanged?.Invoke();
                return;
            }

            if (clientId == network.LocalClientId || !network.IsConnectedClient)
                _ = RecoverConnectionAsync();
        }

        private void Update()
        {
            var game = GameManager.Instance;
            if (!EveryoneLoadedGame || !IsHost || !network.IsServer || game == null) return;
            foreach (var seat in matchSeats)
            {
                if (seat.isHost || TryGetApprovedClient(seat.playerId, out _) ||
                    connections.Reserved(seat.playerId, Now)) continue;
                connections.EndReservation(seat.playerId);
                game.ReleaseNetworkSeat(seat.playerId);
            }
        }

        private async Task RecoverConnectionAsync()
        {
            if (recovering || leaving != null || session == null) return;
            recovering = true;
            ISession room = session;
            Status("Connection lost. Trying to rejoin the table…");
            ClientGameView.Instance?.ShowConnectionStatus(LastStatus);
            try
            {
                await Task.Delay(750); // allow NGO's disconnect/shutdown callbacks to settle
                if (room != session || leaving != null) return;
                if (originalHost != LocalPlayerId && !network.IsConnectedClient)
                {
                    if (!await FinishWithin(room.RefreshAsync(), 2500)) throw new TimeoutException();
                    if (room != session || leaving != null) return;
                    if (room.Host == originalHost)
                    {
                        if (room.State == SessionState.Disconnected &&
                            !await FinishWithin(room.ReconnectAsync(), 2500)) throw new TimeoutException();
                        if (room != session || leaving != null) return;
                        if (network.IsListening && !network.IsConnectedClient && !network.ShutdownInProgress)
                            network.Shutdown();
                        double shutdownDeadline = Now + 2;
                        while (network.ShutdownInProgress && Now < shutdownDeadline && room == session)
                            await Task.Delay(100);
                        if (room != session || leaving != null) return;
                        if (!network.IsListening && !network.ShutdownInProgress)
                        {
                            // A brief transport interruption can reuse the existing DTLS allocation.
                            // If Relay has expired it, this attempt ends cleanly instead of rejoining as a new seat.
                            network.NetworkConfig.ConnectionData = admissionPayload;
                            if (network.StartClient())
                            {
                                double connectDeadline = Now + 8;
                                while (!network.IsConnectedClient && network.IsListening &&
                                    Now < connectDeadline && room == session && leaving == null)
                                    await Task.Delay(100);
                            }
                        }
                    }
                }
                if (room != session || leaving != null) return;
                if (originalHost != LocalPlayerId && network.IsConnectedClient)
                {
                    Status("Reconnected to the table.");
                    return;
                }
            }
            catch (Exception e) { Debug.LogWarning($"[Session] Rejoin failed ({e.GetType().Name})."); }
            finally { recovering = false; }

            if (room == session && leaving == null)
                await ReturnToLobbyAsync("The connection to the host ended. You can join another table.");
        }

        private static async Task<bool> FinishWithin(Task operation, int milliseconds)
        {
            if (await Task.WhenAny(operation, Task.Delay(milliseconds)) != operation)
            {
                _ = ObserveLateLeaveAsync(operation);
                return false;
            }
            await operation;
            return true;
        }

        private async Task ReturnToLobbyAsync(string message)
        {
            await LeaveAsync();
            Status(message);
            Time.timeScale = 1;
            if (this != null && SceneManager.GetActiveScene().name != "Lobby")
                SceneManager.LoadScene("Lobby");
        }
    }
}
