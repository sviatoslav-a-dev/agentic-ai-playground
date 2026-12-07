---
name: tech-design
description: Write or update the technical design in docs/features/<feature>/tech-design.md from template/tech-design-template.md, for a feature that has a spec. The skill questions the user about every open design choice, checks the approach against the ADRs and the architecture, hands decisions that need an ADR back to the user, writes the technical design as a draft, and changes its status only with the user's explicit approval. It never commits and never changes source code.
argument-hint: <feature folder or name>
disable-model-invocation: true
---

# Write a technical design

The user's initial prompt is: $ARGUMENTS

If it is empty, list the folders in `docs/features/` and ask which feature to design before going on.

## Ground rules (apply in every phase)

- **Never assume. Ask.** You may read facts from the code and the documents, but every design choice that the spec, the ADRs, `CLAUDE.md` or the existing code do not dictate is the user's to make. Whatever you infer is a proposal: show it to the user and get it confirmed before it goes into the technical design. Never fill a gap with a default. If an answer is ambiguous, ask again.
- **Status.** A new technical design is created with `status: draft`. Change the status of the technical design, the spec or any other document only after the user explicitly approves that specific change in this conversation, asked as its own question. Approving the content is not approving a status change.
- **No git writes.** Never stage, commit, push, stash or create branches. The user commits.
- **No source changes.** This skill writes only `tech-design.md` and, with the user's agreement, the spec's `tech-design` front-matter field. It never changes code, project files or ADRs.
- **Write only in phase 6.** Do not create or change any file before then.
- **How, not what.** Refer to the spec's requirement IDs (R1, R2…) instead of restating requirements.

Follow these phases in order.

## 1. Gather context and check the gates (no questions to the user yet, except for the gates)

- Resolve the feature folder `docs/features/<feature>/`. Read `spec.md` in full.
- **Gates.** Stop and ask the user before going on if any of these holds:
  - There is no `spec.md`. Suggest running `/spec` first, and stop.
  - The spec's status is not `approved`. Ask whether to stop, or to design against the unapproved spec anyway. Do not change the spec's status.
  - The spec has entries under Open Questions. List them and ask whether to stop or go on.
  - `tech-design.md` already exists with status `implemented`. It is a record of finished work. Ask the user how to proceed, and do not overwrite it unless they say so.
  - `tech-design.md` already exists with another status. This is an **update**: read it in full.
- Read `template/tech-design-template.md`. It is the only source for the document's structure.
- Read `CLAUDE.md`, `docs/README.md`, and `docs/architecture/` if it exists.
- List `docs/adr/`. Read every ADR's front matter and title, and the full text of every ADR the spec lists and every ADR that touches the feature.
- Read the code the feature will touch: `Program.cs` and the service-collection extensions, the controllers, services, entities, configurations and mapping registers involved, and any similar feature to reuse as a pattern. Read the technical designs of related features.
- Read the spec's Related section for `ADR candidate: …` entries.

## 2. Draft the approach and find the open choices

Work out a candidate design, for yourself only:

- For each requirement in the spec, decide which layer and which component handles it.
- List the files to add or change, the key types and signatures, data and migration changes, the error mapping, the tests, and the order of tasks.

Then classify every choice as:

- **dictated:** it follows from the spec, an ADR, `CLAUDE.md` or a clear pattern in the code. Note the source.
- **open:** more than one reasonable option exists, or the source is unclear.

Check coverage: every requirement must map to at least one change and one test, and every acceptance criterion to an entry in the test plan.

## 3. Ask questions until nothing is assumed

- Use AskUserQuestion. Ask at most 4 questions per call and run as many rounds as you need.
- Ask about every **open** choice. Give two or three concrete options with their trade-offs and mark your recommendation.
- Show the **dictated** choices to the user as a list with their sources and ask them to confirm it. If the user disagrees, the choice becomes open.
- Ask about every requirement or acceptance criterion your draft does not cover.
- If the spec turns out to be incomplete or ambiguous, say so. Ask whether to stop and fix the spec with `/spec`, or to record the gap as a risk. Do not fill it with your own behavior.
- Stop only when every choice is dictated and confirmed, or decided by the user.

## 4. ADR check

Compare the approach with the `accepted` and `proposed` ADRs and with the architecture overview. Classify each significant choice, including the spec's ADR candidates:

- **follows ADR-NNNN:** link it in the front matter and the Related section.
- **contradicts ADR-NNNN:** it needs a new ADR that supersedes that one.
- **new architectural decision:** it needs a new ADR, because at least one of these holds: it is hard to reverse; it affects more than this feature; it chooses between real alternatives that someone would later ask "why?" about; it adds a dependency, a package or infrastructure; or it changes a rule in `CLAUDE.md` or the architecture overview.
- **local choice:** it belongs in the Risks and Alternatives section, not in an ADR.

Also check project fit against every Architecture and Conventions rule in `CLAUDE.md` that the design touches, and name each rule the design would break.

Show the classification to the user and ask them to confirm it. You must not decide alone that a choice does or does not need an ADR.

If at least one ADR is needed, give the user the decision question and the options you found, ready to pass to `/adr`, and ask how to go on:

- **Pause:** stop here. The user runs `/adr`, then `/tech-design <feature>` again to continue.
- **Avoid the decision:** change the design so that it no longer needs the ADR, and go back to phase 3.
- **Write a blocked draft:** write the technical design as `draft`, with a `Blocked on ADR: <question>` entry in Risks and Alternatives. It cannot be approved until the ADR exists.

## 5. Confirm the design

Summarize what you are going to write: the approach, the changes by layer, the key signatures, data and migrations, the error mapping, the test plan and the task list. Say whether you will also set `tech-design: tech-design.md` in the spec's front matter. Ask the user to confirm. Do not continue without that confirmation.

## 6. Write the technical design

- **Path:** `docs/features/<feature>/tech-design.md`.
- **Content:** keep the template's headings and order, replace every `{placeholder}`, and remove the template's HTML comments. Remove an optional section, or a layer under Changes by Layer, only if the user confirmed it is not touched; for a layer, write "unchanged" instead. Set `date` to today (YYYY-MM-DD).
- **New document:** `status: draft`. **Update:** keep the existing status, and change only what the user agreed to.
- **Signatures, not implementation.** Write the signatures other code depends on. No method bodies, no DI registration code.
- **Tasks:** ordered and small, so that each one builds and can be checked on its own. Each names the files it touches and the requirement IDs it covers. The last tasks are the build, the checks from the Confirmation sections of the related ADRs, and the documentation update.
- **Spec link:** if the user agreed, set `tech-design: tech-design.md` in the spec's front matter. Change nothing else in the spec.

## 7. Status

Ask the user whether the technical design's status should change, for example from `draft` to `approved`. Rules:

- Leave the status unchanged unless the user explicitly says to change it.
- Do not offer `approved` while it is blocked on an ADR, or while the spec is not `approved`; say what must happen first.
- Never set `implemented` here.

## 8. Finish

Tell the user:

- the file's path and status;
- the ADRs it follows, and any ADR still needed;
- the risks and spec gaps that were recorded;
- the next step: approve the technical design, then run `/clear` and `/implement <feature>` in a fresh session;
- that nothing has been committed.
