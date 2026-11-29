---
status: accepted
date: 2026-11-29
deciders: [Peter Hedberg]
supersedes: [ADR 20261108-post-delivery-reports-only-to-http-urls](20261108-post-delivery-reports-only-to-http-urls.md)
---

# ADR 20261129-post-delivery-reports-in-the-format-the-address-names: Post delivery reports to http(s) URLs in the format the address names, and report a blocked SMS at once

## Context and Problem Statement

[ADR 20261108-post-delivery-reports-only-to-http-urls](20261108-post-delivery-reports-only-to-http-urls.md) posted
reports as JSON alone, since no other format had been seen, and recorded a `content_type` of
`application/xml` or `application/x-www-form-urlencoded` as not sent.
[ADR 20261120-answer-a-send-as-k8-does](20261120-answer-a-send-as-k8-does.md) left a number K8 blocks unreported until
someone saw K8 report one. On 2026-11-29, K8 was seen to post a report as XML and as a form when the address asked for
them, and to post a blocked report for a number it blocks within half a second. The XML and the form report were each
seen with an `echo` of one string only, so how K8 writes a nested `echo`, a list or characters outside ASCII in either
format is still unknown.

## Considered Options

- Keep posting JSON alone.
- Write XML and forms as K8 was seen to, and follow the Python libraries K8's output points to where a value was not
  seen.
- Write them only for an `echo` of the shape that was seen, and record any other as not sent.

## Decision Outcome

**A delivery report is posted only to an http(s) URL, with the receiver's certificate checked, as JSON, XML or a form
as the address's `content_type` names, matched without regard to case; a held-back send and a number K8 blocks are
reported at once; an e-mail or `sms:` address and any other `content_type` are recorded as not sent, and nothing is
retried.** `ReportSender` picks the writer from its table of formats: `DeliveryReport.Json`, `ReportXml` or
`ReportForm`, the last two walking the JSON report's fields in its order. `MessageStore.Blocked` queues every message
blocked as it is stored, and `BlockedReports` reports each. `AutomaticReports`, `Emulator__FailingNumbers` and the
reports on request work as before.

K8 runs on Python, and its texts already follow Python's rules
([ADR 20261120-refuse-a-send-as-k8-was-seen-to](20261120-refuse-a-send-as-k8-was-seen-to.md)). Its XML writes an empty
element as ElementTree does, `<to_name />`, and its form writes `echo` as `json.dumps` does, so where a value was not
seen the emulator writes what those would with their defaults, as K8 was seen to use them wherever that could be told:
its JSON escapes `ł` as `json.dumps` does by default, so its XML is taken to write a character outside ASCII as
ElementTree's default reference, such as `&#229;`. A value that is not a string goes into the XML as Python's `str()`,
a choice of the emulator's own, since ElementTree takes text alone. Recording an unseen shape as not sent would cost a
test its report for an `echo` nested one level deeper than the probe's, which is a likely `echo` for an app to send.

## Consequences

- **Good:** an app's XML or form report handler, and its handling of a blocked number's report, can be tested locally.
- **Bad:** an `echo` that is not an object of strings, or text outside ASCII, may be written differently from K8, and
  nothing tells a test so.
- **Follow-up:** none.
