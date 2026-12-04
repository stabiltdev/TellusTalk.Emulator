---
status: accepted
date: 2026-12-04
deciders: [Peter Hedberg]
---

# ADR 20261204-answer-a-send-in-the-format-accept-or-its-body-names: Answer a send it takes in the format Accept names, and otherwise in its body's format

## Context and Problem Statement

On 2026-12-04 ([k8-behaviour.md](../k8-behaviour.md)), K8 answered a JSON body with `Accept: application/xml` in XML,
an XML body with `Accept: application/json` in JSON, and a request without `Accept` or with `Accept: */*` in its
body's format. The emulator answered JSON whatever was asked, so a client that asked for XML met an answer K8 does
not give. [ADR 20261120-answer-a-send-as-k8-does](20261120-answer-a-send-as-k8-does.md) decides what an
answer holds, and stands; this record decides its format.

## Considered Options

- Answer in JSON always.
- Answer in the body's format alone.
- Answer in the format `Accept` names, and otherwise in the body's format.

## Decision Outcome

**A send that is taken is answered in the first of JSON, XML and a form that `Accept` names, by quality, and otherwise
in its body's format; refusals, server errors, the emulator's limits and armed failures keep their answers.**
`AnswerFormats.Choose` takes the entries of `Accept` with a quality above 0, highest first and in the header's order
among equals, and the first whose type is `application/json`, `application/xml` or `text/xml`, or
`application/x-www-form-urlencoded`; `*/*` names none. `SendAnswer` writes the answer as `application/json`,
`application/xml` or `application/x-www-form-urlencoded`, without a charset: XML as K8 was seen to write it, `<root>`
holding the members in their order with a list of one object as one element holding its fields, and a form with the
names in alphabetical order and a list of one object as one pair of its `json.dumps`.

Answering JSON always, or in the body's format alone, gives an answer K8 was seen not to give. Where K8 was not seen,
the emulator weighs `Accept`'s entries by quality, keeps the header's order among equals, and matches its three
formats by name only, never by a range such as `application/*`; it takes `text/xml` as XML, since K8 reads a
`text/xml` body as XML, and answers a form as K8 answers a form body. A list of several objects gets an element or a
pair per object, and in XML a character outside ASCII a reference and an empty value an empty element, as in an XML
report.

## Consequences

- **Good:** a client that asks for XML meets the answer K8 gives it, and one that names nothing, or `*/*`, the answer
  in its body's format.
- **Bad:** a browser's `Accept`, which names `application/xml` before `*/*`, gets XML on a JSON send. Quality values,
  several types, `text/xml`, a form, and lists of several objects in XML and form answers rest on readings, not on
  answers seen. A range such as `application/*` names none of the three, so it gets the body's format.
- **Follow-up:** none.
