---
status: superseded by [ADR 20261204-read-an-xml-body-as-k8-converts-it](20261204-read-an-xml-body-as-k8-converts-it.md)
date: 2026-11-29
deciders: [Peter Hedberg]
supersedes: [ADR 20261129-answer-a-body-k8-does-not-read-as-a-send-as-k8-does](20261129-answer-a-body-k8-does-not-read-as-a-send-as-k8-does.md)
---

# ADR 20261129-take-a-list-of-send-objects-as-one-job: Answer a body K8 does not read as a send as K8 does, and take a list of send objects as one job

## Context and Problem Statement

[ADR 20261129-answer-a-body-k8-does-not-read-as-a-send-as-k8-does](20261129-answer-a-body-k8-does-not-read-as-a-send-as-k8-does.md)
kept a JSON list of send objects as the emulator's limit, although K8 took a list of two as one job on 2026-11-29,
answering it as a send to two recipients ([k8-behaviour.md](../k8-behaviour.md)). A client that sends several messages
in one request met a `400` that K8 never gives. Only that one list was sent, so how K8 answers a list it refuses part
of, or one with other recipients, was not seen.

## Considered Options

- Take a list as one job of every recipient of its objects, each object read as a send of its own, and refuse the list
  with the first object refused.
- Take a list, and catch the objects that pass beside a refusal of the others.
- Keep the list as the emulator's limit.

## Decision Outcome

**JSON that does not parse, an empty body and JSON that is false by Python's truth test are read as an empty object.
JSON that is neither an object nor a list of objects, and a body of another type than JSON, XML or a form, are refused
`400` with the validator's errors as `application/json`, written as K8 wrote them. A list of send objects is one job:
each object is read as a send of its own, every message carries the warning `body-is-a-list`, and the answer counts
every recipient of every object, with the entries of each in its lists, in the list's order. The first object refused
refuses the list, and nothing in it is caught. XML and form bodies stay the emulator's limits.** `SendEndpoint` tells
the types apart; `SendRequestReader` reads the body, and a list as an `AcceptedList`; `BodyValidation` writes the
errors; `MessageFactory` makes one job of a list's requests; and `TellusTalkRefusal` answers in either of K8's forms.

The bodies K8 does not read stand for the reasons the superseded record gives. A list is answered as the send to
several recipients it was seen to match, and so it is refused as one: a send K8 refuses has none of its recipients
caught, and a list it refuses part of is taken to have none of its objects caught. Catching the rest would rest on a
reading just as much, and leave messages behind a refusal. No schema in the specification defines a list, so it is
warned about, as a field no schema defines is.

## Consequences

- **Good:** a client that sends several messages in one request meets K8's answer, and its messages are caught.
- **Bad:** the answer to a list with one object or with several recipients per object, the order of its invalid
  entries, a list K8 refuses part of, and JSON that is false, a body of another type than `text/plain` or without one,
  and a value outside ASCII in the errors all rest on readings.
- **Follow-up:** none.
