---
name: spec
description: Write or update a feature spec in docs/features/<feature>/spec.md from template/spec-template.md. Use when the user wants to specify a feature, describe what a feature should do, or write or change its requirements or acceptance criteria. The skill questions the user until every requirement is confirmed and testable, checks it against the code, other specs and the ADRs, writes the spec as a draft, and changes its status only with the user's explicit approval. It never commits.
argument-hint: <feature to specify, or the folder of an existing spec>
---

# Write a feature spec

The user's initial prompt is: $ARGUMENTS

If it is empty, ask which feature they want to specify before going on.

## Ground rules (apply in every phase)

- **Never assume. Ask.** You may read facts from the code and the documents, but everything about intended behavior, scope, names, values, limits and priorities comes from the user. Whatever you infer, from the code or otherwise, is a proposal: show it to the user and get it confirmed before it goes into the spec. Never fill a gap with a default or a "reasonable" guess. If an answer is ambiguous, ask again. The code shows what exists today, not what is intended.
- **Status.** A new spec is created with `status: draft`. Change the status of a spec, or of any other document, only after the user explicitly approves that specific change in this conversation, asked as its own question. Approving the content is not approving a status change.
- **No git writes.** Never stage, commit, push, stash or create branches. The user commits.
- **Write only in phase 5.** Do not create or change any file before then.
- **What, not how.** The spec states behavior that a test can pass or fail. File names, classes, signatures, layers and migrations belong in the technical design.

Follow these phases in order.

## 1. Gather context (no questions to the user yet)

- Read `docs/README.md` and `template/spec-template.md`. The template is the only source for the spec's structure.
- Read `CLAUDE.md`, and `docs/architecture/` if it exists.
- List `docs/features/`. Read the front matter of every `spec.md` and the full text of any spec whose feature touches this one. If `docs/features/<feature>/spec.md` already exists for this feature, this is an **update**: read it in full.
- List `docs/adr/`. Read every ADR's front matter and title, and the full text of any ADR that touches the feature.
- Read the code that already implements related behavior (controllers, services, entities, `.http` files). You need to know what exists, so that you can tell the user what is new and what changes.

## 2. Analyze the prompt and find the gaps

Map what you know onto the template sections:

- Problem and Goal
- Non-goals
- Users and Scenarios
- Requirements
- Acceptance Criteria: the happy path, every error path and every edge case
- Interface: endpoints, request and response shapes, error codes, or chatbot tool names and parameters
- Business Rules and Edge Cases
- Open Questions
- Front matter: owner, related ADRs

Mark each section as **given** (the user said it), **found** (you read it in the code or a document; note where) or **missing**. A **found** section still needs the user's confirmation before it is written.

## 3. Ask questions until nothing is assumed

- Use AskUserQuestion. Ask at most 4 questions per call and run as many rounds as you need.
- Ask in this order: the problem and goal; scope and non-goals; the behavior of each scenario; error paths and edge cases; the interface.
- Go through the edge cases systematically and ask about each that applies: invalid input, unknown ids, conflicts and duplicates, missing permissions or membership, empty results, limits and paging, time zones and dates, concurrency.
- Offer concrete options drawn from your analysis and mark your recommendation, but treat nothing as decided until the user picks it.
- Present every **found** fact as a question ("The code does X today. Should the feature keep that?").
- Challenge weak points:
  - words that a test cannot check, such as "fast", "appropriate" or "user-friendly";
  - a requirement with no acceptance criterion, or a criterion with no requirement;
  - a contradiction with another spec or an ADR;
  - a requirement that describes implementation rather than behavior.
- Propose the feature folder name (`docs/features/<kebab-case-feature>/`) and the owner (suggest `git config user.name`), and get both confirmed.
- Stop only when every section is **given** or confirmed, and the user says there is nothing more to add.

## 4. Check alignment before writing

Report your findings to the user in a short list:

1. **Project fit:** what already exists in the code, what is new, and which existing behavior would change.
2. **Conflicts with other specs:** requirements of other features that this spec contradicts or overlaps.
3. **Conflicts with ADRs:** requirements that cannot be met without breaking an `accepted` or `proposed` ADR.
4. **ADR candidates:** questions that are really about *how* to build the feature and look like architectural decisions: a new dependency or infrastructure, a cross-cutting concern, or a choice that is hard to reverse. Do not resolve them in the spec. They go into the spec's Related section as `ADR candidate: …`, for the technical design to handle.
5. **Open questions:** behavior questions still unanswered. They go into the Open Questions section.

Then summarize the content you are going to write (requirements with IDs and acceptance criteria) and ask the user to confirm it. Do not continue without that confirmation.

## 5. Write the spec

- **Path:** `docs/features/<feature>/spec.md`, with the folder name the user confirmed.
- **Content:** keep the template's headings and order, replace every `{placeholder}`, and remove the template's HTML comments. Remove an optional section only if the user confirmed there is nothing to say. Set `date` to today (YYYY-MM-DD).
- **New spec:** `status: draft`. Number requirements R1, R2… and put the requirement ID in each acceptance criterion's heading.
- **Update:** change only what the user agreed to. Keep the existing status. Never renumber requirements: a new requirement gets the next free ID, and a dropped one stays in the table as `R<n> (retired: <reason>)`. If the spec has a technical design, or its status is `approved` or `implemented`, tell the user that the technical design and the code may now be out of date.
- **Front matter:** `adrs` lists the ADRs the feature depends on. Set `tech-design` only if `tech-design.md` exists; otherwise remove the line.
- Write only what the user confirmed. Do not invent stakeholders, numbers or limits.

## 6. Status

Ask the user whether the spec's status should change, for example from `draft` to `approved`. Rules:

- Leave the status unchanged unless the user explicitly says to change it.
- Do not offer `approved` while the Open Questions section has entries; tell the user what must be answered first.
- Never set `implemented` here. That happens after implementation.

## 7. Finish

Tell the user:

- the file's path and status;
- the number of requirements and acceptance criteria;
- the open questions and ADR candidates, if any;
- the next step: approve the spec, then run `/tech-design <feature>`;
- that nothing has been committed.
