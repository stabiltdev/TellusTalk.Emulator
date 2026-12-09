# What K8 was seen to do

The emulator does what TellusTalk's K8 service was seen to do, and follows TellusTalk's
[published specification](https://k8api.tellustalk.com/openapi_docs/redoc.html), or a reading of what K8 answered,
where nothing was seen. Each
observation carries its date, so a later change in TellusTalk's API can be told from an old observation. Numbers are
from PTS's range for fiction, and no account is named.

## Observed

### Credentials

- **2026-11-07:** a send without an `Authorization` header → `401` with `Content-Type: text/html; charset=utf-8`, no
  `WWW-Authenticate`, and the text "The server could not verify that you are authorized to access the URL requested.
  You either supplied the wrong credentials (e.g. a bad password), or your browser doesn't understand how to supply
  the credentials required." The answer carries the same headers as every other answer to a send.
- **2026-11-29:** a user K8 does not know, and a known user with a wrong password → `401` with `Content-Type:
  text/plain; charset=utf-8`, no `WWW-Authenticate`, and as the body a JSON string with nothing after its closing
  quote, which holds `{"trademark":"tellustalk","host":"k8api.tellustalk.com","acl_dict":{"webpages:PUBLIC":"get,post"},"session_time":"2026-11-29T01:37:25.462Z","expiration_time":"2026-11-29T02:37:25.462Z","error":"Missing user probe-unknown-user or wrong password"}`
  followed by a line break, written as the escape `\n` inside the quotes; the user name as given, and
  `expiration_time` an hour after `session_time`. Its `Content-Length` was 275 for the made-up user, as many bytes as
  a second request's body held, and one less for the known user's shorter name. Neither left a row in the admin's
  log.

### The answer to a send

- **2026-11-07:** a send of one SMS → `200` with `Content-Type: application/json`, no charset, and a body of
  `job_id`, `job_uuid`, `log_uuid` and `job_size`, where the three ids are the same value and `job_size` is the number
  of recipients.
- **2026-11-07:** any send → the headers `X-Request-Id`, `X-Content-Type-Options: nosniff`, `Strict-Transport-Security:
  max-age=31536000; includeSubDomains`, `Cross-Origin-Opener-Policy: same-origin`, `Referrer-Policy:
  strict-origin-when-cross-origin`, `Cross-Origin-Resource-Policy: same-origin` and `Permissions-Policy: geolocation=(),
  camera=(), microphone=()`, on refusals too.
- **2026-11-07:** a send → ids (`job_id`, `job_uuid`, `log_uuid`, `X-Request-Id` and a report's request id) that are
  version 1 UUIDs written as 32 lowercase hexadecimal characters without hyphens.
- **2026-11-17:** a send to two SMS numbers, and to three → `job_id`, `job_uuid` and `job_size` (`2`, `3`), without
  `log_uuid`. The admin's log had a row per recipient, each with a log id of its own other than the job's; with one
  recipient the log id was the job's.
- **2026-11-17:** `sms:+4670174062X` → `{"job_id":…,"job_uuid":…,"log_uuid":…,"invalid_recipients":[{"address":"sms:+4670174062X","error":"Number Not Numeric"}],"job_size":1}`,
  the address as sent, its `+` unescaped. The admin's log showed it Blocked (1) with `failed_reason`
  `txtNUMBER_NOT_NUMERIC`, and nothing was sent.
- **2026-11-24:** `sms:+` and `sms:` → `200` with `invalid_recipients` `[{"address":"sms:+","error":"Not a Number"}]`
  and `[{"address":"sms:","error":"Missing Address"}]`, `job_size` `1`. The admin's log showed each Blocked (1), with
  `failed_reason` `txtNOT_A_NUMBER` and `txtMISSING_ADDRESS`, `failed_details` the address, and an empty `to_address`.
- **2026-11-24:** `sms:0701740660`, `0701740661` without a prefix, and `sms:46701740662` → accepted, and the admin's log
  showed them as `sms:+46701740660`, `sms:+46701740661` and `sms:+46701740662`, with the user's country code for local
  messages empty; with it at `46`, a local number became the same.
- **2026-11-17:** `report_to: "not an address"` →
  `{"job_id":…,"job_uuid":…,"invalid_report_to":[{"address":"not an address","error":"Unknown Address Type"}],"log_uuid":…,"job_size":1}`,
  and the message went out; `reply_to: "not an address"` alike, with `invalid_reply_to`.
- **2026-11-17:** a `group:` recipient in seven forms (`box.` and an address book's id, a label, the id alone, the
  address book's alias, its name, `template.` and a template's id, and the template's whole address) → each `200` with
  `job_size` `1` and `log_uuid` the job's id, logged once as Awaiting Send (10); nothing reached a member.

### What K8 does not serve

- **2026-11-29:** `GET /send/v1` with credentials → `404` with `Content-Type: text/plain` without a charset,
  `Allow: POST`, and the text "Method not supported: GET".
- **2026-11-29:** `POST /send/v2` with credentials → `404` with `Content-Type: text/html; charset=utf-8` and Werkzeug's
  description of a 404, "The requested URL was not found on the server. If you entered the URL manually please check
  your spelling and try again." Both answers carried the headers of every other answer, and neither left a row in the
  admin's log.
- **2026-12-01:** `HEAD /send/v1` without credentials → `401` with `Content-Type: text/html; charset=utf-8`, no
  `WWW-Authenticate`, and a `Content-Length` of 220, as many bytes as the text of the `401` to a send without an
  `Authorization` header.
- **2026-12-01:** `HEAD /` without credentials → `404` with `Content-Type: text/html; charset=utf-8` and a
  `Content-Length` of 120, as many bytes as Werkzeug's description of a 404. Both answers carried the headers of every
  other answer.

### Requests K8 accepts that the specification forbids

- **2026-11-07:** a send with a field no schema defines → accepted, and the field is ignored.
- **2026-11-07:** a send with `"sms_flash": "true"`, a string where the specification has a boolean → accepted.
- **2026-11-07:** a send to a number written with spaces → accepted, and the spaces are removed.
- **2026-11-07:** a send with a bare e-mail address as `report_to` → accepted.
- **2026-11-07:** a send with a twelve-character sender name → accepted, and the name is passed on whole.
- **2026-11-17:** `null` in `html`, `echo`, `scheduled_send_time`, `billing_id`, `sms_flash`, `sms_single_thread`,
  `sms_format`, `sms_character_set` and `sms_udh` → accepted.
- **2026-11-17:** another type than the specification's in `html` (`123`), `scheduled_send_time` (`1763400000`, sent at
  once), `billing_id` (`123`), `sms_max_parts` (`"2"`), `sms_flash` (`1`), `sms_validity_time` (`"60"`),
  `sms_single_thread` (`"true"`) and `sms_udh` (`123`) → accepted.
- **2026-11-17:** a number without a prefix, `+46701740620` → accepted and stored as `sms:+46701740620`; a number
  written with hyphens, `sms:+46-70-174-06-21` → accepted and stored without them.
- **2026-11-17:** a 14-character `subject` as the sender (passed on whole), `sms_single_thread` beside a text sender,
  `sms_format: "gsm"`, a binary SMS whose text is not hex, an emoji under `sms_character_set: gsm`, `sms_max_parts` of
  `0` and `-1`, a text of three parts under `sms_max_parts: 1` (stored whole), and a `scheduled_send_time` that is a word
  or not ISO 8601 (sent at once) → accepted.
- **2026-11-29:** a JSON list of two send objects, each to one SMS number, where every schema defines an object →
  `200` with `job_id`, `job_uuid` and `job_size` `2`, without `log_uuid`: one job for both, as a send to two recipients
  is answered.

### Parts

- **2026-11-24:** a text of 160 GSM characters, and one of 161 → reports with `quantity` `1` and `2`.
- **2026-11-24:** a text of 320 GSM characters under `sms_max_parts: 1` → `200` with nothing to show the limit, and a
  report whose `text` was the first 160 characters, `quantity` `1`; the admin's log kept the text whole.
- **2026-11-24:** the same text without `sms_max_parts`, with the user's Max number of parts (Settings, SMS, Mail → SMS)
  at 1 → the same, and a real phone got one SMS of the first 160 characters. The setting's default is the
  organisation's, 8; `Emulator__SmsMaxParts` mirrors it.
- **2026-11-24:** a text of 100 characters with `ł`, under `sms_character_set: gsm` and under `optimize` → reports with
  `quantity` `2` both, and `ł` kept in their `text`. So under `gsm` too, a character outside the GSM alphabet sends the
  text as UCS-2.
- **2026-11-25:** `ł` under `sms_character_set: gsm` → a real phone showed `ł`.
- **2026-11-25:** a text of 320 GSM characters under `sms_max_parts: 3`, with the user's Max number of parts at 1 → a
  report with the whole text and `quantity` `3`; under `sms_max_parts: 1`, with the setting at 3 → the first 160
  characters and `quantity` `1`. `sms_max_parts` holds either way, and the setting applies only without it.

- **2026-12-09:** a text of 306 and of 307 GSM characters → reports with `quantity` `2` and `3` and the text whole; a
  text of 70 and of 71 characters with `ł` → `quantity` `1` and `2`, and 135 → `3`; 158 characters and `€`, which
  takes two septets, 160 in all → `quantity` `1`, and 159 and `€` → `2`.
- **2026-12-09:** a text of 133 and of 134 characters with `ł` → `quantity` `2` and a report whose `text` held the first
  126, and 200 and 201 characters → `quantity` `3` and the first 189. So a part counts 67 characters and a report keeps
  63 of each; a text of 71 and of 135 characters, within 126 and 189, came back whole.

### The header

- **2026-11-24:** `sms_header: "H"` beside a text of 159 characters, and of 160 → reports with `quantity` `2` both, and
  `text` the text alone; the admin's log had the text alone too.
- **2026-11-25:** `sms_header: "Header"` beside `Probe T23 body.` → a real phone showed the header, a blank line and the
  text. `sms_header: "H"` beside 158 characters → `quantity` `2`, so the header and the text are joined by two
  characters, `\n\n`.
- **2026-12-09:** `sms_header: ""` beside 159 characters → `quantity` `1`, so an empty header adds no blank line.
- **2026-12-09:** `sms_header: "Header"` beside 300 characters, with `sms_max_parts: 2` → `quantity` `2` and a `text` of
  all 300 characters.

### Tracking links

- **2026-11-24:** a text with `redirect=` and an https URL, twice, and one with `--LINK_VIEW--` → the admin's log and
  the reports had each text as sent.
- **2026-11-25:** both in one text, from a test user → a real phone showed the text exactly as sent, with no link in
  place of either.

### Flash SMS

- **2026-11-29:** `sms_flash: true` → an iPhone showed the text in a dialog over the screen, with a button to dismiss
  it and no sender; the admin's log did not mark the message as flash.
- **2026-11-29:** `"sms_flash": "true"` → the same; `"sms_flash": "false"` → an ordinary SMS. So K8 does not read the
  string by Python's truth test.

### Scheduled sends

- **2026-11-24:** three sends scheduled for the same wall time, one without an offset, one with `Z` and one with
  `+01:00` → the one without an offset went out with the `Z` one, an hour after the `+01:00` one. K8 reads a time
  without an offset as UTC. The admin's log showed `scheduled_time` empty for all three; their report times showed
  when each went out.

### Delivery reports

- **2026-11-07:** a delivered SMS with a URL in `report_to` → a `POST` of JSON with `log_status` `txtDELIVERED`,
  `log_status_code` `22`, an empty `failed_reason`, `article_id` `SMS_Sent`, `to_protocol` `SMS`, `to_address`
  `sms:<number>`, `from_address` `user_id:<user>`, the message text as `text`, `html` and `text_linebreaksbr`, `echo`
  as sent, `quantity` as the number of parts, the three ids, `report_time` and `template_optional_line`, in the order
  the README shows.
- **2026-11-07:** a failed SMS → the same report with `log_status` `txtDELIVERY_FAILED`, `log_status_code` `21` and
  `failed_reason` `txtFAILED_REASON: txtOPERATOR_ROUTING_ERROR, None`.
- **2026-11-07:** a report → the headers `Content-Type: application/json`, `Accept: */*`, and a `webpages-request-id` and
  an `x-webpages-request-id` with the same value, and every header named in the address's settings.
- **2026-11-14:** a send with a `subject` and a URL in `report_to` → a report whose `text` is the subject, a blank line
  and the message, while the phone shows only the message; `html` and `text_linebreaksbr` write each line break as
  `<br>` followed by the line break. The other fields and the headers were as on 2026-11-07, with a `User-Agent` of
  Python's aiohttp.
- **2026-11-14:** a JSON report → one line as Python's `json.dumps` writes it by default, with a space after each comma
  and colon, and `+` as itself. On 2026-11-24, a report whose `text` held `ł` wrote it as the escape `\u0142`, in
  lower case.
- **2026-11-14:** a failed SMS → its report about a second after the send; a delivered one → after five to eight
  seconds.
- **2026-11-24:** a report address whose settings name `Authorization: Report probe-sh1`, `Report-Secret` and
  `X-Probe-MiXeD` → a report with all three and their values as written, beside K8's own headers. The names' case could
  not be seen, since the receiver was reached through a proxy that rewrites them.
- **2026-11-28:** a report address whose settings name `Authorization` and
  `traceparent: 00-5e1f0c7a9d2b4e3f8a6c1b0d9e8f7a61-3c2b1a0f9e8d7c6b-01` → a report with both as written: one
  `traceparent`, and no `tracestate`. No report whose settings named no `traceparent` has carried one, so K8 adds no
  trace context of its own.
- **2026-11-28:** report addresses of 345 and 2,125 characters → accepted, and each report posted to the whole path.
- **2026-11-29:** a report address whose settings name `content_type: application/xml` → a `POST` with
  `Content-Type: application/xml`, no charset and no XML declaration: `<root>` holding the JSON report's fields in its
  order, each as an element, `null` and `""` both an empty element written `<to_name />`, `echo`'s object
  `{"probe": "V31a"}` as `<echo><probe>V31a</probe></echo>`, and `report_time` written `2026-11-29T01:36:27.813+00:00Z`
  where the JSON report writes `…813Z`. The other headers were those of a JSON report.
- **2026-11-29:** a report address whose settings name `content_type: application/x-www-form-urlencoded` → a `POST`
  with `Content-Type: application/x-www-form-urlencoded`: the report's fields with their names in alphabetical order,
  `null` and `""` both empty, a space as `+`, `echo` as Python's `json.dumps` of the object, `{"probe": "V31b"}` with a
  space after the colon, and `report_time` as in the XML report.
- **2026-11-24:** a report → a row of its own in the admin's log: article HTTP Sent, `to_address` the URL, subject
  "Delivery Report", the send's `job_uuid` and a `log_uuid` of its own.
- **2026-11-24:** a receiver that answers `500`, or `401` → the report failed at once, and the admin's log showed
  Delivery Failed (21) with `failed_reason` `HTTPError: Error Code: 500` and `reason: Internal Server Error` on a second
  line, or `401` and `Unauthorized`. Nothing was sent again within two and a half hours.
- **2026-11-24:** a receiver that does not answer → the report failed after 60 seconds, with `failed_reason`
  `RequestError: Internal request timed out, url: ` and the URL. Nothing was sent again. While it waited, the same
  user's later reports to other receivers went out about two seconds after their sends.
- **2026-11-24:** a receiver that answers `302` → K8 followed it with a `GET` without the report; one that answers
  `307` → the same `POST` with the report. Both were logged Delivery Success (22) on the target's `200`.
- **2026-11-25:** a receiver that answers `204 No Content` → the report failed, and the admin's log showed Delivery
  Failed (21) with `failed_reason` `HTTPError: Error Code: 204` and `reason: No Content` on a second line. Nothing was
  sent again within an hour.
- **2026-11-29:** a receiver that answers `201` → the admin's log showed the report Delivery Success (22); one that
  answers `202` → Delivery Failed (21), with `failed_reason` `HTTPError: Error Code: 202` and `reason: Accepted` on a
  second line.
- **2026-11-29:** a send to `sms:+4670174068X` with a URL in `report_to` → a JSON report about 0.3 seconds after the
  send, with `log_status` `txtBLOCKED`, `log_status_code` `1`, `failed_reason`
  `txtFAILED_REASON: txtNUMBER_NOT_NUMERIC, sms:+4670174068X`, `failed_details` `sms:+4670174068X`, and `to_address` and
  `report_time` `null`. The request had no `subject` or `echo`, and both were `null`. The other fields were those of
  every report, and the admin's log showed the report's own row Delivery Success (22).
- **2026-11-29:** a report to an https URL on a host under `.invalid` → Delivery Failed (21) a second after the report's
  row, with `failed_reason`
  `RequestError: OSError (type=ClientConnectorDNSError; ex=-2 Cannot connect to host <host>:443 ssl:default [Name or service not known]), url: `
  and the URL.
- **2026-11-24:** an SMS with an `html` of its own → a report whose `html` was the text, not the request's `html`.
- **2026-11-24:** an SMS with `attachments` of one file → accepted; the report's `text` was the text alone, `quantity`
  `1`, and the admin's log listed the attachment's name.
- **2026-11-25:** an SMS with an `html` of its own and an attachment → a real phone showed the text alone.
- **2026-11-29:** an SMS with `sms_validity_time: 60`, and one without it, to a phone switched off for ten minutes → the
  admin's log showed each as Awaiting Report (20); both arrived when the phone came on, about ten and a half minutes
  after the sends, and each got one report, delivered, then. No report came before it.
- **2026-11-29:** a test user's settings offered no preliminary report.

### The user's report recipients

As of 2026-11-14, TellusTalk's user setting SMS Report Recipients (Settings, SMS) holds rows of a kind (Email, HTTP,
HTTPS, SMS, MMS, Fax or SMPP), a "when" (Never, Always, When Success, When Failed, Always with message, Delivered with
message or Failed with message) and an address, and one language for them all.

- **2026-11-14:** sends to `send/v1`, delivered and failed, with and without `report_to` → no report on any of eight
  rows: HTTPS at each of the seven "when", and Email at Always. A `report_to` URL got its report as usual.
- **2026-11-14:** an SMS sent from TellusTalk's own Send page by the same user → a report on the HTTPS row at Always and
  an e-mail on the Email row. The emulator catches only `send/v1`, so it has no report recipients of its own.
- **2026-11-14:** the language at English → the same JSON report to a `report_to` URL as at the default, whose e-mail
  report was in Swedish.

### Replies

- **2026-11-29:** the phone replied to a message sent from a reply number → the reply joined the newest SMS sent to that
  recipient from that reply number. Two replies to one message and one reply to another all joined a third, newer
  message from the same number, which had neither `report_to` nor `reply_to`.
- **2026-11-29:** a reply to a message with `reply_to` → K8 made a `POST` to that URL 0.3 s after it received the reply,
  with `Content-Type: application/json` without a charset, `Accept: */*`, and `webpages-request-id` and
  `x-webpages-request-id` carrying one value. The body held, in this order, `html`, `subject`, `to_address`,
  `from_name`, `from_address`, `conversation_uuid`, `quantity`, `job_uuid`, `text`, `received_time`, `to_name`,
  `log_uuid` and `echo`. `html` and `text` were the reply; `subject`, `from_name` and `to_name` were `""`;
  `to_address` was `user_id:<user>` and `from_address` `sms:<the phone>`; `conversation_uuid` and `job_uuid` were the
  message's, `log_uuid` the reply's own; `quantity` was `1`; `received_time` had milliseconds and `Z`; `echo` was the
  message's as sent. The body had no `log_status`, `log_status_code`, `article_id`, `report_time` or
  `text_linebreaksbr`, and was written with a space after each comma and colon.
- **2026-11-29:** a reply to a message without `reply_to` → an e-mail to the user's own address, with the subject `Re:`,
  the reply, the original message quoted, `Från:` and the phone, `Received Time` in Swedish time without an offset, the
  inbound row's `log_uuid` and the message's `echo`. A message with only `report_to` got its reply by e-mail too;
  `report_to` received nothing.
- **2026-11-29:** the admin's log after a reply → an "SMS Reply" row, Inbound (400), from `sms:<the phone>` to
  `user_id:<user>`, with the message's `job_uuid` and `conversation_uuid`
  and a log id of its own. A reply K8 passed on by e-mail added an "Email Message Reply" row, Delivery Success (22).

### The sender

- **2026-11-07:** a send without sender fields → the phone did not show the specification's `replysms` default; it
  showed what the account's Sender setting said (see the user's Sender setting below).
