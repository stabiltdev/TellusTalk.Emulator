---
status: accepted
date: 2026-12-06
deciders: [Peter Hedberg]
supersedes: [ADR 20261204-read-an-xml-body-as-k8-converts-it](20261204-read-an-xml-body-as-k8-converts-it.md)
---

# ADR 20261206-read-xml-and-form-bodies-as-k8-converts-them: Answer a body K8 does not read as a send as K8 does, take a list of send objects as one job, and read XML and form bodies as K8 converts them

## Context and Problem Statement

[ADR 20261204-read-an-xml-body-as-k8-converts-it](20261204-read-an-xml-body-as-k8-converts-it.md) kept form bodies
as the emulator's limit, answered `415`. On 2026-11-29 and 2026-12-04 ([k8-behaviour.md](../k8-behaviour.md)), K8
took a send as `application/x-www-form-urlencoded`, answered it as a form, and read it into the fields its JSON path
reads: a repeated name a list, every value a string, the names that begin `echo_` the members of `echo`. It refused
such fields as it refuses JSON and XML, with the same text for two `text`. A client that posts forms met a `415` K8
never gives.

## Considered Options

- Convert a form body into the JSON object K8 reads from it, as an XML body is converted, and read that object with
  the reader XML goes through.
- Read the form with ASP.NET's form reader, `ReadFormAsync`.
- Rewrite the form as JSON text and read it with the reader JSON bodies go through.

## Decision Outcome

**JSON that does not parse, an empty body that is not XML and JSON that is false by Python's truth test are read as an
empty object. JSON that is neither an object nor a list of objects, and a body of another type than JSON, XML or a
form, are refused `400` with the validator's errors as `application/json`, written as K8 wrote them. A list of send
objects is one job: each object is read as a send of its own, every message carries the warning `body-is-a-list`, and
the answer counts every recipient of every object, with the entries of each in its lists, in the list's order. The
first object refused refuses the list, and nothing in it is caught. An XML body (`application/xml` or `text/xml`) is
converted as K8 converts it, the root's name ignored, a repeated element a list, every value a stripped string,
attributes ignored, a field named by its local name, and read as that JSON object; XML that is not well-formed is
answered `500` with expat's text. A form body (`application/x-www-form-urlencoded`) is decoded as Werkzeug decodes it
and converted as K8 converts it, a repeated name a list, every value a string, the names that begin `echo_` the members
of `echo`, and read as that JSON object; a form that is not UTF-8 has no fields.** `BodyFormats` tells the types apart
by their media type, without regard to case and whatever its parameters; `SendRequestReader` reads a JSON body, and a
list as an `AcceptedList`; `BodyValidation` writes the errors; `MessageFactory` makes one job of a list's requests; and
`TellusTalkRefusal` answers in either of K8's forms. `XmlBody` converts an XML body into the JSON object, decoded in
the encoding its byte order mark, declaration or first bytes show, or gives expat's error, which is answered as a
`FailedInTellusTalk`; `FormBody` converts a form body into the JSON object; and `SendRequestReader.ReadConverted`
reads either object as a JSON body's, without a warning for a string where the specification has a number or a
boolean. A caught XML or form send has in `fields` what K8 read from it, in `request` the XML decoded or the form as
sent, and in `requestContentType` the type as sent.

The bodies K8 does not read, a list and XML stand for the reasons the superseded record gives. K8 converts a form into
the structure its JSON path reads, as it converts XML, so a form goes through the reader XML goes through and keeps
every rule, refusal and warning of a JSON body. ASP.NET's form reader refuses more than 1,024 fields and keys over
2,048 characters, decodes a body that is not UTF-8 its own way and does not keep the body as sent, so it would refuse
what K8 takes; and a form rewritten as JSON text loses that its values are text, so `sms_max_parts=3` would carry a
`wrong-json-type` warning. K8's `401` and `404` texts are Werkzeug's, so where K8 was not seen the form is decoded as
Werkzeug 3.1.9 decodes it: an escape that does not decode as UTF-8 kept as written, a `%` without two hex digits kept,
a body that is not UTF-8 read as having no fields, and the `charset` parameter ignored. K8's validation errors are
pydantic 2's, which rules out Werkzeug 2.2.3; between 2.3.8 and 3.1.9 the emulator follows the newer. A repeated
`echo_` name is a list, `echo_` alone the member `""`, and the `echo_` names replace an `echo` beside them.

## Consequences

- **Good:** a client that sends XML or a form meets K8's answer, its refusals and its server errors, and its messages
  are caught with the fields K8 read from it.
- **Bad:** the answer to a list with one object or with several recipients per object, the order of its invalid
  entries, a list K8 refuses part of, JSON that is false, a body of another type than `text/plain` or without one, and
  a value outside ASCII in the errors rest on readings. So do, in XML, mixed content, a root without child elements,
  stripping beyond `text`, parse errors other than an unexpected end and an unbound prefix, and a declared prefix. In a
  form, the decoding beyond what was seen rests on Werkzeug 3.1.9, where 2.2.3 reads a byte that does not decode as
  U+FFFD and 2.3.8 answers a body that is not UTF-8 `413`. The `echo_` rules beyond `echo_probe` and the absence of a
  size limit rest on readings of what was seen, not on Werkzeug, which does nothing with `echo_` names.
- **Follow-up:** none.
