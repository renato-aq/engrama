# ADR-006: Expected failures as results

- **Status:** Accepted
- **Date:** 2026-12-03

## Context

Some failures are part of normal use: the assistant asks for a note that does not exist, sends an unknown note type, or picks a title that is already taken. [ADR-004](004-hexagonal-architecture-with-lightweight-cqrs.md) chose plain handlers without a mediator and left open how they report these cases.

The forces at play:

- **The reader of an error is an LLM.** A clear message lets the assistant correct the call and try again. A generic one ends the attempt or invites guessing.
- **MCP has two error channels.** A tool result marked with `isError` is meant for the model. A protocol error reports that the request itself failed, and clients may not show it to the model.
- **Several callers.** The MCP server, the worker and the evaluation CLI call the same handlers and present failures differently.
- **Real faults must stay visible.** A full disk or a bug should not look like a user mistake.

## Decision

1. **Handlers return a result.** It holds either the value or an expected failure. The type is small and lives in `Engrama.Core`, with no external library.
2. **An expected failure has a kind and a message.** There are three kinds to start with:

   | Kind | Example |
   |---|---|
   | `NotFound` | No note exists at the path, or the project does not exist |
   | `Invalid` | Unknown type, missing title, path outside the repository |
   | `Conflict` | A note already exists at the path, or it changed since it was read |

3. **Validation reports every problem at once,** so the assistant can fix the call in one attempt.
4. **Messages say what to do next.** For example: "A note already exists at `runbooks/rotating-mtls-certificates.md`. Read it, merge the new content into it and call `update_note`. If the subject is different, use a more specific title."
5. **Everything else is an exception.** Handlers do not catch exceptions to turn them into results.
6. **The MCP adapter translates both cases in one place.** An expected failure becomes a tool result with `isError` and the message. An exception is logged and becomes a tool result with `isError` and a generic message.
7. **Messages never contain** stack traces, absolute paths of the host or configuration values.

## Alternatives considered

### Exceptions for expected failures

- Idiomatic in .NET, with no extra type, and handlers return plain values.
- Rejected because the possible failures would be invisible in the handler's signature, and expected cases would mix with real faults in logs and traces.

### A result library (FluentResults, ErrorOr, OneOf)

- Ready-made, with helpers for composition.
- Rejected because the need is one small type, and the core has no external dependencies.

### Null or boolean returns

- The simplest option for a missing note.
- Rejected because it cannot explain why a call failed, which is what the assistant needs.

## Consequences

### Positive

- The assistant can recover from its own mistakes without the user's help.
- Failures are visible in signatures and easy to assert in tests.
- Error logs contain only real faults.

### Negative and risks

- **Callers can ignore a failure.** The type must make it hard to read the value without checking.
- **More code in each handler** than throwing an exception.
- **Messages become part of the tool design.** Changing one can change how assistants behave.

### Follow-up work

- Create the result type with the first handler that needs it.
- Test that each kind of failure reaches an MCP client as a tool result with `isError`.
