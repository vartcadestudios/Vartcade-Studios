using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TDTS.Networking
{
    /// <summary>
    /// Online play, one device per player (spec C1). Signs in to Unity Gaming Services, hosts a table
    /// (public: listed for anyone to find; private: code only), finds open public tables, joins by code or
    /// by picking a table, and lets the host start the game once everyone is ready (Relay, so no port
    /// forwarding). Each player shares their name, their chosen look and whether they're ready.
    /// Lives across scenes; created on demand by the Lobby.
    /// </summary>
    public partial class SessionManager : MonoBehaviour
    {
        public static SessionManager Instance { get; private set; }

        public const int MinPlayers = 4; // empty seats are filled by bots
        public const int MaxPlayers = 6;
        private const string NameKey = "name";
        private const string LookKey = "look";   // which of the six characters (PlayerLook)
        private const string ReadyKey = "ready"; // "1" once the player presses READY
        private const string WearKey = "wear";   // what they wear from the shop (Wardrobe.Look, "outfit;acc+acc;frame;mat")
        private const string VersionKey = "tdtsProtocol";
        public const string TablePrefix = "Bunker ni ";
        private const string PlayerNamePref = "TDTS.PlayerName";

        [SerializeField] private string gameSceneName = "Game";

        private ISession session;
        private Task signIn;
        private readonly SemaphoreSlim playerWrites = new SemaphoreSlim(1);

        public ISession Session => session;
        public bool InSession => session != null || InLanSession;
        public bool IsHost => InLanSession ? network.IsHost : session != null && session.IsHost;
        public string JoinCode => InLanSession ? lanAddress : session?.Code ?? "";
        public string LocalPlayerId => InLanSession ? LanPlayerId(network.LocalClientId) : session?.CurrentPlayer?.Id;
        /// <summary>"Bunker ni (host)". Every table is named after its host.</summary>
        public string TableName => session?.Name ?? "";
        public bool IsPublic => session != null && !session.IsPrivate;

        /// <summary>Fires whenever the player list, host or code changes.</summary>
        public event Action OnSessionChanged;
        /// <summary>A line for the Lobby status bar (errors included).</summary>
        public event Action<string> OnStatus;

        /// <summary>Host: every device has finished loading the Game scene, so it is safe to spawn into it.</summary>
        public bool EveryoneLoadedGame { get; private set; }
        public event Action OnEveryoneLoadedGame;

        public static SessionManager GetOrCreate()
        {
            if (Instance == null)
                new GameObject("SessionManager").AddComponent<SessionManager>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            EnsureNetworkManager();
            ConfigureNetwork();
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            CloseLan();
            Detach();
            if (network != null)
            {
                network.ConnectionApprovalCallback = null;
                network.OnClientConnectedCallback -= HandleConnected;
                network.OnClientDisconnectCallback -= HandleDisconnected;
            }
            Instance = null;
        }

        public static string SavedPlayerName
        {
            get => PlayerPrefs.GetString(PlayerNamePref, "");
            set => PlayerPrefs.SetString(PlayerNamePref, value);
        }

        // ---------- Setup ----------

        /// <summary>The session hands Relay to Netcode through NetworkManager.Singleton, so make one if the scene has none.</summary>
        private static void EnsureNetworkManager()
        {
            if (NetworkManager.Singleton == null)
            {
                var go = new GameObject("NetworkManager");
                DontDestroyOnLoad(go);
                var transport = go.AddComponent<UnityTransport>();
                var manager = go.AddComponent<NetworkManager>();
                manager.NetworkConfig = new NetworkConfig
                {
                    NetworkTransport = transport,
                    EnableSceneManagement = true,
                };
            }
            NetworkGameBridge.RegisterPrefab(NetworkManager.Singleton);
        }

        private Task SignInAsync()
        {
            return signIn ??= SignInOnce();
        }

        private async Task SignInOnce()
        {
            Status("Connecting to Unity services...");
            var options = new InitializationOptions();
#if UNITY_EDITOR
            // Multiplayer Play Mode runs several players on one PC; each needs its own anonymous account.
            options.SetProfile("p" + Guid.NewGuid().ToString("N").Substring(0, 12));
#endif
            await UnityServices.InitializeAsync(options);
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        // ---------- Host / join / leave ----------

        /// <summary>
        /// Opens a table named "Bunker ni (your name)". Public tables are listed for anyone to find and join;
        /// private ones are join-by-code only. Both get a code, so friends can always join by code.
        /// </summary>
        public async Task<bool> HostAsync(string playerName, bool isPublic = false)
        {
            return await Run(isPublic ? "Opening a public table..." : "Opening a table...", async () =>
            {
                Attach(await WithRetry(async region => (ISession)await MultiplayerService.Instance.CreateSessionAsync(TableOptions(playerName, isPublic, region))));
                Status(isPublic ? $"Your table is on the board. Friends can also use the code {session.Code}."
                                : $"Private table open. Share the code {session.Code} with your group.");
            }, playerName);
        }

        /// <summary>
        /// The Relay region to use. Picking one skips the automatic region speed test (QoS), which times out
        /// on some networks. Singapore is the nearest to the team; null lets Unity pick.
        /// </summary>
        public const string PreferredRelayRegion = "asia-southeast1";

        /// <summary>
        /// Runs a session call, retrying when Unity's servers time out (seen on slow or filtered networks):
        /// up to 3 tries in the preferred region, then once more letting Unity pick the region.
        /// </summary>
        private async Task<ISession> WithRetry(Func<string, Task<ISession>> attempt)
        {
            Exception last = null;
            string[] regions = { PreferredRelayRegion, PreferredRelayRegion, PreferredRelayRegion, null };
            for (int i = 0; i < regions.Length; i++)
            {
                try
                {
                    return await attempt(regions[i]);
                }
                catch (Exception e) when (IsTimeout(e) || (regions[i] != null && IsRegionProblem(e)))
                {
                    last = e;
                    Debug.LogWarning($"[Session] Try {i + 1} failed ({e.Message}); trying again...");
                    Status(i + 1 < regions.Length ? $"Unity's servers are slow to answer. Trying again ({i + 2} of {regions.Length})..." : "Still trying...");
                    await Task.Delay(1500);
                }
            }
            throw last;
        }

        private static bool IsTimeout(Exception e)
        {
            for (Exception x = e; x != null; x = x.InnerException)
            {
                string m = x.Message ?? "";
                if (m.Contains("timeout") || m.Contains("Timeout") || m.Contains("timed out") || m.Contains("relay join code")) return true;
            }
            return false;
        }

        private static bool IsRegionProblem(Exception e) => (e.Message ?? "").ToLowerInvariant().Contains("region");

        private SessionOptions TableOptions(string playerName, bool isPublic, string region = PreferredRelayRegion)
        {
            return new SessionOptions
            {
                Name = TablePrefix + CleanName(playerName), // "Bunker ni (host)"
                MaxPlayers = MaxPlayers,
                IsPrivate = !isPublic,
                PlayerProperties = MyProperties(playerName),
                SessionProperties = new Dictionary<string, SessionProperty>
                {
                    { VersionKey, new SessionProperty(ProtocolVersion.ToString(), VisibilityPropertyOptions.Public, PropertyIndex.String1) },
                },
            }.WithRelayNetwork(new RelayNetworkOptions(region))
                .WithNetworkOptions(new NetworkOptions { RelayProtocol = RelayProtocol.DTLS });
        }

        // ---------- Public tables ----------

        /// <summary>One open public table in the list.</summary>
        public struct PublicTable
        {
            public string id, name;
            public int players, maxPlayers;
        }

        /// <summary>Public tables that haven't started and still have a free seat, newest first.</summary>
        public async Task<List<PublicTable>> ListPublicTablesAsync()
        {
            var tables = new List<PublicTable>();
            try
            {
                await SignInAsync();
                QuerySessionsResults results = await MultiplayerService.Instance.QuerySessionsAsync(
                    new QuerySessionsOptions { Count = 30, FilterOptions = CompatibleTables() });
                foreach (ISessionInfo info in results.Sessions)
                {
                    if (info.IsLocked || info.HasPassword || info.AvailableSlots <= 0) continue;
                    tables.Add(new PublicTable
                    {
                        id = info.Id,
                        name = string.IsNullOrWhiteSpace(info.Name) ? "Open table" : info.Name,
                        players = info.MaxPlayers - info.AvailableSlots,
                        maxPlayers = info.MaxPlayers,
                    });
                }
            }
            catch (Exception e)
            {
                if (signIn != null && signIn.IsFaulted) signIn = null;
                Debug.LogWarning($"[Session] Couldn't list public tables: {e.Message}");
                Status(Explain(e));
            }
            return tables;
        }

        /// <summary>Takes a seat at a public table from the list.</summary>
        public async Task<bool> JoinPublicAsync(string sessionId, string playerName)
        {
            return await Run("Joining the table...", async () =>
            {
                var options = JoinOptions(playerName);
                Attach(await MultiplayerService.Instance.JoinSessionByIdAsync(sessionId, options));
                Status("You're in. Press READY when you're set.");
            }, playerName);
        }

        /// <summary>Quick play: sits you at any open public table, or opens a new public one if there isn't any.</summary>
        public async Task<bool> QuickPlayAsync(string playerName)
        {
            return await Run("Finding a table...", async () =>
            {
                var quick = new QuickJoinOptions
                {
                    Timeout = TimeSpan.FromSeconds(6), CreateSession = true, Filters = CompatibleTables()
                };
                Attach(await WithRetry(region => MultiplayerService.Instance.MatchmakeSessionAsync(quick, TableOptions(playerName, true, region))));
                Status(IsHost
                    ? "No open tables, so you opened a public one. Players can join from the list."
                    : "Joined a public table. Press READY when you're set.");
            }, playerName);
        }

        public async Task<bool> JoinAsync(string code, string playerName)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (code.Length == 0)
            {
                Status("Type the join code first.");
                return false;
            }

            return await Run($"Joining {code}...", async () =>
            {
                var options = JoinOptions(playerName);
                Attach(await MultiplayerService.Instance.JoinSessionByCodeAsync(code, options));
                Status("You're in. Press READY when you're set.");
            }, playerName);
        }

        /// <summary>Joins a public table picked from the board.</summary>
        public async Task<bool> JoinTableAsync(TableInfo table, string playerName)
        {
            return await Run($"Joining {table.name}...", async () =>
            {
                var options = JoinOptions(playerName);
                Attach(await MultiplayerService.Instance.JoinSessionByIdAsync(table.id, options));
                Status("You're in. Press READY when you're set.");
            }, playerName);
        }

        // ---------- Public tables ----------

        /// <summary>An open public table, as shown on the lobby board.</summary>
        public struct TableInfo
        {
            public string id;
            public string name;      // "Bunker ni Marco"
            public string host;      // "Marco"
            public int players;      // already seated
            public int maxPlayers;
            public DateTime created;
        }

        /// <summary>
        /// Public tables that haven't started and still have a seat. Full and started tables are hidden.
        /// The service limits how often this may be called: the board asks every few seconds at most.
        /// </summary>
        public async Task<List<TableInfo>> FindOpenTablesAsync()
        {
            var tables = new List<TableInfo>();
            try
            {
                await SignInAsync();
                QuerySessionsResults results = await MultiplayerService.Instance.QuerySessionsAsync(
                    new QuerySessionsOptions { Count = 40, FilterOptions = CompatibleTables() });
                foreach (ISessionInfo info in results.Sessions)
                {
                    if (info == null || info.IsLocked || info.HasPassword || info.AvailableSlots <= 0) continue;
                    string name = string.IsNullOrWhiteSpace(info.Name) ? "Bunker" : info.Name.Trim();
                    tables.Add(new TableInfo
                    {
                        id = info.Id,
                        name = name,
                        host = name.StartsWith(TablePrefix) ? name.Substring(TablePrefix.Length) : "",
                        players = info.MaxPlayers - info.AvailableSlots,
                        maxPlayers = info.MaxPlayers,
                        created = info.Created,
                    });
                }
                tables.Sort((a, b) => b.created.CompareTo(a.created)); // newest first
            }
            catch (Exception e)
            {
                if (signIn != null && signIn.IsFaulted) signIn = null;
                Debug.LogWarning($"[Session] Couldn't list tables: {e.Message}");
                Status(Explain(e));
            }
            return tables;
        }

        // ---------- Ready and look ----------

        /// <summary>Guests press READY; the host can start once every guest is ready.</summary>
        public async Task SetReadyAsync(bool ready) => await SaveMine(ReadyKey, ready ? "1" : "0");

        /// <summary>Shares which character you picked, so everyone sees your puppet.</summary>
        public async Task SetLookAsync(int look) => await SaveMine(LookKey, look.ToString());

        /// <summary>Shares your clothes from the shop, so everyone sees your outfit and accessories.</summary>
        public async Task SetWearAsync(string wear) => await SaveMine(WearKey, wear ?? "");

        private async Task SaveMine(string key, string value)
        {
            if (InLanSession)
            {
                if (leaving == null && !starting && !MatchInProgress) SaveLanPlayer(key, value);
                return;
            }
            ISession room = session;
            if (room?.CurrentPlayer == null || leaving != null) return;
            await playerWrites.WaitAsync();
            try
            {
                if (room != session || leaving != null || room.IsLocked) return;
                var previous = room.CurrentPlayer.Properties.TryGetValue(key, out var property) ? property : null;
                room.CurrentPlayer.SetProperty(key, new PlayerProperty(value, VisibilityPropertyOptions.Member));
                try { await room.SaveCurrentPlayerDataAsync(); }
                catch
                {
                    room.CurrentPlayer.SetProperty(key, previous);
                    OnSessionChanged?.Invoke();
                    throw;
                }
                OnSessionChanged?.Invoke();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Session] Couldn't save {key}: {e.Message}");
                Status("Couldn't reach the table. Try again.");
            }
            finally { playerWrites.Release(); }
        }

        /// <summary>True when every guest has pressed READY (the host starts the game, so counts as ready).</summary>
        public bool EveryoneReady => IsHost && network.IsHost &&
            GetSeats().TrueForAll(s => s.isHost || (s.ready && TryGetApprovedClient(s.playerId, out _)));
        internal bool CanStartGame => !starting && leaving == null && !MatchInProgress && EveryoneReady;

        public Task LeaveAsync() => leaving ??= LeaveOnceAsync();

        private async Task LeaveOnceAsync()
        {
            await Task.Yield();
            if (lanNetwork != null)
            {
                CloseLan();
                this.leaving = null;
                Status("Left the table.");
                return;
            }
            ISession leaving = session;
            if (network != null && network.SceneManager != null)
                network.SceneManager.OnLoadEventCompleted -= HandleLoadEventCompleted;
            Detach();
            try
            {
                if (leaving != null)
                {
                    var leave = leaving.IsHost ? leaving.AsHost().DeleteAsync() : leaving.LeaveAsync();
                    // Don't strand the menu when the device has no network.
                    if (await Task.WhenAny(leave, Task.Delay(4000)) == leave) await leave;
                    else lateLeave = ObserveLateLeaveAsync(leave);
                }
            }
            catch (Exception e) { Debug.LogWarning($"[Session] Leave failed ({e.GetType().Name})."); }
            finally
            {
                if (network != null && network.IsListening) network.Shutdown();
                connections.Clear();
                matchSeats = null;
                localProofDigest = originalHost = null;
                admissionPayload = null;
                if (network != null) network.NetworkConfig.ConnectionData = Array.Empty<byte>();
                EveryoneLoadedGame = false;
                this.leaving = null;
                Status("Left the table.");
            }
        }

        private static async Task ObserveLateLeaveAsync(Task leave)
        {
            try { await leave; }
            catch (Exception e) { Debug.LogWarning($"[Session] Late leave failed ({e.GetType().Name})."); }
        }

        /// <summary>Host only: lock the table and move every device to the Game scene together.</summary>
        public async void StartGame()
        {
            if (!IsHost || starting || leaving != null || MatchInProgress) return;
            if (!EveryoneReady)
            {
                Status("Wait until everyone is ready.");
                return;
            }

            if (InLanSession)
            {
                try { LoadMatch(); }
                catch (InvalidOperationException e)
                {
                    matchSeats = null;
                    if (network.SceneManager != null) network.SceneManager.OnLoadEventCompleted -= HandleLoadEventCompleted;
                    Status(e.Message);
                }
                OnSessionChanged?.Invoke();
                return;
            }

            ISession room = session;
            starting = true;
            OnSessionChanged?.Invoke();
            IHostSession host = room.AsHost();
            try
            {
                Status("Starting the match…");
                host.IsLocked = true;
                await host.SavePropertiesAsync();
                if (room != session || leaving != null) return;
                await room.RefreshAsync();
                if (room != session || leaving != null) return;
                if (!EveryoneReady) throw new InvalidOperationException("A player is still connecting or is no longer ready.");

                LoadMatch();
            }
            catch (Exception e)
            {
                matchSeats = null;
                if (network?.SceneManager != null) network.SceneManager.OnLoadEventCompleted -= HandleLoadEventCompleted;
                if (room == session && leaving == null && IsHost)
                {
                    try
                    {
                        host.IsLocked = false;
                        await host.SavePropertiesAsync();
                    }
                    catch (Exception restoreError)
                    {
                        Debug.LogWarning($"[Session] Unlock failed ({restoreError.GetType().Name}).");
                        _ = ReturnToLobbyAsync("The table could not be unlocked. Open a new table to try again.");
                        return;
                    }
                    Debug.LogWarning($"[Session] Start failed ({e.GetType().Name}).");
                    Status("Couldn't start. Check that all players are connected and ready, then try again.");
                }
            }
            finally
            {
                starting = false;
                OnSessionChanged?.Invoke();
            }
        }

        private void LoadMatch()
        {
            matchSeats = GetSeats();
            EveryoneLoadedGame = false;
            network.SceneManager.OnLoadEventCompleted += HandleLoadEventCompleted;
            if (network.SceneManager.LoadScene(gameSceneName, LoadSceneMode.Single) != SceneEventProgressStatus.Started)
                throw new InvalidOperationException("Unity could not load the game scene.");
        }

        private void HandleLoadEventCompleted(string sceneName, LoadSceneMode mode, List<ulong> loaded, List<ulong> timedOut)
        {
            if (sceneName != gameSceneName || !MatchInProgress || leaving != null) return;
            network.SceneManager.OnLoadEventCompleted -= HandleLoadEventCompleted;
            if (timedOut.Count > 0 || matchSeats.Exists(s => !s.isHost &&
                (!TryGetApprovedClient(s.playerId, out ulong client) || !loaded.Contains(client))))
            {
                _ = ReturnToLobbyAsync("A player couldn't load the match. Open a new table to try again.");
                return;
            }
            EveryoneLoadedGame = true;
            OnEveryoneLoadedGame?.Invoke();
        }

        // ---------- Players ----------

        [Serializable]
        public struct SeatInfo
        {
            public string playerId;
            public string name;
            public bool isHost;
            public bool isYou;
            public bool ready;
            public int look; // PlayerLook index, or -1 if they haven't picked
            public string wear; // Wardrobe.Look as text ("" = the default top)
        }

        /// <summary>Everyone at the table in join order, which is the same on every device.</summary>
        public List<SeatInfo> GetSeats()
        {
            var seats = new List<SeatInfo>();
            if (InLanSession)
            {
                foreach (SeatInfo player in lanRoster.players)
                {
                    SeatInfo seat = player;
                    seat.isYou = seat.playerId == LocalPlayerId;
                    seat.name = UniqueSeatName(seat.name, seats);
                    seats.Add(seat);
                }
                return seats;
            }
            if (session == null) return seats;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (IReadOnlyPlayer player in session.Players)
            {
                if (string.IsNullOrEmpty(player.Id) || !seen.Add(player.Id)) continue;
                string name = player.Properties != null && player.Properties.TryGetValue(NameKey, out PlayerProperty p)
                    ? p.Value
                    : "";
                if (string.IsNullOrWhiteSpace(name)) name = $"Player {seats.Count + 1}";
                name = CleanName(name);

                // Two people both called "Player" can't tell their turns apart: number the repeats
                seats.Add(new SeatInfo
                {
                    playerId = player.Id,
                    name = UniqueSeatName(name, seats),
                    isHost = player.Id == session.Host,
                    isYou = player.Id == LocalPlayerId,
                    ready = Prop(player, ReadyKey) == "1",
                    look = int.TryParse(Prop(player, LookKey), out int look) ? look : -1,
                    wear = Prop(player, WearKey),
                });
            }
            return seats;
        }

        private static string UniqueSeatName(string name, List<SeatInfo> seats)
        {
            string unique = name;
            for (int n = 2; seats.Exists(s => s.name == unique); n++) unique = $"{name} {n}";
            return unique;
        }

        // ---------- Helpers ----------

        private async Task<bool> Run(string startMessage, Func<Task> work, string playerName)
        {
            if (session != null || lanNetwork != null || opening || leaving != null || recovering || (lateLeave != null && !lateLeave.IsCompleted) ||
                network.IsListening || network.ShutdownInProgress)
            {
                Status("You are already at a table. Leave it first.");
                return false;
            }

            opening = true;
            SavedPlayerName = CleanName(playerName);
            try
            {
                await SignInAsync();
                BeginAdmission();
                Status(startMessage);
                await work();
                return true;
            }
            catch (Exception e)
            {
                if (signIn != null && signIn.IsFaulted) signIn = null; // let a failed sign-in retry
                string failure = e is SessionException sessionError ? sessionError.Error.ToString() : e.GetType().Name;
                Debug.LogWarning($"[Session] Table request failed ({failure}).");
                Status(openingDisconnectReason ?? Explain(e));
                return false;
            }
            finally { opening = false; }
        }

        private static string CleanName(string playerName)
        {
            string name = (playerName ?? "").Replace("<", "").Replace(">", "").Replace("\n", " ").Replace("\r", " ").Trim();
            if (name.Length == 0) name = "Player";
            return name.Length > 16 ? name.Substring(0, 16) : name;
        }

        private static string Prop(IReadOnlyPlayer player, string key)
            => player.Properties != null && player.Properties.TryGetValue(key, out PlayerProperty p) ? p.Value : "";

        /// <summary>What everyone at the table can see about you: name, chosen look, not ready yet.</summary>
        private JoinSessionOptions JoinOptions(string playerName) =>
            new JoinSessionOptions { PlayerProperties = MyProperties(playerName) }
                .WithNetworkOptions(new NetworkOptions { RelayProtocol = RelayProtocol.DTLS });

        private static List<FilterOption> CompatibleTables() => new List<FilterOption>
        {
            new FilterOption(FilterField.StringIndex1, ProtocolVersion.ToString(), FilterOperation.Equal)
        };

        private Dictionary<string, PlayerProperty> MyProperties(string playerName)
        {
            return new Dictionary<string, PlayerProperty>
            {
                { NameKey, new PlayerProperty(CleanName(playerName), VisibilityPropertyOptions.Member) },
                { LookKey, new PlayerProperty(TDTS.UI.PlayerLook.Saved.ToString(), VisibilityPropertyOptions.Member) },
                { ReadyKey, new PlayerProperty("0", VisibilityPropertyOptions.Member) },
                { WearKey, new PlayerProperty(TDTS.UI.Wardrobe.Current.ToString(), VisibilityPropertyOptions.Member) },
                { AdmissionKey, new PlayerProperty(localProofDigest, VisibilityPropertyOptions.Member) },
            };
        }

        private void Attach(ISession joined)
        {
            session = joined;
            originalHost = joined.Host;
            session.Changed += HandleChanged;
            session.PlayerJoined += HandlePlayerEvent;
            session.PlayerHasLeft += HandlePlayerLeft;
            session.SessionHostChanged += HandleHostChanged;
            session.RemovedFromSession += HandleRemoved;
            session.Deleted += HandleRemoved;
            OnSessionChanged?.Invoke();
        }

        private void Detach()
        {
            if (session == null) return;
            session.Changed -= HandleChanged;
            session.PlayerJoined -= HandlePlayerEvent;
            session.PlayerHasLeft -= HandlePlayerLeft;
            session.SessionHostChanged -= HandleHostChanged;
            session.RemovedFromSession -= HandleRemoved;
            session.Deleted -= HandleRemoved;
            session = null;
            OnSessionChanged?.Invoke();
        }

        private void HandleChanged() => OnSessionChanged?.Invoke();
        private void HandlePlayerEvent(string playerId) => OnSessionChanged?.Invoke();
        private void HandlePlayerLeft(string playerId)
        {
            if (IsHost)
            {
                if (connections.TryGetClient(playerId, out ulong client))
                {
                    connections.Disconnect(client, null);
                    if (network.ConnectedClients.ContainsKey(client)) network.DisconnectClient(client);
                }
                connections.EndReservation(playerId);
            }
            OnSessionChanged?.Invoke();
        }

        private void HandleRemoved()
        {
            if (leaving == null) _ = ReturnToLobbyAsync("The table was closed.");
        }

        private void HandleHostChanged(string hostId)
        {
            if (hostId != originalHost && leaving == null)
                _ = ReturnToLobbyAsync("The original host left. Open a new table to play again.");
        }

        private void Status(string message)
        {
            LastStatus = message;
            OnStatus?.Invoke(message);
        }

        private static string Explain(Exception e)
        {
            string text = e.Message ?? "";
            if (text.Contains("not linked") || text.Contains("projectId") || text.Contains("Project ID"))
                return "This project isn't linked to Unity Cloud (Edit > Project Settings > Services).";
            if (text.Contains("404") || text.Contains("not found") || text.Contains("NotFound"))
                return "No table with that code. Check the letters and try again.";
            if (text.Contains("full") || text.Contains("Full"))
                return "That table is full (6 players).";
            if (text.Contains("locked") || text.Contains("Locked"))
                return "That game has already started.";
            if (IsTimeout(e))
                return "Unity's servers didn't answer in time. Check your internet (a school or office network, VPN or firewall can block it) and try again.";
            return "Couldn't connect. Check the connection and make sure both devices use the same game version.";
        }
    }
}