- **2026-11-29:** `sms_originator_text` of 12 and of 16 characters, and a `subject` of 13 characters as the sender → an
  iPhone showed the first 11 characters of each, and the admin's log showed each whole as the sender.

### The user's Sender setting

As of 2026-11-14, TellusTalk's user setting Sender (Settings, SMS) offers Reply SMS, Number, Short code, Text and
Subject. Reply SMS is the default. The reply number is the two-way number TellusTalk assigns the account; it is no setting.

- **2026-11-14:** a send without sender fields, with the user's Sender at Reply SMS or at Subject → the phone shows the
  reply number.
- **2026-11-14:** a send without sender fields, with the user's Sender at Text → the phone shows that text.
- **2026-11-14:** a send without sender fields, with the user's Sender at Number → the phone shows that number.
- **2026-11-14:** `sms_originator_source: replysms` with the user's Sender at Reply SMS, and again at Text → the phone
  shows the reply number both times.
- **2026-11-14:** source `subject` beside `subject`, with the user's Sender at Reply SMS → the phone shows the subject.

### Reply numbers

- **2026-11-29:** sends from two users to the same recipients → each user got one reply number per recipient from a
  pool, kept across messages with `sms_single_thread` and without. One user's sends came from …110 to one recipient,
  from …111 to four others and from …112 to the phone. Another user's came from …111 to the phone and to the first
  recipient, and from …112 to the second, apparently the lowest number no other user held for that recipient.

