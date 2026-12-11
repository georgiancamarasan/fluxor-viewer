# The Viewer holds only the newest Session

The Viewer holds one Session at a time: a Snapshot from a Session it hasn't seen replaces whatever it holds, connected or not, across every Host app. A developer debugs one Host app at a time and only ever cares about the run they just started, so keeping several Sessions cost a Session picker, rules for following a reloaded app, a Disconnected Session limit with Forget, and Clear disconnected, all for Sessions nobody went back to. The newest Session stays after it disconnects, so the Actions before a crash or a stop can still be inspected.

A replaced Session is remembered by id until the Viewer restarts and its messages are accepted and discarded, so a background tab whose connection blips can't take the Viewer back. It isn't rejected, because a rejection stops the middleware with a Warning in the Host app on every ordinary reload.

## Consequences

- Two tabs of a Host app, or two Host apps, can't be watched at once from one Viewer: the newest wins. Run a second Viewer on another `--port` for a second Host app.
- After a Viewer restart no replaced ids are remembered, so every open tab reconnects as a new Session and whichever reconnects last is held.
