using System.Threading.Tasks;
using Steamworks;
using Steamworks.Data;
using UnityEngine;
using UnityEngine.UI;

namespace Netick.Examples.Steam
{
    public class SteamLobbyButton : MonoBehaviour
    {
        public Text LobbyNameText;
        public Text LobbyLatencyText;

        public Lobby AssociatedLobby;

        private int currentGeneration = 0;

        public async void OnPress()
        {
            await SteamLobbyExample.JoinLobby(AssociatedLobby.Id);
        }

        public void SetupButton(Lobby lobby)
        {
            currentGeneration++;
            AssociatedLobby = lobby;

            LobbyNameText.text = lobby.GetData(SteamLobbyExample.LobbyNameKey);
            EstimateLatency(currentGeneration);
        }

        async void EstimateLatency(int generation)
        {
            LobbyLatencyText.text = "-ms";
            await SteamNetworkingUtils.WaitForPingDataAsync();

            if (!this || generation != currentGeneration || !gameObject.activeInHierarchy || !SteamClient.IsValid)
                return;

            string pingStr = AssociatedLobby.GetData(SteamLobbyExample.LobbyLocationKey);
            for (int i = 0; i < 5 && string.IsNullOrEmpty(pingStr); i++)
            {
                AssociatedLobby.Refresh();
                await Task.Delay(1000);
                if (!this || generation != currentGeneration || !gameObject.activeInHierarchy || !SteamClient.IsValid)
                    return;
                pingStr = AssociatedLobby.GetData(SteamLobbyExample.LobbyLocationKey);
            }

            if (string.IsNullOrEmpty(pingStr))
                return;

            var location = NetPingLocation.TryParseFromString(pingStr);
            if (!location.HasValue)
                return;

            int ping = SteamNetworkingUtils.EstimatePingTo(location.Value);
            if (ping == -1)
                return;

            LobbyLatencyText.text = $"{ping} ms";
        }
    }
}