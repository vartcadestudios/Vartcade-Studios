using System.IO;
using Unity.Netcode;
using TDTS.Data;
using TDTS.Managers;

namespace TDTS.Networking
{
    /// <summary>
    /// One card in your own hand, as the host sends it to you. The front is always there;
    /// the back only once you have peeked at it (spec V8), so a client never learns a back early.
    /// </summary>
    public struct CardSnapshot : INetworkSerializable
    {
        public int selectionId; // populated only for the recipient's hand
        public FrontType front;
        public SupplyKind frontSupply;
        public MorningActionType morningAction;
        public int keyDesignIndex;
        public bool frontUsed;

        public bool peeked;
        public BackType back;
        public SupplyKind backSupply;
        public NightActionType nightAction;

        /// <summary>Just the front: how anyone else's card is sent, since fronts are public.</summary>
        public static CardSnapshot FrontOf(CardData card) => new CardSnapshot
        {
            front = card.front,
            frontSupply = card.frontSupply,
            morningAction = card.morningAction,
            keyDesignIndex = card.keyDesignIndex,
            frontUsed = card.frontUsed,
        };

        public static CardSnapshot From(CardData card)
        {
            var snap = new CardSnapshot
            {
                front = card.front,
                frontSupply = card.frontSupply,
                morningAction = card.morningAction,
                keyDesignIndex = card.keyDesignIndex,
                frontUsed = card.frontUsed,
                peeked = card.peeked,
            };
            if (card.peeked)
            {
                snap.back = card.back;
                snap.backSupply = card.backSupply;
                snap.nightAction = card.nightAction;
            }
            return snap;
        }

        /// <summary>Front and back, as if peeked: every hand is turned over once Sundown has decided the results.</summary>
        public static CardSnapshot Revealed(CardData card)
        {
            CardSnapshot snap = FrontOf(card);
            snap.peeked = true;
            snap.back = card.back;
            snap.backSupply = card.backSupply;
            snap.nightAction = card.nightAction;
            return snap;
        }

