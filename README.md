# Netick 3 Facepunch Transport

This Unity 6000.3.19f1 URP project uses [Netick for GameObjects](https://github.com/NetickNetworking/NetickForGameObjects) and Unity Pipeline. Unity Package Manager installs both when the project opens.

The Facepunch transport and Steam demo still use Netick 2 APIs. Both assemblies have a temporary `NETICK_2` constraint so the editor can import the assets during migration. The demo cannot run until the scripts and serialized references are ported and the constraints are removed.

The demo materials in `Assets/NetickSteamDemos/DemoGame/Materials` still use the built-in Standard shader.

## Netick 2 reference

The instructions below apply to the [original Netick 2 project](https://github.com/Milk-Drinker01/Netick2-Facepunch-Transport).

### Requirements
- Unity 2021.3 or newer
- [Netick 2 for Unity](https://github.com/NetickNetworking/NetickForUnity)
- [Facepunch.Steamworks](https://github.com/Facepunch/Facepunch.Steamworks) (Included in project files)

### Installation
1. Clone or download the repository and import the files into your project.
2. Pass reference to `FacepunchTransportProvider` scriptable object from `Netick/Transports/Facepunch` to `StartAsHost` or and `StartAsClient` methods of Netick. [Using transport in Netick](https://netick.net/docs/2/articles/getting-started-guide/2-setting-up-the-game.html#transport)
3. FacepunchTransport requires you to initialize SteamClient before starting the server. There is a MonoBehavior named `Facepunch Initializer` that can do that for you, place it on a game object in your starting scene.

### Usage
Facepunch provides several APIs for games, including matchmaking. In order to connect using Facepunch, you need to pass the Lobby owners SteamID as an address to `Connect` method of sandbox. 
```cs
var sandbox = Netick.Unity.Network.StartAsClient(Transport, Port, SandboxPrefab);
sandbox.Connect(Port, CurrentLobby.Owner.Id.ToString());
```
For a complete lobby example, see `Assets/NetickSteamDemos/SteamNetick.unity`.

### Demo Features
 - Steam Lobbies and matchmaking example
 - Create public, private, and friends only lobbies
 - Join friends lobbies with the "Join Friend" button on steam
 - Public lobby browser with distance queries and latency estimation
 - Steam command line to auto-join lobbies on startup, when the game is started by clicking "join friend" on steam
 - Voice Chat (hold V to record and transmit steam voice data)

### Additional Documentation
[Netick](https://netick.net/docs/2) | [Facepunch](https://wiki.facepunch.com/steamworks/) | [Steamworks](https://partner.steamgames.com/doc/home)
