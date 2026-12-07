---
level: "{context | containers | components}"
status: "{current | needs review}"
date: {YYYY-MM-DD when this was last checked against the code}
---

# {C4 level and subject, e.g. "Containers: ChatApi"}

<!-- One file per C4 level. Stop at the components level: code-level diagrams go stale at once and the
     code already shows them. Each diagram answers a single question and has at most about 12
     elements; split it if it grows. Every box and every arrow carries a label, and every arrow says
     what flows and over which protocol. -->

## Scope

{One or two sentences: what this diagram shows and what it leaves out.}

## Diagram

<!-- Mermaid renders in GitHub and VS Code. Use the C4 syntax below, or a plain flowchart if the C4
     layout is poor. Keep the element ids stable so that diffs stay small. -->

```mermaid
C4Context
    title {System Context diagram for ...}

    Person(user, "{Actor}", "{who they are}")
    System(system, "{System}", "{what it does, one line}")
    System_Ext(ext, "{External system}", "{what it provides}")

    Rel(user, system, "{does what}", "{protocol}")
    Rel(system, ext, "{does what}", "{protocol}")
```

<!-- For the containers level use C4Container with Container(), ContainerDb(), System_Boundary().
     For the components level use C4Component with Component() inside a Container_Boundary(). -->

## Elements

<!-- One row per box. This table is what makes the diagram searchable and readable without rendering it. -->

| Element | Type | Responsibility | Code or doc |
|---------|------|----------------|-------------|
| {name} | {person / system / container / component} | {one line} | {path or link} |

## Relationships

| From | To | What flows | Protocol |
|------|----|-----------|----------|
| {element} | {element} | {data or request} | {HTTP/JSON, SQL, …} |

## Notes

<!-- Optional: trust boundaries, deployment assumptions, things that are planned but not built yet.
     Mark planned elements as such, in the diagram (dashed or "planned" in the label) and here. -->

* {note}
