# ADR-003: Aspire for local orchestration

- **Status:** Accepted
- **Date:** 2026-12-03

## Context

[ADR-002](002-dotnet-postgresql-pgvector-local-embeddings.md) defines a system with four moving parts: the MCP server, the indexing worker, PostgreSQL with pgvector, and Ollama. All of them have to run together during development.

The forces at play:

- **Development loop.** Starting everything, with the right connection strings and startup order, should take one command. Debugging the .NET projects should not require rebuilding container images.
- **Visibility.** A search or an indexing job crosses several processes. Learning RAG means seeing where the time goes: embedding, keyword query, vector query, fusion.
- **Running without the SDK.** Someone who only wants to use Engrama should not need the .NET SDK.
- **Deployment target.** The roadmap goes from Docker Compose to Kubernetes with Helm. The development tooling must not dictate how the system is deployed.

## Decision

Aspire orchestrates the development environment. Docker Compose remains the way to run Engrama without the .NET SDK.

1. **The AppHost describes the development environment.** `Engrama.AppHost` starts the MCP server, the worker, PostgreSQL (using a pgvector image) and Ollama, and passes connection information to the .NET projects.
2. **Shared defaults live in one project.** `Engrama.ServiceDefaults` configures OpenTelemetry, health checks and HTTP resilience for the MCP server and the worker.
3. **Aspire stays at the edge.** The core and the adapters do not reference Aspire packages. The services read standard .NET configuration and export telemetry over OTLP, so they run the same way under Aspire, Docker Compose or Kubernetes.
4. **`docker-compose.yml` is a supported way to run.** It starts with PostgreSQL and Ollama in Phase 0 and gains the Engrama services when they have container images.
5. **Aspire is not the production deployment tool.** Kubernetes deployment uses the Helm chart planned for Phase 7.

## Alternatives considered

### Docker Compose only

- One file, widely known, and needed anyway for running without the SDK.
- Rejected as the development environment because the .NET projects either run in containers, which slows down the edit and debug loop, or run outside Compose with connection strings kept in sync by hand. It also provides no telemetry view without adding more containers.

### Docker Compose plus a local observability stack

Compose with an OpenTelemetry collector, Prometheus, Grafana and a trace store.

- Close to what Phase 7 will run.
- Rejected for now because it is a lot of configuration to maintain before there is anything to observe. The Aspire dashboard covers local needs from the first day.

### Local Kubernetes (kind or k3d, with Tilt or Skaffold)

- Development closely matches the final deployment target.
- Rejected because it brings Kubernetes complexity into every development session, long before Phase 7 needs it.

## Consequences

### Positive

- One command starts the whole system, with debugging available for the .NET projects.
- Logs, traces and metrics are available from the first day, and the instrumentation written now is reused in Phase 7.
- The environment is described in C#, next to the code that depends on it.
- Removing Aspire means deleting the AppHost. No application logic depends on it.

### Negative and risks

- **Two descriptions of the environment.** The AppHost and `docker-compose.yml` can drift apart in image versions, ports and settings.
- **Another dependency to keep current.** Aspire evolves quickly, and upgrades can require changes to the AppHost.
- **Community-maintained integration.** The Ollama integration comes from the Aspire Community Toolkit, not from the core project. If it falls behind, Ollama can be declared as a plain container.
- **No GPU for Ollama in containers on macOS.** Containers cannot use Apple's Metal, so embeddings run on the CPU. This is accepted: Ollama always runs in a container, and nothing has to be installed on the development machine beyond the .NET SDK and a container runtime. The embedding model is small, and indexing is asynchronous.
- **A container runtime is required** for PostgreSQL and Ollama.

### Follow-up work

- Create `Engrama.AppHost` and `Engrama.ServiceDefaults` (Phase 0).
- Pin the same PostgreSQL/pgvector and Ollama image versions in the AppHost and in `docker-compose.yml`.
- Evaluate generating the Compose file from the AppHost, to remove the duplication.
- Keep PostgreSQL data and downloaded models in persistent volumes between runs.
- Measure embedding time on the CPU when Phase 2 starts, for a single query and for a full reindex.
- Keep note content out of logs and trace attributes.
