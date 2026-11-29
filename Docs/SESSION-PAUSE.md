# Session pause and reconnect policy

When any registered participant disconnects, including the host, the multiplayer session enters a five-minute reconnect pause. The host broadcasts the disconnected player's display name and remaining time to every connected peer. A modal Frontiers dialog offers each connected player two choices: wait for reconnection or leave the session. The dialog cannot be dismissed by clicking outside or using a close button.

The host resumes only after every retained participant completes the reconnect handshake. Returning players keep their saved player ID and reconnect token. If the host is unreachable, each client starts a local five-minute wait window and can reconnect when the host restarts from the saved game. At expiry, the game attempts to save as `Frontiers-Reconnect` and the running session shuts down.

The timer uses UTC wall-clock time so it continues while RimWorld simulation ticks are paused. Network queues must continue to be pumped while the game is paused.


After the timeout or an explicit leave action, the saved game clears the expired pause marker before writing. A later host restart therefore creates a fresh five-minute reconnect window instead of immediately inheriting an expired deadline.
