---
name: adr
description: Write a new Architecture Decision Record in docs/adr from template/adr-template.md. Use when the user wants to record, propose or document an architectural or technical decision (an ADR), or when the user asks to supersede or replace an earlier decision. The skill questions the user until the decision is complete, checks it against the codebase and existing ADRs, then writes the file and marks any contradicted ADRs as superseded.
argument-hint: <decision or problem to record>
---

# Write an ADR

The user's initial prompt is: $ARGUMENTS

If it is empty, ask what decision they want to record before going on.

Follow these phases in order. Do not write any file before phase 5.

## 1. Gather context (no questions to the user yet)

- Read `template/adr-template.md`. It is the only source for the ADR's structure.
- List `docs/adr/`. For every existing ADR, read its front matter (`status`, `date`) and title. Read the full text of any ADR whose topic touches the new decision.
- Read `CLAUDE.md`, then the code the decision affects (for example `src/ChatApi/Program.cs`, the csproj, controllers or services). You need to know how the project works today, not only what the user says. This knowledge is for judging the decision and its fit; it does not go into the ADR as file lists or code (see "What belongs in the ADR" in phase 5).

## 2. Analyze the prompt and find the gaps

Map what the prompt already gives you onto the template sections:

- Context and Problem Statement
- Decision Drivers
- Considered Options (at least two real alternatives, including "do nothing" or "keep the current approach" when it applies)
- Decision Outcome and justification
- Consequences (good and bad)
- Confirmation (how compliance will be checked)
- Pros and Cons per option
- Front matter: decision-makers, consulted, informed

Mark each section as **given**, **inferable** (you can fill it from the code or common knowledge, and you will say so), or **missing**.

## 3. Ask questions to fill the blind spots

- Use AskUserQuestion. Ask at most 4 questions per call and run as many rounds as you need, but don't ask what you can find out from the code.
- Ask first about whatever would change the decision itself: the problem, constraints, options the user rejected and why, and the chosen option if it isn't clear yet.
- Where you can, offer concrete options drawn from your analysis (for example the two or three most likely alternatives) and mark your recommendation.
- Challenge weak points: an option with no stated downside, a driver that no option addresses, or a justification that doesn't follow from the drivers.
- For decision-makers, suggest `git config user.name` as the default, but confirm it.
- Stop when every section is **given** or **inferable** and the user agrees.

## 4. Check alignment before writing

Report your findings to the user in a short list:

1. **Project fit:** does the decision fit the current code and conventions in `CLAUDE.md` (target framework, DI setup in `Program.cs`, nullable-as-errors, and so on)? Name any code that would have to change. This list is for the user in this conversation, not for the ADR.
2. **Conflicts with existing ADRs:** for each ADR whose status is `accepted` or `proposed`, classify the relationship as:
   - **contradicts:** the new decision replaces it. It will be marked superseded.
   - **overlaps:** it partly conflicts. Ask the user whether to supersede it, narrow the new ADR, or record both.
   - **unrelated / compatible:** no action.
3. **Open risks:** anything still weak or untested.

If the decision does not fit the project, say so plainly and ask whether to adjust it, record it as `proposed`, or stop. Ask the user to confirm the list of ADRs to supersede, and the new ADR's status (default `proposed`, or `accepted` if the user says the decision is made). Do not continue without that confirmation.

## 5. Write the ADR

- **File name:** `docs/adr/NNNN-kebab-case-title.md`, where `NNNN` is the next 4-digit number after the highest existing one (start at `0001`). Use present-tense titles that name the problem and the solution, for example `0003-use-semantic-kernel-for-llm-calls.md`.
- **Content:** keep the template's headings and order. Replace every `{placeholder}`. Remove optional sections (marked `<!-- This is an optional element -->`) only if there is truly nothing to say, and remove the template's HTML comments. Set `date` to today (YYYY-MM-DD).
- **Inferred content:** where you filled a section from the code or by inference rather than from the user, keep it factual. Don't invent stakeholders, metrics or benchmarks.
- **Supersession links:** if the ADR supersedes others, add a line under "More Information" for each: `Supersedes [ADR-NNNN](NNNN-title.md).`

### What belongs in the ADR

An ADR records *what* was decided and *why*: the problem, the forces, the options, the choice and its consequences. It is read long after the code has changed, so it must stay true when files are renamed or refactored. Implementation detail goes stale quickly, buries the reasoning, and turns the ADR into a task list that nobody updates. Keep the document at the level of the decision.

- **Keep:** the problem and its constraints; the technologies, patterns or boundaries being chosen between (naming a library, protocol, host or layer is fine when it *is* the decision, e.g. "Microsoft.Extensions.AI" or "the server keeps no conversation state"); architectural rules that follow from the choice (e.g. "controllers do not depend on the model provider"); trade-offs and risks; follow-up decisions left open; links to related ADRs.
- **Leave out:** which files, classes, methods, packages or config keys to add or change; code snippets and DI registration calls; request/response bodies and DTO fields; step-by-step setup or migration instructions; shell commands. Don't add sections the template doesn't have, such as "Implementation outline", "Implementation plan" or "Code changes".
- **Confirmation** states *how* compliance is checked, at the decision level, e.g. "code review checks that only the business layer talks to the model host" or "an architecture test checks that the data layer has no ASP.NET Core dependency". Don't write test scripts, command lines or manual request steps there.
- **Test:** for each sentence, ask "would this still be true and useful after a refactoring that keeps the decision?" If not, it belongs in the code, a spec, or your phase 7 report, not in the ADR.

Do not propose CLAUDE.md edits in the ADR or in your report by default. Mention one only if it passes the three-part test in the Documentation section of `CLAUDE.md`, and then as a single line.

The user may still want the implementation notes. Give them in chat in phase 7 instead of the document.

## 6. Update superseded ADRs

For each ADR the user confirmed in phase 4:

- Set its front-matter `status` to `superseded by [ADR-NNNN](NNNN-new-title.md)`, using the new ADR's number and file name.
- Change nothing else in its body. ADRs are a historical record.

## 7. Finish

Tell the user the new file's path, its status and which ADRs were superseded. Then, in the chat (not in the ADR), outline the implementation the decision implies: the code changes from phase 4, which files and projects they touch, configuration and setup steps, and how to verify them. Don't make those code changes unless the user asks.
