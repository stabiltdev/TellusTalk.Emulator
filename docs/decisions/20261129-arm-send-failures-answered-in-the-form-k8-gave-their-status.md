---
status: accepted
date: 2026-11-29
deciders: [Peter Hedberg]
supersedes: [ADR 20261109-arm-send-failures-as-a-list-for-any-send-or-one-number](20261109-arm-send-failures-as-a-list-for-any-send-or-one-number.md)
---

# ADR 20261129-arm-send-failures-answered-in-the-form-k8-gave-their-status: Arm send failures as a list, for any send or for one number, each answered in the form K8 gave its status

## Context and Problem Statement

[ADR 20261109-arm-send-failures-as-a-list-for-any-send-or-one-number](20261109-arm-send-failures-as-a-list-for-any-send-or-one-number.md)
answered an armed `401` as K8 refuses a send without credentials, and every other status in the specification's form,
since that `401` was the only failure K8 had been seen giving. On 2026-11-29 K8 answered wrong credentials with a
`401` of another form, a JSON string as plain text that names the user, and a path it does not serve with Werkzeug's
`404` text as HTML ([k8-behaviour.md](../k8-behaviour.md)). A configured client always sends credentials, so the
`401` it meets is the one for credentials K8 turns down, which the emulator, taking any credentials, cannot give.

## Considered Options

- Answer an armed `401` as K8 answers wrong credentials, and an armed `404` as K8 answers a path it does not serve.
- Keep an armed `401` as K8 answers a send without credentials, and a `404` in the specification's form.

## Decision Outcome

**A test arms a list of failures with `PUT /api/send-failures` for any send, or `PUT /api/send-failures/{number}` for
sends to one number. Each has a status from 400 to 599, a count and a delay in seconds; the next sends spend them in
order, each waiting its delay, then answered with the status and TellusTalk's headers, and recording nothing. Failures
for any send are spent before the request is read; a number's once it is read, by the first recipient in `to` that has
any, one per send. A `401` is answered as K8 answers wrong credentials, with the request's user name and host; a `404`
as K8 answers a path it does not serve; every other status in the specification's form.** `SendFailures` holds them;
`GET` reads what is left, and `DELETE` clears a number or everything. `FailureResult` writes the answer, and
`WrongCredentials` the `401`'s text.

The list, the numbers and the delays stand for the reasons the superseded record gives. A send without credentials
already meets K8's other `401` for real, so an armed one is free to stand for credentials K8 turns down. The `404` K8
was seen giving to a `POST` is the one for a path it does not serve, so an armed `404` stands for a send that reaches
no endpoint.

## Consequences

- **Good:** a client's handling of credentials K8 turns down can be tried against K8's text, its user name included.
- **Bad:** a test that read the armed `401`'s former text gets another; `host` names the host the request was made
  to, which K8 may write as its own whatever the request; and every form but the `401` and the `404` rests on the
  specification.
- **Follow-up:** none.
