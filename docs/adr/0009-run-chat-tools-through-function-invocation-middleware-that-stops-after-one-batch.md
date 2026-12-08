---
status: accepted
date: 2026-12-08
decision-makers: Sviatoslav.A
consulted:
informed:
---

# Run chat tools through function-invocation middleware that stops after one batch of calls

## Context and Problem Statement

The [chat-list-my-bookings](../features/chat-list-my-bookings/spec.md) feature is the first one in which the chat model calls a tool. The model chooses `list_my_bookings`, the server reads the caller's bookings through `IBookingService`, and the result goes straight to the client as a data block with a short sentence written by the server ([ADR-0008](0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md)). The tool result never goes back to the model: the spec requires exactly one model call per message (R7). When one model response holds several tool calls, every call must run, in call order, and each must add its own block (R6).

[ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) chose Microsoft.Extensions.AI and set aside its `UseFunctionInvocation()` middleware for this step, but deferred the choice of Microsoft Agent Framework to it. It also stated that `ChatService` depends only on `IChatClient`, which leaves the tools no way to reach the booking service. [ADR-0007](0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md) passes the caller to `ChatService` in a `ChatRequestContext` and forbids the member id in anything sent to the model (R11).

The standard function-invocation loop sends every tool result back to the model for a final answer, which is a second model call. A spike on 2026-12-07 ([brainstorm findings](../features/[brainstorm]-chat-gym-actions/brainstorm.md#findings-from-the-spike)) showed that ending the loop from inside a tool silently drops the later calls of the same response, and that ending it after the last call of the batch runs every call with one model call. The middleware also sends tool errors back to the model by default, while the spec requires an unexpected tool failure to become a 503 (R9).

How should the chat let the model call tools, so that every call in one model response runs in order with exactly one model call per message, and how do the tools reach the BusinessLogic services for the caller without the member id reaching the model?

## Decision Drivers

* Every call runs (R6): all tool calls of one model response run in call order, and none is dropped, even when two are identical.
* One model call per message (R7): tool results go to the client, never back to the model, which keeps tokens and latency low (ADR-0008).
* The member id never reaches the model (R11, ADR-0007): no tool argument or schema contains it, and the caller travels beside the conversation.
* Same rules as the REST endpoints: tools call the BusinessLogic services in-process and pass the member id as a parameter ([ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md)).
* Safe data access: the scoped `GymDbContext` is not thread-safe, so tool calls of one request must not run at the same time.
* Failures stay visible (R9): an unexpected tool error is reported to the member as a failure, not hidden, not handed to the model, and not confused with an unavailable model.
* Learning value: use the mainstream Microsoft.Extensions.AI mechanism for tools, as ADR-0005 planned, so that what is learned carries over.
* Fit the layers: provider types stay in the `IChatClient` registration, and BusinessLogic keeps its own result types ([ADR-0002](0002-split-chatapi-into-web-business-logic-and-data-access-projects.md)).
* Few tokens and fast replies: the spike measured that turning the model's thinking off cuts output tokens about 5–10× and answers 4–10× faster with `qwen3:8b`.
* Small change: no new project, no schema change, and the server stays stateless.

## Considered Options

Who runs the tool calls:

* Function-invocation middleware in the `IChatClient` pipeline, with an invoker that ends the loop after the last call of the batch
* The standard function-invocation loop, with tool results sent back to the model for a final answer
* No invocation middleware: `ChatService` reads the tool calls from the one model response and runs them itself
* Microsoft Agent Framework

How the tools reach the services:

* A scoped BusinessLogic tool set that `ChatService` depends on, bound to the request's `ChatRequestContext`
* A new orchestrator service that wraps `ChatService` and owns the tools

Where thinking is turned off:

* A default in the `IChatClient` registration
* On each call in `ChatService`

## Decision Outcome

Chosen options: "Function-invocation middleware with an invoker that ends the loop after the last call of the batch", "A scoped BusinessLogic tool set that `ChatService` depends on" and "A default in the `IChatClient` registration".

* **Middleware with a batch-aware invoker** is the mainstream Microsoft.Extensions.AI mechanism that ADR-0005 planned for, and the spike showed that it meets R6 and R7 together: every call of the response runs, and the loop ends before the second model call. It keeps argument binding, tool dispatch and the tool messages in the library instead of in hand-written code.
* **A scoped tool set** is the smallest way to give the tools the caller and the services. The caller stays outside the conversation, and no extra service layer is needed.
* **The registration default** puts a host- and model-specific setting where ADR-0005 put every other provider concern, so `ChatService` stays host-agnostic.

The decision has these parts:

* **One batch, then stop.** The function-invocation middleware is added to the singleton `IChatClient` pipeline in its registration. Its invoker ends the loop after the last call of the model's batch, so each message makes exactly one model call. A tool never ends the loop itself, because that drops the later calls of the same response.
* **In order, one at a time.** The calls of a batch run one after another in call order and never concurrently, because they share the request's scoped database context.
* **Results go to the client, not the model.** `ChatService` builds the blocks and the reply sentences from the tool results, in call order, beside the model's response. It never builds them by parsing model text, and it drops any text the model wrote beside its tool calls. Tool results are never sent back to the model.
* **Tools per request.** The tools are built for each request from a scoped BusinessLogic tool set, bound to that request's `ChatRequestContext`, and passed with the call. The singleton client holds no tools and no caller. The tools call BusinessLogic services, not repositories, and pass the member id as a parameter. No tool argument or schema contains the member id.
* **Unexpected tool errors end the turn.** An unexpected tool error is never sent to the model. It stops the batch, no later call of the batch runs, and the model is not called again. `ChatService` returns it as a tool-failure outcome of its own, separate from the model being unavailable, and Web maps it to the R9 503 with no id and no exception text. Expected results of later tools, such as "no session matches", are tool results, not errors.
* **Thinking off by default.** The model's reasoning effort is set to none as a default of the client registration, so every call gets it and `ChatService` does not carry a host-specific setting.
* **No Agent Framework yet.** Its agents and sessions bring nothing to a stateless server that makes one model call per message, and its tool loop is the same middleware with the same need to stop after one batch.

This ADR replaces one point of ADR-0005: "`ChatService` depends only on `IChatClient`". `ChatService` now reaches the model only through `IChatClient` and the gym data only through the tool set, and it still uses no provider types. The rest of ADR-0005 stays in force, and this ADR settles its deferred Agent Framework question for now.

### Consequences

* Good, because every call of one model response runs and adds its own block, and the model is called exactly once per message, so a request costs one model pass whether or not a tool runs.
* Good, because the tools use the standard Microsoft.Extensions.AI tool mechanism, which carries over to other projects and to Agent Framework, which builds on it.
* Good, because neither the model nor a forged history can choose another member: the caller is bound into the tools and never appears in a schema or a message.
* Good, because tools and REST endpoints use the same services, so the same booking rules apply to both.
* Good, because a tool failure is reported as its own failure, and no exception text reaches the model or the member.
* Good, because thinking is off on every call: replies are faster and cheaper, and the spike found the answers more consistent.
* Bad, because the decision uses a loop and then makes it stop after one turn. Running every call with one model call depends on how the middleware's invoker reports the batch, which only a throwaway spike has checked so far. A library upgrade could change it without a compile error.
* Bad, because a wrong setting fails silently: a tool that ends the loop itself drops calls, and concurrent invocation would share the database context across threads. Only review and tests catch these.
* Bad, because a tool exception comes out of the model call, so `ChatService` has to tell a tool failure apart from an unavailable model with care.
* Bad, because `ChatService` gains a second dependency, so a test of it needs a fake chat client and a tool set.
* Bad, because the model's own text beside a tool call is always dropped, even when it would have been useful.
* Bad, because the thinking default applies to every call and every host. Harder questions may get weaker answers, and some hosts behind the OpenAI-compatible endpoint, such as some Gemini models, may not accept a reasoning effort of none.
* Neutral, because a later tool that needs a second model pass, for example to explain its result, would need this decision revisited.

### Confirmation

* Code review checks the following:
  * The function-invocation middleware and the reasoning default are configured only in the `IChatClient` registration, and `ChatService` uses no provider types.
  * No tool ends the loop itself, and concurrent invocation stays off.
  * The tools are built per request from the scoped tool set. They call BusinessLogic services, not repositories or `GymDbContext`, and no tool argument or schema contains the member id.
  * Blocks and sentences are built from tool results, never from model text, and tool results are not sent back to the model.
  * A tool error is not sent to the model and maps to the tool-failure outcome, not to "model unavailable".
* The feature spec's acceptance criteria for R6, R7, R9 and R11 check the behaviour with a scripted model: two calls in one response, a model that counts its calls, a failing tool, and the model request logged at `Trace` level.
* Once a test project exists, add `ChatService` tests with a scripted chat client for two calls in one response, identical calls, one model call per message and a failing tool. Run them after every Microsoft.Extensions.AI upgrade.

## Pros and Cons of the Options

### Function-invocation middleware in the `IChatClient` pipeline, with an invoker that ends the loop after the last call of the batch

* Good, because it is the mechanism ADR-0005 planned for and the one most .NET guides use.
* Good, because the library binds the arguments, dispatches the calls and records the tool messages.
* Good, because the spike showed that it runs every call of a batch with one model call.
* Bad, because the loop is configured never to loop, which depends on details of the invoker that can change between library versions.
* Bad, because tool errors go back to the model by default, so failure handling must be configured, and a tool error has to be told apart from a model error.

### The standard function-invocation loop, with tool results sent back to the model for a final answer

* Good, because it needs no custom invoker and is how the middleware works out of the box.
* Good, because the model can write a natural reply about the results.
* Bad, because every tool call costs a second model call, which breaks R7, and the lists go back to the model, which ADR-0008 exists to avoid.
* Bad, because the reply text then comes from the model, not from the server's sentence templates.

### No invocation middleware: `ChatService` reads the tool calls from the one model response and runs them itself

* Good, because exactly one model call follows from the code, with no loop to stop.
* Good, because a tool failure never passes through the model call, so it is easy to tell apart from an unavailable model.
* Good, because it can still build the tool schemas and bind the arguments with `AIFunctionFactory`.
* Bad, because the dispatch of calls, unknown tool names and argument errors become application code.
* Bad, because it teaches less of the standard tool mechanism, which the playground exists to learn.

### Microsoft Agent Framework

* Good, because it is Microsoft's framework for agents, sessions and workflows, and it wraps the same `IChatClient`.
* Bad, because its tool loop is the same function-invocation middleware, so it needs the same stop after one batch.
* Bad, because its agents and sessions add a package and concepts that a stateless server with one model call per message does not use.

### A scoped BusinessLogic tool set that `ChatService` depends on, bound to the request's `ChatRequestContext`

* Good, because the caller is bound into the tools for one request and never enters the conversation.
* Good, because the tools reach the services through dependency injection, in the same scope as the rest of the request.
* Neutral, because it replaces ADR-0005's rule that `ChatService` depends only on `IChatClient`.
* Bad, because `ChatService` gains a dependency, and the tool set grows with every chat feature.

### A new orchestrator service that wraps `ChatService` and owns the tools

* Good, because `ChatService` keeps ADR-0005's rule and stays a pure model call.
* Bad, because it adds a service layer and a second chat contract for one feature, and the controller has to call the orchestrator instead.
* Bad, because the orchestrator still has to pass the tools into the model call, so `ChatService` changes anyway.

### A default in the `IChatClient` registration

* Good, because the setting belongs to the host and model, and the registration is the one place that knows them.
* Good, because every call gets it, including calls from later features.
* Bad, because it applies to every host, and a host that rejects it fails every call until the setting changes.

### On each call in `ChatService`

* Good, because the setting is visible beside the tools in each call.
* Bad, because `ChatService` then carries a host- and model-specific setting, which ADR-0005 keeps in the registration.

## More Information

* Amends [ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md): it replaces only the rule that `ChatService` depends only on `IChatClient`, and settles the deferred Agent Framework question for now. ADR-0005 is not superseded, and its status is unchanged.
* Builds on [ADR-0002](0002-split-chatapi-into-web-business-logic-and-data-access-projects.md), [ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md), [ADR-0006](0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md), [ADR-0007](0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md) and [ADR-0008](0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md). None is superseded.
* Follow-up decisions this ADR leaves open:
  * A tool that needs a second model pass, if one is ever needed.
  * Microsoft Agent Framework, if the server ever keeps sessions or runs multi-step agent loops.
  * Whether client-sent history is still acceptable once tools change data (left open by ADR-0005), decided with the booking feature.
* Revisit this decision if a Microsoft.Extensions.AI upgrade changes how the invoker reports a batch or ends the loop, if a host used through the endpoint setting rejects a reasoning effort of none, or if the tool set grows large enough to need its own structure.
* Sources: the [chat-list-my-bookings spec](../features/chat-list-my-bookings/spec.md) (R6, R7, R9, R11) and the spike findings in the [chat gym actions brainstorm](../features/[brainstorm]-chat-gym-actions/brainstorm.md#findings-from-the-spike), run with Microsoft.Extensions.AI 11.0.1 and `qwen3:8b` on 2026-12-07.
