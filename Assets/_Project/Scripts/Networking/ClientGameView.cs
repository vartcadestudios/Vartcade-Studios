using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using TDTS.Data;
using TDTS.Managers;

namespace TDTS.Networking
{
    /// <summary>
    /// The table as an online client sees it. Holds only what the host's last SeatSnapshot said,
    /// so other players are a name and the fronts of their cards. Buttons become requests to the host, which
    /// runs the rules and answers with a new snapshot. GameManager adds this on clients.
    /// </summary>
    public class ClientGameView : MonoBehaviour, IGameView
    {
        public static ClientGameView Instance { get; private set; }

        private NetworkGameBridge bridge;
        private bool hasSnapshot;
        private SeatSnapshot snap;

        private readonly List<PlayerData> players = new List<PlayerData>();
        private readonly List<string> playLog = new List<string>();
        private PlayerData localPlayer;
        private PlayerData selectedTarget;
        private int selectedCardIndex = -1;
        private double nextSnapshotRequest;
        private bool connectionReady;

        public event Action<GameState, GameState> OnStateChanged;
        public event Action OnHandsChanged;
        public event Action OnDeckChanged;
        public event Action OnPlayLogChanged;
#pragma warning disable CS0067 // refusals are told by the host in the log; the client has no separate signal yet
        public event Action<string> OnRefused;
#pragma warning restore CS0067
        public event Action OnTargetChanged;
        public event Action OnTurnChanged;
        public event Action<RondoResult> OnRondoSpun;
        public event Action<int> OnLocalPeek;

        private void Awake()
        {
            Instance = this;
            GameView.Current = this;
            playLog.Add("Waiting for the host...");
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (ReferenceEquals(GameView.Current, this)) GameView.Current = null;
        }

        public void Attach(NetworkGameBridge b)
        {
            bridge = b;
            connectionReady = false;
            nextSnapshotRequest = Time.unscaledTimeAsDouble + 0.5;
        }

        public void Detach(NetworkGameBridge b)
        {
            if (bridge != b) return;
            bridge = null;
            connectionReady = false;
        }

        private void Update()
        {
            if (connectionReady || bridge == null || !bridge.IsSpawned ||
                Time.unscaledTimeAsDouble < nextSnapshotRequest) return;
            nextSnapshotRequest = Time.unscaledTimeAsDouble + 1;
            bridge.RequestSnapshotRpc();
        }

        internal void ShowConnectionStatus(string message) => Say(message);

        // ---------- State ----------

        public GameState CurrentState => hasSnapshot ? snap.state : GameState.Init;
        public int CurrentDay => hasSnapshot ? snap.day : 1;
        public int SundownDay => hasSnapshot ? snap.sundownDay : 10;
        public int BunkerCapacity => hasSnapshot ? snap.bunkerCapacity : 2;
        public int BunkerSeated
        {
            get
            {
                int n = 0;
                foreach (PlayerData p in players) if (p.isSeated) n++;
                return n;
            }
        }
        public int DeckCount => snap.deckCount;
        public bool LimitActions => !hasSnapshot || snap.limitActions;
        public int ActionsLeft => snap.actionsLeft;
        public int PeeksThisTurn => snap.peeksThisTurn;
        public bool StoleOrSwappedThisTurn => snap.stoleOrSwapped;
        public int TurnNumber => snap.turnNumber;
        public DayRule CurrentDayRule => snap.dayRule;
        public RondoResult? TodaysRondo => hasSnapshot && snap.rondo >= 0 ? (RondoResult)snap.rondo : (RondoResult?)null;
        public bool EyesClosed => snap.eyesClosed;

        public IReadOnlyList<PlayerData> Players => players;
        public PlayerData LocalPlayer => localPlayer;
        public PlayerData ActivePlayer => Seat(hasSnapshot ? snap.activeSeat : -1);
        public bool IsLocalTurn => ActivePlayer != null && ActivePlayer == localPlayer;

