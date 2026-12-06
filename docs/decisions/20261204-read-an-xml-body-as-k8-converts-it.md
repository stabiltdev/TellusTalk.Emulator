---
status: superseded by [ADR 20261206-read-xml-and-form-bodies-as-k8-converts-them](20261206-read-xml-and-form-bodies-as-k8-converts-them.md)
date: 2026-12-04
deciders: [Peter Hedberg]
supersedes: [ADR 20261129-take-a-list-of-send-objects-as-one-job](20261129-take-a-list-of-send-objects-as-one-job.md)
---

# ADR 20261204-read-an-xml-body-as-k8-converts-it: Answer a body K8 does not read as a send as K8 does, take a list of send objects as one job, and read an XML body as K8 converts it

## Context and Problem Statement

[ADR 20261129-take-a-list-of-send-objects-as-one-job](20261129-take-a-list-of-send-objects-as-one-job.md) kept XML
and form bodies as the emulator's limits, answered `415`. On 2026-11-29 and 2026-12-04
([k8-behaviour.md](../k8-behaviour.md)), K8 took XML as `application/xml` and `text/xml` and read it into the fields its
JSON path reads: the root's name ignored, a repeated element a list, every value a string, `text` stripped, a field in
a default namespace named by its local name. It refused such fields as it refuses JSON, and answered XML that is not
well-formed `500` with the error of Python's expat parser. A client that sends XML met a `415` K8 never gives.

## Considered Options

- Convert an XML body into the JSON object K8 reads from it, and read that object with the reader JSON bodies go
  through.
- Read XML with a reader of its own, into the same request.
- Bind the body to a type by its content type, with a serializer such as `XmlSerializer`.

## Decision Outcome

**JSON that does not parse, an empty body that is not XML and JSON that is false by Python's truth test are read as an
empty object. JSON that is neither an object nor a list of objects, and a body of another type than JSON, XML or a
form, are refused `400` with the validator's errors as `application/json`, written as K8 wrote them. A list of send
objects is one job: each object is read as a send of its own, every message carries the warning `body-is-a-list`, and
the answer counts every recipient of every object, with the entries of each in its lists, in the list's order. The
first object refused refuses the list, and nothing in it is caught. An XML body (`application/xml` or `text/xml`) is
converted as K8 converts it, the root's name ignored, a repeated element a list, every value a stripped string,
attributes ignored, a field named by its local name, and read as that JSON object; XML that is not well-formed is
answered `500` with expat's text; form bodies stay the emulator's limit.** `BodyFormats` tells the types apart by
their media type, without regard to case and whatever its parameters; `SendRequestReader` reads a JSON body, and a
list as an `AcceptedList`; `BodyValidation` writes the errors; `MessageFactory` makes one job of a list's requests; and
`TellusTalkRefusal` answers in either of K8's forms. `XmlBody` converts an XML body into the JSON object, decoded in
the encoding its byte order mark, declaration or first bytes show, or gives expat's error, which is answered as a
`FailedInTellusTalk`; `SendRequestReader.ReadXml` reads the object as a JSON body's, without a warning for a string
where the specification has a number or a boolean. A caught XML send has in `fields` what K8 read from it, in
`request` the XML decoded, and in `requestContentType` the type as sent.

The bodies K8 does not read stand for the reasons the superseded record gives, and so does a list. K8 converts XML into
the structure its JSON path reads, so converting it the same way keeps every rule, refusal and warning of a JSON body
for XML with one reader to maintain. A reader of its own would repeat those rules and could drift from them; and
`XmlSerializer`, binding `to` and `text` as strings, keeps the last of two elements of either, so it loses a recipient
and takes two `text` where K8 refuses them. Where K8 was not seen, the emulator strips every value as K8 stripped
`text`, drops text beside child elements, reads a root without child elements as an empty object, names an element
with a declared prefix by its local name, and answers other parse errors with expat's
`not well-formed (invalid token)`. Form bodies, which K8 reads by rules of their own, such as `echo_probe` as `echo`'s
`probe`, stay the emulator's limit.

## Consequences

- **Good:** a client that sends XML meets K8's answer, its refusals and its server errors, and its messages are caught
  with the fields K8 read from it.
- **Bad:** the answer to a list with one object or with several recipients per object, the order of its invalid
  entries, a list K8 refuses part of, JSON that is false, a body of another type than `text/plain` or without one, and
  a value outside ASCII in the errors rest on readings. So do, in XML, mixed content, a root without child elements,
  stripping beyond `text`, parse errors other than an unexpected end and an unbound prefix, and a declared prefix.
- **Follow-up:** none.
