# Stabilt.TellusTalk.Emulator.Testcontainers

Runs [TellusTalk Emulator](https://github.com/stabiltdev/TellusTalk.Emulator), a local stand-in for TellusTalk's K8
send API, from [Testcontainers for .NET](https://dotnet.testcontainers.org/). The emulator catches what an app sends
and serves it to tests; nothing reaches a real phone or mailbox. Not affiliated with TellusTalk.

```csharp
await using var tellusTalk = new TellusTalkEmulatorBuilder()
    .WithSmsSender(TellusTalkSmsSender.Text("Acme"))
    .Build();

await tellusTalk.StartAsync();

// The app under test, such as a WebApplicationFactory's host:
builder.UseSetting("TellusTalk:BaseUrl", tellusTalk.GetBaseAddress());
```

`StartAsync` returns once the emulator's health endpoint answers. `GetBaseAddress` is the address the app takes where it
would have `https://k8api.tellustalk.com/`, such as `http://127.0.0.1:32768/`; the app's TellusTalk client still needs
a user name and password, and the emulator takes any. The same address serves the emulator's page and the read API a
test asserts with, `api/messages`.

| Method | Sets |
|---|---|
| `WithSmsSender(sender)` | The user's Sender setting, shown when a request sets none: `TellusTalkSmsSender.Text(name)`, `.Number(number)`, `.ReplySms` or `.Subject` |
| `WithReplyNumbers(numbers)` | Adds numbers TellusTalk hands out for replies, tried in order; each call adds to the earlier ones |
| `WithReplyNumber(number)` | Obsolete: use `WithReplyNumbers` |
| `WithSmsMaxParts(maxParts)` | The user's Max number of parts, which cuts a text sent without `sms_max_parts`; 8 by default |
| `WithAccountSender(sender)` | Obsolete; use `WithSmsSender` |
| `WithFailingNumbers(numbers)` | Adds numbers whose delivery reports say the operator could not deliver; each call adds to the earlier ones |
| `WithReportDelay(delay)` | How long after a message is sent, or falls due, its delivery report goes out |
| `WithRetentionLimit(limit)` | How many messages the emulator keeps |
| `WithDuplicateBlocking(enabled)` | Whether an SMS that duplicates one from the five minutes before is held back, as TellusTalk does; on by default |

The package runs the emulator image of its own version, `ghcr.io/stabiltdev/tellustalk-emulator:<version>`;
`new TellusTalkEmulatorBuilder(image)` runs another.
