---
status: accepted
date: 2026-12-07
deciders: [Peter Hedberg]
---

# ADR 20261207-push-the-pages-changes-over-a-websocket: Push the page's changes over a plain WebSocket

## Context and Problem Statement

The page stays live by hearing of each change over `/api/events`. Behind Azure Front Door a stream of server-sent events
there answered `504`, and [Front Door does not support
them](https://learn.microsoft.com/azure/frontdoor/standard-premium/websocket). The emulator runs behind it where a
test environment is built like production.

## Considered Options

- A plain WebSocket.
- SignalR over WebSockets.
- Server-sent events with a heartbeat.

## Decision Outcome

**The changes go over a plain WebSocket at `/api/events`, one text message for each, and the page reconnects and
refreshes itself.** The page tries again after 0, 2, 10 and then every 30 seconds, starting over once a connection has
lasted five seconds, and refreshes each time a connection opens.

There is one kind of event, and all the page does with it is refresh. SignalR would put a `signalr.min.js` in `wwwroot`
to be updated by hand, and any client of the events would need a SignalR library. A heartbeat would lean on a transport
Front Door does not support.

## Consequences

- **Good:** the page stays live behind Front Door, with no dependency on either side.
- **Bad:** the reconnecting and the closing handshake are the emulator's own code, and a client of server-sent events
  stops working.
- **Bad:** any web page may open the socket and learn that something changed, though not what. A same-host `Origin`
  check would fail behind Front Door, which sends the origin's own name as `Host`.