### Choosing the sender without a source

Observed with the user's Sender at Reply SMS unless it says otherwise.

- **2026-11-14:** `subject` alone → the phone shows the subject. `sms_originator_text` alone shows that text, also with
  the user's Sender at Text, and `sms_originator_number` alone shows that number.
- **2026-11-14:** `subject` beside `sms_originator_text`, and all three fields → the phone shows the subject.
  `sms_originator_text` beside `sms_originator_number` → it shows the text.
- **2026-11-14:** `subject: ""` with the user's Sender at Text → the phone shows the reply number. So it did for
  `sms_originator_text: ""` beside `sms_originator_number` and for `subject: ""` beside `sms_originator_text`, with the
  Sender probably at Text, and for `sms_originator_number: ""` alone with the Sender at Reply SMS. The empty field takes
  its place in the order and then shows the reply number.
- **2026-11-17:** `sms_originator_number: "Acme"` alone → accepted; the admin's log showed the source `number` and the
  account's reply number as the sender.

### Sender fields K8 refuses

Each refusal is a `400` with `Content-Type: text/html; charset=utf-8`, the same headers as every other answer, and the
text as the body without a trailing newline. K8 runs on Python, so a value after `got` or `string:` is Python's `str()`
of the parsed JSON value.

- **2026-11-14:** `subject`, `sms_originator_source`, `sms_originator_text` or `sms_originator_number` that is `null`
  → `Invalid <field> not a string: None`. `subject` was also null beside a source and its value, and the other three
  without one.
- **2026-11-14:** `subject: 123` → `Invalid subject not a string: 123`, and `sms_originator_number: 46701740699` beside
  source `text` and its value → `Invalid sms_originator_number not a string: 46701740699`.
- **2026-11-14:** `subject` that is `true`, `1.50`, `["Acme", 1, null]` or `{"name": "Acme", "on": true}` → `Invalid
  subject not a string: True`, `... 1.5`, `... ['Acme', 1, None]` and `... {'name': 'Acme', 'on': True}`.
- **2026-11-14:** `sms_originator_source` that is `123` or `true`, `sms_originator_text` that is `true` or `["Acme"]`,
  and `sms_originator_number` that is `true` or `{"number": "+46701740699"}` → `Invalid <field> not a string: 123`,
  `... True`, `... True`, `... ['Acme']`, `... True` and `... {'number': '+46701740699'}`.
- **2026-11-14:** an `sms_originator_source` that is none of `replysms`, `text`, `number` and `subject`, matched exactly
  (`Text` and the empty string included) → `Invalid sms_originator_source: <value>; must be one of
  frozenset({'replysms', 'number', 'text', 'subject'})`. A Python `frozenset` is ordered by hash randomisation per
  process, and the order was seen to vary between K8's servers; the emulator always gives the order seen twice.
- **2026-11-14:** source `subject` without `subject`, or with `""` → `400 Bad Request: Missing/invalid 'subject'.
  Expected non-empty string, got 'None'.` and `... got ''.`, the only text that ends in a period.
- **2026-11-14:** source `text` without `sms_originator_text`, or with `""` → `400 Bad Request: Missing/invalid
  'sms_originator_text'. Expected string, got 'None'` and `... got ''`.
- **2026-11-14:** source `number` without `sms_originator_number`, or with `""` → `400 Bad Request: Missing/invalid
  'sms_originator_number'. Expected number, got 'None'` and `... got ''`.
- **2026-11-14:** `sms_originator_number: ""` without a source, with the user's Sender at Reply SMS → accepted.

### Fields K8 refuses

Each refusal is a `400` and each server error a `500`, both with `Content-Type: text/html; charset=utf-8` and the text
as the body; the other headers were not recorded. A value in a text is Python's `str()` of the parsed JSON value, as
for the sender fields.

- **2026-11-17:** `to` that is `null`, or no `to` → `key: to is missing or empty`; `to: 46701740619` → `key: to is of
  type <class 'int'> expected (str,dict,list)`.
- **2026-11-17:** `text` that is `null` or `""`, or no `text` → `key: text is missing or empty`; `text: 123` → `key:
  text is of type int expected (str)`, without the `<class …>` of the text for `to`.
- **2026-11-17:** `report_to` that is `null` or `123` → `400 Bad Request: report_to is of type <class 'NoneType'>.
  Expected (list,dict,str)` and `... <class 'int'>. Expected (list,dict,str)`; `reply_to` alike, named `reply_to`.
- **2026-11-17:** `sms_validity_time: null` and `sms_max_parts: null` → `Invalid sms_validity_time not an int: None` and
  `Invalid sms_max_parts not an int: None`.
- **2026-12-04:** `sms_max_parts` that is `"abc"` or `[1]`, and `sms_validity_time: "1.0"` → `Invalid sms_max_parts not
  an int: abc`, `... [1]` and `Invalid sms_validity_time not an int: 1.0`; `sms_max_parts` of `1.5`, and of `true` →
  accepted.
- **2026-12-09:** `sms_max_parts: NaN` → `Invalid sms_max_parts not an int: nan`, and `sms_validity_time: Infinity` and
  `sms_max_parts: -Infinity` → `cannot convert float infinity to integer`, so K8 reads the three constants in a JSON
  body, as Python's `json` does by default.
- **2026-12-09:** `sms_max_parts: 1e400` → `cannot convert float infinity to integer`, without the field's name: Python's
  `json` reads the number as infinity, and `int()` of it raises an `OverflowError`, which K8 answers with its text
  alone, where it answers a `ValueError` as `Invalid <field> not an int: <value>`.
