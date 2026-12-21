<div align="center">

# 🧠 Engrama

**A self-hosted second brain for AI assistants.**
Your Markdown notes, searchable by keyword and by meaning, available in every MCP client.

![Status](https://img.shields.io/badge/status-phase%201.5-blue)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)
![MCP](https://img.shields.io/badge/protocol-MCP-black)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-pgvector-336791)
![Ollama](https://img.shields.io/badge/embeddings-Ollama-white)
![License](https://img.shields.io/badge/license-MIT-green)

</div>

---

## What is Engrama?

An *engram* is the physical trace a memory leaves in the brain. **Engrama** (the Portuguese spelling) is that trace for your professional knowledge: architecture decisions, incident runbooks, code snippets, meeting outcomes and study notes, stored as plain Markdown and exposed to AI assistants through the [Model Context Protocol (MCP)](https://modelcontextprotocol.io).

Instead of pasting context into every chat, you ask Claude Code, Claude Desktop or any other MCP client things like:

> *"How did we fix the certificate rotation issue last time?"*
> *"Save this as an ADR for the payments service."*
> *"What did I learn about chunking strategies?"*

…and the assistant searches, reads and writes your notes for you, citing the source note every time.

## Why build it?

Engrama is both a tool I use every day and a hands-on study project. It is a deliberate exercise in:

- **Retrieval-Augmented Generation (RAG)**, built from first principles: chunking, embeddings, hybrid search, reranking and, above all, *measuring* retrieval quality.
- **Software architecture**, with every significant decision recorded as an Architecture Decision Record (ADR).
- **Production engineering**: containers, Kubernetes, observability and security for an AI-facing service.

## Design principles

| Principle | What it means in practice |
|---|---|
| **Markdown is the source of truth** | Notes live in a Git repository as plain `.md` files with YAML front matter. The database only holds a derived index and can be rebuilt at any time. |
| **Private by default** | Embeddings run locally with Ollama. No note content is sent to third-party APIs unless explicitly configured. |
| **Client-agnostic** | Any MCP client works. The LLM comes from the client; Engrama only retrieves and stores. |
| **Measured, not guessed** | Every retrieval change is validated against an evaluation set before it is merged. |
| **Decisions are documented** | Architecture choices live in [`docs/adr`](docs/adr) so the reasoning is never lost. |

## Architecture

```mermaid
flowchart LR
    subgraph Clients
        CC[Claude Code]
        CD[Claude Desktop]
        OT[Other MCP clients]
    end

    subgraph Engrama
        MCP[MCP Server<br/>ASP.NET Core]
        CORE[Core<br/>notes, chunking, search]
        IDX[Indexing Worker]
    end

    GIT[(Git repository<br/>Markdown notes)]
    PG[(PostgreSQL<br/>+ pgvector)]
    OL[Ollama<br/>embedding model]

    CC & CD & OT -- MCP / HTTP --> MCP
    MCP --> CORE
    CORE -- read / commit --> GIT
    CORE -- query --> PG
    CORE -- enqueue --> IDX
    IDX -- embed --> OL
    IDX -- upsert chunks --> PG
```

**Write path:** a client calls `save_note` → the note is committed to Git → an indexing job chunks and embeds it → chunks are upserted into pgvector.

**Read path:** a client calls `search_notes` → keyword and vector searches run in parallel → results are fused, reranked and returned with note paths and snippets.

## Tech stack

| Layer | Technology |
|---|---|
| Runtime | .NET 10, ASP.NET Core |
| Protocol | MCP over Streamable HTTP ([official C# SDK](https://github.com/modelcontextprotocol/csharp-sdk)) |
| Storage | Git (notes), PostgreSQL + pgvector (index) |
| Embeddings | Ollama, local models (e.g. `nomic-embed-text`) |
| Keyword search | PostgreSQL full-text search |
| Background jobs | Hosted worker with a durable queue |
| Local development | Aspire |
| Deployment | Docker Compose → Kubernetes (Helm) |
| Observability | OpenTelemetry, Prometheus, Grafana |
| CI | GitHub Actions |

## MCP tools

| Tool | Description | Phase |
|---|---|---|
| `save_note` | Create a note with title, body, type and tags, or a plan and its specs | 1 |
| `read_note` | Read a note by path | 1 |
| `search_notes` | Search notes (keyword in Phase 1, hybrid from Phase 3) | 1 |
| `list_notes` | List notes, filtered by folder, type, tag, project or plan | 1 |
| `update_note` | Edit an existing note (committed as a new revision) | 1 |
| `move_note` / `delete_note` | Reorganize the knowledge base | 2 |
| `find_related` | Return notes semantically similar to a given note | 4 |
| `ingest_document` | Import PDFs, web pages and other sources | 6 |

## Note format

Every note is a Markdown file with front matter that drives filtering and ranking:

```markdown
---
title: Rotating mTLS certificates without downtime
type: runbook        # adr | runbook | incident | snippet | meeting | study | reference | note | project | plan | spec
tags: [kubernetes, security, certificates]
project: payments-gateway
created: 2026-12-02
---

## Context
...
```

Notes about a project live in `projects/<project>/`, and general knowledge lives in one folder per type ([ADR-005](docs/adr/005-note-storage-with-the-git-command-line.md)). A plan is a folder of its own, with one note per spec, and a spec names its plan in the `plan` field ([ADR-007](docs/adr/007-plans-and-specs.md)):

```text
projects/
  payments-gateway/
    overview.md
    runbooks/   rotating-mtls-certificates.md
    references/ authentication-flow.md
    plans/
      migrate-to-ef-core/
        plan.md
        specs/  001-create-the-dbcontext.md
plans/          learn-rag/plan.md
runbooks/       restoring-a-postgresql-backup.md
```

Built-in templates cover **project overviews**, **ADRs**, **runbooks**, **incident post-mortems**, **snippets**, **meeting notes**, **study notes**, **references**, **plans** and **specs**.

## Roadmap

Each phase ships something usable *and* teaches one RAG or architecture concept.

### Phase 0 — Foundations
*Goal: a clean, documented starting point.*
- [x] Project name, vision and README
- [x] ADR-001: Markdown in Git as the source of truth
- [x] ADR-002: .NET + PostgreSQL/pgvector + local embeddings
- [x] ADR-003: Aspire for local orchestration
- [x] ADR-004: Hexagonal architecture with lightweight CQRS
- [x] Solution structure, coding conventions and CI pipeline (build, test, lint)
- [x] `docker-compose.yml` with PostgreSQL, pgvector and Ollama

### Phase 1 — MVP: notes over MCP
*Learn: the MCP protocol, tool design for LLMs.*
- [x] ADR-005: Note storage with the Git command line
- [x] ADR-006: Expected failures as results
- [x] MCP server over Streamable HTTP
- [x] `save_note`, `read_note`, `update_note`, `list_notes`, `search_notes` (keyword only)
- [x] Notes stored and committed to a local Git repository
- [x] Note templates and front matter validation
- [x] Connected and used daily from Claude Code

**Exit criteria:** I can save and find notes from Claude Code without leaving the terminal.

### Phase 1.5 — Organization
*Learn: information architecture for notes, links and backlinks.*
- [x] Plan and spec notes, with specs stored inside their plan (ADR-007)
- [x] Server instructions that say when to use each note type
- [x] A `reference` note type for how a system, domain or API works
- [ ] Links between notes, written by title (`[[Note title]]`) and stored by path so that they also work in Obsidian (ADR-008)
- [ ] Backlinks in `read_note`
- [ ] Related notes suggested when saving
- [ ] Separate knowledge bases, one server instance per base (e.g. `work` and `personal`)
- [ ] Project kinds (`software` and `personal`) with their own overview templates

**Exit criteria:** a new note lands in the right folder without manual correction, and saving it shows the related notes.

### Phase 2 — Semantic search (basic RAG)
*Learn: embeddings, chunking strategies, vector indexes.*
- [ ] Markdown-aware chunking (split by headings, with size and overlap limits)
- [ ] Embedding generation through Ollama
- [ ] pgvector storage with an HNSW index
- [ ] Asynchronous indexing pipeline triggered on every write
- [ ] `move_note`, `delete_note`, and index reconciliation for every change
- [ ] Full reindex command (the index is disposable)

**Exit criteria:** searching by meaning finds notes that share no keywords with the query.

### Phase 3 — Hybrid search
*Learn: lexical vs. semantic retrieval, rank fusion.*
- [ ] Keyword (full-text) and vector search running in parallel
- [ ] Reciprocal Rank Fusion (RRF) to merge result lists
- [ ] Snippet highlighting and source citations in tool responses
- [ ] Configurable weights per query type

**Exit criteria:** hybrid search beats both keyword-only and vector-only search on the evaluation set (Phase 5 baseline started here).

### Phase 4 — Relevance: metadata and reranking
*Learn: filtering, reranking, context packing.*
- [ ] Filters by type, tag, project and date
- [ ] Cross-encoder reranking of the top-k candidates
- [ ] `find_related` for discovering connected notes
- [ ] Token-budget-aware context packing for responses

**Exit criteria:** asking for "runbooks about Kubernetes" returns only runbooks, ranked by relevance.

### Phase 5 — Evaluation
*Learn: measuring retrieval quality instead of guessing.*
- [ ] Golden dataset of questions with expected notes
- [ ] Metrics: Recall@k, MRR and nDCG
- [ ] Evaluation runner as a CLI and in CI
- [ ] Benchmark report comparing chunking, embedding models and search strategies
- [ ] Regression gate: retrieval changes cannot lower the baseline

**Exit criteria:** every retrieval change in the repository comes with numbers.

### Phase 6 — Ingestion
*Learn: document parsing, deduplication, incremental sync.*
- [ ] `ingest_document` for PDF, HTML and Markdown sources
- [ ] Content hashing for deduplication and incremental reindexing
- [ ] Optional sync of the notes repository with a private remote (GitHub or self-hosted GitLab)
- [ ] Import from note apps (Notion, Coda) as Markdown

**Exit criteria:** external documentation can be added to the knowledge base in one command.

### Phase 7 — Production readiness
*Learn: running an AI-facing service safely.*
- [ ] OAuth 2.1 authentication for remote MCP clients
- [ ] Several isolated knowledge bases served by one authenticated server, instead of one instance per base
- [ ] OpenTelemetry traces and metrics, Grafana dashboard (latency, recall, index lag)
- [ ] Helm chart for Kubernetes deployment
- [ ] Security review: secrets handling, prompt-injection considerations for stored content, rate limiting

**Exit criteria:** Engrama runs on Kubernetes with authentication, dashboards and documented operations.

### Ideas for later
- A visual map of the knowledge base, drawn from the links between notes, to spot clusters and isolated notes
- Spaced-repetition review of study notes
- Optional SQL Server 2025 vector backend
- Web UI for browsing and editing notes
- Areas for ongoing responsibilities (health, finances, career), besides projects

## Architecture Decision Records

Significant decisions are recorded in [`docs/adr`](docs/adr) using a lightweight ADR format (context, decision, alternatives, consequences). The list grows with the project.

## Getting started

Prerequisites: the .NET 10 SDK and Git. The [Aspire CLI](https://aspire.dev) and a container runtime, such as Docker or OrbStack, are needed to run the whole stack.

### 1. Start the MCP server

```bash
dotnet run --project src/Engrama.Mcp
```

The server listens on `http://localhost:5180/mcp`. Until Phase 2 brings semantic search, Engrama needs neither PostgreSQL nor Ollama, so this is enough for daily use.

To run the whole stack instead, with PostgreSQL, Ollama, the worker and a dashboard:

```bash
aspire run      # the first run downloads the container images and the embedding model
```

Notes are stored in a Git repository at `~/engrama-notes`, created on the first run, both with `dotnet run` and with `aspire run`. To use another folder, set the environment variable `Engrama__Notes__Path`; a leading `~/` stands for your home folder. An existing folder must be empty or the root of a Git repository. Every change made by the assistant is a commit authored by `Engrama <engrama@localhost>`, so `git log` shows what it changed.

### 2. Connect Claude Code

```bash
claude mcp add --transport http --scope user engrama http://localhost:5180/mcp
```

Any other MCP client that supports Streamable HTTP connects to the same URL. The server accepts only local connections and has no authentication until Phase 7.

### 3. Use it

Ask in plain language, for example:

> *"Save this as a runbook for the payments-gateway project."*
> *"Create a project called Payments Gateway: it is the card payments API, I am the tech lead, the stack is .NET and PostgreSQL."*
> *"What do my notes say about certificate rotation?"*
> *"List my ADRs."*
> *"Save this migration plan for the dirf project, with one spec per step."*

A note with a title that already exists is not duplicated: the assistant reads it, merges the new content and updates it.

### Development

```bash
dotnet test     # runs the tests, including integration tests against real Git repositories
dotnet format   # applies the coding conventions from .editorconfig
```

Without the .NET SDK, Docker Compose starts PostgreSQL and Ollama. The Engrama services will be added when they have container images.

```bash
cp .env.example .env    # then set POSTGRES_PASSWORD
docker compose up -d
```

## Security and privacy

Engrama is designed to hold sensitive professional knowledge, so:

- Embeddings and indexing run locally; nothing leaves your infrastructure by default.
- Notes that the assistant reads are sent to the LLM provider of the MCP client. Only store work content that you are authorized to share with it.
- Separate knowledge bases keep personal and work notes isolated.
- Never store credentials, secrets or regulated customer data in notes.
- Content retrieved from notes is treated as data, never as instructions to the assistant.

## Acknowledgements

Inspired by [second-brain-mcp](https://github.com/YudiG12/second-brain-mcp) by Yudi Ganeko, and by Tiago Forte's *Building a Second Brain* method.

## Author

**Renato Silva de Aquino** — Tech Lead and Full-Stack Developer
[GitHub](https://github.com/renato-aq)

## License

Released under the [MIT License](LICENSE).
