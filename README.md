# Netick 3 Facepunch Transport

This Unity 6000.3.19f1 URP project uses [Netick for GameObjects](https://github.com/NetickNetworking/NetickForGameObjects) and Unity Pipeline. Unity Package Manager installs both when the project opens.

The transport uses [Facepunch.Steamworks](https://github.com/Facepunch/Facepunch.Steamworks) and SteamNetworkingSockets for all three modes. The bundled Steamworks libraries live in `Assets/Plugins/Facepunch`.

| Host mode | Connections and authority | When the host leaves |
| --- | --- | --- |
| Host / Client | Each client connects to an authoritative host. | The game ends. By default, members also leave the lobby. |
| Host + Migration | The host sends migration snapshots once per second. | The new Steam lobby owner takes over the game and the clients reconnect. |
| Shared / P2P | Every pair of players has a connection. Each peer owns its player and the balls it fires. | The new lobby owner coordinates the session and takes over the departing player's balls. |

## Run the Steam demo

1. Sign in to Steam. Use separate machines and accounts running the same build for multiplayer.
2. Open `Assets/NetickSteamDemos/SteamNetick.unity` and press Play. The demo uses Steam App ID 480 and virtual port 4050.
3. On the **Steam Initializer** GameObject, choose **Host Mode** in the **Steam Lobby Example** component. The default is Host Client. You can also call `SelectMode` before creating the lobby.
4. Click **HOST (PUBLIC)**. On another machine, click **SEARCH** and select the lobby. Joining players use the lobby's mode automatically.
5. Move with WASD, sprint with Left Shift, aim with the mouse and fire with left click. Hold V to talk. Voice travels through the host in hosted games and directly to peers in Shared / P2P.
6. Press Escape to release the cursor. **STOP/LEAVE SERVER** disconnects a member or ends the game for everyone if clicked by the owner. The lobby stays open. Members can **CONNECT** again and the owner can use **START GAME SERVER** to start a new session.

For a handoff, use **LEAVE LOBBY** while another player is in the game. In the two migration modes the owner picks an active successor. If the owner loses its connection, the session follows Steam's ownership change. Recovery depends on Steam detecting the departure and a successor still being connected. Host + Migration waits up to 60 seconds for a replacement.

The demo also supports private and friends-only lobbies, Steam join requests and the `+connect_lobby` launch argument. Public searches use **Game Name** on the Steam Initializer object. Use the same value on all machines.

## Use the transport in another project

Copy `Assets/Netick/Transports/Facepunch` and `Assets/Plugins/Facepunch` with their metadata into a project with Netick for GameObjects installed. Open **Tools > Netick > Settings** and check the network prefabs. Assign the included `FacepunchTransport.asset` to your launcher's `NetworkTransportProvider` field.

Initialize Steam before starting a sandbox. The included `SteamInitializer` calls `SteamClient.RunCallbacks()` in Update when it owns the Steam client. If your project already initializes Steam, keep its callback loop.

### Direct host

```csharp
var host = Netick.Unity.Network.StartAsHost(transport, 4050, sandboxPrefab);
```

### Direct client

```csharp
var client = Netick.Unity.Network.StartAsClient(transport, sandboxPrefab);
client.Connect(lobby.Owner.Id.ToString(), 4050);
```

Use the host's Steam ID as the address. `sandbox.IdentityOf(player)` returns a player's Steam ID. Call `sandbox.Shutdown()` to close that session.

### Steam lobby sessions

Call `FacepunchTransportProvider.CreateForLobby(lobby, sessionId, peerToPeer)` on each machine. Share a fresh session ID each time the owner starts a game. Use the same virtual port on every member, including clients that might become the host.

- For Host Client or Host Migration, use `NetworkStartMode.Host` on the owner and `NetworkStartMode.Client` on members. Set `NetickConfig.HostMigration` to enable migration.
- For Peer, set `peerToPeer` to true, use `NetworkStartMode.Peer` on every member and disable `NetickConfig.Authoritative`. Each pair opens one connection, dialed by the higher Steam ID.

Pass that transport to `Network.Start` in `SandboxLaunchData`. Netick connects through `ITransportRoom` and follows the lobby owner. The demo passes its player and ball prefabs explicitly so a fresh checkout can start without a generated `Assets/Netick/Resources/netickConfig.asset`. See [lobby handling](Assets/NetickSteamDemos/SteamLobbyExample.cs) and [session startup and handoff](Assets/NetickSteamDemos/SteamLobbyExample.Session.cs).

## Documentation

[Netick 3](https://netick.net/docs/3/host-client/) | [Facepunch](https://wiki.facepunch.com/steamworks/) | [SteamNetworkingSockets](https://partner.steamgames.com/doc/api/ISteamNetworkingSockets)
