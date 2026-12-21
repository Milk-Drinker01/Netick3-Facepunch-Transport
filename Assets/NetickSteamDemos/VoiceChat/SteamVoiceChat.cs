using System.Buffers.Binary;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Netick;
using Netick.Unity;
using Steamworks;
using System.IO;
using System;

namespace Netick.Transports.Facepunch.Extras
{
    public class SteamVoiceChat : NetickBehaviour
    {
        private const byte VoiceDataID = 0;
        private const int HeaderSize = 1 + sizeof(int);
        private const int MaxPacketSize = 896;
        private readonly List<(NetworkPlayerId peer, long slot)> _connections = new();

        private enum VoicePollType
        {
            Update,
            FixedUpdate
        }

        [SerializeField]
        private VoicePollType VoicePollMethod = VoicePollType.FixedUpdate;

        private readonly MemoryStream localVoiceStream = new(4096);
        private readonly MemoryStream compressedDataReceived = new(MaxPacketSize);
        private readonly MemoryStream uncompressedDataReceived = new();
        private readonly byte[] packet = new byte[MaxPacketSize];

        public override void NetworkStart()
        {
            Sandbox.Events.OnDataReceived += OnDataReceived;
            Sandbox.Events.OnShutdown += StopRecording;
        }

        public override void NetworkDestroy()
        {
            Sandbox.Events.OnDataReceived -= OnDataReceived;
            Sandbox.Events.OnShutdown -= StopRecording;
            StopRecording(Sandbox);
        }

        private void StopRecording(NetworkSandbox sandbox)
        {
            if (SteamClient.IsValid && sandbox.IsPrimary)
                SteamUser.VoiceRecord = false;
        }

        public override void NetworkUpdate()
        {
            if (VoicePollMethod == VoicePollType.Update)
                CheckAndSendVoiceData();
        }

        public override void NetworkFixedUpdate()
        {
            if (VoicePollMethod == VoicePollType.FixedUpdate)
                CheckAndSendVoiceData();
        }

        void CheckAndSendVoiceData()
        {
            if (!Sandbox.IsPrimary || !SteamClient.IsValid || Sandbox.IsResimulating)
                return;

            bool record = Sandbox.InputEnabled && Keyboard.current != null && Keyboard.current.vKey.isPressed;
            if (SteamUser.VoiceRecord != record)
                SteamUser.VoiceRecord = record;
            if (!SteamUser.HasVoiceData || !Sandbox.LocalPeer.IsValid)
                return;

            localVoiceStream.SetLength(0);
            int length = SteamUser.ReadVoiceData(localVoiceStream);
            if (length <= 0 || length > MaxPacketSize - HeaderSize)
                return;

            packet[0] = VoiceDataID;
            BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(1), Sandbox.LocalPeer.Id);
            localVoiceStream.GetBuffer().AsSpan(0, length).CopyTo(packet.AsSpan(HeaderSize));
            var data = packet.AsSpan(0, HeaderSize + length);
            SendToPeers(Sandbox.LocalPeer, data);
        }

        private void OnDataReceived(NetworkSandbox sandbox, NetworkPlayerId sender, ReadOnlySpan<byte> data)
        {
            if (data.Length <= HeaderSize || data.Length > MaxPacketSize || data[0] != VoiceDataID)
                return;

            if (sandbox.StartMode == NetworkStartMode.Peer)
            {
                if (!sandbox.HasPlayer(sender))
                    return;
            }
            else if (sandbox.IsServer)
            {
                if (!sandbox.HasPlayer(sender))
                    return;

                // only the server can relay another player's voice
                data.CopyTo(packet);
                BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(1), sender.Id);
                SendToPeers(sender, packet.AsSpan(0, data.Length));
            }
            else
            {
                sender = new NetworkPlayerId(BinaryPrimitives.ReadInt32LittleEndian(data.Slice(1)));
                if (!sandbox.HasPlayer(sender))
                    return;
            }

            if (SteamClient.IsValid && sandbox.TryGetPlayerObject<SteamVoiceClient>(sender, out var speaker))
                DecompressVoice(speaker, data.Slice(HeaderSize));
        }

        private void SendToPeers(NetworkPlayerId sender, ReadOnlySpan<byte> data)
        {
            Sandbox.GetConnections(_connections);
            foreach (var (peer, _) in _connections)
                if (peer != sender)
                    Sandbox.SendData(peer, data, reliable: false);
        }

        private void DecompressVoice(SteamVoiceClient speaker, ReadOnlySpan<byte> data)
        {
            compressedDataReceived.SetLength(0);
            compressedDataReceived.Write(data);
            compressedDataReceived.Position = 0;
            uncompressedDataReceived.SetLength(0);
            int written = SteamUser.DecompressVoice(compressedDataReceived, data.Length, uncompressedDataReceived);
            if (written > 0)
                speaker.VoiceDataReceived(uncompressedDataReceived.GetBuffer(), written);
        }
    }
}