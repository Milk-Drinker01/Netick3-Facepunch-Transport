using System;
using System.Linq;
using Netick;
using Netick.Transports.Facepunch;
using Netick.Unity;
using Steamworks;
using Steamworks.Data;
using UnityEngine;
using Network = Netick.Unity.Network;

public partial class SteamLobbyExample
{
    private const string ModeKey = "Netick.Mode";
    private const string SessionKey = "Netick.Game";
    private NetworkSandbox _sandbox;
    private string _seenSession;
    private string _activeSession;
    private float _joinDeadline;
    private bool _starting;

    private SessionMode _lobbyMode;

    public SessionMode Mode => CurrentLobby.Id == 0 ? HostMode : _lobbyMode;
    public bool IsOwner => SteamClient.IsValid && CurrentLobby.Id != 0 && _lobbyOwner == SteamID;
    public bool IsPlaying => _sandbox != null && _sandbox.IsRunning;
    public bool IsMigrating => IsPlaying && _sandbox.IsMigratingHost;
    public bool IsJoining => IsPlaying && (_sandbox.IsAwaitingSession || !_sandbox.LocalPeer.IsValid);
    public bool CanConnect => !IsOwner && !IsPlaying && !string.IsNullOrEmpty(_seenSession);

    public void SelectMode(SessionMode mode)
    {
        if (!_creating && CurrentLobby.Id == 0)
            HostMode = mode;
    }

    public static bool TryGetMode(Lobby lobby, out SessionMode mode)
    {
        return Enum.TryParse(lobby.GetData(ModeKey), out mode) && mode >= SessionMode.HostClient && mode <= SessionMode.Peer;
    }

    private void RefreshLobby(Lobby lobby)
    {
        if (_starting || !SteamClient.IsValid || lobby.Id == 0 || lobby.Id != CurrentLobby.Id || !TryGetMode(lobby, out var mode))
            return;

        _lobbyMode = mode;
        var owner = lobby.Owner.Id;
        if (owner == 0)
            return;

        bool changedOwner = owner != _lobbyOwner;
        _lobbyOwner = owner;
        string session = lobby.GetData(SessionKey);
        if (changedOwner && Mode == SessionMode.HostClient && LeaveLobbyWhenHostLeaves)
        {
            LeaveLobby();
            return;
        }

        if (changedOwner && IsOwner)
        {
            UpdateOwnerDetails();
            if (Mode == SessionMode.HostClient || (!IsPlaying && !TransferSession()))
            {
                EndSession();
                return;
            }
        }

        if (IsPlaying && session != _activeSession)
            _sandbox.Shutdown();

        if (IsJoining && !IsMigrating && Time.unscaledTime > _joinDeadline)
        {
            Debug.LogWarning("Timed out joining the Netick session.");
            _sandbox.Shutdown();
        }

        if (session == _seenSession)
            return;
        _seenSession = session;
        if (AutoStartServerWithLobby && CanConnect)
            ConnectToGameServer();
    }

    private bool TransferSession()
    {
        if (Mode == SessionMode.HostClient || string.IsNullOrEmpty(_seenSession))
            return false;

        foreach (var member in CurrentLobby.Members)
        {
            if (member.Id == SteamID || !FacepunchTransport.IsPlaying(CurrentLobby, member, _seenSession))
                continue;
            if (IsPlaying && !_sandbox.Players.Any(p => _sandbox.IdentityOf(p) == member.Id.Value))
                continue;

            CurrentLobby.Owner = member;
            return true;
        }
        return false;
    }

    public void StartGameServer()
    {
        if (_starting || !IsOwner || !CurrentLobby.IsOwnedBy(SteamID) || Network.IsRunning)
            return;

        string session = Guid.NewGuid().ToString("N");
        StartSession(session);
        _seenSession = session;
        if (!CurrentLobby.SetData(SessionKey, session))
        {
            _sandbox.Shutdown();
            _seenSession = null;
            Debug.LogError("Steam could not announce the session.");
            return;
        }
        if (Mode != SessionMode.Peer)
            CurrentLobby.SetGameServer(SteamID);
    }

    public void ConnectToGameServer()
    {
        if (!_starting && SteamClient.IsValid && CurrentLobby.Id != 0 && CanConnect && !Network.IsRunning)
            StartSession(_seenSession);
    }

    private void StartSession(string session)
    {
        bool mesh = Mode == SessionMode.Peer;
        var config = NetickConfig.Default != null ? Instantiate(NetickConfig.Default) : ScriptableObject.CreateInstance<NetickConfig>();
        config.HostMigration = Mode == SessionMode.HostMigration;
        config.Authoritative = !mesh;
        if (config.HostMigration)
        {
            config.MigrationSnapshotSeconds = 1f;
            config.MigrationWaitSeconds = 60f;
        }

        _starting = true;
        try
        {
            _sandbox = Network.Start(new SandboxLaunchData
            {
                Mode = mesh ? NetworkStartMode.Peer : IsOwner ? NetworkStartMode.Host : NetworkStartMode.Client,
                Transport = Transport.CreateForLobby(CurrentLobby, session, mesh),
                Port = Port,
                Config = config,
                SandboxPrefab = SandboxPrefab,
                Prefabs = Prefabs
            });
            _activeSession = session;
            _joinDeadline = Time.unscaledTime + 60f;
            _sandbox.Events.OnShutdown += OnNetickShutdown;
            _sandbox.Events.OnBecameHost += OnBecameHost;
            _sandbox.Events.OnConnectFailed += OnConnectFailed;
            _sandbox.Events.OnDisconnectedFromServer += (sandbox, _) => sandbox.Shutdown();
        }
        finally
        {
            _starting = false;
            Destroy(config);
        }
    }

    private static void OnConnectFailed(NetworkSandbox sandbox, ConnectionFailedReason reason)
    {
        if (!sandbox.IsMigratingHost && (reason == ConnectionFailedReason.Incompatible || sandbox.IsAwaitingSession))
            sandbox.Shutdown();
    }

    private void OnBecameHost(NetworkSandbox sandbox)
    {
        if (!SteamClient.IsValid || CurrentLobby.Id == 0 || !CurrentLobby.IsOwnedBy(SteamID))
            return;

        _lobbyOwner = SteamID;
        UpdateOwnerDetails();
        if (sandbox.IsServer)
            CurrentLobby.SetGameServer(SteamID);
    }

    private void EndSession()
    {
        CurrentLobby.SetData(SessionKey, "");
        if (Mode != SessionMode.Peer)
            CurrentLobby.SetGameServer("127.0.0.1", 0);
        _seenSession = null;
    }

    public void DisconnectFromServer()
    {
        if (IsOwner && CurrentLobby.IsOwnedBy(SteamID))
            EndSession();
        _sandbox?.Shutdown();
    }

    private void OnNetickShutdown(NetworkSandbox sandbox)
    {
        _activeSession = null;
        _sandbox = null;
        OnGameServerShutdown?.Invoke();
    }
}
