# ADR-004: Hexagonal architecture with lightweight CQRS

- **Status:** Accepted
- **Date:** 2026-12-03

## Context

The code needs a structure before the first feature is written.

The forces at play:

- **Several external systems.** Git, PostgreSQL and Ollama are slow, can fail, and need infrastructure to run. Some will be swapped or compared, such as embedding providers now and rerankers in Phase 4.
- **Several entry points.** The same use cases are called by the MCP server, the indexing worker and, from Phase 5, an evaluation CLI. The evaluation is only meaningful if it runs exactly the search that MCP clients use.
- **Reads and writes already differ.** [ADR-001](001-markdown-in-git-as-source-of-truth.md) sends writes to Git and serves searches from a derived index.
- **Small domain, complex algorithms.** The domain has few entities and rules: notes, front matter and chunks. The complexity is in chunking, fusion and ranking, which are mostly pure logic.
- **Small team.** Every abstraction has to pay for itself.

## Decision

### Hexagonal architecture with a single core project

```text
src/
  Engrama.Core/             domain, use cases and ports
    Notes/  Indexing/  Search/
  Engrama.Infrastructure/   driven adapters: Git, PostgreSQL, Ollama
  Engrama.Mcp/              driving adapter: MCP tools over HTTP
  Engrama.Worker/           driving adapter: indexing jobs
  Engrama.AppHost/          Aspire orchestration (ADR-003)
  Engrama.ServiceDefaults/  telemetry, health checks, resilience (ADR-003)
tests/
```

1. **Dependencies point to the core.** `Engrama.Core` references no other project and no Git, database, Ollama, MCP or ASP.NET Core package. A library that only computes, in process and without I/O, is allowed when writing the same logic by hand would be worse. The only one so far is YamlDotNet, which reads and writes the front matter. Each one is listed in the architecture test.
2. **Domain and use cases share one project.** The boundary that matters is between inside and outside. The core is organized by feature (`Notes`, `Indexing`, `Search`), not by technical layer.
3. **Driving adapters are thin.** MCP tools and worker jobs translate input, call a handler and translate the result. `Engrama.Mcp` and `Engrama.Worker` are also the composition roots, and only their startup code references `Engrama.Infrastructure`.

### Ports only at external boundaries

An interface is created in one of two cases:

- **The code crosses the process boundary.** This is a port, such as the note repository (Git), the chunk index (PostgreSQL), the job queue (PostgreSQL) and embedding generation (Ollama).
- **There is more than one real implementation.** This is a strategy inside the core. Chunking is the likely first case, when Phase 5 compares approaches.

Everything else is a concrete class or a pure function called directly. Reciprocal Rank Fusion, front matter validation and the handlers themselves have no interface.

### Lightweight CQRS

1. **One handler per use case**, such as `SaveNoteHandler` or `SearchNotesHandler`. Each is a plain class, injected directly, with no mediator library.
2. **Commands write to Git** and enqueue indexing work.
3. **Queries do not change state.** `search_notes` reads the index. `read_note` reads the Git repository, so a note can be read immediately after it is saved.
   - **Until the index exists (Phase 1),** `list_notes` and `search_notes` read the Markdown files through the note repository port. With few notes this is fast enough, and the tools can be used before any indexing is built.
   - **From Phase 2,** `search_notes` reads the index. `list_notes` keeps reading the repository, so a new note is listed immediately, unless measurements show that it is too slow.
4. **No event sourcing and no second database.** Git already keeps the history, and the index is already the read model.

## Alternatives considered

### Separate `Domain` and `Application` projects

The layout common in Onion and Clean Architecture.

- The compiler prevents the domain from depending on use cases.
- Rejected because the domain is too small to justify the extra project. Hexagonal architecture does not require it, and splitting later is a mechanical refactoring.

### Interfaces for every class

- Uniform, and every dependency can be mocked.
- Rejected because it adds files and registrations without adding flexibility. Mocking pure logic also makes tests weaker: a search test should exercise the real fusion algorithm.

### A mediator library (MediatR)

- Familiar, with pipeline behaviors for validation and logging.
- Rejected because it adds indirection between a tool and its handler for a small number of use cases. Current versions are also dual-licensed (RPL-1.5 or commercial), an unnecessary constraint for an MIT project.

### Vertical slices without ports

Each feature talks directly to Git, PostgreSQL and Ollama.

- The least code to start with.
- Rejected because handlers could only be tested with the infrastructure running, and comparing providers would mean changing use cases. The core still borrows the organization by feature.

## Consequences

### Positive

- Use cases are tested with in-memory fakes, without containers.
- MCP clients, the worker and the evaluation CLI run the same code.
- Replacing an embedding provider or adding a reranker does not change the use cases that depend on the port.
- Going from an MCP tool to its logic is a direct method call, easy to navigate and debug.

### Negative and risks

- **Boundaries inside the core are not enforced by the compiler.** Nothing stops an entity from depending on a handler. This relies on architecture tests and review.
- **Eventual consistency is visible.** A note that was just saved can be read but may not appear in search results yet. Tool responses should make this clear to the assistant.
- **Commit and enqueue are not atomic.** A failure between the Git commit and the enqueue leaves a note unindexed. The worker therefore compares the last indexed commit with `HEAD` periodically, in addition to the startup and on-demand reconciliation described in ADR-001. The queue only makes indexing prompt. Git is what guarantees that no change is missed, including edits made outside Engrama.
- **Cross-cutting concerns have no pipeline.** Without a mediator, validation, logging and tracing need an explicit approach.
- **Fakes can hide adapter problems.** Adapters need integration tests against a real Git repository, PostgreSQL and Ollama.

### Follow-up work

- Create the solution with this structure (Phase 0).
- Add architecture tests to CI: the core has no infrastructure dependencies, and entities do not depend on handlers.
- Implement the periodic reconciliation in the worker, with a configurable interval (Phase 2).
- Set up integration tests for the adapters.
