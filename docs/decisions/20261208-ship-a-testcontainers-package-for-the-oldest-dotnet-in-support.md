---
status: accepted
date: 2026-12-08
deciders: [Peter Hedberg]
supersedes: [ADR 20261111-ship-a-testcontainers-package-of-the-images-version](20261111-ship-a-testcontainers-package-of-the-images-version.md)
---

# ADR 20261208-ship-a-testcontainers-package-for-the-oldest-dotnet-in-support: Ship a Testcontainers package that runs the image of its own version, for the oldest .NET in support

## Context and Problem Statement

[ADR 20261111-ship-a-testcontainers-package-of-the-images-version](20261111-ship-a-testcontainers-package-of-the-images-version.md)
had the package target `net8.0`. .NET 8 left support on 2026-11-10, and the client package targets `net10.0`, so a test
project on .NET 8 could start the emulator but not read what it caught. 1.0.0 is about to fix what each package supports.

## Considered Options

- Target the oldest .NET in support, as the client package does.
- Keep `net8.0`, and have the client package target it too.

## Decision Outcome

**`Stabilt.TellusTalk.Emulator.Testcontainers` builds the emulator's container and runs the image of its own version;
one version tag publishes the image, then this package beside the Aspire package. It targets the oldest .NET in
support.** `TellusTalkEmulatorBuilder` sets the image, the port and a wait for the health endpoint; a `With…` method
sets each of the emulator's settings, as in the Aspire package; and `TellusTalkEmulatorContainer.GetBaseAddress` gives
the address an app takes in TellusTalk's place.

The types take the shape of Testcontainers' own modules, a builder and a container with `GetBaseAddress`, but live in
the package's own namespace: a test file needs a `using` for any module, so borrowing Testcontainers' would gain
nothing. Testcontainers' modules take their image in the constructor and are dropping their defaults, which go stale;
this package's default is the image released with it, so `new TellusTalkEmulatorBuilder()` runs that, and
`new TellusTalkEmulatorBuilder(image)` another.

A .NET out of support gets no security updates, and supporting one here would hold the client package to it as well.
The package asks for the `Testcontainers` version its tests run with; Testcontainers is a test project's dependency, so
moving one up to it costs little. The tests start the emulator in Docker from an image built from the same commit, named
by `TELLUSTALK_EMULATOR_TEST_IMAGE`. CI builds that image before the tests; without it they are skipped, so the other
tests still need no Docker.

## Consequences

- **Good:** a test project adds the emulator in a few lines and gets settings by name; the package and the image it
  runs never drift apart, and CI tries one against the other; and the three packages ask for the same .NET.
- **Bad:** a test project on .NET 8 or 9 cannot take the package; a new setting goes into both packages; every CI run
  builds the image; and publishing the package needs nuget.org's Trusted Publishing policy for the repository.
- **Follow-up:** none.
