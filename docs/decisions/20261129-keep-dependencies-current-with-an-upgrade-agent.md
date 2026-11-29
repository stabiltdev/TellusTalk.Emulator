---
status: accepted
date: 2026-11-29
deciders: [Peter Hedberg]
supersedes: [ADR 20261111-keep-dependencies-current-with-dependabot](20261111-keep-dependencies-current-with-dependabot.md)
---

# ADR 20261129-keep-dependencies-current-with-an-upgrade-agent: Keep dependencies current with an upgrade agent's pull requests, and move Aspire.Hosting only for a vulnerability

## Context and Problem Statement

Dependabot's version updates moved versions and left the rest to whoever merged: one failing update held back a
grouped pull request, and an update that needed code changes waited for someone to make them. The owner's repositories
are now kept current by one upgrade agent that runs outside them, and two sources of version updates would propose the
same packages twice.

## Considered Options

- Dependabot's version updates, as before.
- Dependabot's version updates beside the agent's pull requests.
- The agent's pull requests for version updates, with Dependabot's security updates kept on.

## Decision Outcome

**Updates to the NuGet packages, the .NET SDK in `global.json` and the workflow's actions come as pull requests from an
upgrade agent that runs outside the repository; Dependabot opens only security updates; and `Aspire.Hosting` moves only
for a vulnerability.** There is no `.github/dependabot.yml`. Security updates are on in the repository's settings. The
agent brings a week's minor and patch updates in one pull request and a major in a pull request of its own, builds and
tests each update before it proposes it, and reads the rules it must keep, `Aspire.Hosting`'s among them, from
`AGENTS.md`.

An agent that verifies each update leaves out the one that breaks instead of holding back the rest, and can make the
code changes an update needs. A security update moves a package to the first version with the fix, which is the version
[ADR 20261111-ship-an-aspire-package-on-the-oldest-aspire-without-known-vulnerabilities](20261111-ship-an-aspire-package-on-the-oldest-aspire-without-known-vulnerabilities.md)
asks for, so `Aspire.Hosting` keeps to that record's rule.

## Consequences

- **Good:** a week's updates arrive built and tested, in one pull request; an advisory still becomes a pull request the
  day it is published.
- **Bad:** the agent runs on the owner's computer, so a week's updates come when it next runs; a security pull request
  and the agent's may move the same package, and whichever merges first wins.
- **Follow-up:** none.
