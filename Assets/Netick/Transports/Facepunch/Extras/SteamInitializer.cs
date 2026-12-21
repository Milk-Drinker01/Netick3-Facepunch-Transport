using System;
using System.Collections;
using Steamworks;
using UnityEngine;

namespace Netick.Transports.Facepunch.Extras
{
    public class SteamInitializer : MonoBehaviour
    {
        public static event Action OnInitialize;
        public static SteamInitializer instance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void OnLoad()
        {
            OnInitialize = delegate { };
            instance = null;
        }

        [SerializeField]
        protected uint AppID = 480;

        private bool _ownsClient;

        void Awake()
        {
            if (instance == null)
            {
                DontDestroyOnLoad(gameObject);
                instance = this;
                InitSteam();
            }
            else
                Destroy(gameObject);
        }

        public virtual uint GetAppId()
        {
            return AppID;
        }

        public virtual bool IsSteamEnabled()
        {
            return true;
        }

        private void InitSteam()
        {
            if (SteamClient.IsValid)
                return;

            if (!IsSteamEnabled())
                return;

            StartCoroutine(TryStartSteam());

            StartCoroutine(EnsureValidity());
        }

        IEnumerator TryStartSteam()
        {
            while(true)
            {
                try
                {
                    SteamClient.Init(GetAppId(), false);
                    _ownsClient = true;
                    yield break;
                }
                catch (Exception e)
                {
                    Debug.LogWarning($"Steam initialization failed. Check that Steam is running. {e.Message}");
                }
                yield return new WaitForSecondsRealtime(5f);
            }
        }

        IEnumerator EnsureValidity()
        {
            yield return new WaitUntil(() => SteamClient.IsValid);
            Debug.Log("Successfully Initialized Steam");
            OnInitialize?.Invoke();
        }

        private void Update()
        {
            if (_ownsClient && SteamClient.IsValid)
                SteamClient.RunCallbacks();
        }

        private void OnDestroy()
        {
            if (instance != this)
                return;
            instance = null;
            ShutDownSteam();
        }

        void OnApplicationQuit()
        {
            ShutDownSteam();
        }

        protected virtual void ShutDownSteam()
        {
            if (_ownsClient && SteamClient.IsValid)
            {
                _ownsClient = false;
                SteamClient.Shutdown();
            }
        }
    }
}
