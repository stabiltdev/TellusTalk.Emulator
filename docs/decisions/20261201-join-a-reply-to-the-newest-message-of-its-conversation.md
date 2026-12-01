---
status: accepted
date: 2026-12-01
deciders: [Peter Hedberg]
---

# ADR 20261201-join-a-reply-to-the-newest-message-of-its-conversation: Join a reply to the newest SMS its recipient got from that reply number, and post it to reply_to as K8 does

## Context and Problem Statement

An app that sends from a reply number also takes the answer: K8 posts what the recipient replies to the `reply_to` of
the message it joins. The emulator catches the send but had no recipient to answer it, so an app's reply handling could
not be tried. A reply carries no message id, so the emulator has to decide how a test or the page names one, and which
message a reply belongs to.

## Considered Options

- A reply as the phone sends it: `POST /api/replies` with the recipient's number, the reply number and the text.
- A reply to a named message: `POST /api/messages/{id}/replies`.
- Where a person writes a reply: the page, or the read API only.

## Decision Outcome

**A reply is `POST /api/replies` with `from`, `to` and `text`, as the phone sends it, and joins the newest SMS that went
out to `from` and showed `to` as its sender.** The emulator's own condition is that `to` is a number the pool handed
out, so a request's own `sms_originator_number` holds no reply. `ReplySender` finds the message, posts the reply through
`AddressPoster` to each address in its `reply_to`, in the format and with the headers and settings the address names as
a delivery report's, and records the reply and its posts on the message. A message without a `reply_to` records one
unsent post whose target is the user name, since K8 was seen to e-mail such a reply to the user's own address and the
emulator sends no e-mail. A `reply_to` that is an e-mail or SMS address records one unsent post for each address, since
the emulator sends neither; what K8 does with such an address was not observed. A message's `report_to` gets no reply.

`POST /api/messages/{id}/replies` loses because a real reply may land on another message than the one a test names: the
newest message to the number from that reply number takes it, and a route that names an id would let a test do what a
phone cannot. The page is where a person writes a reply, in the phone it already shows. Without its script the phone's field posts a
form to `/replies`; with it the script posts to `/api/replies`. Both send through `ReplySender`.

The client package of [ADR 20261115-ship-a-package-that-reads-what-the-emulator-caught](20261115-ship-a-package-that-reads-what-the-emulator-caught.md)
lists, reads and clears what the emulator caught; `ReplyAsync` is the first call that acts, as that record anticipated.

## Consequences

- **Good:** a test replies as the recipient does, and meets the joining K8 applies; the read API lists each reply and
  what became of every post.
- **Bad:** a reply's post is inferred in part, not observed: the escaping of characters outside ASCII follows K8's JSON
  delivery report of 2026-11-24, which wrote `ł` as an escape; the XML and form formats, the address's headers, the
  failure rules and failed reasons, `quantity` for several parts, `html` with line breaks and `echo: null` follow the
  delivery report's. Only a reply posted as JSON with ASCII text was seen.
- **Follow-up:** the e-mail K8 sends for a message without `reply_to`, and replies on other channels, wait for
  observation.