- **2026-11-17:** `sms_header` that is `null` or `123` → `Invalid sms_header not a string: None` and `... 123`.
- **2026-11-17:** `sms_character_set: 1`, and `sms_format: 1` without `sms_character_set` → `Invalid sms_character_set
  not a string: 1` both times.
- **2026-11-17:** `sms_character_set: "latin1"` → `Invalid sms_character_set: latin1; must be one of
  frozenset({'optimize', 'unicode', 'binary', 'gsm'})`.
- **2026-12-09:** `sms_character_set: "GSM"` → `Invalid sms_character_set: GSM; must be one of frozenset({'gsm',
  'unicode', 'optimize', 'binary'})`, so the value is matched exactly; `sms_character_set: ""` → accepted. That
  day the `frozenset` came in two more orders, `{'gsm', 'unicode', 'optimize', 'binary'}` and `{'binary', 'gsm',
  'unicode', 'optimize'}`: like the sender sources, it varies between K8's servers, and the emulator gives the order
  of 2026-11-17.
- **2026-11-17:** `sms_character_set: "binary"` without `sms_udh` → `400 Bad Request: Binary sms_format missing
  sms_udh`.
- **2026-11-17:** `billing_id: "billing id-1"` → `Invalid billing_id billing id-1`.
- **2026-12-09:** `billing_id` of `abc_123` and `abc.123` → `Invalid billing_id abc_123` and `... abc.123`; `åbc123`,
  `""` and `true` → accepted.
- **2026-11-17:** `attachments: null` → `500` with `'NoneType' object is not iterable`, and `attachments: "file"` →
  `500` with `'str' object has no attribute 'pop'`. Neither was in the admin's log.
- **2026-11-24:** `attachments: ["file"]` → `500` with `'str' object has no attribute 'pop'`, and `attachments: 1` →
  `500` with `'int' object is not iterable`, neither in the admin's log; `attachments: {}` → accepted and sent, though
  the admin's log answered a 500 page for that row's details and left it out of an export.
- **2026-12-09:** `attachments` of `[]` and `""` → accepted; `[[]]` → `500` with `pop expected at most 1 argument, got
  2`, `[1]` with `'int' object has no attribute 'pop'`, `[true]` with `'bool' object has no attribute 'pop'` and `5`
  with `'int' object is not iterable`.
- **2026-11-17, 2026-12-09:** a request that breaks two of these rules → the refusal of the first in these orders: `to`
  before `attachments`; `attachments` before `sms_validity_time`, `sms_max_parts`, `sms_header`, `reply_to`,
  `report_to` and `sms_character_set`; `billing_id` before a sender field; a sender field before `sms_max_parts`;
  `sms_validity_time` before `report_to`; `reply_to` before `report_to` before `sms_character_set` before
  `sms_header`; `sms_validity_time` and `sms_max_parts` before `sms_header`. Which of `sms_validity_time` and
  `sms_max_parts` came first varied between K8's servers, the same two ways for `null` and for `"abc"`: of four servers,
  told apart by the node at the end of `X-Request-ID`, two refused the validity time first and two the max parts, each
  in the same way every time it was asked.
- **2026-11-17:** each refusal of these fields but `billing_id`'s → a row in the admin's log, Blocked (1), with the
  refusal's text as `failed_reason`. The refusal of `billing_id` and the `500`s had no row.

### Bodies K8 does not read as a send

- **2026-11-29:** JSON without its closing brace, and an empty body, each as `application/json` → `400` with
  `Content-Type: text/html; charset=utf-8` and `key: to is missing or empty`, as for a body without `to`. The admin's
  log had a row for each, Blocked (1), with that text as `failed_reason` and `failed_details` `{}`; so K8 read both as
  an empty object, and both counted toward the user's dispatches.
- **2026-11-29:** a JSON list of two strings → `400` with `Content-Type: application/json` without a charset, and
  errors in the form of pydantic, a Python validator, followed by a line break:
  `[{"type":"dict_type","loc":["dict[any,any]"],"msg":"Input should be a valid dictionary","input":["sms:+46701740692","Probe V33d: a JSON list."]},{"type":"dict_type","loc":["list[dict[any,any]]",0],"msg":"Input should be a valid dictionary","input":"sms:+46701740692"},{"type":"dict_type","loc":["list[dict[any,any]]",1],"msg":"Input should be a valid dictionary","input":"Probe V33d: a JSON list."}]`,
  the list written without the spaces it was sent with. So K8 validates a body as an object or a list of objects.
- **2026-11-29:** a JSON body of 71 bytes as `text/plain` → the same kind of `400`, with an error for the object and
  one of type `list_type`, `Input should be a valid list`, for the list, each with
  `"input":"<Excluded bytes:len=71>"`. So K8 did not read the body as JSON.
- **2026-11-29:** the validator's refusals → no row in the admin's log.

### XML bodies

- **2026-11-29:** `<root>` holding `to`, `text` and `report_to` as elements, as `application/xml` → `200` with
  `Content-Type: application/xml`, no charset, and
  `<root><job_id>…</job_id><job_uuid>…</job_uuid><log_uuid>…</log_uuid><job_size>1</job_size></root>`: no declaration,
  and the fields of a JSON answer in their order. The SMS went out and was reported as a JSON send is, with the JSON
  report its `report_to` asked for.
- **2026-12-04:** `application/xml; charset=utf-8` and `text/xml` → each read as XML and answered as
  `application/xml`.
- **2026-12-04:** a root element named `send` → read as `root` is.
- **2026-12-04:** `<to>` twice and `<report_to>` twice → two recipients, answered with `job_size` `2` and without
  `log_uuid`, and each reported to both addresses. `<text>` twice → `400` with `key: text is of type list expected
  (str)`. So a repeated element is read as a list.
- **2026-12-04:** `echo` holding `<probe>WX4</probe><n>1</n><flag>true</flag><none/><list>a</list><list>b</list>` → a
  report whose `echo` was `{"probe": "WX4", "n": "1", "flag": "true", "none": "", "list": ["a", "b"]}`: each value a
  string, an empty element `""`, a repeated element a list. `echo` holding text alone → that text.
- **2026-12-04:** UTF-8 without a declaration, `<text>` holding spaces before and after, `&amp;` and a line break → a
  report whose `text` had no spaces around it, `&`, and the line break.
- **2026-12-04:** ISO-8859-1 under `<?xml version="1.0" encoding="ISO-8859-1"?>`, indented, with
  `<![CDATA[Probe WX2: åäö & <b>CDATA</b>]]>` as the text → a report whose `text` was `Probe WX2: åäö & <b>CDATA</b>`.
- **2026-12-04:** `<sms_max_parts>1</sms_max_parts>` beside 261 GSM characters → a report whose `text` was the first
  160 and `quantity` `1`, so the string was read as a count.
- **2026-12-04:** `<sms_max_parts>abc</sms_max_parts>`, `<sms_max_parts>1.0</sms_max_parts>` and
  `<sms_validity_time>abc</sms_validity_time>` → `400` with `Invalid sms_max_parts not an int: abc`, `... 1.0` and
  `Invalid sms_validity_time not an int: abc`. Of the three, only `"sms_max_parts": "abc"` was also sent as JSON, and
  K8 answered it alike.
- **2026-12-04:** `<sms_flash>yes</sms_flash>`, and `<sms_single_thread>yes</sms_single_thread>` → each accepted.
- **2026-12-04:** `<sms_header/>`, and `<text lang="sv">` → each accepted.
- **2026-12-04:** `<root xmlns="urn:probe">` with `to` and `text` in that namespace → accepted, so a field in a
  default namespace is named by its element's local name. `<x:to>` without a declaration of `x` → `500` with
  `unbound prefix: line 1, column 6`, expat's error at the column where `<x:to` began; so K8 reads namespaces. An
  element with a declared prefix was not sent.
- **2026-12-04:** XML without `text` → `400` with `key: text is missing or empty`, as for JSON.
- **2026-12-04:** XML without its closing tag → `500` with `Content-Type: text/html; charset=utf-8` and
  `no element found: line 1, column 84`, the error of Python's expat parser, at the column where the body ended.
- **2026-12-07:** `<!DOCTYPE root>` before the root, and a doctype declaring an entity that is not used → each read,
  and refused for its missing `to` with `key: to is missing or empty`, as a body without a doctype is. An entity
  declared as `abc` and used as `<sms_max_parts>&e;</sms_max_parts>` → `400` with
  `Invalid sms_max_parts not an int: abc`, so K8 expands an entity its doctype declares.
- **2026-12-07:** `&e;` in `text` without a declaration → `500` with `undefined entity: line 1, column 33`, expat's
  error at the column of the `&`.
- **2026-12-07:** `<x/>` after the root element → `500` with `junk after document element: line 1, column 63`, at the
  `<` of `<x/>`. The byte `C3` after the root element, where the body ends inside a character in UTF-8 →
  `partial character: line 1, column 65`, at the byte.
- **2026-12-07:** a body that ends `</root`, without the end tag's `>` → `500` with
  `unclosed token: line 1, column 60`, at the `<` of `</root`.
- **2026-12-07:** an empty body as `application/xml` → `500` with `no element found: line 1, column 0`.
- **2026-12-07:** the bytes `C3 20`, which are not UTF-8, in `text` of a body without a declaration → `500` with
  `not well-formed (invalid token): line 1, column 30`, at the byte `C3`.
