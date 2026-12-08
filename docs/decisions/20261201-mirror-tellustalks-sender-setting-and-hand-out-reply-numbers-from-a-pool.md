---
status: superseded by [ADR 20261208-set-the-sender-and-the-reply-numbers-without-aliases](20261208-set-the-sender-and-the-reply-numbers-without-aliases.md)
date: 2026-12-01
deciders: [Peter Hedberg]
supersedes: [ADR 20261114-mirror-tellustalks-sender-setting-and-reply-number](20261114-mirror-tellustalks-sender-setting-and-reply-number.md)
---

# ADR 20261201-mirror-tellustalks-sender-setting-and-hand-out-reply-numbers-from-a-pool: Mirror TellusTalk's Sender setting in the settings, and hand out reply numbers from a pool, one per user and recipient

## Context and Problem Statement

[ADR 20261114-mirror-tellustalks-sender-setting-and-reply-number](20261114-mirror-tellustalks-sender-setting-and-reply-number.md)
gave the account one reply number. On 2026-11-29 K8 was seen to hand out reply numbers from a pool: each user got one
per recipient, kept across messages, apparently the lowest no other user held for that recipient
([k8-behaviour.md](../k8-behaviour.md)). With one number, two users sending to one recipient show the same number, so a
reply cannot tell their messages apart. K8 keeps a pair's number; the emulator has to decide where it remembers it.

## Considered Options

- For the user's Sender: two settings, the Sender and the reply numbers; one `AccountSender`; two keys, `Kind` and
  `Value`; the kind inferred from the value.
- For a pair's number: derived from the messages the emulator holds; a memory of its own, kept until restart; a memory
  of its own that `DELETE /api/messages` clears.

## Decision Outcome

**`Emulator__SmsSender` takes `replysms`, `text:<name>`, `number:<number>` or `subject`, in the words of a request's
`sms_originator_source`, and defaults to `replysms`. `Emulator__ReplyNumbers` is the pool, numbers of `+` and digits
separated by commas and tried in the order written, and defaults to `+46701740698` alone, a fresh account's behaviour.
Wherever K8 shows the reply number, the emulator shows the number of the user and the recipient: the one a stored SMS
between them shows, else the first that no stored SMS from another user to that recipient shows, else, with every
number held, the pool's first, shared.** `SenderSettings` and `ReplyNumberPool` read the settings, and a value that
does not parse stops the emulator with a message naming the variable and the forms. `SenderResolver` marks a shown
reply number with `ShownSender.IsReplyNumber`, and `MessageStore.Add` replaces it by the pair's number under its lock,
so two users sending to one recipient at once cannot take the same free number. Only a number the pool handed out
holds one: a request's own `sms_originator_number` that equals a pool number holds nothing. `Emulator__ReplyNumber` is
obsolete and honoured as a pool of one when `ReplyNumbers` is not set. `Emulator__AccountSender` is obsolete and
honoured only when `SmsSender` is not set: `+` and digits mean `replysms` with that number as a pool of one unless
`ReplyNumbers` or `ReplyNumber` is set, anything else means `text:<value>`. Both packages write the same variables
through `WithSmsSender` and `WithReplyNumbers`; `WithReplyNumber` and `WithAccountSender` are obsolete and still write
their own, so the server holds the one translation.

One key is one row in the README and the flat style of `Emulator__FailingNumbers`, where two keys leave a `Value` that
means nothing for `replysms` and `subject`. Inferring the kind cannot express Subject or Reply SMS. Deriving a pair's
number from the messages held lets `DELETE /api/messages` start every pair over, so tests that clear between them get
the same numbers whatever order they run in. A memory kept until restart is closer to K8, but it survives that
`DELETE`, so the number a second user gets depends on which tests ran before. A memory the `DELETE` clears behaves as
the chosen one, with more state to keep in step with removal and the retention limit.

## Consequences

- **Good:** two users sending to one recipient are shown different numbers, as on K8; tests that clear the messages get
  the same numbers in any order; existing configurations keep working.
- **Bad:** a pair may get another number once its messages are deleted or dropped by the retention limit, where K8
  keeps it; sharing the first number when every number is held, and a message shown with a name holding none, are the
  emulator's own choices; two settings, `SmsSender` and `ReplyNumbers`, and two aliases, `ReplyNumber` and `AccountSender`, to keep until the aliases are removed.
- **Follow-up:** short code as the user's Sender, and per-user settings, wait for observation and a later step.
