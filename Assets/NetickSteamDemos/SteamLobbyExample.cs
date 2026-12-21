using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Netick.Unity;
using Netick.Transports.Facepunch;
using Netick.Transports.Facepunch.Extras;
using Network = Netick.Unity.Network;
using Steamworks;
using Steamworks.Data;
using System.Linq;

public partial class SteamLobbyExample : MonoBehaviour
{
    public enum SessionMode
    {
        HostClient,
        HostMigration,
        Peer
    }

    public enum DistanceFilter
    {
        Close,
        Default,
        Far,
        WorldWide
    }

    public enum LobbyType
    {
        Public,
        FriendsOnly,
        Private
    }

    public const string LobbyNameKey = "LobbyName";
    public const string LobbyLocationKey = "PingLocation";
    public static event Action<Lobby> OnLobbyEnteredEvent;
    public static event Action OnLobbyLeftEvent;
    public static event Action OnLobbySearchStart;
    public static event Action<List<Lobby>> OnLobbySearchFinished;
    public static event Action OnGameServerShutdown;
    public static Lobby CurrentLobby;
    private SteamId _lobbyOwner;
    private bool _creating;
    private static bool _joiningLobby;
    private float _nextRefresh;
    private bool _callbacksInitialized;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void OnLoad()
    {
        CurrentLobby = default;
        _joiningLobby = false;
        OnLobbyEnteredEvent = delegate { };
        OnLobbyLeftEvent = delegate { };
        OnLobbySearchStart = delegate { };
        OnLobbySearchFinished = delegate { };
        OnGameServerShutdown = delegate { };
    }

    [SerializeField] bool AutoStartServerWithLobby = true;
    [SerializeField] bool LeaveLobbyWhenHostLeaves = true;

    [Header("Lobby Host Settings")]
    [SerializeField] private SessionMode HostMode = SessionMode.HostClient;
    [SerializeField] int NumberOfSlots = 16;

    [Header("Lobby Search Settings")]
    [Tooltip("Use the same value on both machines to find each other on Steam App ID 480.")]
    [SerializeField] string GameName = "Netick3-Facepunch";
    [SerializeField] DistanceFilter LobbySearchDistance = DistanceFilter.WorldWide;
    [SerializeField] int MinimumSlotsAvailable = 1;

    [Header("Netick Settings")]
    [SerializeField] FacepunchTransportProvider Transport;
    [SerializeField] GameObject SandboxPrefab;
    [SerializeField] int Port = 4050;
    [SerializeField] NetworkObject[] Prefabs;

    public static SteamId SteamID => SteamClient.SteamId;

    #region callbacks

    private void Start()
    {
        if (SteamClient.IsValid)
            InitLobbyCallbacks();
        else
            SteamInitializer.OnInitialize += InitLobbyCallbacks;
    }

    void OnDestroy()
    {
        SteamInitializer.OnInitialize -= InitLobbyCallbacks;
        if (!_callbacksInitialized)
            return;

        SteamFriends.OnGameLobbyJoinRequested -= JoinRequested;
        SteamMatchmaking.OnLobbyCreated -= OnLobbyCreated;
        SteamMatchmaking.OnLobbyEntered -= OnLobbyEntered;
        SteamMatchmaking.OnLobbyMemberLeave -= OnMemberLeft;
        SteamMatchmaking.OnLobbyMemberDisconnected -= OnMemberLeft;
        SteamMatchmaking.OnLobbyDataChanged -= RefreshLobby;
        _sandbox?.Shutdown();
    }

