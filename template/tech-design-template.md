---
status: "{draft | approved | implemented | abandoned}"
date: {YYYY-MM-DD when the technical design was last updated}
spec: {spec.md, or a link to the spec this technical design implements}
adrs: [{ADR-0000, ...: decisions this technical design must follow}]
---

# Technical design: {feature name}

<!-- A technical design says HOW to build what the spec describes, in enough detail that an agent can
     implement it in one session without guessing. It must not restate the spec: link to requirement
     IDs (R1, R2, …) instead. If a choice is hard to reverse or affects other features, write an ADR
     and link it here; otherwise decide it in this document. When the work is merged, set the status
     to "implemented". The technical design is then a record and is not kept up to date. -->

## Approach

{Three to eight sentences: the shape of the solution and why it fits the existing architecture.
Name the layers and the existing services or patterns it reuses.}

## Changes by Layer

<!-- List every file to add or change, with its role. Follow the layering and naming rules in CLAUDE.md.
     Remove layers that are not touched, but say so: "DataAccess: unchanged." -->

### Web

* `{path}`: {add | change}, {what it does and which requirements it covers}

### BusinessLogic

* `{path}`: {add | change}, {…}

### DataAccess

* `{path}`: {add | change}, {…}

## Key Types and Signatures

<!-- Only the signatures other code depends on. Do not write implementation. -->

```csharp
{interface, record or method signatures}
```

## Data and Migrations

<!-- Entities, columns, indexes, seed data. State whether a migration is needed and its name. -->

{changes, or "No schema change."}

## Error Handling

<!-- Map each failure to its result type and, where relevant, its HTTP status or tool error. -->

| Situation | Result | Status |
|-----------|--------|--------|
| {situation} | {outcome or exception} | {code} |

## Test Plan

<!-- One line per acceptance criterion in the spec, or the group of criteria a test covers. Say
     which kind of test it is (unit, integration, architecture, manual .http request). -->

* {criterion or requirement}: {test kind and what it asserts}

## Tasks

<!-- Ordered, small, each one buildable and checkable on its own. The implementer ticks the boxes. -->

- [ ] {task 1}
- [ ] {task 2}
- [ ] Build the solution (command in CLAUDE.md)
- [ ] Update docs: spec, C4 files if the structure changed, CLAUDE.md only if it passes the three-part test in its Documentation section

## Risks and Alternatives

<!-- One line per rejected alternative with the reason. A comparison that needs more than a few lines
     is a decision for an ADR. -->

* {risk or rejected alternative, and why}

## Related

* {spec, ADRs, related technical designs}
