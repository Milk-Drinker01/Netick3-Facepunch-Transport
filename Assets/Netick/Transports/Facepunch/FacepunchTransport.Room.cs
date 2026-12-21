using System;
using Steamworks;
using Steamworks.Data;

namespace Netick.Transports.Facepunch
{
    public sealed partial class FacepunchTransport
    {
        private const string SettingsKey = "Netick.Settings";
        private const string MemberKey = "Netick.Session";
        private readonly Lobby _lobby;
        private readonly string _sessionId;
        private readonly bool _mesh;
        private ulong _activeOwner;

        public bool InRoom => _lobby.Id.Value != 0 && SteamClient.IsValid;

        public ulong RoomOwner
        {
            get
            {
                if (!InRoom)
                    return 0;

                var owner = _lobby.Owner;
                ulong id = owner.Id.Value;
                if (id == 0 || id == _activeOwner)
                    return id;

                // steam can briefly assign the lobby to a spectator between hosts
                if (id != LocalIdentity && !IsPlaying(_lobby, owner, _sessionId))
                    return 0;

                return _activeOwner = id;
            }
        }

        internal FacepunchTransport(SendType sendType, bool flush, LogLevel level, Lobby lobby, string sessionId, bool mesh)
            : this(sendType, flush, level)
        {
            if (lobby.Id.Value == 0 || string.IsNullOrEmpty(sessionId))
                throw new ArgumentException("A Steam lobby and session ID are required.");
            _lobby = lobby;
            _sessionId = sessionId;
            _mesh = mesh;
        }

        public static bool IsPlaying(Lobby lobby, Friend member, string sessionId)
        {
            return !string.IsNullOrEmpty(sessionId) && lobby.GetMemberData(member, MemberKey) == sessionId;
        }

        public bool TryGetSessionSettings(out byte[] settings)
        {
            settings = null;
            if (!InRoom)
                return false;

            string value = _lobby.GetData(SettingsKey);
            // the lobby can outlive several sessions
            if (string.IsNullOrEmpty(value) || !value.StartsWith(_sessionId + ":", StringComparison.Ordinal))
                return false;

            try
            {
                settings = Convert.FromBase64String(value.Substring(_sessionId.Length + 1));
                return settings.Length > 0;
            }
            catch (FormatException)
            {
                return false;
            }
        }

        public void SetSessionSettings(ReadOnlySpan<byte> settings)
        {
            if (!InRoom || RoomOwner != LocalIdentity)
                return;
            if (!_lobby.SetData(SettingsKey, _sessionId + ":" + Convert.ToBase64String(settings)))
                throw new InvalidOperationException("Steam rejected the Netick session settings.");
        }

        public void ConnectToRoom(bool everyone)
        {
            if (!InRoom || _host == null)
                return;

            ulong self = LocalIdentity;
            ulong owner = RoomOwner;
            foreach (var member in _lobby.Members)
            {
                ulong id = member.Id.Value;
                // the higher Steam ID dials each mesh link, even after ownership changes
                if (id == self || (everyone ? id > self : id != owner) || _bySteamId.ContainsKey(id))
                    continue;
                if (IsPlaying(_lobby, member, _sessionId))
                    Dial(id);
            }
        }

        private bool CanAccept(ulong id)
        {
            if (id == 0 || _bySteamId.ContainsKey(id))
                return false;
            if (_sessionId == null)
                return true;
            if (!InRoom || (_mesh ? id <= LocalIdentity : RoomOwner != LocalIdentity))
                return false;

            foreach (var member in _lobby.Members)
                if (member.Id.Value == id)
                    return IsPlaying(_lobby, member, _sessionId);
            return false;
        }

        private void OnMemberLeft(Lobby lobby, Friend member)
        {
            if (lobby.Id == _lobby.Id && _bySteamId.TryGetValue(member.Id.Value, out var link))
                Disconnect(link.Id);
        }

        private void JoinSession()
        {
            if (!InRoom)
                return;
            SteamMatchmaking.OnLobbyMemberLeave += OnMemberLeft;
            SteamMatchmaking.OnLobbyMemberDisconnected += OnMemberLeft;
            _lobby.SetMemberData(MemberKey, _sessionId);
        }

        private void LeaveSession()
        {
            if (_sessionId == null)
                return;
            _activeOwner = 0;
            SteamMatchmaking.OnLobbyMemberLeave -= OnMemberLeft;
            SteamMatchmaking.OnLobbyMemberDisconnected -= OnMemberLeft;
            if (InRoom)
                _lobby.SetMemberData(MemberKey, "");
        }
    }
}
