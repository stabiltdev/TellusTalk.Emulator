# Changelog

What changes between releases of the image and the three packages, which share a version. The project follows
[Semantic Versioning](https://semver.org/).

## 1.0.1 - 2026-12-11

### Changed

- A `billing_id` with letters and numbers in any script, such as `åbc123`, is accepted; one with another character,
  such as `abc_123`, is refused.
- An empty `sms_character_set` is accepted as none given, as TellusTalk takes it.
- A request that breaks two rules gets the refusal TellusTalk gave in more of the pairs seen: a `billing_id` before a
  sender field, a sender field before `sms_max_parts`, and `sms_validity_time` before `report_to`.
- A number too large for a float in `sms_max_parts` or `sms_validity_time`, such as `1e400`, is refused with
  `cannot convert float infinity to integer`, as TellusTalk does, instead of with the field's name.
- A delivery report's `text` for a UCS-2 SMS of two or more parts holds 63 characters a part, as TellusTalk's was seen
  to, where `quantity` counts 67; the message in the page and the read API keeps its whole text.
- An `attachments` list holding a list is answered `500` with `pop expected at most 1 argument, got 2`, as TellusTalk
  answers it, instead of being accepted.

## 1.0.0 - 2026-12-08

The first stable release. The changes listed are those since 0.8.0.

### Breaking

- `Emulator__ReplyNumber` and `Emulator__AccountSender` are no longer read, and `WithReplyNumber` and
  `WithAccountSender` are gone from the Aspire and Testcontainers packages. Use `Emulator__ReplyNumbers`
  (`WithReplyNumbers`) and `Emulator__SmsSender` (`WithSmsSender`). A configuration that still sets a removed variable
  gets the defaults without an error.
- The Aspire and Testcontainers packages need .NET 10 or later.
- `GET /api/events` is a WebSocket, not a stream of server-sent events.
- `sender.shown` in the read API, and `ShownSender.Shown` in the client package, hold the first 11 characters of a longer
  sender name, as a phone shows it; `fields` keeps the name whole.

### Added

- XML and form send bodies, multipart forms included, and a JSON list of send objects as one job. A send is answered in
  the format `Accept` names, and otherwise in its body's.
- Replies to an SMS: from the page, `POST /api/replies` and the client package's `ReplyAsync`, posted to the message's
  `reply_to`.
- A pool of reply numbers, one for each user and recipient.
- Delivery reports as XML or a form when the address asks for it, and a report at once for a number TellusTalk blocks.
- `requestContentType` on a message in the read API.

### Changed

- More requests are answered as TellusTalk answers them: a body it does not read as a send, another method or path, an
  `sms_max_parts` or `sms_validity_time` it does not read as a number, and the `401` and `404` a test arms.
- A report in JSON is written as TellusTalk writes it, and a receiver's `201` counts as delivered.
- `"sms_flash": "true"` is shown as a flash SMS.
