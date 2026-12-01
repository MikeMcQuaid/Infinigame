# Expedition co-op on the local network

**Design for v1.** A host can open an expedition to three guests on the same Wi-Fi or Ethernet network, for up to four players in total. Friends can drop in, fight together, fly separate ships and visit different worlds. The host's device runs the expedition and owns its save. Nearby play must work with the internet disconnected and everyone signed out of platform services.

## Hosting and joining

The host chooses **Open to nearby players** from an expedition. **Join nearby** lists the host's name and occupied places, for example **Mike · 2/4**. A guest can join an expedition already in progress. Give them their own suit, the gear unlocked in that expedition and a safe arrival point near the host. Once ships are unlocked, a guest joining in orbit arrives in their own ship.

Windows, macOS, Steam Deck through Proton, iPhone, iPad and SteamVR on Windows can all host or join using the same local connection protocol. Advertise and discover games with DNS-SD. Include **Join by address** and show the host's local address in the hosting menu for networks that allow direct connections but filter discovery. Explain local-network permission when opening Nearby on Apple devices and the private-network firewall setting when troubleshooting a Windows host. Show a clear reason when a game is full or the two builds use incompatible networking or world-generation rules. [Windows service discovery](https://learn.microsoft.com/en-us/windows/win32/api/windns/nf-windns-dnsservicebrowse) · [Apple local-network permissions](https://developer.apple.com/documentation/technotes/tn3179-understanding-local-network-privacy)

## Who controls what

| Action | Expedition rule |
|---|---|
| Fight, dig, explore and fly | Everyone can act independently. The host confirms hits, deaths, terrain damage and mission outcomes. Two punches that break the same wall open it once for everyone. |
| Arm a demolition charge | Once the last mind in a burrow falls, any player at the charge can arm it. The host accepts the first valid request and starts one escape countdown visible to the whole party. |
| Build and upgrade | Only the host can place or upgrade factories, shipyards and moon engines. Explain this at the build prompt. Check the sender at the host's construction entry point too. Guests can clear the defenders while the host chooses the site. |
| Progress and saves | The host saves the shared mission, structures and expedition unlocks. Each player keeps personal credit on their device. Credit a weapon kill to the player who dealt the finishing damage and a shared objective to the players who took part. Rejoining must never award the same event twice. A guest's solo slot stays separate. Preserve the existing rule for achievements in a cheated expedition. |
| Pause and reconnect | If the host pauses, backgrounds the app or is interrupted, freeze combat, projectiles, orbits and mission timers for everyone. Record the paused tick and checkpoint on the host when possible. Guests see **Waiting for host**. A guest's map, level-up screen or interruption affects only that guest. If the host disappears abruptly, guests stop at the last confirmed state. The original host can reopen the saved checkpoint and guests can rejoin. Time away adds no simulation time. |

## A fight on Earth and another on Luna

The current game has one local player, one moving scene origin and one active reference body. Supporting independent travel means separating the host's simulation from the host's camera. Give each player and moving entity a reference body, a position in that body's frame and a shared simulation time. Each device converts this into its own view. The host simulates combat around every occupied location, including two distant burrows on the same planet. It can draw just the local view. [Frames of reference](ARCHITECTURE.md#frames-of-reference) · [Current game loop](Assets/Infinigame/Runtime/Game.cs)

A joining device generates the base system from the expedition seed. The host supplies a snapshot of the current mission, clock, colonies, terrain edits, breached walls, players and nearby encounters. Apply subsequent changes in order from the snapshot's tick so a wall destroyed during joining stays open. Send detailed combat updates to players near a fight and a smaller location update for every distant teammate. Keep head and wrist tracking, touch aim, cockpit movement and immediate weapon feedback local while the host confirms the result. [Terrain and orbits](Assets/Infinigame/Core/SolarSystemDescriptor.cs) · [Player controls](Assets/Infinigame/Runtime/PlayerInput.cs)

**Every teammate stays identifiable on the HUD.** Give each a short name and distinct symbol. Use a world marker in view, a direction indicator out of view and the body name when a teammate is underground, over the horizon or on another world. Keep an entry for each teammate when markers overlap. In VR, anchor visible markers to the world, put directions on the suit or cockpit instruments and keep them readable as the player turns their head. On iPhone and iPad keep them clear of the thumb controls.

## Playtests before calling v1 ready

1. With internet disconnected, host on Mac and join from Windows, then reverse the roles. Exercise discovery, direct address, a mid-mission join and reconnect in both directions. Check the full-session and incompatible-build messages.
2. Fill a party with a Mac, a Windows Index player, a Deck and an iPad. Repeat with iPhone touch controls and with a mobile host. Check headset aiming and head tracking during combat and locate every teammate from the ground and cockpit, including one behind the viewer and one on another body.
3. Have a guest punch through a wall, land the final hit and arm the charge. Have another player try to arm it at the same moment. A guest joining during demolition should see the same remaining time as everyone else. Verify one kill credit, one detonation and one factory that only the host can build.
4. Interrupt the host during a demolition countdown. Resume after a brief interruption, then repeat after the device sleeps and loses its connection. Verify the countdown, projectiles and party positions resume from the checkpoint. Repeat with a guest interruption while the others keep fighting.
5. Put all four players in separate encounters. Measure host simulation time, local frame time and network traffic on Deck and iPhone as well as desktop. Use those measurements to tune distant updates while preserving independent travel.

## Future option for private internet games

If players want to join from different networks, consider **Unity Relay** with a private join code. The same player's device would still host. Keep discovery and connection setup separate from expedition rules so a future relay can carry the same messages. Revisit Relay pricing using measured traffic from four-player flights and fights before choosing the service. V1 uses direct LAN connections and requires no dedicated server. [Unity Relay](https://docs.unity.com/en-us/mps-sdk/networking/relay-servers) · [Unity service pricing](https://unity.com/products/gaming-services/pricing)
