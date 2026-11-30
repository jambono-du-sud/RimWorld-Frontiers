# Host connection monitor and diagnostics

The host's multiplayer window contains a live **SUPERVISION HÔTE — CONNEXIONS EN DIRECT**
panel. It keeps the 12 most recent connection events.

Each event shows:
- local timestamp;
- remote TCP endpoint (IP address and source port);
- connection state;
- player name and short player ID once the `hello` handshake succeeds;
- the reason when the peer is rejected or disconnects.

A TCP accept is not yet a player identity. Until the first valid `hello` packet is
received, the UI intentionally labels the peer **Identification en attente**.
A peer that does not identify within 10 seconds is closed and marked as expired.

## Reading the states

| State | Meaning |
|---|---|
| Identification en attente | TCP reached the host; waiting for the Frontiers identity packet |
| Identifié | Player ID, name and reconnect token accepted |
| Refusé | Host rejected the handshake; the detail field gives the reason |
| Identification expirée | TCP opened but no valid identity arrived within 10 seconds |
| Déconnecté avant identification | Peer closed before sending its identity |
| Déconnecté | Previously authenticated player left the session |

If no event appears when the client clicks Join, check LAN discovery, the host
TCP port, Windows Firewall and whether both processes use the same build.
If an event appears but remains pending, check the client's Player.log for a
handshake/send exception. If it is refused, the host panel now shows the exact
reason and both Player.log files can confirm the exchange.

The host panel is a recent-event list, not a packet capture or a security audit
log; it is kept in memory and resets when the lobby is recreated.
