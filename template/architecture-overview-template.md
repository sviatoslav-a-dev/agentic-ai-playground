---
status: "{current | needs review}"
date: {YYYY-MM-DD when this was last checked against the code}
---

# Architecture Overview

<!-- This is the one living description of how the system is built. It must match the code: whoever
     changes the structure changes this file in the same pull request. Keep it short; detail goes in
     the C4 files, ADRs and feature docs, and this file links to them instead of repeating them. -->

## Purpose and Scope

{What the system is for, who uses it, and what it is not. Three to five sentences.}

## Constraints and Principles

<!-- Rules that every change must respect. Each line links to the ADR that decided it. -->

* {rule, e.g. "Web depends on BusinessLogic and BusinessLogic on DataAccess, never the other way."} ([ADR-0000](../adr/0000-title.md))
* …

## System at a Glance

{One short paragraph and a link to each C4 diagram.}

* Context: [c4-context.md](c4-context.md)
* Containers: [c4-containers.md](c4-containers.md)
* Components: [c4-components.md](c4-components.md)

## Technology Stack

| Concern | Choice | Decided in |
|---------|--------|------------|
| {Runtime} | {.NET 10} | {ADR or "n/a"} |
| {Storage} | {…} | {ADR-0000} |

## Cross-Cutting Concerns

<!-- One short entry per concern. State the current approach, or "not decided yet". -->

* **Configuration and secrets:** {…}
* **Error handling:** {…}
* **Logging and observability:** {…}
* **Authentication and authorization:** {…}
* **Time and time zones:** {…}

## Quality Attributes

<!-- The few attributes that drive design here, each measurable or at least checkable. -->

* {attribute}: {target and how it is checked}

## Known Gaps

<!-- Honest list of what is missing or temporary, so that nobody, human or agent, assumes otherwise. -->

* {gap, and the ADR or feature that will close it}

## Where to Find What

* Decisions: [docs/adr/](../adr/)
* Feature specs and technical designs: [docs/features/](../features/)
* Domain terms: [glossary.md](glossary.md)
