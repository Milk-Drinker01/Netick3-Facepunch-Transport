using System;
using System.Collections.Generic;
using System.Globalization;
using Steamworks;
using Steamworks.Data;
using UnityEngine;

namespace Netick.Transports.Facepunch
{
    /// <summary>Netick datagrams over Steam relay sockets. Addresses are Steam IDs.</summary>
    public sealed partial class FacepunchTransport : INetworkTransport, INetworkDialer, ITransportIdentity,
        ITransportAddresses, ITransportRoom, ISocketManager
    {
        #region transport

        private readonly SendType _sendType;
        private readonly bool _forceFlush;
        private readonly LogLevel _logLevel;
        private readonly Dictionary<int, FacepunchConnection> _connections = new();
        private readonly Dictionary<ulong, FacepunchConnection> _bySteamId = new();
        private readonly List<FacepunchConnection> _outgoing = new();
        private readonly Queue<(FacepunchConnection link, bool opened, NetConnectionEnd reason)> _changes = new();

        private ITransportHost _host;
        private SocketManager _listener;
        private int _port;

        public ulong LocalIdentity => SteamClient.IsValid ? SteamClient.SteamId.Value : 0;

        public FacepunchTransport(SendType sendType, bool forceFlush, LogLevel logLevel = LogLevel.Error)
        {
            _sendType = sendType;
            _forceFlush = forceFlush;
            _logLevel = logLevel;
        }

        public void Start(ITransportHost host, bool isServer, int port)
        {
            if (_host != null)
                throw new InvalidOperationException("Transport is already running.");
            if (!SteamClient.IsValid)
                throw new InvalidOperationException("Initialize SteamClient before starting the Facepunch transport.");

            _host = host ?? throw new ArgumentNullException(nameof(host));
            _port = port;
            try
            {
                if (isServer || InRoom)
                {
                    _listener = SteamNetworkingSockets.CreateRelaySocket<SocketManager>(port);
                    _listener.Interface = this;
                }
                JoinSession();
            }
            catch
            {
                Stop();
                throw;
            }
        }

        public void Stop()
        {
            if (_host == null)
                return;

            _host = null;
            LeaveSession();
            if (_listener != null)
                _listener.Interface = null;
            foreach (var link in _connections.Values)
                link.Close();
            if (SteamClient.IsValid)
                _listener?.Close();

            _listener = null;
            _connections.Clear();
            _bySteamId.Clear();
            _outgoing.Clear();
            _changes.Clear();
        }

        private void Track(FacepunchConnection link)
        {
            _connections.Add(link.Id, link);
            _bySteamId.Add(link.PlayerSteamID, link);
            if (link.Outgoing)
                _outgoing.Add(link);
        }

        internal void Opened(FacepunchConnection link) => _changes.Enqueue((link, true, default));

        internal void Closed(FacepunchConnection link, NetConnectionEnd reason)
        {
            if (link.Closed)
                return;
            link.Close();
            _changes.Enqueue((link, false, reason));
        }

        public void Poll()
        {
            while (_host != null && _changes.TryDequeue(out var change))
            {
                var link = change.link;
                if (change.opened)
                {
                    if (link.Closed || link.Connected)
                        continue;
                    link.Connected = true;
                    if (_logLevel <= LogLevel.Developer)
                        Debug.Log($"Connected to Steam user {link.PlayerSteamID}.");
                    _host.TransportConnected(link.Id);
                    continue;
                }

                _connections.Remove(link.Id);
                _bySteamId.Remove(link.PlayerSteamID);
                _outgoing.Remove(link);
                if (link.Connected)
                    _host.TransportDisconnected(link.Id);
                // room dials retry until both members see the same lobby data
                else if (link.Outgoing && !InRoom)
                    _host.TransportConnectFailed(change.reason is NetConnectionEnd.Remote_Timeout or NetConnectionEnd.Misc_Timeout
                        ? ConnectionFailedReason.Timeout : ConnectionFailedReason.Refused);
            }

            _listener?.Receive();
            for (int i = 0; i < _outgoing.Count; i++)
                _outgoing[i].Poll();
        }

        public void Send(int connectionId, ReadOnlySpan<byte> data)
        {
            if (_connections.TryGetValue(connectionId, out var connection) && connection.Connected && !connection.Closed)
                connection.Send(data, _sendType, _forceFlush);
        }

        public void Disconnect(int connectionId)
        {
            if (!_connections.TryGetValue(connectionId, out var link) || link.Closed)
                return;
            if (link.Connected && SteamClient.IsValid)
                link.Connection.Flush();
            Closed(link, NetConnectionEnd.App_Generic);
        }

        public bool TryGetRemoteIdentity(int connectionId, out ulong identity)
        {
            identity = _connections.TryGetValue(connectionId, out var link) ? link.PlayerSteamID : 0;
            return identity != 0;
        }

        public string RemoteAddress(int connectionId) => TryGetRemoteIdentity(connectionId, out var identity)
            ? identity.ToString(CultureInfo.InvariantCulture) : null;

        internal unsafe void Receive(FacepunchConnection link, IntPtr data, int size)
        {
            if (size > 0 && link.Connected && !link.Closed)
                _host.ReceivePacket(link.Id, new ReadOnlySpan<byte>(data.ToPointer(), size));
        }

        #endregion

        #region incoming connections

        void ISocketManager.OnConnecting(Connection connection, ConnectionInfo info)
        {
            ulong id = info.Identity.SteamId.Value;
            if (_host == null || !CanAccept(id) || connection.Accept() != Result.OK)
            {
                connection.Close();
                return;
            }
            Track(new FacepunchConnection(this, connection, id));
        }

        void ISocketManager.OnConnected(Connection connection, ConnectionInfo info)
        {
            if (_connections.TryGetValue(unchecked((int)connection.Id), out var link))
                Opened(link);
        }

        void ISocketManager.OnDisconnected(Connection connection, ConnectionInfo info)
        {
            if (_connections.TryGetValue(unchecked((int)connection.Id), out var link))
                Closed(link, info.EndReason);
        }

        void ISocketManager.OnMessage(Connection connection, NetIdentity identity, IntPtr data, int size, long messageNum, long recvTime, int channel)
        {
            if (_connections.TryGetValue(unchecked((int)connection.Id), out var link))
                Receive(link, data, size);
        }

        #endregion

        #region outgoing connections

        public void Connect(string address, int port)
        {
            if (_host == null || _listener != null || _outgoing.Count != 0)
                throw new InvalidOperationException("Connect requires an idle Facepunch client.");
            if (!ulong.TryParse(address, NumberStyles.None, CultureInfo.InvariantCulture, out ulong id) || id == 0)
                throw new ArgumentException("Expected a Steam ID.", nameof(address));

            if (port != 0)
                _port = port;
            Dial(id);
        }

        private void Dial(ulong id)
        {
            var manager = SteamNetworkingSockets.ConnectRelay<ConnectionManager>(id, _port);
            var link = new FacepunchConnection(this, manager.Connection, id, manager);
            manager.Interface = link;
            Track(link);
            if (_logLevel <= LogLevel.Developer)
                Debug.Log($"Connecting to Steam user {id}.");
        }

        #endregion
    }
}
