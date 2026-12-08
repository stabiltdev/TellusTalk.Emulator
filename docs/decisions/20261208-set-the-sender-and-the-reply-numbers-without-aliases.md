---
status: accepted
date: 2026-12-08
deciders: [Peter Hedberg]
supersedes: [ADR 20261201-mirror-tellustalks-sender-setting-and-hand-out-reply-numbers-from-a-pool](20261201-mirror-tellustalks-sender-setting-and-hand-out-reply-numbers-from-a-pool.md)
---

# ADR 20261208-set-the-sender-and-the-reply-numbers-without-aliases: Mirror TellusTalk's Sender setting and hand out reply numbers from a pool, set through `SmsSender` and `ReplyNumbers` without aliases

## Context and Problem Statement

[ADR 20261201-mirror-tellustalks-sender-setting-and-hand-out-reply-numbers-from-a-pool](20261201-mirror-tellustalks-sender-setting-and-hand-out-reply-numbers-from-a-pool.md)
set the user's Sender and the pool of reply numbers, and kept `Emulator__ReplyNumber` and `Emulator__AccountSender` as
obsolete aliases for them, in the server and in both packages. With 1.0.0 about to be tagged, whatever it carries is
what later releases have to keep until the next major version.

## Considered Options

- Remove the aliases before 1.0.0, without a further notice period.
- Keep them in 1.0.0 as obsolete, and remove them in 2.0.0.

## Decision Outcome

**`Emulator__SmsSender` takes `replysms`, `text:<name>`, `number:<number>` or `subject`, in the words of a request's
`sms_originator_source`, and defaults to `replysms`. `Emulator__ReplyNumbers` is the pool, numbers of `+` and digits
separated by commas and tried in the order written, and defaults to `+46701740698` alone, a fresh account's behaviour.
Wherever K8 shows the reply number, the emulator shows the number of the user and the recipient: the one a stored SMS
between them shows, else the first that no stored SMS from another user to that recipient shows, else, with every
number held, the pool's first, shared. No other setting or package method sets either.** `SenderSettings` and
`ReplyNumberPool` read the settings, and a value that does not parse stops the emulator with a message naming the
variable and the forms. `SenderResolver` marks a shown reply number with `ShownSender.IsReplyNumber`, and
`MessageStore.Add` replaces it by the pair's number under its lock, so two users sending to one recipient at once cannot
take the same free number. Only a number the pool handed out holds one: a request's own `sms_originator_number` that
equals a pool number holds nothing. Both packages write the variables through `WithSmsSender` and `WithReplyNumbers`.

Removing the aliases before 1.0.0 touches only configurations written for a pre-release, where keeping them would carry
their translation in the server and two obsolete methods in each package through every 1.x release.

One key is one row in the README and the flat style of `Emulator__FailingNumbers`, where two keys, `Kind` and `Value`,
leave a `Value` that means nothing for `replysms` and `subject`, and inferring the kind from the value cannot express
Subject or Reply SMS. Deriving a pair's number from the messages held lets `DELETE /api/messages` start every pair over,
so tests that clear between them get the same numbers whatever order they run in. A memory kept until restart is closer
to K8, but it survives that `DELETE`, so the number a second user gets depends on which tests ran before, and a memory
the `DELETE` clears behaves as the chosen one, with more state to keep in step with removal and the retention limit.

## Consequences

- **Good:** two users sending to one recipient are shown different numbers, as on K8; tests that clear the messages get
  the same numbers in any order; 1.0.0 has one way to set the Sender and one to set the reply numbers.
- **Bad:** a configuration that still sets `Emulator__ReplyNumber` or `Emulator__AccountSender` gets the defaults
  without an error, as any unknown variable does; a pair may get another number once its messages are deleted or dropped
  by the retention limit, where K8 keeps it; sharing the first number when every number is held, and a message shown
  with a name holding none, are the emulator's own choices.
- **Follow-up:** short code as the user's Sender, and per-user settings, wait for observation and a later step.