- **2026-12-04:** a number K8 blocks beside another recipient, and `report_to` `not an address` →
  `<root><job_id>…</job_id><job_uuid>…</job_uuid><invalid_report_to><address>not an address</address><error>Unknown Address Type</error></invalid_report_to><invalid_recipients><address>sms:+4670174067X</address><error>Number Not Numeric</error></invalid_recipients><job_size>2</job_size></root>`:
  a list of one object as one element holding the object's fields.

So K8 does not read XML as the Python library xmltodict does, which reads an empty element as `null` and an attribute
into the element's value.

### Encodings of XML bodies

Each body held `<to>` and `<text>` and went as `application/xml`; each declaration was
`<?xml version="1.0" encoding="…"?>` with nothing before it. Each refusal was `500` with `Content-Type: text/html;
charset=utf-8` and its text alone as the body.

- **2026-12-04:** windows-1252 under `encoding="windows-1252"`, with `€` as the byte `80` and `åäö` in the text →
  taken, its `text` read as `€ and åäö`. The same bytes under `encoding="cp1252"`, and ISO-8859-15 with `€` as `A4`
  under `encoding="ISO-8859-15"` → each taken.
- **2026-12-04:** UTF-16LE with a byte order mark under `encoding="UTF-16"` → taken, its `text` read as written.
  UTF-16LE without a byte order mark or a declaration → taken.
- **2026-12-04:** UTF-8 under `encoding="utf-32"` → `multi-byte encodings are not supported`, with no line or column.
- **2026-12-04:** UTF-8 under `encoding="ucs-4"` → `unknown encoding: ucs-4`, and under
  `encoding="x-no-such-encoding"` → `unknown encoding: x-no-such-encoding`, each with no line or column.
- **2026-12-04:** UTF-8 under `encoding="UTF-16"` → `encoding specified in XML declaration is incorrect: line 1, column
  30`, the column where `UTF-16` begins inside its quotes.
- **2026-12-04:** UTF-32LE with a byte order mark under `encoding="UTF-32"`, and UTF-32LE without a byte order mark or
  a declaration → `not well-formed (invalid token): line 1, column 1` both times.
- **2026-12-04:** UTF-8 without a declaration, `<root><text>åäöåäö</text>&</root>` → `not well-formed (invalid token):
  line 1, column 26`. Counted from 0, the `&` is character 25 and byte 31, and the `<` after it character 26 and byte
  32, so expat counts columns in characters and names the character after a bare `&`.
- **2026-12-07:** UTF-8 with a byte order mark and without a declaration,
  `<root><text>Probe YX4: a byte order mark.</text>&</root>` → `not well-formed (invalid token): line 1, column 50`.
  Counted from 0 after the mark, the `<` after the `&` is character 49, so expat counts the byte order mark as a column.
- **2026-12-07:** UTF-8 under `encoding="utf8"`, with `åäö` in the text → `not well-formed (invalid token): line 1,
  column 60`, at the `å`, so `utf8` reads ASCII alone.

### Form bodies

- **2026-11-29:** `to`, `text` and `report_to` as `application/x-www-form-urlencoded` → `200` with that type, no
  charset, and `job_id=…&job_size=1&job_uuid=…&log_uuid=…`, the names in alphabetical order. The SMS went out and was
  reported as a JSON send is.
- **2026-12-04:** `to` twice and `report_to` twice → two recipients, each reported to both addresses. `text` twice →
  `400` with `key: text is of type list expected (str)`.
- **2026-12-04:** `echo_probe=WF2&echo_n=1` → a report whose `echo` was `{"probe": "WF2", "n": "1"}`;
  `echo={"probe": "WF3"}`, percent-escaped → `echo` as that text, a string.
- **2026-12-04:** `sms_max_parts=1` beside 261 GSM characters → a report whose `text` was the first 160 and `quantity`
  `1`.
- **2026-12-04:** `%C3%A5%C3%A4%C3%B6`, `%2B` and `+` in the text → `åäö`, a plus and a space.
- **2026-12-04:** `sms_header=` with no value → accepted; no `text` → `400` with `key: text is missing or empty`.
- **2026-12-04:** a number K8 blocks beside another recipient, and `report_to=not+an+address` →
  `invalid_recipients=%7B%22address%22%3A+%22sms%3A%2B4670174067X%22%2C+%22error%22%3A+%22Number+Not+Numeric%22%7D&invalid_report_to=%7B%22address%22%3A+%22not+an+address%22%2C+%22error%22%3A+%22Unknown+Address+Type%22%7D&job_id=…&job_size=2&job_uuid=…`:
  each object of a list as `json.dumps` writes it.
- **2026-12-07:** `sms_max_parts=%E5` beside `to` and `text` → `400` with `Invalid sms_max_parts not an int: `
  followed by U+FFFD, the bytes `EF BF BD`. So an escape that does not decode as UTF-8 is read as the replacement
  character.
- **2026-12-07:** the same fields with `sms_max_parts=` followed by the byte `E5`, so that the body is not UTF-8 →
  `400` with `Content-Type: application/json` and the validator's two errors, each with
  `"input":"<Excluded bytes:len=86>"`, the whole body: K8's answer to a body of a type it does not parse. So K8 handed
  its validator the bytes of a form that is not UTF-8.
- **2026-12-07:** `echo=plain&echo_n=1`, and `echo_n=1&echo=plain` → a report whose `echo` was
  `["plain", {"n": "1"}]` both times: `echo`'s value, then the object of the `echo_` names, whichever came first.
  `echo_n=1&echo_n=2&echo_=x` → `{"n": ["1", "2"], "": "x"}`: a repeated `echo_` name a list, and `echo_` alone the
  member `""`.
- **2026-12-07:** `to`, `text` and `sms_max_parts` `abc` as `multipart/form-data`, a part each with CRLF line breaks →
  `400` with `Invalid sms_max_parts not an int: abc`, as for the same fields URL-encoded. So K8 reads a multipart form
  as a form.

### Answers to XML and form bodies

- **2026-12-04:** a JSON body with `Accept: application/xml` → the answer in XML; an XML body with
  `Accept: application/json` → the answer in JSON. A request without `Accept`, and one with `Accept: */*`, was
  answered in its body's format, XML or JSON.
- **2026-12-04:** the refusals of XML and form bodies, `400` and `500` alike → `Content-Type: text/html;
  charset=utf-8`, as for JSON. Every answer carried the headers of every other answer.
- **2026-12-04:** the refusals of two `text` and of no `text`, in XML and as a form → a row each in the admin's log,
  Blocked (1), with the refusal's text as `failed_reason`; the `500` of XML without its closing tag left none.

### Duplicates

Observed with fresh test users sending to numbers from PTS's range for fiction, each with `report_to` on a local
receiver. A send that went out reported `txtDELIVERY_FAILED` within about three seconds; a send held back reported
`txtBLOCKED` within half a second.

- **2026-11-14:** an SMS identical to one the same user sent 10 seconds before → held back. The same text to another
  number, or with a `subject` where the first had none, went out; the text in lower case, or with a trailing space, went
  out too. The same text to the same number written `+46 70 174 06 08` was held back. So the key includes the user, the
  recipient's number as K8 normalises it, `subject`, and `text` as sent, compared exactly.
- **2026-11-14:** another `sms_originator_text`, `echo`, `report_to`, `sms_header`, `html`, `sms_flash`, `sms_max_parts`,
  `sms_validity_time`, `reply_to`, `billing_id` or `sms_single_thread` → each held back, so none of them is part of the
  key. The report of a held-back send with another `report_to` went to that send's own `report_to`.
- **2026-11-14:** the same request from another user of the same organisation → went out.
- **2026-11-14:** the same number twice in one request's `to` → the second held back as a duplicate of the first.
- **2026-11-14:** an identical send 4 minutes 40 seconds after the first → held back; 5 minutes 20 seconds after → went
  out. A send 5 minutes 21 seconds after the first that went out and 4 minutes 39 seconds after the last held back also
  went out, so the window counts back from the request's arrival against sends that were not held back themselves.
- **2026-11-14:** an identical send at once, 7 seconds after a send scheduled 4 minutes ahead and 5 seconds after one
  scheduled 11 minutes ahead → each held back. Both scheduled sends went out when they fell due. A scheduled send
  counts from when K8 received it.
- **2026-11-14:** the answer to a held-back send → `200` with `job_id`, `job_uuid`, `log_uuid` and `job_size`, as for any
  send.
- **2026-11-14:** the report of a held-back send → the report of any send with `log_status` `txtBLOCKED`,
  `log_status_code` `1`, `failed_reason` `txtFAILED_REASON: txtDUPLICATE_MESSAGE, Duplicate of message <id> sent within
  5 minutes.`, `failed_details` `Duplicate of message <id> sent within 5 minutes.` and `report_time` `null`, where
  `<id>` is the `log_uuid` of the send it duplicates. The other fields and the headers were those of every report.

## Not observed

Where TellusTalk's behaviour has not been observed, the emulator follows its specification or, where one of K8's
answers shows how it reads a value, a reading of that answer, such as Python's `int()` or truth test. These are the
places; each is settled when someone observes the real thing.

