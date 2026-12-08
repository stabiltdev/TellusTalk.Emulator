---
status: accepted
date: 2026-12-08
deciders: [Peter Hedberg]
supersedes: [ADR 20261111-ship-an-aspire-package-on-the-oldest-aspire-without-known-vulnerabilities](20261111-ship-an-aspire-package-on-the-oldest-aspire-without-known-vulnerabilities.md)
---

# ADR 20261208-ship-an-aspire-package-for-the-oldest-dotnet-in-support: Ship an Aspire package that runs the image of its own version, for the oldest .NET in support and on the oldest Aspire without a known vulnerability

## Context and Problem Statement

[ADR 20261111-ship-an-aspire-package-on-the-oldest-aspire-without-known-vulnerabilities](20261111-ship-an-aspire-package-on-the-oldest-aspire-without-known-vulnerabilities.md)
had the package target `net8.0`. .NET 8 left support on 2026-11-10, and the client package targets `net10.0`, so an
AppHost's tests on .NET 8 could not read what the emulator caught. 1.0.0 is about to fix what each package supports.

## Considered Options

- Target the oldest .NET in support, as the client package does.
- Keep `net8.0`, and have the client package target it too.

## Decision Outcome

**`Stabilt.TellusTalk.Emulator.Aspire` adds the emulator to an AppHost and runs the image of its own version; one version
tag publishes the image and then the package. It targets the oldest .NET in support and asks for the oldest
`Aspire.Hosting` without a known vulnerability.** `AddTellusTalkEmulator` sets the image, the port and the health check;
a `With…` method sets each of the emulator's settings; and `WithReference` gives an app the address as
`TellusTalk__BaseUrl`, the setting `TellusTalk:BaseUrl` a TellusTalk client reads, or under a name the app chooses. The
methods live in Aspire's own namespaces, as its integrations' do. The csproj names the .NET, and
`Directory.Packages.props` the Aspire version.

A .NET out of support gets no security updates, and supporting one in the packages would hold the client package to it
as well. A package that asks for a vulnerable Aspire leaves every AppHost that has not moved past it exposed, and a
suppressed advisory would hide the next one as well. The record names the rules rather than the versions, so the next
.NET or advisory changes the csproj and not this record.

## Consequences

- **Good:** an AppHost adds the emulator in one line and gets settings by name; the package and the image it runs never
  drift apart; and the three packages ask for the same .NET.
- **Bad:** an AppHost on .NET 8 or 9, or on an older Aspire, has to upgrade to take the package; the package follows
  Aspire's hosting API, which changes often; and publishing it needs nuget.org's Trusted Publishing policy for the
  repository.
- **Follow-up:** none.
