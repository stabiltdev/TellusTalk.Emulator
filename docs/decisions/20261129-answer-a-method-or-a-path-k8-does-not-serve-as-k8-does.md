---
status: accepted
date: 2026-11-29
deciders: [Peter Hedberg]
---

# ADR 20261129-answer-a-method-or-a-path-k8-does-not-serve-as-k8-does: Answer a method or a path K8 does not serve as K8 does

## Context and Problem Statement

On 2026-11-29 K8 answered `GET /send/v1` with a `404` and the plain text `Method not supported: GET`, and
`POST /send/v2` with a `404` and Werkzeug's description as HTML, both with its usual headers
([k8-behaviour.md](../k8-behaviour.md)). The emulator gave ASP.NET Core's empty `405` and `404`, so a client that
reads the status or the text met answers K8 does not give. The emulator serves its own paths beside K8's, at the root,
as [ADR 20261108-serve-tellustalks-paths-at-the-root](20261108-serve-tellustalks-paths-at-the-root.md) has it.

## Considered Options

- Map a fallback endpoint for every path the emulator does not serve.
- Rewrite the framework's empty `405` on `send/v1`, and its `404` where no endpoint matched, after the fact.
- Keep the framework's answers.

## Decision Outcome

**Another method than `POST` on `send/v1` is answered `404` with `Method not supported: <method>` as `text/plain` and
`Allow: POST`, and a path outside the emulator's own with `404` and Werkzeug's description as `text/html`, each with
TellusTalk's headers and whether or not the request has credentials. The read API under `api/`, the page and its files
keep the framework's answers.** `NotServedAnswers` rewrites them; `TellusTalkMethodNotSupported` and
`TellusTalkNotFound` write them.

A fallback endpoint takes the requests the framework answers `405` or `415` on the read API too, since endpoint routing
weighs a route constraint only after it has chosen by method and content type; even a constraint that turns away
`api/` leaves those requests a bare `404`. Rewriting after the fact touches only an answer the framework left empty.
A `404` from an endpoint, such as an unknown message, is left alone. That the other methods and a request without
credentials are answered as the one probe was is a reading, listed in k8-behaviour.md.

## Consequences

- **Good:** a client that calls the wrong method or path meets K8's status and text locally.
- **Bad:** the emulator answers a path that K8 may serve under another API, such as its log API, as one it does not
  serve; and a path that ends in a file name keeps the framework's `404` even outside the page.
- **Follow-up:** none.