        public CardData ToCard() => new CardData
        {
            front = front,
            frontSupply = frontSupply,
            morningAction = morningAction,
            keyDesignIndex = keyDesignIndex,
            frontUsed = frontUsed,
            peeked = peeked,
            back = back,
            backSupply = backSupply,
            nightAction = nightAction,
        };

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref selectionId);
            serializer.SerializeValue(ref front);
            serializer.SerializeValue(ref frontSupply);
            serializer.SerializeValue(ref morningAction);
            serializer.SerializeValue(ref keyDesignIndex);
            serializer.SerializeValue(ref frontUsed);
            serializer.SerializeValue(ref peeked);
            serializer.SerializeValue(ref back);
            serializer.SerializeValue(ref backSupply);
            serializer.SerializeValue(ref nightAction);
        }
    }

    /// <summary>
    /// Everything one seat may know about the table, sent by the host to that seat's device only.
    /// Other players appear as a name and the fronts of their cards; their backs never leave the host.
    /// Seats are indexes into the turn order.
    /// </summary>
    public struct SeatSnapshot : INetworkSerializable
    {
        public int revision;
        public int yourSeat;

        public GameState state;
        public int day;
        public int sundownDay;
        public int bunkerCapacity;
        public int deckCount;
        public bool limitActions;
        public int actionsLeft;
        public int peeksThisTurn;
        public bool stoleOrSwapped;
        public int activeSeat;   // -1 between phases
        public int turnNumber;
        public DayRule dayRule;
        public int rondo;        // -1 = no Rondo today, else a RondoResult
        public bool eyesClosed;

        public string[] names;
        public int[] handCounts;
        public bool[] seated;          // Sundown results
        public string[] resultReasons;

        public CardSnapshot[] hand;    // your own hand only
        public CardSnapshot[] fronts;  // every seat's fronts in seat order, handCounts[i] of them each

        public int[] phaseTurnOrder;
        public CardSnapshot offeredCard;
        public int tradeFrom;          // -1 = no trade waiting
        public int tradeTo;
        public int tradeWanted;        // the card asked for, as an index into tradeTo's hand
        // The decision deadline is for the trade response if tradeFrom >= 0, otherwise for the turn.
        public double tradeDeadline, nightDeadline;

        public string[] log;           // already filtered for this seat (spec C1)
        public int peekIndex;          // -1, or the card you just peeked at

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref revision);
            serializer.SerializeValue(ref yourSeat);
            serializer.SerializeValue(ref state);
            serializer.SerializeValue(ref day);
            serializer.SerializeValue(ref sundownDay);
            serializer.SerializeValue(ref bunkerCapacity);
            serializer.SerializeValue(ref deckCount);
            serializer.SerializeValue(ref limitActions);
            serializer.SerializeValue(ref actionsLeft);
            serializer.SerializeValue(ref peeksThisTurn);
            serializer.SerializeValue(ref stoleOrSwapped);
            serializer.SerializeValue(ref activeSeat);
            serializer.SerializeValue(ref turnNumber);
            serializer.SerializeValue(ref dayRule);
            serializer.SerializeValue(ref rondo);
            serializer.SerializeValue(ref eyesClosed);

            SerializeStrings(serializer, ref names, SessionManager.MaxPlayers);
            SerializeArray(serializer, ref handCounts);
            SerializeArray(serializer, ref seated);
            SerializeStrings(serializer, ref resultReasons, SessionManager.MaxPlayers);
            SerializeCards(serializer, ref hand);
            SerializeCards(serializer, ref fronts);

            SerializeArray(serializer, ref phaseTurnOrder);
            serializer.SerializeValue(ref tradeFrom);
            if (tradeFrom >= 0) serializer.SerializeValue(ref offeredCard);
            serializer.SerializeValue(ref tradeTo);
            serializer.SerializeValue(ref tradeWanted);
            serializer.SerializeValue(ref tradeDeadline);
            serializer.SerializeValue(ref nightDeadline);

            SerializeStrings(serializer, ref log, 40);
            serializer.SerializeValue(ref peekIndex);
        }

        private static void SerializeStrings<T>(BufferSerializer<T> serializer, ref string[] values, int max) where T : IReaderWriter
        {
            int count = values?.Length ?? 0;
            serializer.SerializeValue(ref count);
            CheckCount(count, max);
            if (serializer.IsReader) values = new string[count];
            for (int i = 0; i < count; i++)
            {
                string s = values[i] ?? "";
                serializer.SerializeValue(ref s);
                values[i] = s;
            }
        }

        private static void SerializeArray<T>(BufferSerializer<T> serializer, ref int[] values) where T : IReaderWriter
        {
            int count = values?.Length ?? 0;
            serializer.SerializeValue(ref count);
            CheckCount(count, SessionManager.MaxPlayers);
            if (serializer.IsReader) values = new int[count];
            for (int i = 0; i < count; i++) serializer.SerializeValue(ref values[i]);
        }

        private static void SerializeArray<T>(BufferSerializer<T> serializer, ref bool[] values) where T : IReaderWriter
        {
            int count = values?.Length ?? 0;
            serializer.SerializeValue(ref count);
            CheckCount(count, SessionManager.MaxPlayers);
            if (serializer.IsReader) values = new bool[count];
            for (int i = 0; i < count; i++) serializer.SerializeValue(ref values[i]);
        }

        private static void SerializeCards<T>(BufferSerializer<T> serializer, ref CardSnapshot[] cards) where T : IReaderWriter
        {
            int count = cards?.Length ?? 0;
            serializer.SerializeValue(ref count);
            CheckCount(count, 512);
            if (serializer.IsReader) cards = new CardSnapshot[count];
            for (int i = 0; i < count; i++) serializer.SerializeValue(ref cards[i]);
        }

        private static void CheckCount(int count, int max)
        {
            if (count < 0 || count > max) throw new InvalidDataException("Invalid TDTS snapshot array length.");
        }
    }
}