        public PlayerData GetPlayerAfterLocal(int seatsAfter)
        {
            if (localPlayer == null || seatsAfter <= 0 || seatsAfter >= players.Count) return null;
            return players[(snap.yourSeat + seatsAfter) % players.Count];
        }

        public int HandCount(PlayerData player)
        {
            int seat = players.IndexOf(player);
            return seat >= 0 && snap.handCounts != null && seat < snap.handCounts.Length ? snap.handCounts[seat] : 0;
        }

        public IReadOnlyList<string> PlayLog => playLog;

        private readonly List<PlayerData> phaseTurnOrder = new List<PlayerData>();
        public IReadOnlyList<PlayerData> PhaseTurnOrder => phaseTurnOrder;
        public CardData OfferedCard { get; private set; }
        public bool HasPendingTrade => hasSnapshot && snap.tradeFrom >= 0;
        public PlayerData TradeTo => HasPendingTrade ? Seat(snap.tradeTo) : null;
        public float TradeSecondsLeft => HasPendingTrade ? SecondsLeft(snap.tradeDeadline) : 0f;
        public float TurnSecondsLeft => connectionReady && !HasPendingTrade && snap.tradeDeadline >= 0
            ? SecondsLeft(snap.tradeDeadline) : -1f;
        internal float NightPauseSecondsLeft => SecondsLeft(snap.nightDeadline);
        private float SecondsLeft(double deadline)
        {
            var manager = NetworkManager.Singleton;
            return connectionReady && deadline >= 0 && manager != null
                ? Mathf.Max(0f, (float)(deadline - manager.ServerTime.Time))
                : 0f;
        }
        public int TradeWantedIndex => HasPendingTrade ? snap.tradeWanted : -1;

        public PlayerData SelectedTarget => selectedTarget;
        public int SelectedCardIndex => selectedCardIndex;

        private PlayerData Seat(int seat) => seat >= 0 && seat < players.Count ? players[seat] : null;
        private int SeatOf(PlayerData player) => player == null ? -1 : players.IndexOf(player);

        // ---------- Snapshots from the host ----------

        public void Apply(SeatSnapshot next)
        {
            if (next.names == null || next.yourSeat < 0 || next.yourSeat >= next.names.Length ||
                (connectionReady && next.revision < snap.revision)) return;
            GameState previousState = CurrentState;
            int previousTurn = snap.turnNumber;
            int previousRondo = hasSnapshot ? snap.rondo : -1;
            int previousDay = snap.day;
            var previousHand = snap.hand;

            snap = next;
            hasSnapshot = true;
            connectionReady = true;

            // Keep the same PlayerData per seat so a picked target stays picked between snapshots
            int count = next.names?.Length ?? 0;
            while (players.Count < count) players.Add(new PlayerData(""));
            if (players.Count > count) players.RemoveRange(count, players.Count - count);
            for (int i = 0; i < count; i++)
            {
                players[i].playerName = next.names[i];
                players[i].hand.Clear();
                players[i].isSeated = next.seated != null && i < next.seated.Length && next.seated[i];
                players[i].resultReason = next.resultReasons != null && i < next.resultReasons.Length ? next.resultReasons[i] : "";
            }

            phaseTurnOrder.Clear();
            if (next.phaseTurnOrder != null)
                foreach (int index in next.phaseTurnOrder)
                    if (Seat(index) is PlayerData player) phaseTurnOrder.Add(player);
            OfferedCard = HasPendingTrade ? next.offeredCard.ToCard() : null;
            localPlayer = Seat(next.yourSeat);
            if (localPlayer != null && next.hand != null)
                foreach (CardSnapshot card in next.hand) localPlayer.hand.Add(card.ToCard());

            // Everyone else's hand holds just the fronts, which are public
            int nextFront = 0;
            for (int i = 0; i < count && next.fronts != null && next.handCounts != null && i < next.handCounts.Length; i++)
            {
                int cards = next.handCounts[i];
                if (players[i] != localPlayer)
                    for (int n = 0; n < cards && nextFront + n < next.fronts.Length; n++)
                        players[i].hand.Add(next.fronts[nextFront + n].ToCard());
                nextFront += cards;
            }

            playLog.Clear();
            if (next.log != null) playLog.AddRange(next.log);

            // The host clears picks when hands move or a new turn starts; do the same here
            if (selectedCardIndex >= 0 && (previousHand == null || next.hand == null ||
                selectedCardIndex >= previousHand.Length || selectedCardIndex >= next.hand.Length ||
                previousHand[selectedCardIndex].selectionId != next.hand[selectedCardIndex].selectionId))
                selectedCardIndex = -1;
            if (next.turnNumber != previousTurn || next.state != previousState)
            {
                selectedTarget = null;
                selectedCardIndex = -1;
            }
            if (selectedTarget != null && !players.Contains(selectedTarget)) selectedTarget = null;

            if (next.state != previousState) OnStateChanged?.Invoke(previousState, next.state);
            // The same result can come up two days running, so a new day counts as a new spin
            if (next.rondo >= 0 && (next.rondo != previousRondo || next.day != previousDay)) OnRondoSpun?.Invoke((RondoResult)next.rondo);
            OnDeckChanged?.Invoke();
            OnHandsChanged?.Invoke();
            OnPlayLogChanged?.Invoke();
            OnTargetChanged?.Invoke();
            OnTurnChanged?.Invoke();
            if (next.peekIndex >= 0) OnLocalPeek?.Invoke(next.peekIndex);
        }

