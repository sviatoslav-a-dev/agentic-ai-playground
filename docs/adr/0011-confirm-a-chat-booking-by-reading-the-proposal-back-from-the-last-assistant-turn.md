---
status: accepted
date: 2026-12-08
decision-makers: Sviatoslav.A
consulted:
informed:
---

# Confirm a chat booking by reading the proposal back from the last assistant turn

## Context and Problem Statement

The [chat-book-class](../features/chat-book-class/spec.md) feature books a class in two messages. First, the model calls a proposal tool, and the server replies with a fixed sentence that names the class, date, time and room, plus a `BookClass` proposed action. Then the member replies "yes", the model calls a confirmation tool, and that tool books the session.

[ADR-0008](0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md) keeps every internal id out of chat responses, and it keeps `proposedAction` for display only, with no id and no token. [ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) and [ADR-0010](0010-keep-the-client-sent-chat-history-when-chat-tools-change-data.md) keep the server stateless: the client sends the conversation back with every message and may alter it. The request contract stays unchanged. So when the "yes" arrives, the server has no record of what it proposed. All that remains is the text of its earlier reply, in a history the client controls.

Both ADR-0008 and ADR-0010 left the same question open. How does a typed confirmation find the proposed class session again, with no id, no token and no server state, so that it books exactly what the member was shown?

## Decision Drivers

* Book what was shown: a confirmation must book the session in the proposal the member just read, not a session that the model rebuilds from the conversation.
* Protect against model mistakes: a small local model can copy class names, days and times wrongly. The confirmation guards against the model, not against the member (ADR-0010).
* No id, token or server state: nothing in a response, and nothing the server stores, identifies the proposal (ADR-0008, ADR-0010).
* One confirmation path: a typed "yes" and a UI Yes button, which sends the same text, confirm in the same way (ADR-0008).
* An unchanged contract: no new request or response fields, so requests can still be replayed by hand from the `.http` files.
* Nothing machine-readable shown to the member: the reply stays a plain sentence.
* No more than REST: whatever the history says, the confirmation books only a real session, only for the caller and only under the booking rules ([ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md), ADR-0010).

## Considered Options

* Parse the server's proposal sentence from the last assistant turn, and find the session again by class, date, time and room
* The model passes class, day and time as arguments to the confirmation tool
* The model passes class, day and time, and the server checks them against the last proposal
* A machine-readable marker appended to the proposal text
* The client sends the proposed action's parameters back in the request
* An opaque confirmation token, or a pending action stored on the server

## Decision Outcome

Chosen option: "Parse the server's proposal sentence from the last assistant turn, and find the session again by class, date, time and room". It is the only option that books exactly what the member was shown, with no id, token, server state or contract change, and without the model copying any detail. The model decides only *whether* the member confirmed. The server decides *what* is booked, from text that the server wrote itself.

The decision has these parts:

* **The confirmation tool takes no arguments.** It has no class, day or time for the model to fill in or get wrong, and no member id (ADR-0007, ADR-0009).
* **Only the last history turn counts, and only an assistant turn.** The tool reads that turn from the client-sent history directly, not through the model. A proposal expires as soon as any other turn follows it.
* **One proposal, read strictly.** The turn must hold exactly one line in the exact proposal form the server writes. Anything else, including a missing history, means there is nothing to confirm. Parsing is exact, not fuzzy: a line the server did not write in that form is not a proposal.
* **One definition writes and reads the sentence.** The proposal sentence is now a format that two server turns share, so the code that writes it and the code that reads it are one definition and cannot drift apart. A later change of wording must still read the old wording, or proposals that are open when the change ships can no longer be confirmed.
* **Find the session again in current data.** The session is looked up by class, date, time and room (or no room). The year-less date is read as the nearest date with that day and month, and its weekday must match. With no match, the session is no longer available. With more than one match, the tool books nothing, because twin sessions cannot be told apart without an id.
* **A request, not a fact.** The parsed sentence is treated as a request from the caller (ADR-0010), not as proof that the server made the proposal. Every booking rule is checked again when the tool runs, the booking is only ever for the authenticated caller, and the booking goes through the same BusinessLogic service as the REST endpoint.

This settles the follow-up "how a typed confirmation finds the proposed class session again", left open by ADR-0008 and ADR-0010. It supersedes no ADR.

### Consequences

