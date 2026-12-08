# TellusTalk Emulator

A local stand-in for [TellusTalk](https://tellustalk.com/)'s
[K8 send API](https://k8api.tellustalk.com/openapi_docs/redoc.html). It catches what an app sends and shows it on a
web page, so nothing reaches a real phone or mailbox during development and testing.

Not affiliated with TellusTalk.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/overview-dark.png">
  <img alt="The page: the sent messages in a list, a flash SMS marked with a bolt, and the selected SMS on a phone, marked where its second part begins, with its parts, details and request beside it." src="docs/screenshots/overview-light.png">
</picture>

## What it does

- Takes `POST /send/v1` the way TellusTalk's K8 platform does, so an app runs its real TellusTalk client against it
  with only the base address changed.
- Answers with a job id in TellusTalk's form and the headers TellusTalk sends.
- Catches a message for each recipient, on every channel: SMS, e-mail, fax, MMS, voice and groups.
- Keeps every message in memory and shows it on a page at `/`: a list of the sent, the scheduled and the blocked, each
  SMS as the recipient's phone shows it, with the parts it splits into, and a message on another channel plainly, each
  with its request as sent and in a readable form.
- Serves what it caught to automated tests through a read API under `/api/`, which the package
  [`Stabilt.TellusTalk.Emulator.Client`](src/Stabilt.TellusTalk.Emulator.Client/README.md) reads as typed models.
- Posts a delivery report, in the form TellusTalk posts one, to each URL in an SMS's `report_to`: delivered, or failed
  for a number set to fail, blocked at once for a send it held back or a number it blocks, and on request from the page
  or the read API.
- Lets a test or the page reply as the recipient of an SMS sent from a reply number, and posts the reply to the message's
  `reply_to` as TellusTalk posts it.
- Holds back an SMS that duplicates one the same user sent in the five minutes before, and blocks an SMS number that is
  not numeric, as TellusTalk does.
- Refuses only what TellusTalk refuses and what it cannot record; everything TellusTalk's specification forbids but
  TellusTalk accepts becomes a warning on the message.
- Answers the next sends, to any number or to one, with the `4xx` and `5xx` a test arms, late if asked, so a client's
  retries and timeouts can be tried.

It sends nothing onward. Its only outgoing calls are the delivery reports and the replies to the URLs a request names.

## What it covers

| | Covered | Not yet |
|---|---|---|
| Platform | K8, `k8api.tellustalk.com` | The legacy platform, `api.tellustalk.com`; the HTTP-GET API; e-mail-to-SMS |
| API | `POST /send/v1` | K8's other APIs |
| Channel | SMS, with every field the specification defines for it; e-mail, fax, MMS, voice and groups, caught and listed | A view of their own, reports and hold-back for e-mail, fax, MMS, voice and groups; `log:` addresses, secure messages, signatures and payments, which are refused |
| Body | JSON, XML and forms, a list of send objects as one job, and TellusTalk's refusals of a body it does not read as a send | |
| Delivery reports | JSON, XML or a form to http(s) URLs, automatically and on request | Reports by e-mail or SMS, other report formats, retries |
| Replies | A reply to an SMS from a reply number, joined to the newest message as TellusTalk joins it and posted to `reply_to` | The e-mail TellusTalk sends for a message without `reply_to`; replies on other channels |
| Storage | In memory | Persistence: a restart empties the lists |
| Failures | TellusTalk's own `401` for missing credentials and, when a test arms it, for wrong ones, its `400` refusals of fields, its `500` for `attachments`, for XML that is not well-formed and for XML in an encoding it does not read, and its `404` for another method or path, refusals of what the emulator cannot record, and a list of `4xx` and `5xx`, late if asked, for the next sends to any number or to one, on request | Dropped connections |

## Running it

```shell
docker run --rm -p 8080:8080 ghcr.io/stabiltdev/tellustalk-emulator:<version>
```

A release is tagged with its version, such as `0.1.0`, with its major and minor version, `0.1`, and with `latest`; a
pre-release, such as `0.2.0-beta.1`, only with its version.

Open `http://localhost:8080/` for the page, and give the app `http://localhost:8080/` where it would have
`https://k8api.tellustalk.com/`. Any user name and password are accepted, but the credentials must be sent up front:
TellusTalk answers `401` without a `WWW-Authenticate` challenge, and so does the emulator. TellusTalk's `401` for wrong
credentials a test gets by arming it; see [failing sends](#failing-sends).

### From an Aspire AppHost

The package [`Stabilt.TellusTalk.Emulator.Aspire`](src/Stabilt.TellusTalk.Emulator.Aspire/README.md) adds the emulator,
healthy once it answers, and gives an app its address:

```csharp
var tellusTalk = builder
    .AddTellusTalkEmulator("tellustalk")
    .WithSmsSender(TellusTalkSmsSender.Text("Acme"));

builder
    .AddProject<Projects.Api>("api")
    .WithReference(tellusTalk)
    .WaitFor(tellusTalk);
```

`WithReference` sets `TellusTalk__BaseUrl`, the setting `TellusTalk:BaseUrl`; its second argument names another. The
credentials still come from the app's own configuration, and any will do. The package runs the image of its own
version. Without the package, the same container is:

```csharp
var tellusTalk = builder
    .AddContainer("tellustalk", "ghcr.io/stabiltdev/tellustalk-emulator", "<version>")
    .WithHttpEndpoint(targetPort: 8080, name: "http")
    .WithHttpHealthCheck("/api/health", endpointName: "http");
```

### From Testcontainers

The package [`Stabilt.TellusTalk.Emulator.Testcontainers`](src/Stabilt.TellusTalk.Emulator.Testcontainers/README.md)
starts the emulator once it answers, and gives its address:

```csharp
await using var emulator = new TellusTalkEmulatorBuilder()
    .WithSmsSender(TellusTalkSmsSender.Text("Acme"))
    .Build();

await emulator.StartAsync();

var baseAddress = new Uri(emulator.GetBaseAddress());
```

It has the Aspire package's settings, by the same names, and runs the image of its own version. Without the package, the
same container is:

```csharp
var emulator = new ContainerBuilder("ghcr.io/stabiltdev/tellustalk-emulator:<version>")
    .WithPortBinding(8080, assignRandomHostPort: true)
    .WithWaitStrategy(Wait
        .ForUnixContainer()
        .UntilHttpRequestIsSucceeded(request => request
            .ForPort(8080)
            .ForPath("/api/health")))
    .Build();

await emulator.StartAsync();

var baseAddress = new Uri($"http://{emulator.Hostname}:{emulator.GetMappedPublicPort(8080)}/");
```

### Reading what was sent in a test

The package [`Stabilt.TellusTalk.Emulator.Client`](src/Stabilt.TellusTalk.Emulator.Client/README.md) lists, reads and
clears what the emulator caught, with the filters escaped:

```csharp
using var emulatorApi = new TellusTalkEmulatorClient(baseAddress);

// Before each test: start from empty lists.
await emulatorApi.DeleteMessagesAsync();

// … the code under test sends an SMS …

var sent = await emulatorApi.GetMessagesAsync(new MessageQuery
{
    State = MessageState.Sent,
    Channel = MessageChannel.Sms,
    To = "+46701740605",
});
var message = Assert.Single(sent);

Assert.Equal("Your code is 482913", message.Text);
Assert.Equal("Acme", message.Sender!.Shown);
Assert.Empty(message.Warnings);
```

Without the package, the same is:

```csharp
using var emulatorApi = new HttpClient { BaseAddress = baseAddress };

// Before each test: start from empty lists.
await emulatorApi.DeleteAsync("api/messages");

// … the code under test sends an SMS …

var list = await emulatorApi.GetFromJsonAsync<JsonElement>("api/messages?state=sent&channel=sms&to=%2B46701740605");
var message = list.GetProperty("messages")[0];

Assert.Equal("Your code is 482913", message.GetProperty("text").GetString());
Assert.Equal("Acme", message.GetProperty("sender").GetProperty("shown").GetString());
Assert.Empty(message.GetProperty("warnings").EnumerateArray());
```

### Settings

| Environment variable | Default | Meaning |
|---|---|---|
| `Emulator__SmsSender` | `replysms` | The user's Sender in TellusTalk: `replysms`, `text:<name>`, `number:<number>` or `subject`. Shown when a request has no sender field. |
| `Emulator__ReplyNumbers` | `+46701740698` | The numbers TellusTalk hands out for replies, `+` and digits, separated by commas and tried in the order written. Each user is shown one per recipient: the first no other user holds for that recipient, kept as long as the emulator holds a message between them that shows it; when every number is held, the first is shared. Shown for `replysms`, for Sender `replysms` or `subject`, when the sender field K8 chose is empty, and for an `sms_originator_number` that is not `+` and digits. |
| `Emulator__SmsMaxParts` | `8` | The user's Max number of parts in TellusTalk, 1 or more: a text sent without `sms_max_parts` is cut to what fits that many parts. `sms_max_parts` holds over it. |
| `Emulator__ReplyNumber` | none | Obsolete. Honoured only when `Emulator__ReplyNumbers` is not set, as a pool of one. |
| `Emulator__AccountSender` | none | Obsolete. Honoured only when `Emulator__SmsSender` is not set: a value of `+` and digits means `replysms` with that number as a pool of one (unless `ReplyNumbers` or `ReplyNumber` is set); anything else means `text:<value>`. |
| `Emulator__RetentionLimit` | `1000` | How many messages are kept; the oldest go first. |
| `Emulator__ReportDelaySeconds` | `1` | How long after a message is sent, or falls due, its delivery report goes out. |
| `Emulator__FailingNumbers` | none | Numbers whose reports say the operator could not deliver, separated by commas. |
| `Emulator__BlockDuplicates` | `true` | Whether an SMS is held back, as TellusTalk does, when the same user sent the same subject and text to the same number in the five minutes before. |

## Refusals and warnings

The emulator refuses:

- a body TellusTalk does not read as a send, as TellusTalk answers it. JSON that does not parse, an empty body that is
  not XML, and JSON that is false by Python's truth test, such as `null` or `[]`, are read as an empty object, so they
  are refused for their `to` below. JSON that is neither an object nor a list of objects, a body of another type than
  JSON, XML or a form, such as JSON sent as `text/plain`, and a form without fields, such as one that is not UTF-8,
  are refused with `400` and the errors of TellusTalk's validator as `application/json`, such as
  `[{"type":"dict_type","loc":["dict[any,any]"],"msg":"Input should be a valid dictionary","input":"<Excluded bytes:len=71>"},{"type":"list_type","loc":["list[dict[any,any]]"],"msg":"Input should be a valid list","input":"<Excluded bytes:len=71>"}]`.
  XML that is not well-formed, or in an encoding TellusTalk does not read, is answered `500` with the text of Python's
  expat parser or of Python itself as `text/html`, such as `no element found: line 1, column 84` or
  `unknown encoding: x-no-such-encoding`;
- what TellusTalk refuses, each with TellusTalk's own text as `text/html`: a request without credentials, or with
  malformed ones, with `401`; and with `400`, in this order:
  - a `to` or `text` that is absent, null or empty, `0` and `false` included (`key: to is missing or empty`), or of
    another type than `to` takes (a string, a list or an object) or `text` takes (a string);
  - a `reply_to` or `report_to` that is null, a number or a boolean;
  - an `sms_validity_time` or `sms_max_parts` that Python's `int()` cannot read, such as null, `"abc"`, `"1.0"` or
    `[1]` (`Invalid sms_max_parts not an int: abc`); a number with a fraction, `true` and `false` pass;
  - a character set, `sms_character_set` or, when that is absent or null, `sms_format`, that is neither null nor a
    string, or a string other than `optimize`, `gsm`, `unicode` or `binary`, matched exactly; and a binary SMS whose
    `sms_udh` is absent, null or empty, `0` and `false` included;
  - an `sms_header` that is not a string, null included;
  - a sender field (`subject`, `sms_originator_source`, `sms_originator_text` or `sms_originator_number`) that is null
    or not a string (`Invalid subject not a string: None`), an `sms_originator_source` other than `replysms`, `text`,
    `number` or `subject`, matched exactly, case included, and a source of `subject`, `text` or `number` without its
    value (`subject`, `sms_originator_text` or `sms_originator_number`, absent or empty);
  - a `billing_id` string holding anything but ASCII letters and digits, `å` included; an empty one, or one that is no
    string, passes.

  Where TellusTalk was not seen to check two of them against each other, the order is the emulator's, and where a rule
  rests on a reading of TellusTalk's text rather than on a value seen, [k8-behaviour.md](docs/k8-behaviour.md) says so.
  All come before the emulator's own limits;
- what TellusTalk answers with `500`, with its text as `text/html`: an `attachments` that Python cannot iterate, such as
  null (`'NoneType' object is not iterable`), or one holding an item without `pop`, such as a string's characters
  (`'str' object has no attribute 'pop'`). A list of objects, as the specification has it, passes. It comes before the
  refusals of the fields after `text`;
- what it cannot record, each with a `400` and a `text/plain` body that begins `TellusTalk Emulator:` and says it is
  the emulator's limit: recipient objects (the form secure messages and signatures take) as `to` or in it, a `to` list
  holding something other than an address, and a `log:` recipient, which TellusTalk answers with a `log_href` the
  emulator cannot give.

In a list of send objects, the first object refused refuses the list, with that object's answer, and nothing in the
list is caught.

A request K8 does not serve is answered as K8 answers it, with TellusTalk's headers and credentials or not: another
method than `POST` on `send/v1` with `404`, `Allow: POST` and `Method not supported: <method>` as `text/plain`; and a
path outside the emulator's own, which are the read API under `api/`, the page and its files, with `404` and Werkzeug's
text, `The requested URL was not found on the server. …`, as `text/html`.

Everything else is accepted and answered as TellusTalk answers it. What TellusTalk's specification forbids, or what
TellusTalk was seen to correct quietly, becomes a warning on the message, shown on the page and served by the read API:

| Code | When |
|---|---|
| `body-is-a-list` | A body that is a list of send objects, which no send schema defines; TellusTalk takes it as one job. |
| `unknown-field` | A field no send schema defines; TellusTalk ignores it. |
| `wrong-json-type` | A field of another JSON type than the schema's, such as `"sms_flash": "true"`. |
| `to-missing-prefix` | A recipient without any channel's prefix; the emulator reads it as an SMS number. |
| `to-spaces-removed` | Spaces in a number; the emulator removes them, as TellusTalk does in an SMS number. |
| `to-hyphens-removed` | Hyphens in a number; the emulator removes them after the spaces, as TellusTalk does in an SMS number. |
| `to-not-digits` | A number that is not `+` followed by digits. |
| `to-email-invalid` | An `email:` address without a name, `@` and a domain. |
| `originator-text-too-long` | On an SMS, `sms_originator_text` over 11 characters; TellusTalk accepts it, and a phone shows its first 11. |
| `subject-too-long` | On an SMS, `subject` as the sender, named or chosen by TellusTalk, over 11 characters; a phone shows its first 11. |
| `originator-number-invalid` | On an SMS, `sms_originator_number` that is not `+` followed by digits; the reply number is shown instead, as TellusTalk sends it. |
| `single-thread-without-replysms` | On an SMS, `sms_single_thread` when the source that decided the sender, or the user's Sender setting when it decided, is not `replysms`. |
| `format-deprecated` | On an SMS, `sms_format`, which `sms_character_set` replaces. |
| `binary-not-hex` | A binary SMS whose text is not hex. |
| `gsm-unsupported-characters` | On an SMS, characters outside the GSM alphabet under `sms_character_set: gsm`; the emulator sends the text as UCS-2, as TellusTalk does. |
| `max-parts-invalid` | On an SMS, `sms_max_parts` below 1. |
| `max-parts-exceeded` | On an SMS, a text needing more parts than `sms_max_parts` allows; the emulator cuts it to what fits them, as TellusTalk does, and keeps binary content whole. |
| `scheduled-time-invalid` | A `scheduled_send_time` that is not an ISO 8601 date and time; the message is sent at once. |
| `report-address-invalid` | A `report_to` or `reply_to` that is no e-mail address, `sms:` number or http(s) URL. |

A warning about the request, or about any of its recipients, is on every message of the request; one about an SMS is
on its SMS messages only. A test can assert that a message carries no warnings, and so catch what TellusTalk would let
through.

## XML bodies

An XML body, sent as `application/xml` or `text/xml`, is converted into the fields of a JSON object: the root
element's name ignored; each element in it a field named by its local name, as TellusTalk read elements in a default
namespace, and an element with a declared prefix the same way by the emulator's choice; a repeated element a list; an
element holding elements an object; and any other element its text as a string, stripped of the whitespace around it,
as TellusTalk stripped `text`. Attributes are ignored. A doctype is read, and an entity it declares expanded where it
is used, as TellusTalk expands one; nothing is fetched, so an external entity reads as empty, and a reference to an
entity that is not declared is refused with `undefined entity`. From there it is read as that JSON, with strings where
JSON has numbers and booleans: a whole number in `sms_max_parts` counts, as TellusTalk was seen to count one, and
`"true"` in `sms_flash` sends a flash SMS, as it does in JSON. Such a string carries no `wrong-json-type` warning, since
XML has nothing but text. A flag other than `true` or `false`, such as `<sms_flash>yes</sms_flash>`, which TellusTalk
accepts without its reading being known, carries one, and so does a list or an object where a string is due. It is
refused as that JSON is, such as with `key: text is of type list expected (str)` for two `text` elements.

The encoding comes from the byte order mark or the XML declaration, such as
`<?xml version="1.0" encoding="windows-1252"?>`, and without either is UTF-16 if one of the first two bytes is `00`,
else UTF-8. A declaration names UTF-8, UTF-16, UTF-16BE, UTF-16LE, ISO-8859-1 or US-ASCII, which Python's expat reads
itself, or an encoding of one byte per character that Python has a codec for and .NET also resolves, read a byte at a
time as that codec decodes it; so `utf8`, which is not expat's name for UTF-8, reads ASCII alone. Another encoding is
refused with the text Python's expat and pyexpat give for it, which is TellusTalk's own for every refusal seen: a name
without a codec with `unknown encoding: <name>`; one of more than a byte per character, such as `utf-32`, with
`multi-byte encodings are not supported`; one whose codec moves a character of XML's syntax, such as EBCDIC's `cp037`,
with `unknown encoding` where the name begins; one of expat's names that disagrees with the bytes, such as `UTF-16`
over UTF-8, with `encoding specified in XML declaration is incorrect` there; and another name over UTF-16 bytes, and
UTF-32 bytes, with `not well-formed (invalid token)`. A message's `request` is the XML decoded. What TellusTalk was not
seen doing with XML, and what the emulator does there, is in [k8-behaviour.md](docs/k8-behaviour.md).

## Form bodies

A form body, sent as `application/x-www-form-urlencoded` or as `multipart/form-data`, which TellusTalk reads as a form
too, is converted into the fields of a JSON object: each name a field, in the order the names first appear; a repeated
name a list, as TellusTalk read two `to`; each name that begins `echo_` a member of an `echo` object, named by the
rest, as TellusTalk read `echo_probe=WF2&echo_n=1` as `{"probe": "WF2", "n": "1"}`; `echo` alone a string, as
TellusTalk read it; and `echo` beside `echo_` names a list of its value and their object, as TellusTalk read
`echo=plain&echo_n=1` as `["plain", {"n": "1"}]`. From there it is read as an XML body's fields are, so a count
such as `sms_max_parts=2`, and `true` or `false` in a flag such as `sms_flash`, carry no `wrong-json-type` warning.
It is refused as that JSON is, such as with `key: text is of type list expected (str)` for two `text`.

The form is decoded as TellusTalk was seen to decode one, whatever the type's `charset`: in names and values alike, `+`
is a space and an escape such as `%C3%A5` a byte; the bytes are read as UTF-8, and a sequence that does not decode is
U+FFFD, as TellusTalk read `%E5`. A multipart form's fields are its parts without a file name, each decoded as UTF-8,
or as ASCII or ISO-8859-1 when its `Content-Type` names one, and a multipart send is answered as a form. A form without
fields, such as a body that is not UTF-8, is refused as a body of another type is: with the validator's errors for its
bytes, or, when it is empty, as an empty object. A message's `request` is the form as sent. What TellusTalk was not
seen doing with forms, and what the emulator does there, is in [k8-behaviour.md](docs/k8-behaviour.md).

## The answer

A send the emulator takes is answered `200`, as TellusTalk answers it: `job_id` and `job_uuid`, the same id;
`log_uuid`, that id again, only when the request has one recipient, since each of several gets a log id of its own;
and `job_size`, the number of recipients, blocked ones included. Between them, each only when it has an entry, come
the lists of what TellusTalk could not use, every entry `{"address": <as sent>, "error": <text>}`:

- `invalid_report_to` and `invalid_reply_to`, before `log_uuid`: a `report_to` or `reply_to` that is no e-mail address,
  `sms:` number or http(s) URL, with `Unknown Address Type`. The rest of the request goes out.
- `invalid_recipients`, after `log_uuid`: an `sms:` number that is not numeric, with `Number Not Numeric`.

```json
{"job_id":"5d656a5cdafd11f1ba39a2551b38e481","job_uuid":"5d656a5cdafd11f1ba39a2551b38e481","log_uuid":"5d656a5cdafd11f1ba39a2551b38e481","invalid_recipients":[{"address":"sms:+4670174062X","error":"Number Not Numeric"}],"job_size":1}
```

The answer comes in the first of JSON, XML and a form that the request's `Accept` names, by quality, `text/xml`
counting as XML, and otherwise in the format of the request's body; `*/*` names none of them. It is `application/json`,
`application/xml` or `application/x-www-form-urlencoded`, without a charset. Refusals, server errors, the emulator's
limits and armed failures keep their own answers whatever `Accept` names.

In XML, without a declaration, the answer is `<root>` holding the members in their order, each list as an element per
entry holding its fields, a character outside ASCII as a reference such as `&#229;`, and an empty value as an empty
element such as `<address />`. The answer to one recipient:

```xml
<root><job_id>5d656a5cdafd11f1ba39a2551b38e481</job_id><job_uuid>5d656a5cdafd11f1ba39a2551b38e481</job_uuid><log_uuid>5d656a5cdafd11f1ba39a2551b38e481</log_uuid><job_size>1</job_size></root>
```

As a form, the members come with their names in alphabetical order, and each list as a pair per entry, written as
Python's `json.dumps` writes it. The answer to one recipient:

```text
job_id=5d656a5cdafd11f1ba39a2551b38e481&job_size=1&job_uuid=5d656a5cdafd11f1ba39a2551b38e481&log_uuid=5d656a5cdafd11f1ba39a2551b38e481
```

A JSON list of send objects is one job, answered as a send to all their recipients: `job_size` counts the recipients
of every object, `log_uuid` is there only when the list holds one object with one recipient, and each list of what
TellusTalk could not use holds the entries of every object, in the list's order. Each object is read as a send of its
own, with its own sender, text, schedule and report addresses.

## Duplicates

An SMS is held back when the same user sent an SMS with the same `subject` and `text` to the same number in the five
minutes before it was received, whatever its other fields. Of two identical sends that arrive at once, the one the
emulator stores second is held back. A held-back send counts for no later one. It is answered as any send, reaches no
phone, and is listed as `blocked`. `Emulator__BlockDuplicates=false` turns it off.

A message on another channel is never held back and holds back no SMS, since what TellusTalk counts as a duplicate
there has not been observed.

## Numbers TellusTalk blocks or rewrites

An `sms:` number that, without its spaces and hyphens, is empty, is a `+` alone, or holds anything but digits after an
optional leading `+` is blocked, as TellusTalk blocks it: the send is answered with the number in
`invalid_recipients`, with the error `Missing Address`, `Not a Number` or `Number Not Numeric`, and the number's message
is listed as `blocked`, with `blockedReason` `missingAddress`, `notANumber` or `numberNotNumeric`, and reaches no phone.
It is no original for a duplicate and is never held back as one, never falls due, and is reported at once as blocked.
The request's other recipients go out.

An address without a prefix is never blocked this way, since it may be an e-mail address.

An SMS number of digits without `+` is read as Swedish when TellusTalk was seen to read it so: a local number such as
`0701740605` becomes `+46701740605`, and `46701740605` becomes `+46701740605`. Any other, such as one beginning with
`00`, is kept as written. Each keeps the `to-not-digits` warning.

## Delivery reports

An SMS with a URL in `report_to` gets a report `Emulator__ReportDelaySeconds` after it is sent, or after it falls due
if it was scheduled. The report says delivered, or failed when the recipient is one of `Emulator__FailingNumbers`, so
an app's failure path can be tried with a number of its own. A report of either kind can also be sent at once, any
number of times: from the buttons beside the message on the page, or with `POST /api/messages/{id}/reports`. A
message on another channel is not reported, since TellusTalk's report for another channel has not been observed.

A report is posted once, as TellusTalk posts it: a receiver that answers with an error, or does not answer within 60
seconds, does not get it again. A redirect is followed, a `302` as a `GET` without the report and a `307` as the same
`POST`. A receiver that keeps the emulator waiting holds up no other report.

Each report is a `POST`, unless the address's settings choose another format, with the JSON TellusTalk was seen
sending:

```json
{
  "log_status": "txtDELIVERED",
  "log_status_code": 22,
  "failed_reason": "",
  "article_id": "SMS_Sent",
  "to_protocol": "SMS",
  "to_address": "sms:+46701740605",
  "to_name": null,
  "from_address": "user_id:tester",
  "from_name": "",
  "subject": null,
  "text": "Your order has shipped.",
  "html": "Your order has shipped.",
  "echo": null,
  "quantity": 1,
  "log_uuid": "5d656a5cdafd11f1ba39a2551b38e481",
  "conversation_uuid": "5d656a5cdafd11f1ba39a2551b38e481",
  "job_uuid": "5d656a5cdafd11f1ba39a2551b38e481",
  "report_time": "2026-11-07T22:00:01.000Z",
  "failed_details": null,
  "text_linebreaksbr": "Your order has shipped.",
  "template_optional_line": "--------------"
}
```

TellusTalk writes the body on one line as Python's `json.dumps` does, and so does the emulator: a space after each
comma and colon, and every character outside ASCII as a `\uXXXX` escape. The emulator also writes a number in `echo` as
Python would, such as `1.50` as `1.5`; how TellusTalk writes one has not been observed.

A failed report has `"log_status": "txtDELIVERY_FAILED"`, `"log_status_code": 21` and
`"failed_reason": "txtFAILED_REASON: txtOPERATOR_ROUTING_ERROR, None"`. `echo` carries the request's `echo` as it was
sent, and `quantity` the number of parts, the header's included. A request's `subject` heads `text`, followed by a
blank line; the SMS itself carries the message alone. `text` leaves the `sms_header` out. `text_linebreaksbr` and
`html` write each line break as `<br>` followed by the line break; a request's own `html` is not reported, as
TellusTalk does not report it.

A held-back send is reported at once, without the delay and whatever `Emulator__FailingNumbers` holds. Its report has
`"log_status": "txtBLOCKED"`, `"log_status_code": 1`, `"report_time": null`,
`"failed_reason": "txtFAILED_REASON: txtDUPLICATE_MESSAGE, Duplicate of message <id> sent within 5 minutes."` and
`"failed_details": "Duplicate of message <id> sent within 5 minutes."`, where `<id>` is the message it duplicates.

A message blocked for its number is reported at once too. Its report has `"log_status": "txtBLOCKED"`,
`"log_status_code": 1`, `"to_address": null`, `"report_time": null`,
`"failed_reason": "txtFAILED_REASON: txtNUMBER_NOT_NUMERIC, <address>"` and `"failed_details": "<address>"`, where
`<address>` is the recipient as sent, such as `sms:+4670174068X`; a `+` alone has `txtNOT_A_NUMBER` and an empty number
`txtMISSING_ADDRESS`.

The request carries `Content-Type: application/json` for a JSON report, `Accept: */*`, a `webpages-request-id` and an
`x-webpages-request-id` with the same value, and every header in the address's settings, such as
`https:{"headers":{"Authorization":"Basic …"}}://example.se/reports`. Like TellusTalk, it adds no trace context: a
`traceparent` reaches the receiver only when the settings name one.

The settings' `content_type` chooses another format, as TellusTalk writes it, matched without regard to case. With
`application/xml`, such as `https:{"content_type":"application/xml"}://example.se/reports`, the report goes as
`Content-Type: application/xml`, without an XML declaration: `<root>` holding the JSON's fields in its order, each as an
element, `null` and `""` both an empty element such as `<to_name />`, `echo`'s object as elements of their own, a
character outside ASCII as a reference such as `&#229;`, and `report_time` written `2026-11-07T22:00:01.000+00:00Z`.
With `application/x-www-form-urlencoded`, it goes as a form of that type: the fields with their names in alphabetical
order, `null` and `""` both empty, a space as `+`, an object or a list in `echo` as Python's `json.dumps` writes it,
such as `{"probe": "1"}`, and `report_time` as in XML. Any other `content_type` is recorded as not sent, since
TellusTalk's other report formats have not been seen.

Every attempt, with the receiver's status or why it was not sent, is kept on the message: on the page and in the read
API's `reports`. TellusTalk was seen to log a report delivered on a `200` or `201` and failed on a `202`, `204`, `401`
or `500`; the emulator takes every answer but `200` and `201` to fail it, so an attempt that met another answer, none
in time, or a host that does not resolve, also carries the reason TellusTalk's log gives it. The emulator checks the receiver's certificate, so from inside a container an app
on the host is best given an `http://host.docker.internal:<port>/…` address.

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/message-dark.png">
  <img width="620" alt="An SMS's details: a to-spaces-removed warning, two report addresses, one with a masked header, and four report attempts, the two to a receiver that answers 500 with the reason TellusTalk's log fails them with." src="docs/screenshots/message-light.png">
</picture>

## Replies

A reply is what the recipient's phone sends back to the number an SMS was shown from. `POST /api/replies` takes
`{"from":"+46701740605","to":"+46701740698","text":"JA"}`: the recipient's number, the reply number it was sent to, and
the text. The reply joins the newest SMS that went out to `from` and showed `to` as its sender, as TellusTalk joins it,
and is answered `404` when none did. The emulator also requires that `to` is a number its pool handed out, so a
message whose `sms_originator_number` is a pool number of its own holds no reply.

On the page, a reply is written as the recipient, in the phone's field under the newest message of a conversation: the
one a reply joins. An older message of the conversation links to the newest instead, and an SMS shown with a name or
from a number of its own rather than the pool's, to a recipient not written as `+` and digits, blocked, or scheduled for
later keeps the phone's inert bar. The page shows each reply in the phone and under Replies,
with what was posted to each address.

The reply is posted to each URL in that message's `reply_to`, as JSON in TellusTalk's order of fields: `html`,
`subject`, `to_address`, `from_name`, `from_address`, `conversation_uuid`, `quantity`, `job_uuid`, `text`,
`received_time`, `to_name`, `log_uuid` and `echo`, written as a [delivery report](#delivery-reports)'s JSON is. That a
reply escapes characters outside ASCII is inferred from TellusTalk's JSON delivery report, which wrote `ł` escaped, since
a reply holding such characters was not seen posted. The headers, the address's own headers and format settings, the
redirects, the 60-second limit and the certificate check are those of a delivery report too. A message's `report_to`
gets no reply.

A message without `reply_to` is recorded as one post, not sent, whose target is the user name: without a `reply_to`
TellusTalk e-mails the reply to the user's own address, and the emulator sends no e-mail. A `reply_to` that is an e-mail
or SMS address is recorded as not sent, one post for each address, since the emulator sends no e-mail or SMS; what
TellusTalk does with such an address has not been observed.

`POST /api/replies` answers with the reply:

```json
{
  "id": "5d656a5cdafd11f1ba39a2551b38e482",
  "messageId": "5d656a5cdafd11f1ba39a2551b38e481",
  "receivedAt": "2026-11-07T22:00:05+00:00",
  "from": "+46701740605",
  "text": "JA",
  "posts": [ { "at": "2026-11-07T22:00:05+00:00", "target": "https://example.se/replies", "sent": true, "outcome": "200 OK", "failedReason": null, "body": "{\"html\": \"JA\", …}" } ]
}
```

## The read API

| Request | Answer |
|---|---|
| `GET /api/health` | `Healthy`, as `text/plain` |
| `GET /api/messages?state=sent\|scheduled\|blocked&channel=sms\|email\|fax\|mms\|voice\|group&to=<address>&q=<text>` | `{"total": <n>, "messages": [<message>, …]}`, newest first; every filter is optional, and another `state` or `channel` is answered `400` |
| `GET /api/messages/{id}` | `<message>`, or `404` |
| `DELETE /api/messages/{id}` | `204`, or `404` |
| `DELETE /api/messages` | `204`; every message is removed, the held-back ones too |
| `POST /api/messages/{id}/reports` with `{"status":"delivered"}` or `"failed"` | For an SMS, the attempts, as in a message's `reports`, once the report has been sent; `404` for an unknown message, `400` for a message on another channel or another status |
| `POST /api/replies` with `{"from":"+46701740605","to":"+46701740698","text":"JA"}` | The reply, as in a message's `replies`, once it has been posted; `404` when no SMS to `from` shows the pool's reply number `to` as its sender, `400` for a `from` or `to` that is not `+` and digits or an empty `text`; see [replies](#replies) |
| `GET /api/events` | A WebSocket that sends a text message for each change: `{"kind":"added"}`, `removed`, `cleared`, `due`, `reported` or `replied`; a `GET` without the upgrade is answered `400` |
| `PUT /api/send-failures` with `[<failure>, …]` | The failures armed for any send, as `GET` reads them; see [failing sends](#failing-sends) |
| `PUT /api/send-failures/{number}` with `[<failure>, …]` | The same, for sends to that number only |
| `GET /api/send-failures` or `GET /api/send-failures/{number}` | `[{"status":503,"remaining":1,"delaySeconds":0}, …]`, what is left in the order it will be spent; `[]` when nothing is armed |
| `DELETE /api/send-failures/{number}` | `204`; sends to that number no longer fail |
| `DELETE /api/send-failures` | `204`; no send fails, to any number |

`to` matches a message's `to` as given, on any channel. A `+` in it is sent as `%2B`: one left unescaped arrives as a
space, and the query finds nothing. `q` searches the address, the text, an SMS's sender and another channel's subject.

A `400` or `415` from the read API carries `{"message": "…"}`, saying what is wrong; that includes a body that is
missing, is not JSON, or is not the JSON the endpoint takes. So does the `404` of `POST /api/replies`; any other `404`
has no body.

A message:

```json
{
  "id": "5d656a5cdafd11f1ba39a2551b38e481",
  "jobId": "5d656a5cdafd11f1ba39a2551b38e481",
  "state": "sent",
  "duplicateOf": null,
  "blockedReason": null,
  "channel": "sms",
  "to": "+46701740605",
  "toAsSent": "sms:+46 70 174 06 05",
  "user": "tester",
  "receivedAt": "2026-11-07T22:00:00+00:00",
  "dueAt": null,
  "sender": { "shown": "Probe", "kind": "name", "source": "text", "fromAccount": false },
  "text": "Your order has shipped.",
  "parts": { "characterSet": "gsm", "count": 1, "length": 23, "starts": [0], "leftInLastPart": 137, "maxParts": 8 },
  "reportTo": [ { "kind": "url", "target": "https://example.se/reports", "contentType": null, "headers": {} } ],
  "replyTo": [],
  "fields": { "to": "sms:+46 70 174 06 05", "text": "Your order has shipped.", "sms_originator_source": "text", "sms_originator_text": "Probe", "report_to": "https://example.se/reports" },
  "warnings": [ { "code": "to-spaces-removed", "field": "to", "text": "…" } ],
  "reports": [ { "at": "2026-11-07T22:00:01+00:00", "status": "delivered", "target": "https://example.se/reports", "sent": true, "outcome": "200 OK", "failedReason": null } ],
  "replies": [],
  "request": "<the body as it arrived>",
  "requestContentType": "application/json"
}
```

- A blocked message has `state` `blocked` and says why in `blockedReason`: `duplicate` for a held-back message, whose
  `duplicateOf` names the message it duplicates, or `numberNotNumeric`, `notANumber` or `missingAddress` for an SMS
  number that is not numeric, a `+` alone or empty. Any other message has both `null`, and a message blocked for its
  number has `duplicateOf` `null`. A report attempt's `status` may be `blocked`.
- A single recipient's message takes the job's id; each of several recipients gets an id of its own in the same job.
  A message from a list of send objects has its own object's fields in `fields`, and the whole list in `request`.
- `requestContentType` is the request's `Content-Type` as sent, such as `application/json; charset=utf-8`.
- For an XML send, `fields` holds what TellusTalk read from it, each value a string, a list or an object, and `request`
  the XML as decoded. For a form send, `fields` holds what TellusTalk read from it, and `request` the form as sent.
- `channel` is `sms`, `email`, `fax`, `mms`, `voice` or `group`. For another channel than SMS, `to` is its address
  after the prefix, `text` is the request's `text` as sent, and `sender` and `parts` are `null`.
- `sender.shown` is what the phone shows. A name over 11 characters, from `sms_originator_text`, `subject` or a Sender
  setting of `text:<name>`, is cut to its first 11, as a phone showed it; `fields` keeps it whole. A number is never
  cut.
- `sender.source` is the source the request named, else the field TellusTalk chose (`subject`, `text` or `number`),
  else `account` when the settings decided; whether the request named it is in `fields`. `fromAccount` says the shown
  sender came from the settings or the reply number rather than from the request.
- An SMS's `text` is what the phone shows: `sms_header` above the text after a blank line, and `redirect=` and
  `--LINK_VIEW--` as written, as TellusTalk was seen to send them.
- `parts.length` is in septets for `gsm`, UTF-16 code units for `ucs2` and bytes for `binary`; `starts` are where each
  part begins in `text`.
- `reports` lists every report attempt, oldest first. `sent` says whether the report reached the receiver, whatever it
  answered; `outcome` is the receiver's status, or why the report was not sent or not delivered. `failedReason` is the
  `failed_reason` TellusTalk's log gives a report it fails. A receiver that answers anything but `200` or `201` gets
  `HTTPError: Error Code: <status>` with `reason: <reason phrase>` on a second line, such as `204` and `No Content`; one
  that does not answer within 60 seconds gets `RequestError: Internal request timed out, url: ` and the URL; one whose
  host does not resolve gets
  `RequestError: OSError (type=ClientConnectorDNSError; ex=-2 Cannot connect to host <host>:<port> ssl:default [Name or service not known]), url: `
  and the URL. It is `null` otherwise, a receiver that refuses the connection included, since TellusTalk's text for
  that has not been seen.
- `replies` lists every reply the message got, oldest first, each with its `posts`: one for each address it was posted
  to, or the one unsent post of a message without `reply_to`. A post's `body` is what was posted, also when the receiver
  failed, and `null` when nothing was; `sent` and `outcome` read as a report's, and so does `failedReason`, whose rules
  were not observed for a reply.

## Failing sends

A test can make sends fail, to try its client's retries, timeouts and the point where it gives up. It arms a list of
failures before the code under test sends; the sends spend them in order, and once they are spent, sends go through
again.

```http
PUT /api/send-failures/+46701740605
Content-Type: application/json

[{"status":503,"count":2},{"status":429,"delaySeconds":5}]
```

The next two sends to `+46701740605` are answered `503`, the third `429` five seconds later, and the fourth goes
through. Sends to other numbers are left alone, so tests that each send to a number of their own can share one
emulator. Without a number, `PUT /api/send-failures` arms failures for any send, as when TellusTalk is down.

- A failure has a `status` from 400 to 599, by default 500; a `count`, by default 1; and `delaySeconds`, how long the
  send waits before it is answered, by default 0. A `PUT` without a body arms one failure with 500. Another status, a
  count below 1, a negative delay, or a number that is not `+` followed by digits is answered `400`.
- A `PUT` replaces what was armed for its number, or for any send.
- A failing send is answered with the status, its reason phrase as `text/plain`, such as `Service Unavailable`, and
  TellusTalk's headers, and nothing is recorded. A `401` is answered as TellusTalk answers wrong credentials: as
  `text/plain`, a JSON string that holds an object, whose `error` is `Missing user <user> or wrong password`, and a
  line break after it, with the request's user name and its host as `host`. A `404` is answered as TellusTalk answers a path it does not serve.
- Failures for any send are spent before the request is read. A number's are spent once it is read, by the first
  recipient in `to` that has any, on `sms:`, `mms:`, `voice:` or `fax:` alike; a send spends one failure at most,
  whatever its recipients.
- A delay longer than the client's own timeout tries that timeout, and a client that gives up spends the failure all
  the same.
- Credentials are checked first, so a send without them is answered `401` and spends no failure.
- `DELETE /api/send-failures/{number}` clears a number, and `DELETE /api/send-failures` clears everything, every
  number included. `DELETE /api/messages` leaves failures as they are.

## Behaviour that follows the specification, not observation

Where TellusTalk's behaviour has not been observed, the emulator follows its
[published specification](https://k8api.tellustalk.com/openapi_docs/redoc.html).
[docs/k8-behaviour.md](docs/k8-behaviour.md) lists what was observed, with the dates, and what was not.

## Building

```shell
dotnet build Stabilt.TellusTalk.Emulator.slnx -c Release
dotnet test --solution Stabilt.TellusTalk.Emulator.slnx
dotnet publish src/Stabilt.TellusTalk.Emulator -c Release -r linux-x64 -t:PublishContainer -p:LocalRegistry=Docker
```

The last builds the image into the local Docker as `stabiltdev/tellustalk-emulator:latest`; without `LocalRegistry`,
the SDK would prefer a platform's own container tool, such as `wslc` on Windows, where one runs. Without `-r`, it builds
for both `linux-x64` and `linux-arm64` as one image index, which needs a registry (`-p:ContainerRegistry=…`) or an
archive (`-p:ContainerArchiveOutputPath=…`) rather than the local Docker; a version tag in CI publishes it that way to
`ghcr.io`.

The Testcontainers package's tests start the image named by `TELLUSTALK_EMULATOR_TEST_IMAGE`, such as
`stabiltdev/tellustalk-emulator:latest` once it is built, and are skipped without it; CI builds the image and names it.

Why the emulator works as it does is recorded in [docs/decisions](docs/decisions/README.md), and how its code and tests
are written in [docs/conventions.md](docs/conventions.md). [CONTRIBUTING.md](CONTRIBUTING.md) says how to report a
problem or propose a change.

## Licence

MIT; see [LICENSE](LICENSE). The page's font, Schibsted Grotesk, is under the SIL Open Font License 1.1; see
[`src/Stabilt.TellusTalk.Emulator/wwwroot/fonts/OFL.txt`](src/Stabilt.TellusTalk.Emulator/wwwroot/fonts/OFL.txt).
