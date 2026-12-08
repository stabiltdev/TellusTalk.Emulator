# Decisions

Short, dated records of decisions that shape the emulator: what was faced, what was considered, what was chosen, and
what it costs. Read them before changing something that looks odd; most of the odd things are on purpose.

## When to write one

**Write a record when a change involves:**

1. A new dependency, service or external integration
2. A change to what other repositories depend on: the read API's shape, the image, the settings
3. A behaviour of TellusTalk's that the emulator follows, or deliberately does not
4. A pattern the code will now repeat
5. A choice made deliberately against the obvious option

**Do not write one for** version bumps, naming, formatting, anything one pull request can reverse without consequence,
or anything a record already covers. [conventions.md](../conventions.md) carries the conventions.

## Writing one

Copy [template.md](template.md) to `YYYYMMDD-short-title-with-dashes.md`, dated the day you create the file. The file
name without `.md` is the record's identity, and the heading opens with it:
`# ADR 20261108-mint-version-1-ids-as-tellustalk-does: Mint version 1 UUIDs as TellusTalk does`. Title the record with
the decision itself, as the rule that holds, and add its row to the table below in the same change.

Cite a record as a link with its identity as the text, such as
[ADR 20261108-mint-version-1-ids-as-tellustalk-does](20261108-mint-version-1-ids-as-tellustalk-does.md); in a code
comment, without the link.

## Superseding

An accepted record is not edited. When a decision changes, write a new record whose front matter says
`supersedes: [ADR <identity>](<identity>.md)` and whose context opens with what changed; in the old record, change only
its `status` to `superseded by [ADR <identity>](<identity>.md)`, and update its row here.

## Records

