# Into The Abyss multiplayer

Use this build on every PC. Network version 1.1 includes the expanded terrain and creature roster. Sessions support a host and three guests. The host runs the simulation.

## LAN

Choose Multiplayer > Host LAN. Friends on the same network can select the expedition from the list or enter the host's LAN IPv4 address. LAN uses TCP 7777 for gameplay and UDP 7778 for discovery. No relay is needed.

## Test online rooms on one PC

1. With the .NET 10 runtime installed, run `dotnet AbyssRelay.dll` from the published relay folder. Alternatively run `dotnet run --project Relay/AbyssRelay.csproj -c Release` from the project with the .NET 10 SDK.
2. With no certificate configured, the server listens only on 127.0.0.1, port 7780. Run two copies of the game.
3. Choose Multiplayer > Online Rooms. Enter `127.0.0.1` on both. Click Create Room on one and enter its 10-character code on the other. Click Join, then Ready. The host clicks Start.
4. Close the host to release the room. Stop the server with Ctrl+C.

## Play across networks without a certificate (plain mode)

Run the relay with `ABYSS_PLAIN=1` and it listens on all interfaces without TLS. Players enter the server's IP address with the port, for example `203.0.113.10:7780`. An IP address always uses plain mode and a hostname always uses TLS. Plain traffic is not encrypted, so use it for trusted groups. Full step-by-step server setup is in `SERVER_SETUP.md` in the project folder.

## Play across different networks (TLS)

The relay is self-hosted. There is no public matchmaking service or account registration. You need one reachable server with a DNS name and a trusted TLS certificate for that name, including its private key in a PFX file. Neither the players' PCs nor this project need a copy of the private key.

1. Copy the **published relay folder only** to your server with the .NET 10 runtime. Alternatively build from source with `dotnet publish Relay/AbyssRelay.csproj -c Release -o Build/Relay`.
2. Set `ABYSS_PFX` to the absolute path of the PFX on the server and `ABYSS_PFX_PASSWORD` to its password through the server's secret settings. Leave the certificate outside the game, repository and shared build. Set `ABYSS_PORT` only to change the default TCP port 7780.
3. Run `dotnet AbyssRelay.dll` from the published folder. Confirm the log shows TLS and the expected port. With a certificate configured, the server listens on all IPv4 interfaces. The chosen TCP port must be reachable on the relay server. Players make outbound connections only.
4. Each player opens Multiplayer > Online Rooms and enters the same hostname, for example `relay.example.org` or `relay.example.org:7780`. Use a hostname covered by the certificate. Omit URL prefixes and paths. An IP address (including 127.0.0.1) connects without TLS.
5. The host chooses Create Room and shares the code privately. Guests enter it, click Join, then Ready. The host starts the expedition. A new host session gets a new code.

The relay terminates TLS and forwards game traffic. It is intended for trusted groups. Anyone with access to the server can create rooms, and anyone with a valid code can join an available slot. It has connection and room limits but no user accounts or moderation. Do not publish the raw LAN ports to the internet.

## Verification

To rerun the transport checks, use a separate local relay with no PFX and `ABYSS_PORT=17780`, then run `dotnet run -c Release --project RelayTests/RelayTests.csproj` from the Unity project. These checks also use TCP 17779 for a local LAN test.

The game's built-in automated test supports `-autohost -autorelay 127.0.0.1` and `-autojoin ROOMCODE -autorelay 127.0.0.1`. Only the automated host logs the test code. Use test rooms for automated checks.

