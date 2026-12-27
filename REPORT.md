# Into The Abyss: multiplayer report

## What the game is

A co-op underwater survival game for 1 to 4 players. The crew shares one submarine: one player pilots, the others
swim out with weapons, hunt sea monsters for bounty, and repair the hull when monsters bite it. A match is won when
the crew reaches the contract bounty (600 / 1500 / 3000), and lost when the hull fails.

## Network solution

We chose the guide's **option A style (own C# networking)**, written from scratch with `System.Net`:

| Part | File | What it does |
| --- | --- | --- |
| Protocol | `Net/NetProtocol.cs` | Message types, a binary writer/reader, framing `[length][type][payload]`, snapshot interpolation |
| Transport | `Net/NetTransport.cs` | TCP connections with a reader and a writer thread each, a listener for the host, a connector with timeout, UDP LAN discovery |
| Session | `Net/NetSession.cs` | Host / join / leave, the lobby (players, colours, ready flags, contract), version and "game full" checks, ping and timeouts, loading the game scene for everyone |
| Game sync | `Net/NetGame.cs` | Everything during the match: divers, shots, submarine, damage and repairs, doors, dock, monsters, score, deaths, the ending, late join |
| Other divers | `Net/RemoteDiver.cs` | The visible copy of another player's diver (movement, animation, seat, held weapon, lamp, name tag) |

**Authority.** The host is the authority for the world: it runs the monster AI, simulates the submarine, decides
damage and flooding, counts the score and decides the end of the match. Clients run the same scene but switch these
systems to "puppet" mode: monsters and the submarine follow the host's updates (10 and 20 per second, smoothed by
interpolation), and the hull shows the host's list of broken points.

**Players.** Each player owns their diver: it moves locally with no delay and its state (position, heading, animation,
seat, weapon, aim, alive, in the water) is sent 20 times per second. Positions inside the submarine are sent relative
to the submarine, so divers walking around inside a moving boat stay in place on every screen.

**Combat.** A shot is detected on the shooter's machine (where the aim is exact). The shot is shown to the others as
a harmless visual copy (tracer, projectile, explosion). A hit on a monster is sent to the host, which applies the
damage and credits the kill to that player. Monster bites on a remote player are sent to that player's machine,
which owns its health.

**Robustness.** A client leaving removes its diver and frees its seat; the match continues. If the host leaves, or
nothing is heard for 30 seconds, clients return to the menu with an error message. Failed connections show why
(no answer, refused, full, other version). Players can join a match in progress and receive the full world state.

## Interface

- **Main menu** modelled on the concept art: riveted metal plates (the lit one turns yellow), title, and a 3D scene
  of a diver on the rocks in front of a giant maw. Screens: solo setup, multiplayer (host, LAN list, join by address),
  lobby (4 slots, colours, ready, contract, start), settings (volume, mouse sensitivity, graphics, fullscreen), credits.
- **In game:** contract bounty bar, event feed, scoreboard (hold Tab), pause menu (Esc) with settings, results screen
  (victory or defeat, per-player stats, play again for the host, main menu for everyone).

## Own features

Contract system with shared bounty, scoreboard and results; kill/event feed; six suit colours with name tags; LAN game
browser; joining a match in progress.

## Testing

`Net/AutoTest.cs` drives the real Windows build from the command line: one host and two clients on the same PC run a
script (start, sail out, monsters, a client kill, a client repair, a door, victory, play again, a client leaving, the
host closing) and log the results. See the README for the commands. Results of the last run are in the hand-over
message.

## Known limits

- LAN / direct IP only (no internet relay). Playing over the internet needs port forwarding of TCP 7777 on the host.
- Weapons and tools picked up from the cages are per player (each player has their own copy of the cage).
- The host's PC does all the monster AI, so the host should be the strongest PC.