| Record | Decision | Status |
|---|---|---|
| [20261108-accept-what-tellustalk-accepts-and-warn-about-the-rest](20261108-accept-what-tellustalk-accepts-and-warn-about-the-rest.md) | Accept what TellusTalk accepts and warn about what its specification forbids | accepted |
| [20261108-know-every-field-of-every-send-schema](20261108-know-every-field-of-every-send-schema.md) | Know every field of every send schema, whatever the channel | accepted |
| [20261108-follow-observed-behaviour-before-the-specification](20261108-follow-observed-behaviour-before-the-specification.md) | Follow TellusTalk's observed behaviour before its specification | superseded by [20261114-record-each-observation-of-k8-with-its-date](20261114-record-each-observation-of-k8-with-its-date.md) |
| [20261108-mint-version-1-ids-as-tellustalk-does](20261108-mint-version-1-ids-as-tellustalk-does.md) | Mint version 1 UUIDs as TellusTalk does | accepted |
| [20261108-read-a-time-without-an-offset-as-swedish-time](20261108-read-a-time-without-an-offset-as-swedish-time.md) | Read a scheduled time without an offset as Swedish time | superseded by [20261110-read-a-time-without-an-offset-as-swedish-time-on-an-extra-image](20261110-read-a-time-without-an-offset-as-swedish-time-on-an-extra-image.md) |
| [20261108-post-delivery-reports-only-to-http-urls](20261108-post-delivery-reports-only-to-http-urls.md) | Post delivery reports only to the http(s) URLs a request names, with certificates checked | superseded by [20261129-post-delivery-reports-in-the-format-the-address-names](20261129-post-delivery-reports-in-the-format-the-address-names.md) |
| [20261108-render-the-page-on-the-server-and-swap-it-in-place](20261108-render-the-page-on-the-server-and-swap-it-in-place.md) | Render the page on the server and swap its parts in place | accepted |
| [20261108-serve-tellustalks-paths-at-the-root](20261108-serve-tellustalks-paths-at-the-root.md) | Serve TellusTalk's paths at the root, as TellusTalk serves them | accepted |
| [20261108-ship-an-aspire-package-of-the-images-version](20261108-ship-an-aspire-package-of-the-images-version.md) | Ship an Aspire package that runs the image of its own version | superseded by [20261111-ship-an-aspire-package-on-the-oldest-aspire-without-known-vulnerabilities](20261111-ship-an-aspire-package-on-the-oldest-aspire-without-known-vulnerabilities.md) |
| [20261109-catch-the-sms-recipients-and-name-the-others](20261109-catch-the-sms-recipients-and-name-the-others.md) | Catch a request's SMS recipients and name its others | superseded by [20261115-catch-every-channel-as-a-message-of-its-own](20261115-catch-every-channel-as-a-message-of-its-own.md) |
| [20261109-shorten-tracking-links-as-the-specification-shows-them](20261109-shorten-tracking-links-as-the-specification-shows-them.md) | Shorten tracking links in an SMS text as the specification's examples show them | superseded by [20261125-send-redirect-and-the-view-token-as-written](20261125-send-redirect-and-the-view-token-as-written.md) |
| [20261109-fail-a-counted-number-of-sends-on-request](20261109-fail-a-counted-number-of-sends-on-request.md) | Fail a counted number of sends when a test asks for it | superseded by [20261109-arm-send-failures-as-a-list-for-any-send-or-one-number](20261109-arm-send-failures-as-a-list-for-any-send-or-one-number.md) |
| [20261109-arm-send-failures-as-a-list-for-any-send-or-one-number](20261109-arm-send-failures-as-a-list-for-any-send-or-one-number.md) | Arm send failures as a list, for any send or for one number | superseded by [20261129-arm-send-failures-answered-in-the-form-k8-gave-their-status](20261129-arm-send-failures-answered-in-the-form-k8-gave-their-status.md) |
| [20261110-read-a-time-without-an-offset-as-swedish-time-on-an-extra-image](20261110-read-a-time-without-an-offset-as-swedish-time-on-an-extra-image.md) | Read a scheduled time without an offset as Swedish time, on an image with time zone data | superseded by [20261124-read-a-time-without-an-offset-as-utc](20261124-read-a-time-without-an-offset-as-utc.md) |
| [20261111-ship-an-aspire-package-on-the-oldest-aspire-without-known-vulnerabilities](20261111-ship-an-aspire-package-on-the-oldest-aspire-without-known-vulnerabilities.md) | Ship an Aspire package that runs the image of its own version, on the oldest Aspire without a known vulnerability | superseded by [20261208-ship-an-aspire-package-for-the-oldest-dotnet-in-support](20261208-ship-an-aspire-package-for-the-oldest-dotnet-in-support.md) |
| [20261111-ship-a-testcontainers-package-of-the-images-version](20261111-ship-a-testcontainers-package-of-the-images-version.md) | Ship a Testcontainers package that runs the image of its own version | superseded by [20261208-ship-a-testcontainers-package-for-the-oldest-dotnet-in-support](20261208-ship-a-testcontainers-package-for-the-oldest-dotnet-in-support.md) |
| [20261111-keep-dependencies-current-with-dependabot](20261111-keep-dependencies-current-with-dependabot.md) | Keep dependencies current with Dependabot, and move Aspire.Hosting only for a vulnerability | superseded by [20261129-keep-dependencies-current-with-an-upgrade-agent](20261129-keep-dependencies-current-with-an-upgrade-agent.md) |
| [20261114-fail-reports-only-for-the-numbers-a-setting-names](20261114-fail-reports-only-for-the-numbers-a-setting-names.md) | Fail delivery reports only for the numbers a setting names | accepted |
| [20261114-record-each-observation-of-k8-with-its-date](20261114-record-each-observation-of-k8-with-its-date.md) | Follow TellusTalk's observed behaviour before its specification, and record each observation with its date | accepted |
| [20261114-choose-and-refuse-the-sms-sender-as-k8-does](20261114-choose-and-refuse-the-sms-sender-as-k8-does.md) | Choose the SMS sender and refuse sender fields as K8 does | accepted |
| [20261114-mirror-tellustalks-sender-setting-and-reply-number](20261114-mirror-tellustalks-sender-setting-and-reply-number.md) | Mirror TellusTalk's Sender setting and reply number in the settings | superseded by [20261201-mirror-tellustalks-sender-setting-and-hand-out-reply-numbers-from-a-pool](20261201-mirror-tellustalks-sender-setting-and-hand-out-reply-numbers-from-a-pool.md) |
| [20261114-hold-back-a-duplicate-as-k8-does](20261114-hold-back-a-duplicate-as-k8-does.md) | Hold back a duplicate send as K8 does | accepted |
| [20261115-catch-every-channel-as-a-message-of-its-own](20261115-catch-every-channel-as-a-message-of-its-own.md) | Catch a recipient on every channel as a message of its own | accepted |
| [20261115-serve-the-emulators-own-api-without-a-version](20261115-serve-the-emulators-own-api-without-a-version.md) | Serve the emulator's own API without a version in its paths | accepted |
| [20261115-ship-a-package-that-reads-what-the-emulator-caught](20261115-ship-a-package-that-reads-what-the-emulator-caught.md) | Ship a package that reads what the emulator caught, through the emulator's own API only | accepted |
| [20261120-refuse-a-send-as-k8-was-seen-to](20261120-refuse-a-send-as-k8-was-seen-to.md) | Refuse a send as K8 was seen to, its server errors included | accepted |
| [20261120-answer-a-send-as-k8-does](20261120-answer-a-send-as-k8-does.md) | Answer a send as K8 does: invalid addresses listed, invalid recipients blocked with a reason | accepted |
| [20261124-read-a-time-without-an-offset-as-utc](20261124-read-a-time-without-an-offset-as-utc.md) | Read a scheduled time without an offset as UTC, as K8 does | accepted |
| [20261125-send-redirect-and-the-view-token-as-written](20261125-send-redirect-and-the-view-token-as-written.md) | Send redirect= and --LINK_VIEW-- in an SMS text as written, as K8 does | accepted |
| [20261125-mirror-tellustalks-max-number-of-parts](20261125-mirror-tellustalks-max-number-of-parts.md) | Mirror TellusTalk's Max number of parts in the settings | accepted |
| [20261129-keep-dependencies-current-with-an-upgrade-agent](20261129-keep-dependencies-current-with-an-upgrade-agent.md) | Keep dependencies current with an upgrade agent's pull requests, and move Aspire.Hosting only for a vulnerability | accepted |
| [20261129-answer-a-method-or-a-path-k8-does-not-serve-as-k8-does](20261129-answer-a-method-or-a-path-k8-does-not-serve-as-k8-does.md) | Answer a method or a path K8 does not serve as K8 does | accepted |
| [20261129-answer-a-body-k8-does-not-read-as-a-send-as-k8-does](20261129-answer-a-body-k8-does-not-read-as-a-send-as-k8-does.md) | Answer a body K8 does not read as a send as K8 does | superseded by [20261129-take-a-list-of-send-objects-as-one-job](20261129-take-a-list-of-send-objects-as-one-job.md) |
| [20261129-arm-send-failures-answered-in-the-form-k8-gave-their-status](20261129-arm-send-failures-answered-in-the-form-k8-gave-their-status.md) | Arm send failures as a list, for any send or for one number, each answered in the form K8 gave its status | accepted |
| [20261129-show-a-sender-name-by-the-first-11-characters-a-phone-shows](20261129-show-a-sender-name-by-the-first-11-characters-a-phone-shows.md) | Show a sender name over 11 characters by its first 11, as a phone showed it | accepted |
| [20261129-post-delivery-reports-in-the-format-the-address-names](20261129-post-delivery-reports-in-the-format-the-address-names.md) | Post delivery reports to http(s) URLs in the format the address names, and report a blocked SMS at once | accepted |
| [20261129-take-a-list-of-send-objects-as-one-job](20261129-take-a-list-of-send-objects-as-one-job.md) | Answer a body K8 does not read as a send as K8 does, and take a list of send objects as one job | superseded by [20261204-read-an-xml-body-as-k8-converts-it](20261204-read-an-xml-body-as-k8-converts-it.md) |
| [20261201-mirror-tellustalks-sender-setting-and-hand-out-reply-numbers-from-a-pool](20261201-mirror-tellustalks-sender-setting-and-hand-out-reply-numbers-from-a-pool.md) | Mirror TellusTalk's Sender setting in the settings, and hand out reply numbers from a pool, one per user and recipient | superseded by [20261208-set-the-sender-and-the-reply-numbers-without-aliases](20261208-set-the-sender-and-the-reply-numbers-without-aliases.md) |
| [20261201-join-a-reply-to-the-newest-message-of-its-conversation](20261201-join-a-reply-to-the-newest-message-of-its-conversation.md) | Join a reply to the newest SMS its recipient got from that reply number, and post it to reply_to as K8 does | accepted |
| [20261204-answer-a-send-in-the-format-accept-or-its-body-names](20261204-answer-a-send-in-the-format-accept-or-its-body-names.md) | Answer a send it takes in the format Accept names, and otherwise in its body's format | accepted |
| [20261204-read-an-xml-body-as-k8-converts-it](20261204-read-an-xml-body-as-k8-converts-it.md) | Answer a body K8 does not read as a send as K8 does, take a list of send objects as one job, and read an XML body as K8 converts it | superseded by [20261206-read-xml-and-form-bodies-as-k8-converts-them](20261206-read-xml-and-form-bodies-as-k8-converts-them.md) |
| [20261206-read-xml-and-form-bodies-as-k8-converts-them](20261206-read-xml-and-form-bodies-as-k8-converts-them.md) | Answer a body K8 does not read as a send as K8 does, take a list of send objects as one job, and read XML and form bodies as K8 converts them | accepted |
| [20261207-push-the-pages-changes-over-a-websocket](20261207-push-the-pages-changes-over-a-websocket.md) | Push the page's changes over a plain WebSocket | accepted |
| [20261208-set-the-sender-and-the-reply-numbers-without-aliases](20261208-set-the-sender-and-the-reply-numbers-without-aliases.md) | Mirror TellusTalk's Sender setting and hand out reply numbers from a pool, set through `SmsSender` and `ReplyNumbers` without aliases | accepted |
| [20261208-ship-an-aspire-package-for-the-oldest-dotnet-in-support](20261208-ship-an-aspire-package-for-the-oldest-dotnet-in-support.md) | Ship an Aspire package that runs the image of its own version, for the oldest .NET in support and on the oldest Aspire without a known vulnerability | accepted |
| [20261208-ship-a-testcontainers-package-for-the-oldest-dotnet-in-support](20261208-ship-a-testcontainers-package-for-the-oldest-dotnet-in-support.md) | Ship a Testcontainers package that runs the image of its own version, for the oldest .NET in support | accepted |
