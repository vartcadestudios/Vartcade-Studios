using System;
using System.Collections.Generic;

namespace TDTS.Networking
{
    /// <summary>Host-side NGO connection bindings. The room authenticates the player ID before binding it.</summary>
    internal sealed class NetworkSeats
    {
        private readonly Dictionary<ulong, string> players = new Dictionary<ulong, string>();
        private readonly Dictionary<string, ulong> clients = new Dictionary<string, ulong>(StringComparer.Ordinal);
        private readonly Dictionary<string, double> reservations = new Dictionary<string, double>(StringComparer.Ordinal);

        public bool HasClient(string playerId) => playerId != null && clients.ContainsKey(playerId);
        public bool TryGetClient(string playerId, out ulong clientId) => clients.TryGetValue(playerId, out clientId);
        public bool TryGetPlayer(ulong clientId, out string playerId) => players.TryGetValue(clientId, out playerId);

        public bool TryBind(ulong clientId, string playerId, double now, bool inMatch)
        {
            if (string.IsNullOrEmpty(playerId) || players.ContainsKey(clientId) || HasClient(playerId)) return false;
            if (inMatch && (!reservations.TryGetValue(playerId, out double expires) || now >= expires)) return false;
            reservations.Remove(playerId);
            players.Add(clientId, playerId);
            clients.Add(playerId, clientId);
            return true;
        }

        public void Disconnect(ulong clientId, double? expires)
        {
            if (!players.Remove(clientId, out string playerId)) return;
            clients.Remove(playerId);
            if (expires.HasValue) reservations[playerId] = expires.Value;
        }

        public bool Reserved(string playerId, double now) =>
            reservations.TryGetValue(playerId, out double expires) && now < expires;

        public void EndReservation(string playerId) => reservations.Remove(playerId);

        public void Clear()
        {
            players.Clear();
            clients.Clear();
            reservations.Clear();
        }
    }
}
