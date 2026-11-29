---
status: accepted
date: 2026-11-29
deciders: [Peter Hedberg]
---

# ADR 20261129-show-a-sender-name-by-the-first-11-characters-a-phone-shows: Show a sender name over 11 characters by its first 11, as a phone showed it

## Context and Problem Statement

The emulator showed a sender name over 11 characters whole, warning that TellusTalk passes it on whole, since only
the admin's log had been seen. On 2026-11-29 an iPhone showed the first 11 characters of an `sms_originator_text` of 12
and of 16 characters and of a `subject` of 13, while the admin's log kept each whole
([k8-behaviour.md](../k8-behaviour.md)). The page's phone and the read API's `sender.shown` say what the recipient
sees, so they showed a name no phone showed.

## Considered Options

- Cut a name to its first 11 characters where the emulator shows what the phone shows, and keep the request whole.
- Keep showing the name whole, and say in the warning what a phone shows.

## Decision Outcome

**What the phone shows of a name over 11 characters is its first 11, counted in code points, whether the name comes
from `sms_originator_text`, `subject` or a Sender setting of `text:<name>`; a number is never cut, and the request's
fields keep the name whole.** `SenderName` cuts it and `SenderResolver` applies it; the warnings
`originator-text-too-long` and `subject-too-long` name what a phone shows.

A test that asserts on `sender.shown` should meet what a recipient reads, and the whole name stays in `fields` for one
that asserts on what was sent. The log kept the name whole, so the cut comes after K8 chose the sender, where a name
from the setting goes the same way; that it is cut too is a reading, listed in k8-behaviour.md. A code point is what
Python counts as a character, and a cut by code points never splits an emoji in two.

## Consequences

- **Good:** the page's phone and `sender.shown` show the name a phone showed.
- **Bad:** `sender.shown` changes for a name over 11 characters, a breaking change for a test that read the whole
  name there. How a phone counts a character outside the GSM alphabet, and whether the setting's name is cut, rest on a
  reading.
- **Follow-up:** none.
