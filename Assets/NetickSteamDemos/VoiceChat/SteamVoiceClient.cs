using UnityEngine;
using System.Threading;
using Netick.Unity;
using Steamworks;

namespace Netick.Transports.Facepunch.Extras
{
    public class SteamVoiceClient : NetworkBehaviour
    {
        [SerializeField]
        public float ChatVolume = 1;

        [SerializeField]
        private AudioSource source;

        private float[] voiceBuffer;
        private int readIndex;
        private int writeIndex;
        private AudioClip _clip;

        public override void NetworkStart()
        {
            if (IsInputOwner || !SteamClient.IsValid)
                return;

            int rate = (int)SteamUser.OptimalSampleRate;
            voiceBuffer = new float[rate];
            readIndex = writeIndex = 0;
            _clip = AudioClip.Create("VoiceData", 256, 1, rate, true, OnAudioRead);
            source.clip = _clip;
            source.loop = true;
            source.Play();
        }

        public override void NetworkDestroy()
        {
            if (_clip == null)
                return;
            source.Stop();
            source.clip = null;
            Destroy(_clip);
            _clip = null;
        }

        private void OnDestroy()
        {
            if (_clip != null)
                Destroy(_clip);
        }

        private void OnAudioRead(float[] data)
        {
            int end = Volatile.Read(ref writeIndex);
            int read = readIndex;
            for (int i = 0; i < data.Length; ++i)
            {
                if (read == end)
                    data[i] = 0;
                else
                {
                    data[i] = voiceBuffer[read] * ChatVolume;
                    read = (read + 1) % voiceBuffer.Length;
                }
            }
            Volatile.Write(ref readIndex, read);
        }

        public void VoiceDataReceived(byte[] uncompressed, int length)
        {
            if (voiceBuffer == null)
                return;
            int read = Volatile.Read(ref readIndex);
            int write = writeIndex;
            for (int i = 0; i + 1 < length; i += 2)
            {
                int next = (write + 1) % voiceBuffer.Length;
                if (next == read)
                    break;
                voiceBuffer[write] = (short)(uncompressed[i] | uncompressed[i + 1] << 8) / 32768f;
                write = next;
            }
            Volatile.Write(ref writeIndex, write);
        }
    }
}
