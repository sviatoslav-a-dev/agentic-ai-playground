---
status: "{draft | approved | implemented | deprecated}"
date: {YYYY-MM-DD when the spec was last updated}
owner: {who keeps this spec correct}
adrs: [{ADR-0000, ...: decisions this feature depends on, or empty}]
tech-design: {tech-design.md if a technical design exists, otherwise remove}
---

# {Feature name: noun phrase, e.g. "Member bookings"}

<!-- A spec says WHAT the feature does and WHY. It does not say HOW: file names, classes and
     migrations belong in tech-design.md. Write every requirement so that a test can pass or fail it. -->

## Problem and Goal

{Two to five sentences. Who has which problem, and what outcome means it is solved. State the
user-visible result, not the technique.}

## Non-goals

<!-- Mandatory. Explicit exclusions stop an implementer, human or agent, from adding scope. -->

* {thing that is deliberately not part of this feature}
* …

## Users and Scenarios

<!-- Optional when there is a single obvious user. -->

* {actor}: {what they want to do, in one line}
* …

## Requirements

<!-- One row per rule. IDs are stable: tests, technical designs and code comments refer to them. Use
     "must" for a requirement and "should" for a preference. Never renumber; retire an ID instead. -->

| ID | Requirement |
|----|-------------|
| R1 | {The system must …} |
| R2 | {The system must reject … with …} |

## Acceptance Criteria

<!-- Given/When/Then. Each criterion names the requirement it proves and maps to one test. Cover
     the happy path, every error path and every edge case. -->

### {Short scenario name} (R1)

* **Given** {starting state, using seeded or concrete data where possible}
* **When** {the action or request, with concrete values}
* **Then** {the observable result: status code, response fields, stored state}

### {Another scenario} (R2)

* **Given** …
* **When** …
* **Then** …

## Interface

<!-- Optional. The contract callers see: endpoints, request and response shapes, error codes, or tool
     names and parameters for the chatbot. If the OpenAPI document or an .http file is the source of
     truth, link to it and list only what it cannot express. -->

{contract, or a link to it}

## Business Rules and Edge Cases

<!-- Optional. Rules that need a precise order or a formula, such as "checked in this order: …".
     Include time zones, rounding, concurrency and data-volume limits where they matter. -->

* {rule or edge case}
* …

## Open Questions

<!-- Remove each question when it is answered, and record the answer in the requirements or an ADR.
     A spec must have no open questions left before its status becomes "approved". -->

* {question, and who can answer it}

## Related

* {ADRs, other specs, tech-design.md, issues}