- How K8 cuts a text to more than one part, and binary content; the emulator keeps the parts as the text splits, and
  binary content whole.
- How `binary` expects its content, and how `sms_udh` and TellusTalk's own concatenation header share a part's room.
- How K8 cuts a text with an `sms_header` to `sms_max_parts`: 300 characters under `Header` and `sms_max_parts: 2` came
  back whole, which does not show whether the header counts toward the limit; the emulator cuts the header, the blank
  line and the text as one.
- What a phone gets of a UCS-2 text of several parts, whether a report keeps 63 characters a part from four parts up,
  and with a header or a subject; the emulator cuts a report's text to 63 a part from two parts up, and a phone's to
  nothing.
- Whether `redirect=` and `--LINK_VIEW--` become links for an account that has tracking links turned on, if any can,
  and what the links then look like; the emulator sends them as written, as a test user's SMS had them.
- Which refusal K8 gives when a request breaks more than one sender rule, and how its sender refusals rank against what
  the emulator itself cannot record; the emulator checks the types, then the source, then the missing value.
- The types not yet tried in a given sender field, such as a decimal in `sms_originator_text` or a list in
  `sms_originator_source`; each field was seen refusing several types that are not strings, with the same text, so the
  emulator refuses every such type in all four.
- Which refusal K8 gives when a request breaks two field rules not seen against each other, such as `text` against
  `attachments`, `billing_id` against `sms_validity_time`, or two sender fields; the emulator checks `to`, `text`,
  `attachments`, `billing_id`, the sender fields, `sms_validity_time`, `sms_max_parts`, `reply_to`, `report_to`, the
  character set and `sms_header` in that order, which keeps every order seen on the server seen first.
- Whether `0`, `false`, `[]` and `{}` are missing or empty in `to` and `text`; K8's text reads as Python's truth test,
  so the emulator refuses them as missing or empty, and gives the type text only to a value that is true.
- What `attachments` does beyond the values above. The emulator reads K8's texts as Python iterating the value and
  calling `pop` with a name and a default on each item: a number or a boolean fails as not iterable; a non-empty string
  or object fails on its first character or key, and a list on its first item that is not an object, a list item
  failing as a list's `pop` does; `{}`, `""` and a list of objects pass. `[1]`, `[true]` and `[[]]` were seen to fail so
  and `[]` and `""` to pass; the rest is the reading.
- The types not tried in the fields above: a decimal or a boolean in `to`, a list or an object in `text` or
  `sms_header`, and a decimal or a boolean in `report_to` and `reply_to`. The emulator refuses every type but a string
  in `text` and `sms_header`, and every value but a string, a list or an object in `to`, `report_to` and `reply_to`.
- Which values of `sms_validity_time` and `sms_max_parts` K8 refuses beyond `null`, `"abc"`, `"1.0"` and `[1]`, and
  which it takes beyond `"2"`, `"60"`, `1.5` and `true`. K8's text reads as Python's `int()` run on the value, so the
  emulator refuses what `int()` raises on, written as Python's `str()` writes it: a string other than optional
  whitespace, an optional sign and decimal digits with single underscores between them, such as `""` (an XML body's
  `<sms_max_parts/>`), `"1e3"`, `"0x10"` or `"1__0"`; a string of more than 4,300 digits, Python's default limit; an
  object; and a number too large for a float, which Python's `json` reads as infinity, refused with the `OverflowError`
  text alone, as seen for `1e400` in `sms_max_parts`. It takes every other number, `false`, and a string of any
  Unicode decimal digits, such as `"٢"`.
- How K8 counts what it takes in `sms_max_parts` other than a whole number, such as `"2"` in JSON, `1.5` or `true`; the
  emulator counts what `int()` gives, `2`, `1` and `1`, and `false` as `0`, below the specification's minimum, so the
  user's Max number of parts applies. A count beyond the range of a 32-bit integer it reads as the nearest one.
- Whether K8 reads `"true"` in `sms_single_thread` as true, and how it reads another string, such as
  `<sms_single_thread>yes</sms_single_thread>`, which it accepts; the emulator reads `"true"` as true, as K8 sent
  `"true"` in `sms_flash` as flash, and any other string as false.
- Whether the refusals and server errors of 2026-11-17 carry the headers of every other answer; the emulator gives
  them those headers, as K8's sender refusals were seen to carry them.
- Whether `sms_format` stands in for an `sms_character_set` that is `null` or `""`, as it does for one that is absent;
  the emulator lets it.
- What `sms_format` does beside an `sms_character_set` that is set; the emulator ignores it, whatever its value, apart
  from the `format-deprecated` warning.
- Whether a binary SMS whose `sms_udh` is `""` is refused as missing, and one whose `sms_udh` is `0`, `false`, `[]` or
  `{}`; the emulator refuses them all, by the truth test.
- Which characters K8 takes in a `billing_id` beyond `å` and those seen refused; the emulator reads it as Python's
  `str.isalnum()`, so a letter or a number in any script passes and anything else is refused.
- Whether a `billing_id` that is a list or an object is accepted as `123` and `true` were; the emulator accepts it.
- What a short code as the user's Sender shows; the emulator has no setting for it (issue #35).
- Whether a message shown with a name holds a reply number for its user and recipient, as one shown with the reply
  number does; the emulator gives it none.
- What K8 does when every number of its pool is held by other users for a recipient; the emulator shows the pool's
  first, shared.
- Whether K8 keeps a user's reply number for a recipient for good; the emulator keeps it as long as it holds a message
  between them that shows it, so a pair starts over once its messages are deleted or dropped by the retention limit.
- What K8 does with a reply whose `reply_to` is an e-mail or `sms:` address; the emulator records each such address as
  not sent.
- Whether K8 e-mails a reply when `reply_to` held only invalid addresses; the emulator records it as it does for a
  message without `reply_to`.
- What a report's `text` is for an empty `subject`; the emulator takes it as no subject.
- What else TellusTalk refuses, apart from a missing `Authorization`, the sender fields and the fields above, and with
  what text.
- How K8 reads JSON that is false by Python's truth test, such as `null`, `[]` or `""`, and an empty body of another
  type than JSON; the emulator reads each as an empty object, as K8 read JSON that does not parse.
- What K8 does with `NaN`, `Infinity` and `-Infinity` in a field other than `sms_max_parts` and `sms_validity_time`,
  where it was seen to read them; the emulator does not read them anywhere, and takes such a body as JSON that does
  not parse, so it is refused for its `to`.
- What K8 does with a body of another type than JSON, XML, a form and `text/plain`, or without a type; the emulator
  hands its bytes to the validator, as K8 did for `text/plain`.
- How K8 reads text beside child elements, a root without child elements, whitespace around a value other than
  `text`, whitespace between CDATA sections, an element with a declared prefix, and one local name in two namespaces;
  the emulator drops the text beside child elements, reads such a root as an empty object, strips every value as K8
  stripped `text`, keeps the whitespace between CDATA sections, and names an element by its local name whatever its
  prefix, so one local name in two namespaces is one repeated name, a list.
- Whether K8 sends `<sms_flash>true</sms_flash>`, or `sms_flash=true` in a form, as a flash SMS, as it sends `"true"` in
  JSON; the emulator does.
- How K8 answers XML nested deeper than 65 elements, the root counted; the emulator reads it as an empty object, as it
  reads the JSON body such XML becomes, nested deeper than 64 objects, so it is refused for its `to`.
- Which error K8 gives for XML that is not well-formed other than by an unexpected end, an unbound prefix, a bare `&`,
  an entity that is not declared, a byte that does not decode or what follows the root element. pyexpat refuses an end
  tag that does not match its start tag with `mismatched tag` at the end tag's name, once it has read the end tag as a
  token, and two attributes of one name in a start tag with `duplicate attribute`, once it has read the tag as a token:
  at the second name, before it reads that attribute's value, or, for names whose prefixes are bound to one
  namespace, at the tag's `<`. The emulator does too. It reads a prefix declared with an empty namespace, which pyexpat
  refuses with `must not undeclare prefix` at the tag's `<`. For other faults, such as an XML declaration that does
  not begin the body, which pyexpat answers `XML or text declaration not at start of entity`, the emulator answers
  `not well-formed (invalid token)` at the place .NET's reader names, or at line 1, column 0 where it names none. It
  counts columns in characters, as K8 did, a surrogate pair as one. pyexpat refuses `]]>` in an element's content at
  its `>`, and a processing instruction whose target is `xml` in another case, such as `XML`, after the target; the
  emulator does too. Otherwise that place is not always pyexpat's: an end tag before the root element is refused at its
  name, where pyexpat names its `/`.
- How K8 refuses what follows the root element other than an element and part of a character. pyexpat reads
  whitespace, comments and processing instructions there, and refuses the first other token with
  `junk after document element` where it begins; a character that starts no token there, such as `&`, `=` or the `/`
  of `</`, with `not well-formed (invalid token)` where its tokenizer stops; and a token the body ends inside with
  `unclosed token` where it begins, or `partial character` when the body ends inside a character. A UTF-16 body that
  ends with a byte left over is an unclosed token, and one that ends with half a surrogate pair a partial character.
  The emulator answers each so.
