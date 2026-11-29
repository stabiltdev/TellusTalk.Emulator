---
status: superseded by [ADR 20261129-take-a-list-of-send-objects-as-one-job](20261129-take-a-list-of-send-objects-as-one-job.md)
date: 2026-11-29
deciders: [Peter Hedberg]
---

# ADR 20261129-answer-a-body-k8-does-not-read-as-a-send-as-k8-does: Answer a body K8 does not read as a send as K8 does

## Context and Problem Statement

The emulator refused JSON that does not parse, a body that is no JSON object, and a body of any type but JSON, as
limits of its own. On 2026-11-29 K8 answered JSON that does not parse and an empty body as it answers an empty
object, `key: to is missing or empty`; a JSON list of strings, and a JSON body sent as `text/plain`, with errors as
JSON in the form of pydantic, a Python validator; and took a list of two send objects as one job ([k8-behaviour.md](../k8-behaviour.md)). A client that
sends JSON as `text/plain`, as .NET's `StringContent` does without a media type, met a `415` that K8 never gives.

## Considered Options

- Answer the bodies probed as K8 did, and the rest by the checks K8's answers show.
- Answer only the bodies probed as K8 did, and keep the emulator's limit for the rest.
- Keep the emulator's limits.

## Decision Outcome

**JSON that does not parse, an empty body and JSON that is false by Python's truth test are read as an empty object.
JSON that is neither an object nor a list of objects, and a body of another type than JSON, XML or a form, are refused
`400` with the validator's errors as `application/json`, written as K8 wrote them. XML and form bodies, and a list of send
objects, stay the emulator's limits.** `SendEndpoint` tells the types apart, `SendRequestReader` reads the body,
`BodyValidation` writes the errors, and `TellusTalkRefusal` answers in either of K8's forms.

K8's answers name its checks, and the rules follow the checks rather than only the bodies sent, as
[ADR 20261120-refuse-a-send-as-k8-was-seen-to](20261120-refuse-a-send-as-k8-was-seen-to.md) does for the fields: a
body that cannot be read becomes an empty object, read as Python's truth test, and what remains is validated as an
object or a list of objects. Keeping the limit only where nothing was probed would answer one malformed body as K8 does
and its neighbour as the emulator's fault. A list of send objects is what K8 takes, so refusing it as K8's would make
the emulator stricter than K8; until the emulator records one, it stays a limit whose text says TellusTalk takes it.

## Consequences

- **Good:** a client's malformed body or wrong content type meets K8's status and text locally.
- **Bad:** JSON that is false, a body of another type than `text/plain` or without one, and a value outside ASCII in
  the errors rest on readings; and a client that sends a list of send objects is still refused.
- **Follow-up:** take a list of send objects as one job.
