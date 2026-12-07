# Documentation

This is the map of the project's documentation. Documents are Markdown files in the repository, changed in the same pull request as the code they describe. Humans and Claude Code read the same files.

## Which doc answers which question

| Question | Document | Lifespan |
|---|---|---|
| Why did we choose X? | [ADR](adr/) | Immutable log. Superseded by a new ADR, never edited. |
| What does the system look like? | [Architecture overview and C4 diagrams](architecture/) | Living. Must match the code. |
| What should this feature do? | Feature spec (`features/<feature>/spec.md`) | Living while the feature exists. |
| How will we build this feature? | Technical design (`features/<feature>/tech-design.md`) | Point-in-time. Set to `implemented` when merged, then not maintained. |
| How should Claude work in this repo? | [CLAUDE.md](../CLAUDE.md) and [.claude/skills/](../.claude/skills/) | Living. Kept short. |
| How do I set up and run it locally? | [Setup](setup.md) | Living. |
| What are the endpoints? | Generated OpenAPI document (`/openapi/v1.json`) and the `.http` files in `src/ChatApi/ChatApi.Web/sample-requests` | Generated or kept with the code. |

Every fact has one home. Link to it instead of copying it.

## Structure

```
CLAUDE.md                         commands, conventions, pointers to this map
README.md                         entry point for people
docs/
  README.md                       this file
  architecture/
    overview.md                   principles, constraints, stack, cross-cutting concerns, known gaps
    c4-context.md                 C4 level 1: users, the system, external systems
    c4-containers.md              C4 level 2: processes and data stores
    c4-components.md              C4 level 3: layers and services inside the API
    glossary.md                   gym domain terms
  setup.md                        one-time and optional local setup steps
  adr/                            one numbered, immutable decision per file
  features/
    <feature>/
      spec.md                     what and why: requirements, acceptance criteria
      tech-design.md              how: files, signatures, tests, task list
template/                         one template per document type
.claude/skills/                   skills that create and maintain the documents
```

`adr/` and `architecture/` exist today. `features/` is created when its first document is written.

## Templates and skills

| Document | Template | Skill |
|---|---|---|
| ADR | [adr-template.md](../template/adr-template.md) | `/adr` |
| Feature spec | [spec-template.md](../template/spec-template.md) | `/spec` |
| Technical design | [tech-design-template.md](../template/tech-design-template.md) | `/tech-design` |
| Architecture overview | [architecture-overview-template.md](../template/architecture-overview-template.md) | none yet |
| C4 diagram | [c4-diagram-template.md](../template/c4-diagram-template.md) | none yet |

`/implement` builds a feature from its approved technical design and ends with a documentation check.

## Workflow for a new feature

1. **`/spec <feature>`** writes `spec.md` as a `draft`. Review it. It has no open questions before its status becomes `approved`. Architectural questions it finds are noted for the next step.
2. **`/tech-design <feature>`** writes `tech-design.md` as a `draft`. It checks the approach against the ADRs and the architecture overview. If a choice needs a new or superseding ADR, it stops and hands the decision to you.
3. **`/adr`**, only when step 2 asks for it. Then run `/tech-design` again to continue.
4. **`/implement <feature>`**, preferably in a fresh session (`/clear`). It works through the task list of an `approved` technical design, verifies the result against the spec, and proposes the documentation updates: spec, C4 files if the structure changed, CLAUDE.md only if the change passes its three-part test.
5. Review the diff and commit it yourself.

## Rules

The rules for keeping documents true, changing a document's status and changing ADRs are in the Documentation section of [CLAUDE.md](../CLAUDE.md#documentation), which is loaded in every Claude Code session and checked in code review. The rules below add to them.

* **The code is the source of truth for what exists.** Documents hold intent: why (ADR), what (spec) and how (technical design).
* **New documents start as `draft`.** A stale document misleads Claude, so fix it or ask its owner to.
* **Skills ask, never assume.** Anything a skill infers from the code is shown to you and confirmed before it goes into a document.
* **Skills never commit.** They do not stage, commit, push or create branches. You do.
* **Requirement IDs.** Spec requirements are numbered R1, R2… Technical designs, tests and code comments refer to them. IDs are never renumbered; a dropped requirement is marked as retired.
* **Keep CLAUDE.md short.** It is loaded in every session. Put detail in `docs/` and point to it. The test for adding a line is in the Documentation section of CLAUDE.md.
* **Diagrams are text.** Use Mermaid in Markdown, so diffs are readable and Claude can edit them. Stop at C4 level 3.
