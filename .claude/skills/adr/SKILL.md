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
- Read `CLAUDE.md`, then the code the decision affects (for example `src/ChatApi/Program.cs`, the csproj, controllers or services). You need to know how the project works today, not only what the user says.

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

1. **Project fit:** does the decision fit the current code and conventions in `CLAUDE.md` (target framework, DI setup in `Program.cs`, nullable-as-errors, and so on)? Name any code that would have to change.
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

## 6. Update superseded ADRs

For each ADR the user confirmed in phase 4:

- Set its front-matter `status` to `superseded by [ADR-NNNN](NNNN-new-title.md)`, using the new ADR's number and file name.
- Change nothing else in its body. ADRs are a historical record.

## 7. Finish

Tell the user the new file's path, its status, which ADRs were superseded, and any code changes from phase 4 that the decision implies. Don't make those code changes unless the user asks.