        // ---------- Requests to the host ----------

        private void Say(string line)
        {
            playLog.Add(line);
            OnPlayLogChanged?.Invoke();
        }

        private void Send(NetworkGameBridge.Move move, int hand = -1, int target = -1, int targetCard = -1)
        {
            if (connectionReady && bridge != null && bridge.IsSpawned)
                bridge.MoveRpc(move, snap.revision, hand, target, targetCard);
            else
                Say("Waiting for the host.");
        }

        public void DrawForLocalPlayer()
        {
            Send(NetworkGameBridge.Move.Draw);
        }

        public void TradeSelectedForLocalPlayer(int wantedIndex)
        {
            Send(NetworkGameBridge.Move.OfferTrade, selectedCardIndex, SeatOf(selectedTarget), wantedIndex);
        }

        public void PlaySelectedForLocalPlayer()
        {
            Send(NetworkGameBridge.Move.PlayCard, selectedCardIndex, SeatOf(selectedTarget));
        }

        public void StealForLocalPlayer(int victimCardIndex)
        {
            Send(NetworkGameBridge.Move.Steal, target: SeatOf(selectedTarget), targetCard: victimCardIndex);
        }

        public void SwapSelectedForLocalPlayer()
        {
            Send(NetworkGameBridge.Move.Swap, selectedCardIndex, SeatOf(selectedTarget));
        }

        public void SwapForLocalPlayer(int theirCardIndex)
        {
            Send(NetworkGameBridge.Move.Swap, selectedCardIndex, SeatOf(selectedTarget), theirCardIndex);
        }

        public void PassForLocalPlayer()
        {
            Send(NetworkGameBridge.Move.Pass);
        }

        public void PeekForLocalPlayer(int handIndex)
        {
            Send(NetworkGameBridge.Move.Peek, handIndex);
        }

        public void AnswerTradeForLocalPlayer(bool accept)
        {
            Send(accept ? NetworkGameBridge.Move.AcceptTrade : NetworkGameBridge.Move.RefuseTrade);
        }

        // ---------- Picks stay on this device ----------

        public void SelectTarget(PlayerData player)
        {
            if (player == null || player == localPlayer) return;
            selectedTarget = selectedTarget == player ? null : player;
            OnTargetChanged?.Invoke();
        }

        public void SelectCard(int handIndex)
        {
            selectedCardIndex = selectedCardIndex == handIndex ? -1 : handIndex;
            OnTargetChanged?.Invoke();
        }
    }
}
