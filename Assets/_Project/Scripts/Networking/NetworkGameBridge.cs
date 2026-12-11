using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using TDTS.Data;
using TDTS.Managers;

namespace TDTS.Networking
{
    /// <summary>
    /// Runs the same host-authoritative game protocol for every NGO connection.
    /// </summary>
    public class NetworkGameBridge : NetworkBehaviour
    {
        public const string PrefabPath = "NetworkGameBridge"; // under a Resources folder

        private static GameObject prefab;

        private GameManager gm;
        private readonly Dictionary<ulong, PlayerData> seatOf = new Dictionary<ulong, PlayerData>();
        private readonly Dictionary<PlayerData, int> pendingPeek = new Dictionary<PlayerData, int>();
        private readonly Dictionary<CardData, int> cardIds = new Dictionary<CardData, int>();
        private readonly Dictionary<ulong, double> actionReadyAt = new Dictionary<ulong, double>();
        private int revision;
        private bool dirty;

        public static bool IsOnline => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        public static bool IsOnlineHost => IsOnline && NetworkManager.Singleton.IsServer;
        public static bool IsOnlineClient => IsOnline && !NetworkManager.Singleton.IsServer;

        /// <summary>Every device must register the same network prefabs before connecting.</summary>
        public static void RegisterPrefab(NetworkManager manager)
        {
            if (prefab == null) prefab = Resources.Load<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogError($"[Bridge] Missing Resources/{PrefabPath} prefab.");
                return;
            }
            if (!manager.NetworkConfig.Prefabs.Contains(prefab))
                manager.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = prefab });
        }

        /// <summary>Host only: put the bridge on the network once every device has loaded the Game scene.</summary>
        public static void SpawnForHost()
        {
            SessionManager sessions = SessionManager.Instance;
            if (sessions == null || sessions.EveryoneLoadedGame) Spawn();
            else sessions.OnEveryoneLoadedGame += Spawn;

            static void Spawn()
            {
                if (SessionManager.Instance != null) SessionManager.Instance.OnEveryoneLoadedGame -= Spawn;
                if (!IsOnlineHost || prefab == null || FindAnyObjectByType<NetworkGameBridge>() != null) return;
                Instantiate(prefab).GetComponent<NetworkObject>().Spawn(destroyWithScene: true);
            }
        }

        /// <summary>The spawned bridge on this device (quick chat finds it here).</summary>
        public static NetworkGameBridge Instance { get; private set; }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            if (IsServer)
            {
                gm = GameManager.Instance;
                if (gm == null) return;
                gm.OnStateChanged += HandleStateChanged;
                gm.OnHandsChanged += StateChanged;
                gm.OnDeckChanged += StateChanged;
                gm.OnPlayLogChanged += MarkDirty;
                gm.OnTurnChanged += StateChanged;
                gm.OnTradeOffered += StateChanged;
                gm.OnRondoSpun += HandleRondoSpun;
                gm.OnPeeked += HandlePeeked;
                NetworkManager.OnClientDisconnectCallback += HandleClientLeft;
            }
            else
            {
                ClientGameView view = ClientGameView.Instance;
                if (view != null) view.Attach(this);
                RequestSnapshotRpc();
            }
        }

        public override void OnNetworkDespawn()
        {
            if (Instance == this) Instance = null;
            if (IsServer)
            {
                if (NetworkManager != null) NetworkManager.OnClientDisconnectCallback -= HandleClientLeft;
                if (gm == null) return;
                gm.OnStateChanged -= HandleStateChanged;
                gm.OnHandsChanged -= StateChanged;
                gm.OnDeckChanged -= StateChanged;
                gm.OnPlayLogChanged -= MarkDirty;
                gm.OnTurnChanged -= StateChanged;
                gm.OnTradeOffered -= StateChanged;
                gm.OnRondoSpun -= HandleRondoSpun;
                gm.OnPeeked -= HandlePeeked;
            }
        }

        private void MarkDirty() => dirty = true;
        private void StateChanged()
        {
            revision++;
            dirty = true;
        }

        private void HandleStateChanged(GameState previous, GameState next) => StateChanged();
        private void HandleRondoSpun(RondoResult result) => StateChanged();

        private void HandlePeeked(PlayerData player, int handIndex)
        {
            pendingPeek[player] = handIndex;
            dirty = true;
        }

        private void HandleClientLeft(ulong clientId)
        {
            actionReadyAt.Remove(clientId);
            seatOf.Remove(clientId);
        }

        // Batch everything that changed this frame into one snapshot per client
        private void LateUpdate()
        {
            if (!IsServer || !dirty || gm == null) return;
            dirty = false;
            foreach (var pair in seatOf.ToList()) SendSnapshot(pair.Key, pair.Value);
            pendingPeek.Clear();
        }

        // ---------- Client -> host requests ----------

        /// <summary>Resolve the sender through host approval. No identity is accepted in a gameplay RPC.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        internal void RequestSnapshotRpc(RpcParams rpcParams = default)
        {
            ulong client = rpcParams.Receive.SenderClientId;
            if (gm == null || !AllowRequest(client)) return;
            if (!seatOf.TryGetValue(client, out PlayerData seat))
            {
                var room = SessionManager.Instance;
                seat = gm.Players.FirstOrDefault(player => player != gm.LocalPlayer && gm.IsHuman(player) &&
                    !string.IsNullOrEmpty(player.accountId) && room != null &&
                    room.TryGetApprovedClient(player.accountId, out ulong approved) && approved == client);
                if (seat == null || seatOf.ContainsValue(seat)) return;
                seatOf.Add(client, seat);
            }
            SendSnapshot(client, seat);
        }

        internal enum Move : byte { Draw, OfferTrade, AcceptTrade, RefuseTrade, Peek, Steal, Swap, PlayCard, Pass }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        internal void MoveRpc(Move move, int expectedRevision, int handIndex, int targetSeat, int targetCard,
            RpcParams rpcParams = default)
        {
            ulong client = rpcParams.Receive.SenderClientId;
            if (!TrySeat(client, out PlayerData me) || !AllowRequest(client)) return;
            if (expectedRevision != revision)
            {
                SendSnapshot(client, me);
                return;
            }

            PlayerData target = SeatAt(targetSeat);
            if (targetSeat != -1 && target == null) return;
            switch (move)
            {
                case Move.Draw: gm.DrawCard(me); break;
                case Move.OfferTrade: gm.OfferTrade(me, handIndex, target, targetCard); break;
                case Move.AcceptTrade: gm.AnswerTrade(me, true); break;
                case Move.RefuseTrade: gm.AnswerTrade(me, false); break;
                case Move.Peek: gm.PeekCard(me, handIndex); break;
                case Move.Steal: gm.StealFrom(me, target, targetCard); break;
                case Move.Swap:
                    if (targetCard == -1 || (target != null && targetCard >= 0 && targetCard < target.hand.Count))
                        gm.SwapWith(me, handIndex, target, targetCard);
                    break;
                case Move.PlayCard: gm.PlayChosenCard(me, handIndex, target); break;
                case Move.Pass: gm.PassTurn(me); break;
            }
        }

        private bool AllowRequest(ulong client)
        {
            if (!NetworkManager.ConnectedClients.ContainsKey(client)) return false;
            double now = Time.realtimeSinceStartupAsDouble;
            if (actionReadyAt.TryGetValue(client, out double readyAt) && now < readyAt) return false;
            actionReadyAt[client] = now + 0.075;
            return true;
        }

        // ---------- Quick chat (lines and faces, UI/QuickChat.cs) ----------

        private readonly Dictionary<int, float> chatReadyAt = new Dictionary<int, float>();

        /// <summary>A client says a quick-chat line (or face); the host checks the cooldown and tells everyone.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void ChatRpc(int line, RpcParams rpcParams = default)
        {
            ulong client = rpcParams.Receive.SenderClientId;
            if (TrySeat(client, out PlayerData me) && AllowRequest(client)) HostSay(IndexOf(me), line);
        }

        /// <summary>Host only: shows a line from this seat on every device (2.5 s apart per seat, so nobody floods it).</summary>
        public void HostSay(int seat, int line)
        {
            if (!IsServer || seat < 0 || !TDTS.UI.QuickChat.IsLine(line)) return;
            if (chatReadyAt.TryGetValue(seat, out float ready) && Time.unscaledTime < ready) return;
            chatReadyAt[seat] = Time.unscaledTime + 2.5f;
            ShowChatRpc(seat, line);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void ShowChatRpc(int seat, int line)
        {
            IGameView view = GameView.Current;
            if (view?.Players == null || seat < 0 || seat >= view.Players.Count) return;
            TDTS.UI.QuickChat.Show(view.Players[seat], line);
        }

        private bool TrySeat(ulong client, out PlayerData seat)
        {
            seat = null;
            return gm != null && seatOf.TryGetValue(client, out seat) && gm.IsHuman(seat) &&
                SessionManager.Instance != null &&
                SessionManager.Instance.TryGetApprovedClient(seat.accountId, out ulong approved) && approved == client;
        }

        private PlayerData SeatAt(int seat) => seat >= 0 && seat < gm.Players.Count ? gm.Players[seat] : null;

        private int IndexOf(PlayerData player)
        {
            IReadOnlyList<PlayerData> players = gm.Players;
            for (int i = 0; i < players.Count; i++)
                if (players[i] == player) return i;
            return -1;
        }

        // ---------- Host -> client snapshots ----------

        private void SendSnapshot(ulong client, PlayerData seat)
        {
            if (!TrySeat(client, out PlayerData approvedSeat) || approvedSeat != seat) return;
            SnapshotRpc(BuildSnapshot(seat), RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void SnapshotRpc(SeatSnapshot snapshot, RpcParams rpcParams)
        {
            ClientGameView view = ClientGameView.Instance;
            if (view != null) view.Apply(snapshot);
        }

        private CardSnapshot PrivateCard(CardData card, bool revealed)
        {
            if (!cardIds.TryGetValue(card, out int id))
            {
                id = cardIds.Count + 1;
                cardIds.Add(card, id);
            }
            CardSnapshot snapshot = revealed ? CardSnapshot.Revealed(card) : CardSnapshot.From(card);
            snapshot.selectionId = id;
            return snapshot;
        }

        /// <summary>Only what this seat may know: its own cards, everyone's fronts, and its own view of the log.</summary>
        private SeatSnapshot BuildSnapshot(PlayerData seat)
        {
            IReadOnlyList<PlayerData> players = gm.Players;

            GameManager.TradeOffer trade = gm.PendingTrade;
            float decisionSeconds = trade != null ? gm.TradeSecondsLeft : gm.TurnSecondsLeft;
            return new SeatSnapshot
            {
                revision = revision,
                yourSeat = IndexOf(seat),
                state = gm.CurrentState,
                day = gm.CurrentDay,
                sundownDay = gm.SundownDay,
                bunkerCapacity = gm.BunkerCapacity,
                deckCount = gm.DeckCount,
                limitActions = gm.LimitActions,
                actionsLeft = gm.ActionsLeft,
                peeksThisTurn = gm.ActivePlayer == seat ? gm.PeeksThisTurn : 0,
                stoleOrSwapped = gm.ActivePlayer == seat && gm.StoleOrSwappedThisTurn,
                activeSeat = IndexOf(gm.ActivePlayer),
                turnNumber = gm.TurnNumber,
                dayRule = gm.CurrentDayRule,
                rondo = gm.TodaysRondo.HasValue ? (int)gm.TodaysRondo.Value : -1,
                eyesClosed = gm.EyesClosed,

                names = players.Select(p => p.playerName).ToArray(),
                handCounts = players.Select(p => p.hand.Count).ToArray(),
                // Results are only public once Sundown has decided them
                seated = players.Select(p => gm.CurrentState == GameState.Sundown && p.isSeated).ToArray(),
                resultReasons = players.Select(p => gm.CurrentState == GameState.Sundown ? p.resultReason : "").ToArray(),

                // At Sundown every hand is turned over for the count (the ending flips them card by card)
                hand = seat.hand.Select(c => PrivateCard(c, gm.CurrentState == GameState.Sundown)).ToArray(),
                fronts = players.SelectMany(p => p.hand).Select(c => gm.CurrentState == GameState.Sundown ? CardSnapshot.Revealed(c) : CardSnapshot.FrontOf(c)).ToArray(),

                phaseTurnOrder = gm.PhaseTurnOrder.Select(IndexOf).ToArray(),
                offeredCard = trade != null ? CardSnapshot.FrontOf(trade.card) : default,
                tradeFrom = trade != null ? IndexOf(trade.from) : -1,
                tradeTo = trade != null ? IndexOf(trade.to) : -1,
                tradeWanted = gm.TradeWantedIndex,
                tradeDeadline = decisionSeconds < 0f ? -1 : NetworkManager.ServerTime.Time + decisionSeconds,
                nightDeadline = gm.InNightPause ? NetworkManager.ServerTime.Time + gm.NightPauseSecondsLeft : -1,

                log = gm.LogFor(seat).ToArray(),
                peekIndex = pendingPeek.TryGetValue(seat, out int peek) ? peek : -1,
            };
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            ClientGameView view = ClientGameView.Instance;
            if (view != null) view.Detach(this);
        }
    }
}
