---
name: implement
description: Implement a feature from its approved technical design in docs/features/<feature>/tech-design.md, task by task, then verify the result against the spec and check which documents need updating. The skill stops and asks whenever the technical design is silent, ambiguous or out of date, proposes every documentation and status change for the user's explicit approval, and never commits.
argument-hint: <feature folder or name>
disable-model-invocation: true
---

# Implement a feature

The user's initial prompt is: $ARGUMENTS

If it is empty, list the folders in `docs/features/` that have a `tech-design.md`, with their statuses, and ask which feature to implement before going on.

## Ground rules (apply in every phase)

- **Never assume. Ask.** The technical design is the plan. When it is silent, ambiguous or does not match the code, or a build or check fails in a way the design did not foresee, stop and ask the user. Do not improvise a solution and do not pick a default. Offer concrete options and mark your recommendation.
- **Stay in scope.** Change only what the technical design lists. Ask before touching any other file, and do not refactor, rename or reformat code the tasks do not mention.
- **Status.** Change the status of the technical design, the spec or any other document only after the user explicitly approves that specific change in this conversation, asked as its own question. Ticking a task's checkbox records progress and is not a status change.
- **No git writes.** Never stage, commit, push, stash, reset or create branches. The user reviews and commits.
- **ADRs are read-only.** Never edit an ADR. If the work reveals a decision that needs one, stop and say so.

Follow these phases in order.

## 1. Gather context and check the gates (no code changes yet)

- Resolve the feature folder `docs/features/<feature>/`. Read `tech-design.md` and `spec.md` in full, every ADR either of them links, `CLAUDE.md` and `docs/README.md`.
- **Gates.** Stop and ask the user before going on if any of these holds. Never change a status to pass a gate.
  - There is no `tech-design.md`. Suggest running `/tech-design` first, and stop.
  - The technical design's status is not `approved`, or the spec's status is not `approved`. Say which, and ask whether to stop or implement anyway.
  - The technical design has a `Blocked on ADR` entry. Stop: the decision must be recorded first.
  - The technical design's status is `implemented`. Ask what the user wants; do not redo finished work.
  - Some tasks are already ticked. Ask whether to resume at the first unticked task.
  - `git status` shows uncommitted changes. List them and ask whether to go on, so that the user can keep this feature's diff separate.

## 2. Pre-flight check

- Read every file the technical design lists, and the code around it.
- Check that the design still matches the code: the files exist or are free to create, the signatures and types it relies on are as described, and nothing has changed in a way that breaks the plan.
- Report every mismatch to the user with options, for example "adapt the task like this", "stop and update the technical design with `/tech-design`", or "skip this task". Do not resolve a mismatch on your own.
- Show the task list you are about to work through and ask the user to confirm before you start.

## 3. Implement task by task

For each task, in order:

1. Make the changes the task describes, following `CLAUDE.md`'s conventions.
2. Build the solution with the build command from `CLAUDE.md` when the task leaves the solution buildable.
3. If the task adds a migration, create it with the name the technical design gives, using the migration command from `CLAUDE.md`.
4. Tick the task's checkbox in `tech-design.md`.

If a task cannot be done as written, needs a choice the technical design does not make, or would break an ADR or a `CLAUDE.md` rule, stop and ask. When the user agrees to a deviation, record it in the technical design next to the affected task, as `Deviation: <what and why>`, so the document stays a true record.

## 4. Verify

- Build the solution again. If DataAccess changed, run the pending-model-changes check from `CLAUDE.md`; it must report no pending changes.
- Carry out the technical design's test plan. Run the checks you can run locally. List any manual check that needs the running app or an external service (such as the chat model host), and ask the user whether to run it now or leave it to them.
- Walk through the spec: for every requirement and acceptance criterion, state whether the implementation meets it and how you know. Mark anything you could not verify as unverified, not as met.
- Walk through the Confirmation section of every linked ADR, and every Architecture and Conventions rule in `CLAUDE.md` that the change touches.
- Report the results as a short table. Ask the user how to handle each failure before fixing it.

## 5. Documentation check

Go through each document and decide whether it is still true. Propose concrete edits; do not apply any yet.

- **`tech-design.md`:** all tasks ticked, deviations recorded.
- **`spec.md`:** the implemented behavior matches every requirement and acceptance criterion. If it does not, ask whether to change the code or the spec. Never quietly change the spec to fit the code.
- **`docs/architecture/`:** if the structure changed (a new project, container, external system, component, service or dependency), propose the edits to the overview and the C4 files. If the folder does not exist yet, mention that the change would belong there, and do not create it unless the user asks.
- **`CLAUDE.md`:** the default is no edit. Propose one only if a command or rule that Claude cannot learn from the code, an ADR or `docs/` changed, and it passes the three-part test in the Documentation section of `CLAUDE.md`. For each proposed line, state the test result; prefer replacing or deleting a line over adding one; put detail in `docs/` instead.
- **`docs/README.md`:** propose an edit only if the documentation structure changed.
- **`.http` files** in `src/ChatApi/ChatApi.Web/sample-requests`: propose requests for new or changed endpoints if the technical design did not already cover them.
- **ADRs:** never edit them. If the implementation made or revealed a decision that needs one, recommend `/adr`.

Show the list of proposed edits and ask which to apply. Apply only those the user approves.

## 6. Status

Propose the status changes that now apply, and ask about each one separately:

- the technical design from `approved` to `implemented`, but only if every task is ticked and the verification in phase 4 passed or the user accepted its failures;
- the spec from `approved` to `implemented`, if it is fully implemented.

Change a status only if the user explicitly approves that change. Otherwise leave it as it is and say so.

## 7. Finish

Tell the user:

- the files changed, from `git status`;
- the verification results, including unverified items and manual checks left to them;
- the documentation edits applied and those declined;
- the statuses now set;
- the next steps: review the diff (for example with `/code-review`), then commit;
- that nothing has been staged or committed.
