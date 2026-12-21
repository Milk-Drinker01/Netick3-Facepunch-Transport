using Netick.Unity;
using Steamworks.Data;
using UnityEngine;

namespace Netick.Transports.Facepunch
{
    [CreateAssetMenu(fileName = "FacepunchTransport", menuName = "Netick/Transport/FacepunchTransport", order = 2)]
    public class FacepunchTransportProvider : NetworkTransportProvider
    {
        [Tooltip("Steam send mode for Netick datagrams.")]
        [SerializeField]
        SendType SteamDataSendType = SendType.NoNagle;

        [Tooltip("Flush after each datagram. NoNagle already bypasses the send delay.")]
        [SerializeField]
        bool FlushMessages;

        [SerializeField]
        LogLevel logLevel = LogLevel.Error;

        public override INetworkTransport MakeTransportInstance() => new FacepunchTransport(SteamDataSendType, FlushMessages, logLevel);

        /// <summary>Use the same session identifier and virtual port on every lobby member.</summary>
        public FacepunchTransport CreateForLobby(Lobby lobby, string sessionId, bool peerToPeer)
        {
            return new FacepunchTransport(SteamDataSendType, FlushMessages, logLevel, lobby, sessionId, peerToPeer);
        }
    }
}
