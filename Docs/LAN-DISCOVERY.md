# LAN lobby discovery

Frontiers announces an active lobby over IPv4 multicast so other running game
instances can list it without manually entering an address.

- Multicast group: `239.255.42.99`
- UDP discovery port: `27856`
- TCP gameplay port: the port selected by the host (default `27855`)
- Beacon interval: one second
- A lobby disappears from the list after five seconds without a beacon.

The discovery beacon contains only the session ID, host/player label, colony
label, TCP port, player count and locked/open state. The actual lobby handshake
and all session traffic still use the TCP connection.

For Windows Firewall, allow RimWorld (or the modded RimWorld process) to receive
UDP multicast on port 27856 and TCP connections on the selected host port.
Both game instances on one computer must use the same mod build. Each concurrently running game process claims a different named-mutex slot and uses separate PlayerPrefs keys for its identity, token, profile and saved lobby. The slot is allocated from the first available slot at process startup; if several instances are restarted in a different order, their slot assignment can change. For reliable two-instance testing, start the host first and keep the launch order consistent.

## Two instances on one PC

1. Launch the first RimWorld process and create a Frontiers session.
2. Launch the second RimWorld process and open Frontiers Multiplayer.
3. Wait a few seconds for the host to appear under **Sessions détectées sur le réseau local**.
4. Click **Rejoindre** on that row. The client uses the address/port/session ID
   from the beacon; no manual IP entry is required.

The automated smoke test checks that a second discovery listener in the same
machine receives the host beacon. This does not replace a real two-process
RimWorld gameplay test.
