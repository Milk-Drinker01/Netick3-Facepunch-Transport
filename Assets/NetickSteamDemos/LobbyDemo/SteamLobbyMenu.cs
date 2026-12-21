using Steamworks.Data;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Netick.Examples.Steam
{
    public class SteamLobbyMenu : MonoBehaviour
    {
        public static SteamLobbyMenu instance;

        [SerializeField] private GameObject _eventSystem;
        public GameObject SearchMenu;
        public GameObject LobbyMenu;
        public GameObject LobbyContent;
        public GameObject LobbyInfoPrefab;
        public Button StartServerButton;
        public Button ConnectToServerButton;
        public Button StopServerButton;

        private readonly Stack<SteamLobbyButton> _lobbyPool = new();
        private readonly List<SteamLobbyButton> _activeLobbyButtons = new();
        private SteamLobbyExample _launcher;

        private SteamLobbyButton GetLobbyButton()
        {
            while (_lobbyPool.TryPop(out var button))
                if (button != null)
                    return button;

            var lobbyGO = Instantiate(LobbyInfoPrefab, LobbyContent.transform);
            return lobbyGO.GetComponent<SteamLobbyButton>();
        }

        private void Awake()
        {
            if (instance == null)
            {
                instance = this;
                DontDestroyOnLoad(gameObject);
                _launcher = FindFirstObjectByType<SteamLobbyExample>();
                _eventSystem.transform.SetParent(transform, false);
                _eventSystem.SetActive(true);
                SteamLobbyExample.OnLobbyEnteredEvent += JoinedLobby;
                SteamLobbyExample.OnLobbyLeftEvent += LeftLobby;
                SteamLobbyExample.OnLobbySearchStart += ClearLobbyList;
                SteamLobbyExample.OnLobbySearchFinished += UpdateLobbyList;
                SteamLobbyExample.OnGameServerShutdown += ResetLobbyCamera;
            }
            else
                Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (instance != this)
                return;

            instance = null;
            SteamLobbyExample.OnLobbyEnteredEvent -= JoinedLobby;
            SteamLobbyExample.OnLobbyLeftEvent -= LeftLobby;
            SteamLobbyExample.OnLobbySearchStart -= ClearLobbyList;
            SteamLobbyExample.OnLobbySearchFinished -= UpdateLobbyList;
            SteamLobbyExample.OnGameServerShutdown -= ResetLobbyCamera;
        }

        private void Update()
        {
            if (!LobbyMenu.activeSelf || _launcher == null)
                return;

            bool playing = _launcher.IsPlaying;
            StartServerButton.interactable = _launcher.IsOwner && !playing;
            ConnectToServerButton.interactable = _launcher.CanConnect;
            StopServerButton.interactable = playing;
        }

        private void ClearLobbyList()
        {
            for (int i = 0; i < _activeLobbyButtons.Count; i++)
            {
                _activeLobbyButtons[i].gameObject.SetActive(false);
                _lobbyPool.Push(_activeLobbyButtons[i]);
            }
            _activeLobbyButtons.Clear();
        }

        private void UpdateLobbyList(List<Lobby> lobbies)
        {
            ClearLobbyList();
            foreach (var lobby in lobbies)
            {
                SteamLobbyButton lobbyButton = GetLobbyButton();
                _activeLobbyButtons.Add(lobbyButton);
                lobbyButton.gameObject.SetActive(true);
                lobbyButton.SetupButton(lobby);
            }
        }

        public void JoinedLobby(Lobby lobby)
        {
            SearchMenu.SetActive(false);
            LobbyMenu.SetActive(true);
        }

        public void LeftLobby()
        {
            ClearLobbyList();
            SearchMenu.SetActive(true);
            LobbyMenu.SetActive(false);
        }

        private void ResetLobbyCamera()
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.transform.SetParent(null);
                // the next session loads its camera before unloading this scene
                if (cam.TryGetComponent<AudioListener>(out var listener))
                    listener.enabled = false;
            }

            Cursor.lockState = CursorLockMode.Confined;
            Cursor.visible = true;
        }
    }
}