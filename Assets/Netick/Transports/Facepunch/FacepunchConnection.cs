using System;
using Steamworks;
using Steamworks.Data;

namespace Netick.Transports.Facepunch
{
    internal sealed class FacepunchConnection : IConnectionManager
    {
        private readonly FacepunchTransport _transport;
        private readonly ConnectionManager _dialer;
        public readonly Connection Connection;
        public readonly ulong PlayerSteamID;

        public int Id => unchecked((int)Connection.Id);
        public bool Connected { get; set; }
        public bool Closed { get; private set; }
        public bool Outgoing => _dialer != null;

        public FacepunchConnection(FacepunchTransport transport, Connection connection, ulong steamId, ConnectionManager dialer = null)
        {
            _transport = transport;
            _dialer = dialer;
            Connection = connection;
            PlayerSteamID = steamId;
        }

        public void Poll()
        {
            if (Connected && !Closed)
                _dialer?.Receive();
        }

        public void Close()
        {
            if (Closed)
                return;
            Closed = true;
            if (_dialer != null)
                _dialer.Interface = null;
            if (!SteamClient.IsValid)
                return;
            if (_dialer != null)
                _dialer.Close();
            else
                Connection.Close();
        }

        void IConnectionManager.OnConnecting(ConnectionInfo info) { }

        void IConnectionManager.OnConnected(ConnectionInfo info)
        {
            if (info.Identity.SteamId.Value == PlayerSteamID)
                _transport.Opened(this);
            else
                _transport.Disconnect(Id);
        }

        void IConnectionManager.OnDisconnected(ConnectionInfo info)
        {
            _transport.Closed(this, info.EndReason);
        }

        void IConnectionManager.OnMessage(IntPtr data, int size, long messageNum, long recvTime, int channel)
        {
            _transport.Receive(this, data, size);
        }

        public unsafe void Send(ReadOnlySpan<byte> data, SendType sendType, bool flush)
        {
            fixed (byte* ptr = data)
                Connection.SendMessage((IntPtr)ptr, data.Length, sendType);
            if (flush)
                Connection.Flush();
        }
    }
}