- How K8 refuses a body that ends before its root element does, other than in its content or in an end tag. pyexpat
  refuses the token the body ends inside with `unclosed token` where the token begins, or with `partial character`
  when the body ends inside a character of the token; a CDATA section left open with `unclosed CDATA section` at the
  end, or where it holds back a CR or the brackets that may begin the section's end; and content left open with
  `no element found` at the end, or at a CR it holds back, or with `partial character` at a character the body ends
  inside. It refuses a UTF-16 body that ends with a byte left over where it stops short of the byte, which in content
  is an unclosed token at the byte unless the content ends in a CR or a bracket. In a doctype its tokens are smaller,
  such as a declaration's opening, a name or a literal: it refuses the one the body ends inside where it begins, and
  between them finds no element at the end, a CR there counted as a line break, or a partial character at a character
  the body ends inside, at a name's start when it follows the name. A byte left over there is an unclosed token at the
  byte, unless the doctype ends in a `]` or `)`, or in a name where its grammar takes any name, which it reads to the
  end; there it finds no element. The emulator answers each so, but for a doctype that refers to a parameter entity,
  which it expands, as the next point says. pyexpat refuses a name its grammar does not take there, such as `#PCD` cut
  short of `#PCDATA` or a keyword a byte left over follows, with `syntax error` where the name begins; the emulator
  answers that as .NET's reader refuses it.
- How K8 reads a doctype beyond a name and an entity it declares, and an entity that is not declared elsewhere than in
  an element's text. pyexpat, as Python's ElementTree runs it, refuses one in an attribute's value with
  `undefined entity` where the element's start tag begins, and the emulator does. pyexpat fetches nothing, and refuses
  a reference to an external entity, and to an entity not declared beside an external subset, with
  `undefined entity &<name>;` at the reference, or in an attribute's value with
  `reference to external entity in attribute`; the emulator fetches nothing either, reads an external entity as empty
  and answers the others `undefined entity`. pyexpat expands no parameter entity and ignores the declarations after a
  reference to one; the emulator expands them. For an entity that refers to itself, one that holds part of an element,
  a reference to an unparsed entity, an entity whose value refers to one not declared, and a second doctype, pyexpat
  answers `recursive entity reference`, `asynchronous entity`, `reference to binary entity`, `undefined entity` at the
  reference in the document, and `syntax error`; the emulator answers the unparsed entity `undefined entity` and the
  others `not well-formed (invalid token)`, at the place .NET's reader names. pyexpat refuses entities that expand a
  body more than a hundred times, once past 8 MiB, with
  `limit on input amplification factor (from DTD and entities) breached` at the reference in the document; the
  emulator stops expanding at ten million characters, with `not well-formed (invalid token): line 1, column 0`.