    private void InitLobbyCallbacks()
    {
        if (_callbacksInitialized)
            return;

        _callbacksInitialized = true;
        SteamNetworkingUtils.InitRelayNetworkAccess();
        SteamFriends.OnGameLobbyJoinRequested += JoinRequested;
        SteamMatchmaking.OnLobbyCreated += OnLobbyCreated;
        SteamMatchmaking.OnLobbyEntered += OnLobbyEntered;
        SteamMatchmaking.OnLobbyMemberLeave += OnMemberLeft;
        SteamMatchmaking.OnLobbyMemberDisconnected += OnMemberLeft;
        SteamMatchmaking.OnLobbyDataChanged += RefreshLobby;

        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            if (args[i].Equals("+connect_lobby", StringComparison.OrdinalIgnoreCase) &&
                ulong.TryParse(args[i + 1], out ulong id) && id != 0)
            {
                _ = JoinLobby(id);
                break;
            }
        }
    }

    private void JoinRequested(Lobby lobby, SteamId friend)
    {
        if (_creating || _joiningLobby || CurrentLobby.Id == lobby.Id)
            return;
        LeaveLobby();
        _ = JoinLobby(lobby.Id);
    }

    private void OnLobbyEntered(Lobby lobby)
    {
        CurrentLobby = lobby;
        _lobbyOwner = lobby.Owner.Id;
        OnLobbyEnteredEvent?.Invoke(lobby);
        RefreshLobby(lobby);
    }

    private void OnMemberLeft(Lobby lobby, Friend friend)
    {
        if (lobby.Id != CurrentLobby.Id || friend.Id != _lobbyOwner)
            return;
        if (Mode == SessionMode.HostClient && LeaveLobbyWhenHostLeaves)
            LeaveLobby();
        else
            RefreshLobby(lobby);
    }

    private void Update()
    {
        if (!SteamClient.IsValid || CurrentLobby.Id == 0 || Time.unscaledTime < _nextRefresh)
            return;

        _nextRefresh = Time.unscaledTime + 0.5f;
        RefreshLobby(CurrentLobby);
    }

    #endregion

    #region lobby

    LobbyType _lobbyType;
    public LobbyType CurrentLobbyType => _lobbyType;
    public async void SearchPublicLobbies()
    {
        OnLobbySearchStart?.Invoke();

        if (!SteamClient.IsValid)
            return;

        LobbyQuery query = SteamMatchmaking.LobbyList.WithSlotsAvailable(MinimumSlotsAvailable).WithKeyValue("GameName", GameName);

        query = LobbySearchDistance switch
        {
            DistanceFilter.Close => query.FilterDistanceClose(),
            DistanceFilter.Far => query.FilterDistanceFar(),
            DistanceFilter.WorldWide => query.FilterDistanceWorldwide(),
            _ => query
        };

        var lobbies = await query.RequestAsync() ?? Array.Empty<Lobby>();
        if (!this || !SteamClient.IsValid)
            return;

        var matches = lobbies.Where(l => l.MemberCount > 0 && TryGetMode(l, out _)).Distinct().ToList();

        OnLobbySearchFinished?.Invoke(matches);
    }

    public void CreateLobby(LobbyType lobbyType = LobbyType.Public)
    {
        if (!SteamClient.IsValid || CurrentLobby.Id != 0 || Network.IsRunning || _creating || _joiningLobby)
            return;

        _creating = true;
        _lobbyMode = HostMode;
        _lobbyType = lobbyType;
        _ = SteamMatchmaking.CreateLobbyAsync(NumberOfSlots);
    }

    public void CreateLobby(int lobbyType = 0)
    {
        CreateLobby((LobbyType)lobbyType);
    }

    void OnLobbyCreated(Result status, Lobby lobby)
    {
        _creating = false;
        if (status != Result.OK)
        {
            Debug.LogWarning($"Steam lobby creation failed: {status}");
            return;
        }
        CurrentLobby = lobby;
        _lobbyOwner = SteamID;

        lobby.SetData("GameName", GameName);
        lobby.SetData(ModeKey, Mode.ToString());
        UpdateOwnerDetails();
        lobby.MaxMembers = NumberOfSlots;

        SetLobbyType();
        lobby.SetJoinable(true);

        if (AutoStartServerWithLobby)
            StartGameServer();
    }

    private void UpdateOwnerDetails()
    {
        CurrentLobby.SetData(LobbyNameKey, $"{SteamClient.Name}'s lobby");
        WaitForPingLocation(CurrentLobby.Id);
    }

    async void WaitForPingLocation(SteamId lobbyId)
    {
        await SteamNetworkingUtils.WaitForPingDataAsync();

        if (!this || !SteamClient.IsValid || CurrentLobby.Id != lobbyId || !CurrentLobby.IsOwnedBy(SteamID))
            return;

        var pingLocation = SteamNetworkingUtils.LocalPingLocation;
        if (pingLocation.HasValue)
            CurrentLobby.SetData(LobbyLocationKey, pingLocation.Value.ToString());
    }

    public void ChangeLobbyType(LobbyType _newType)
    {
        _lobbyType = _newType;
        SetLobbyType();
    }

    void SetLobbyType()
    {
        switch (_lobbyType)
        {
            case LobbyType.Public:
                CurrentLobby.SetPublic();
                break;
            case LobbyType.FriendsOnly:
                CurrentLobby.SetFriendsOnly();
                break;
            case LobbyType.Private:
                CurrentLobby.SetPrivate();
                break;
            default:
                break;
        }
    }

    public static async Task JoinLobby(ulong id)
    {
        if (_joiningLobby || !SteamClient.IsValid || CurrentLobby.Id != 0 || id == 0 || Network.IsRunning)
            return;

        _joiningLobby = true;
        try
        {
            if (!(await SteamMatchmaking.JoinLobbyAsync(id)).HasValue)
                Debug.LogWarning("Could not join the Steam lobby.");
        }
        finally
        {
            _joiningLobby = false;
        }
    }

    public void LeaveLobby()
    {
        if (!SteamClient.IsValid || CurrentLobby.Id == 0)
            return;
        if (CurrentLobby.IsOwnedBy(SteamID) && !TransferSession())
        {
            CurrentLobby.SetJoinable(false);
            CurrentLobby.SetPrivate();
            EndSession();
        }

        _sandbox?.Shutdown();
        _seenSession = null;
        var previous = CurrentLobby;
        CurrentLobby = default;
        _lobbyOwner = default;
        previous.Leave();
        OnLobbyLeftEvent?.Invoke();
    }

    #endregion

    public static void OpenInviteFriendsMenu()
    {
        if (!SteamClient.IsValid || CurrentLobby.Id == 0)
            return;

        SteamFriends.OpenGameInviteOverlay(CurrentLobby.Id);
    }

    public static string GetUserName()
    {
        if (!SteamClient.IsValid)
            return "";

        return SteamClient.Name;
    }
}