* Good, because a confirmation books exactly the session in the proposal the member read, and the model cannot change it by copying a detail wrongly.
* Good, because nothing changes in the contract, nothing is stored on the server and no id appears anywhere, so conversations can still be replayed by hand from request files.
* Good, because a typed "yes" and a UI button take the same path, and the reply stays a plain sentence with no marker.
* Good, because a stale proposal cannot book a cancelled, moved, started or full session, or one the member has already booked, since the session is found again and every rule runs again.
* Good, because a forged or model-written proposal line can only book a real session for the caller, under the booking rules, which the caller can already do through REST (ADR-0010).
* Bad, because the client must send the reply text back unchanged. A client that reformats it, translates it or keeps only the `proposedAction` summary can never confirm.
* Bad, because the proposal wording is now a format that the server parses. Rewording, translating or localizing the times of the sentence breaks confirmation unless the old form is still read, and only review and manual tests catch that until a test project exists.
* Bad, because if the model calls the confirmation tool when the member did not agree, for example on "yes, but at 19:00", the proposed session is booked. This is accepted: a mistaken confirmation can book only the session the member was just shown, under every rule, and the member can cancel it through REST. A mistake under the model-arguments options could book a session the member was never shown.
* Bad, because two sessions that share class, start and room cannot be told apart, so neither can be booked through the chat.
* Bad, because the date has no year and is read as the nearest such date. That is correct for proposals of the next seven days, but it ties confirmation to the short booking horizon.
* Neutral, because a line that the model writes in the exact proposal form, without calling the proposal tool, can also be confirmed. It is bounded in the same way as a forged proposal.

### Confirmation

* Code review checks the following:
  * The confirmation tool has no arguments, and it takes the member only from the request context.
  * It reads only the last history turn, only when that turn is an assistant turn, and it requires exactly one proposal line in the exact form.
  * One definition writes and reads the proposal sentence.
  * The session is found again in current data, and the booking goes through the same BusinessLogic booking service and rules as the REST endpoint.
* The feature spec's acceptance criteria check the behaviour with a scripted model: confirm and book, nothing to confirm, a wrong weekday, a session gone at confirmation, twin sessions, rules checked again, and a forged proposal that books only for the caller.
* Once a test project exists, add a round-trip test: every proposal the server writes must be read back as the same class, date, time and room. Also add tests for the rejected forms, and run them after any change to the sentence.

## Pros and Cons of the Options

### Parse the server's proposal sentence from the last assistant turn, and find the session again by class, date, time and room

* Good, because the details come from the server's own sentence, so the model copies nothing.
* Good, because it needs no id, token, stored state, contract change or marker.
* Good, because the confirmation expires on its own once another turn follows the proposal.
* Bad, because the wording of the sentence becomes a parsed format that can break.
* Bad, because the client must send the reply back word for word.
* Bad, because twin sessions cannot be told apart.

### The model passes class, day and time as arguments to the confirmation tool

* Good, because there is no text to parse, and the tool has the same arguments as the proposal tool.
* Bad, because nothing ties the arguments to the proposal, so a "yes" can book something that was never proposed.
* Bad, because a small model may copy the class, day or time wrongly, and the confirmation exists to catch exactly that kind of mistake.

### The model passes class, day and time, and the server checks them against the last proposal

* Good, because a booking needs both the model's arguments and a matching proposal.
* Bad, because the server still has to parse the proposal to check the arguments, so it has every cost of the chosen option.
* Bad, because it adds a new way to fail: a correct proposal that cannot be confirmed because the model copied an argument wrongly.

### A machine-readable marker appended to the proposal text

* Good, because a marker is easier to parse than a sentence, and it can survive rewording.
* Bad, because the client still has to return it, so it is no more trustworthy than the sentence.
* Bad, because the member sees it in the reply, which the reply should not show.

### The client sends the proposed action's parameters back in the request

* Good, because the confirmation gets structured data, with no parsing.
* Bad, because it changes the request contract, which the spec rules out.
* Bad, because a typed "yes" from a text client would carry no parameters, so the two confirmation paths would differ.

### An opaque confirmation token, or a pending action stored on the server

* Good, because a confirmation books exactly what the server proposed, and the server can prove that it made the proposal.
* Bad, because a pending action is server state, with storage and expiry, which ADR-0010 rejected for now.
* Bad, because a token has to be copied back by anyone typing requests by hand, which ADR-0008 rejected for now.

## More Information

* Settles the follow-up decision left open by [ADR-0008](0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md) and [ADR-0010](0010-keep-the-client-sent-chat-history-when-chat-tools-change-data.md). Neither is superseded.
* Builds on [ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md), [ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md), [ADR-0007](0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md) and [ADR-0009](0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md).
* Revisit this decision if:
  * the gym time-zone feature makes the sentence's date and time local, so that reading them back must convert them and the nearest-date rule must hold across daylight-saving changes;
  * replies are translated or localized, or the model is allowed to rewrite tool sentences;
  * a real UI ships and needs exact confirmations, which may justify the confirmation token that ADR-0008 left open;
  * twin sessions or mistaken confirmations turn up in practice.
* Source: the [chat-book-class spec](../features/chat-book-class/spec.md), requirements R7 to R12 and its business rules.