- Which encodings K8 reads in an XML body beyond those seen. K8's answers read as Python's expat run by pyexpat:
  Python 3.10's pyexpat, with expat 2.5.0, gives K8's answer to each body under
  [Encodings of XML bodies](#encodings-of-xml-bodies), and gives the answers below, which the emulator follows. Expat
  takes UTF-16 from a body that starts `FF FE` or `FE FF`, UTF-8 from one that starts `EF BB BF`, and otherwise
  UTF-16BE from a first byte `00`, UTF-16LE from a second and UTF-8 from any other start; so a UTF-16 body without a
  byte order mark that starts with whitespace is read. It reads UTF-8, UTF-16, UTF-16BE, UTF-16LE, ISO-8859-1 and
  US-ASCII itself, by those names without regard to case. pyexpat reads any other name with Python's codec of that
  name, a byte at a time, when the codec decodes the 256 byte values to 256 characters. So `utf8`, which is not
  expat's name for UTF-8, reads ASCII alone, as K8 was seen to, since Python's UTF-8 codec decodes no byte from `80`
  up on its own.
- How K8 refuses an encoding other than those seen. pyexpat answers a name without a codec `unknown encoding: <name>`
  and a codec that does not give 256 characters `multi-byte encodings are not supported`, both without a place. One of
  expat's names over bytes of another width, and a UTF-16 name of the other byte order, are
  `encoding specified in XML declaration is incorrect` where the name begins, as `UTF-16` over UTF-8 was seen. A
  name pyexpat reads with a codec, over UTF-16 bytes, switches expat to the codec's table after the declaration. When
  the character after the declaration is below U+0100, such as `<` or `é`, the first byte `00` expat meets there is
  `not well-formed (invalid token)`, and a body that ends with the declaration is `no element found`, each at a place
  counted over the body's bytes from the first, one column each. The emulator answers each so. For a character from
  U+0100 up, such as U+65E5 in UTF-16LE, pyexpat stops elsewhere, at column 92, and the emulator at the first `00`,
  column 93.
- How K8 answers UTF-32 other than UTF-32LE; the emulator answers `not well-formed (invalid token)` at the first U+0000
  expat meets, reading the body as UTF-16 by its first two bytes: at column 1 for a body that starts `FE FF 00 00` or
  `00 3C 00 00`, as K8 answered `FF FE 00 00` and `3C 00 00 00`, and at column 0 for one that starts `00 00`.
- Whether K8 counts a byte order mark as a column at every place on the first line. It was seen counted before an
  invalid token and before a UTF-32 body's first U+0000; pyexpat counts it at every place on the first line, and the
  emulator does.
- Which names Python finds a codec for. The emulator knows Python's names for its Unicode codecs as Python 3.10 lists
  them: those of UTF-8, such as `utf8` and `utf-8-sig`, read ASCII, and those of UTF-16, UTF-32 and UTF-7, such as
  `utf16` and `utf-7`, are `multi-byte encodings are not supported`. It looks any other name up in .NET as written,
  then in the form Python normalises it to, with `-` between its parts, then in .NET's spelling of a few of Python's:
  `latin-1`, `latin` and `mac-roman`, `iso8859` followed by a number, such as `iso8859_15`, and `cp` followed by one,
  such as `cp1250` and `cp775`. A name .NET gives one of its Unicode encodings for, such as `unicode`, `ucs-2` or
  `unicode-1-1-utf-8`, is none of Python's, and pyexpat and the emulator answer it `unknown encoding: <name>`. A name
  Python knows and .NET does not, such as `mac-cyrillic`, is answered so too; one .NET knows and Python does not, such
  as `x-mac-cyrillic`, is read.
- Whether K8 refuses a byte its codec leaves undefined, such as `81` in cp1252, as `not well-formed (invalid token)`
  there, as pyexpat does; it reads `80`, the euro sign. .NET defines every byte of its single-byte code pages, `81` in
  windows-1252 as U+0081, so the emulator reads it; it refuses only a byte .NET does not decode, such as one from `80`
  up in US-ASCII.
- How K8 answers a single-byte encoding whose codec moves a character expat reads as syntax, such as EBCDIC's
  `cp037`, or Python's `cp864`, which reads `25` as the Arabic percent sign. Expat refuses such a table, and pyexpat
  answers `unknown encoding` at the name, a byte order mark before it counted as a column; the emulator answers so.
- Whether K8 matches an XML type without regard to case, whether the `charset` of `Content-Type` weighs against the XML
  declaration, and how it reads other XML types, such as `application/soap+xml`; the emulator matches without regard
  to case, takes the encoding from the byte order mark, the declaration or the first bytes, never the `charset`, and
  hands the bytes of another type to the validator, as for any other type.
- What K8 does with `attachments` as elements; the emulator reads one element holding elements as an object and
  several as a list, and answers them as it answers the same JSON.
- How K8 decodes a form beyond what was seen, such as a `%` without two hex digits, a pair without `=`, an empty pair,
  a byte order mark, and the type in another case or with a `charset` parameter, and what it answers a form in UTF-8
  that it reads no field from, such as `&&`. The emulator reads a form as Python's `urllib.parse.parse_qsl` reads the
  body decoded as UTF-8, as the Python web framework Quart 0.19 does, which gives K8's answer to every form seen: split
  on `&` alone, an empty pair skipped and a pair without `=` given the value `""`; in names and values alike, `+` a
  space and `%` with two hex digits a byte, a run of such bytes read as UTF-8, each sequence that does not decode a
  U+FFFD, and any other `%` kept; and nothing stripped, so a byte order mark stays in the first name. Quart 0.19 reads
  a body that is not UTF-8 as having no fields, so the emulator hands the validator the bytes of any form it reads no
  field from, as K8 did those of a body that is not UTF-8, and reads an empty one as an empty object, as an empty body
  of any type. It matches the type without regard to case and ignores the `charset` parameter. Werkzeug 2.3.8 and
  3.1.9, whose `401` and `404` texts K8 gives, as Quart does, keep an escape that does not decode as it was written,
  and Quart 0.20 answers a body that is not UTF-8 `413`.
- How K8 reads a multipart form beyond the parts seen, and in which format it answers one it takes. Quart 0.19 reads
  one with Werkzeug's decoder, and the emulator reads one so, as far as .NET's `MultipartReader` goes: each part
  without a file name a field, named by its `Content-Disposition`'s `name` without escapes decoded, its value decoded
  in the charset its `Content-Type` names when that is `ascii`, `us-ascii`, `utf-8` or `iso-8859-1`, and as UTF-8
  otherwise, each sequence that does not decode a U+FFFD; a part with a file name no field; and a body without a
  boundary, one that does not end, and one with a part without `Content-Disposition` without fields, so their bytes go
  to the validator. Werkzeug also takes line breaks of a lone LF or CR, which .NET's reader does not, so the emulator
  reads such a body as having no fields. The emulator answers a multipart send it takes as a form, as it answers a
  URL-encoded one.
- How K8 reads `echo` given more than once beside `echo_` names; the emulator lists each of its values, then the
  object of the `echo_` names.
- Whether K8 limits the size of a form body or the number of its fields; the emulator sets no limit of its own, so
  only Kestrel's default cap on a request body, 30,000,000 bytes, applies, as to every body.
- How K8 writes a value in its validator's errors that is no ASCII string, such as a decimal or a letter such as `å`;
  the emulator writes it as it writes the answer to a send.
- How K8 answers a list of one send object and a list whose objects have several recipients, and what its log shows
  for a list; the emulator answers a list as one send to every recipient of its objects, so `job_size` counts them
  all, `log_uuid` is there only for one object with one recipient, and otherwise each message has an id of its own.
- Where K8's answer lists what it could not use when several objects of a list have such entries, and what it answers
  a list in which one object breaks a rule or holds what the emulator cannot record; the emulator lists the entries of
  every object in the list's order, and answers the first object refused, catching nothing of the list.
- Whether one object of a list holds back another as a duplicate; the emulator holds back an object that repeats
  another, as it holds back a number named twice in one send.
- What K8 answers another method than `GET`, `HEAD` and `POST` on `send/v1`, `HEAD` there with credentials, and a
  method or a path it does not serve without credentials beyond `HEAD /send/v1` and `HEAD /`; the emulator answers
  every other method as `GET`, and a path as `send/v2`, credentials or not, so it answers `HEAD /send/v1` without
  credentials `404` where K8 answered `401`.
- What K8 answers when it fails for a reason of its own: the `4xx` and `5xx` a test arms, but for `401` and `404`, are
  plain text with the reason phrase, as the specification shows them.
- Whether the `host` in K8's `401` for wrong credentials is the host the request was made to or always K8's own; the
  emulator names the request's host.
- Whether a phone shows only the first 11 characters of a longer name that the user's Sender setting Text gives, and
  how it counts a character outside the GSM alphabet; the emulator cuts a name from `sms_originator_text`, `subject` or
  that setting to its first 11 code points, and never what a number field, a Number setting or the reply number gives.
- Whether K8 sends another value of `sms_flash` as flash, such as `1` or `<sms_flash>yes</sms_flash>`, both of which
  it accepts, or `"True"` or `"yes"`; the emulator marks `true` and `"true"` only.
- How TellusTalk treats the other rules the warnings cover.
- Which values a report's status takes besides `txtDELIVERED`, `txtDELIVERY_FAILED` and `txtBLOCKED`, and what
  TellusTalk's preliminary report is; the emulator sends those three, one report per message, whatever
  `sms_validity_time` says.
- How K8 writes in an XML report an `echo` that is not an object of strings, characters outside ASCII, and an `echo`
  key that is no XML name; the emulator writes what Python's ElementTree writes by default, as K8's empty elements
  suggest: an object as elements, a repeated key's last value at its first place, a key as written, and characters
  outside ASCII as references such as `&#229;`. Any other value goes in as Python's `str()`, since ElementTree takes
  text alone.
- How K8 writes in a form report an `echo` that is not an object of strings, and characters outside ASCII; the
  emulator writes what Python's `urlencode` and `json.dumps` would: an object or a list as `json.dumps` writes it, with
  characters outside ASCII as `\uXXXX` escapes, any other value as Python's `str()`, and every character of the form
  outside letters, digits and `_.-~` percent-escaped as UTF-8.
- How K8 writes in a JSON report or reply a number in `echo` such as `1.50` or `1e3`, and a key given twice; the
  emulator writes what Python's `json.dumps` writes of what Python's `json` reads: `1.5`, `1000.0`, and a repeated key's
  last value at its first place.
- Whether K8 matches a report address's `content_type` regardless of case, and what it does with one it does not
  write, such as `text/xml`; the emulator matches regardless of case, and records any other as not sent.
- Whether a receiver's status other than `200`, `201`, `202`, `204`, `401` and `500` fails a report, such as `203`; the
  emulator takes every status but `200` and `201` to fail a report.
- What K8's log gives for a receiver it cannot reach for another reason than a host that does not resolve, such as a
  refused connection or a certificate it does not trust, and for an `http://` host that does not resolve; the emulator
  gives no `failedReason` for the first, and the text above with the URL's port for the second.
- Whether an absent `subject` and `subject: ""` count as the same in the key of a duplicate; the emulator takes them as
  the same.
- Duplicates on channels other than SMS, and what their key is; a log of 2026-11-14 showed an e-mail held back 36 seconds
  after the first. The emulator catches every channel but holds back SMS only, since the key on another channel has not
  been observed.
- What K8 answers a request whose recipients are all on channels other than SMS; the emulator answers as for an SMS.
- Whether K8 sends delivery reports for channels other than SMS, and in what form; the emulator reports SMS only.
- Whether K8 removes spaces and hyphens in a `fax:`, `mms:` or `voice:` number, and whether it blocks one with a
  letter; the emulator removes them as from an SMS number, and keeps a letter with the `to-not-digits` warning.
- How K8 reads a `to` address without a prefix that is no number, such as a bare e-mail address, and whether it blocks
  one; the emulator reads it as an SMS number and never blocks it, though it blocks the same address after `sms:`.
- How K8 reads digits without `+` that begin with neither a single `0` nor `46`, such as `0046…` or another country's
  code, and whether a country code for local messages other than Sweden's changes a local number; the emulator keeps
  such a number as written, with the `to-not-digits` warning.
- In which order `invalid_report_to` and `invalid_reply_to` come when a request has both; the emulator writes
  `invalid_report_to` first.
- Which format K8 answers in for an `Accept` naming another type, several types or quality values, `text/xml`, or a
  form; the emulator takes the first of JSON, XML (`text/xml` too) and a form the header names, by quality, and
  otherwise the body's format.
- How K8 writes a list of several objects in an XML or form answer, and characters outside ASCII and an empty value in
  an XML answer; the emulator writes an element or a pair per object, characters outside ASCII as references, and an
  empty value as an empty element such as `<address />`, as in an XML report.
- Which `report_to` and `reply_to` addresses K8 lists besides one that is no address at all, such as an `sms:` number
  with a letter or a URL without a host, and with what error; the emulator lists every one that is no e-mail address,
  `sms:` number or http(s) URL, with `Unknown Address Type`.
- How K8 writes characters outside ASCII in a JSON answer's addresses; the emulator writes a letter such as `å` as
  it is, as K8 was seen to write a `+`, and escapes some others as `\u` sequences, among them an emoji and a space other
  than U+0020, such as U+00A0.
- Whether a number K8 blocks counts for the duplicate rule, as an original or as a duplicate; the emulator does neither.
- The report of a number K8 blocks as `txtNOT_A_NUMBER` or `txtMISSING_ADDRESS`, whether such a report carries `echo`
  and `subject`, and what its `failed_details` holds for a number written with spaces; the emulator writes the form
  observed for `txtNUMBER_NOT_NUMERIC` with K8's log code, carries `echo` and `subject` as every report does, and writes
  the address as sent.
- What a local number such as `0701740698` as `sms_originator_number` shows as the sender, and what `"Acme"` shows
  beside a named source `number`; the emulator shows the reply number for every `number` that is not `+` and digits.
  On 2026-11-24 the admin's log showed `0701740698` and `46701740698` as the sender as written.
- Whether `sms_header` applies on channels other than SMS; the emulator applies it to SMS only.
- Whether K8 refuses the sender fields and the fields above as it does for an SMS when a request has no SMS recipient,
  such as an e-mail with `html` and no `text`; the emulator does.
- When a held-back send that was itself scheduled reports: at once, or when it would have fallen due; the emulator
  reports it at once, as blocked, and never releases it.
- When a scheduled send to a number K8 blocks reports: at once, or when it would have fallen due; the emulator reports
  it at once, as blocked.
- Whether `sms_character_set`, `sms_format`, `sms_udh`, `sms_originator_source` or `sms_originator_number` are part of
  the key of a duplicate; none was varied alone, and the emulator does not compare them.
- Whether a scheduled send is checked again when it falls due; the emulator checks a send only when it is received.
- Whether two sends exactly five minutes apart count as duplicates; the emulator holds the later one back, so its window
  includes the five minutes.
- What `html` is for a reply with a line break; the emulator writes the text as it is.
- What `quantity` is for a reply of several parts; the emulator writes its parts.
- What `echo` is in a reply to a message without one; the emulator writes `null`.
- Whether a `content_type` or headers in a `reply_to` address's settings apply to a reply; the emulator applies them as
  it does for a report.
- What happens when a `reply_to` receiver fails, and what K8's log shows for it; the emulator follows a report's rules.
- What K8 does with a reply that has no message to join, and with one to a conversation whose newest message was shown
  with a name; the emulator catches no reply for either.
- Whether K8 retries a reply that its receiver fails; the emulator posts it once.
- How a reply's JSON writes characters outside ASCII; the emulator escapes them as Python's `json.dumps` does by
  default.
