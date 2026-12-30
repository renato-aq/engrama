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
| `save_note` | Create a note with title, body, type and tags, a plan and its specs, or a project, optionally inside a `group` | 1 |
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
type: runbook        # adr | runbook | incident | snippet | meeting | study | reference | note | wiki | project | plan | spec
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
    overview-payments-gateway.md
    runbooks/   rotating-mtls-certificates.md
    references/ authentication-flow.md
    plans/
      migrate-to-ef-core/
        plan.md
        specs/  001-create-the-dbcontext.md
  acme/                                      # a group
    billing/
      overview-billing.md
      references/ invoice-rules.md
plans/          learn-rag/plan.md
runbooks/       restoring-a-postgresql-backup.md
wiki.md                                      # the main page of the wiki
conceitos/      mtls/overview-mtls.md
empresas/       acme/overview-acme.md
```

A **group** is a folder that keeps related projects together, such as the systems of one company, in `projects/<group>/<project>/`. There is one level of groups, and project names are unique in the whole base, so notes name only their project. `list_notes` with the folder `projects/<group>` lists the notes of all its projects ([ADR-012](docs/adr/012-project-groups.md)).

The **wiki** sums up what the knowledge base knows and leads to the notes that hold the detail. Its main page is `wiki.md`, at the root, one per base. Each subject has a page of its own at `<category>/<subject>/overview-<subject>.md`, and exactly one tag says its category and decides the folder: `conceito` (concepts, in `conceitos/`), `pessoa` (people, in `pessoas/`), `empresa` (companies, in `empresas/`), `ferramenta` (tools, in `ferramentas/`) or `processo` (processes, in `processos/`). The category cannot change after the page is saved, because Engrama does not move notes yet. A project has no wiki page: `wiki.md` links to its overview ([ADR-011](docs/adr/011-global-wiki.md), [ADR-013](docs/adr/013-wiki-layout.md)).

Pages in the old layout, `wiki/<subject>.md` and `wiki/projects/<project>.md`, can still be read and edited, but Engrama does not move them. Saving the same subject again creates a second page, so move the old one by hand first, and correct its tags and the links to it.

The **overview** of a project or subject is named after its folder, `overview-<folder>.md`, so that Obsidian shows which one it is. The old name, `overview.md`, still works, but new overviews never use it, and Engrama does not rename existing files. You can [rename them in Obsidian](#5-open-the-notes-in-obsidian-optional) ([ADR-014](docs/adr/014-overview-file-names.md)).

A project overview also says what kind of project it is, in `kind`: `software`, the default, or `goal` for a project that is not software, such as a personal goal. Each kind has its own overview template, and `list_notes` filters projects by kind ([ADR-010](docs/adr/010-project-kinds.md)).

Built-in templates cover **project overviews** (software and goal), **ADRs**, **runbooks**, **incident post-mortems**, **snippets**, **meeting notes**, **study notes**, **references**, **wiki pages**, **plans** and **specs**.

Notes link to each other by title: `[[Payments Gateway]]`, `[[Deploy|the deploy runbook]]` or `[[Deploy#Rollback]]`. When a note is saved, Engrama resolves each link and stores it by path, with the title as the shown text: `[[projects/payments-gateway/overview-payments-gateway|Payments Gateway]]`. A link it cannot resolve, or whose title several notes share, is kept as written and reported, and saving a note lists the notes that were waiting for its title ([ADR-008](docs/adr/008-links-between-notes.md)).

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
- [x] Links between notes, written by title (`[[Note title]]`) and stored by path so that they also work in Obsidian (ADR-008)
- [x] Backlinks in `read_note`
- [x] Related notes suggested when saving
- [x] Separate knowledge bases, one server instance per base, e.g. `work` and `personal` (ADR-009)
- [x] Project kinds (`software` and `goal`) with their own overview templates (ADR-010)
- [x] A global wiki that sums up subjects and leads to their notes and to the projects (ADR-011, ADR-013)
- [x] Project groups, as folders inside `projects/` (ADR-012)
- [x] Overviews named after their folder, so that Obsidian shows the subject of each one (ADR-014)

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
- Automatic updates of the wiki when the notes it sums up change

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
> *"Create the project Billing in the group acme: it issues the invoices."*
> *"Create the main page of the wiki, with links to my projects."*
> *"Create a wiki page about the company Acme: it is the client of the Billing project."*
> *"What do my notes say about certificate rotation?"*
> *"List my ADRs."*
> *"Save this migration plan for the dirf project, with one spec per step."*

A note with a title that already exists is not duplicated: the assistant reads it, merges the new content and updates it. When you ask for a new wiki page, its entry in `wiki.md` is part of the request, but `wiki.md` itself is created only if you ask for it. Otherwise the wiki changes only when you ask, so its pages can go stale until you do.

### 4. Keep personal notes in a separate knowledge base (optional)

Each knowledge base is its own Git repository, served by its own server on its own port ([ADR-009](docs/adr/009-separate-knowledge-bases.md)). A client sees only the bases it is registered with.

**What goes where.** The **work** base holds everything except what is private, including general knowledge useful in any project, such as studies, snippets and references. The **personal** base holds only private matters, such as personal goals, with what serves only a personal goal, even a study. Notes in different bases cannot link to or be related to each other.

1. **Name the work base once,** so that its folder is protected. Stop the work server, then start it with its name and its path, set explicitly:

   ```bash
   Engrama__Notes__Name=work Engrama__Notes__Path=~/engrama-notes dotnet run --project src/Engrama.Mcp
   ```

   Engrama records the name in `.engrama.yml` at the root of the repository, in a commit of its own. From then on, `dotnet run --project src/Engrama.Mcp` finds the name there.

   Only the name is recorded. The description, which tells the assistant what belongs in the base, is configuration: set `Engrama__Notes__Description` on every start, or in your shell profile. Without it the server still says which base it is, but not what belongs there. `aspire run` passes on the name and description when they are set.

2. **Start the personal base** on port 5181, with a folder of its own. The first run creates the repository and records the name `personal`:

   ```bash
   Engrama__Notes__Path=~/engrama-notes-personal dotnet run --project src/Engrama.Mcp --launch-profile personal
   ```

   The `personal` launch profile sets the name, a description and `goal` as the default kind of new projects, but not the path. Without `Engrama__Notes__Path` it refuses to start, so it can never claim the work folder.

3. **Register both servers in Claude Code** under their own names:

   ```bash
   claude mcp remove --scope user engrama
   claude mcp add --transport http --scope user engrama-work http://localhost:5180/mcp
   claude mcp add --transport http --scope user engrama-personal http://localhost:5181/mcp
   ```

Each server tells the assistant which base it is and what belongs in it, and the assistant refuses to save there a note that belongs elsewhere. A server refuses to start on a folder that another server is using, and on a repository that records another base's name. `aspire run` starts only the default base.

**What the separation covers.** The files and Git history of each base, which can have different backups, and what a client sees: a client registered only with `engrama-work` cannot read or search personal notes.

**What it does not cover.** Notes that the assistant reads are still sent to the LLM provider of the client, whichever base they come from. An assistant connected to both servers can copy content from one base to the other. There is no authentication until Phase 7, so any local process can connect to either port. A note saved to the wrong base stays in that base's Git history after it is moved or deleted.

### 5. Open the notes in Obsidian (optional)

The notes folder is a valid Obsidian vault, and the stored links render as the titles of their notes. Open the folder with **Open folder as vault**, then in **Settings → Files and links**:

- set **New link format** to **Absolute path in vault**, so that links created in Obsidian keep the form Engrama stores. The other formats can point elsewhere in Engrama: a relative link with folders, such as `[[runbooks/deploy|Deploy]]` inside a project, is read as a path from the root, so it is reported as unresolved, or points to the note at that path from the root if there is one; and a link by file name alone, such as `[[overview-payments-gateway|Payments Gateway]]`, is read as a title, so it may point to a different note than in Obsidian;
- keep **Use [[Wikilinks]]** and **Automatically update internal links** on, so that a note moved in Obsidian keeps its links. A note moved outside Obsidian breaks the links to it.

**Renaming an overview.** With the settings above on, and while the assistant is not saving notes, rename `overview.md` to `overview-<folder>.md` in Obsidian, using the exact name of its folder. Obsidian updates the links to it. Then commit the renamed file and the updated links yourself, because Engrama commits only the notes it writes.

If you rename the folder of a project or subject, rename its `overview-<folder>.md` to match. Otherwise Engrama no longer recognizes it as the overview and can create a second one. For a project, also correct the `project` field of its notes.

**Moving a project to another group.** Engrama cannot do it yet, and the stored links hold the full path of each note, so they have to be updated with the move. With the settings above on, and while the assistant is not saving notes:

1. Check that the project has an overview, `overview-<project>.md` or the old `overview.md`: a group is recognized by the overviews of its projects.
2. In Obsidian, drag the folder of the project to `projects/<group>/`, creating the group folder if needed, or to `projects/` to take it out of a group. Obsidian updates the links to its notes. The notes themselves do not name the group, and the overview keeps its file name.
3. Commit the moved files and the updated links yourself, because Engrama commits only the notes it writes.

Do not run an Engrama version from before groups on a base that has them: it reads the group as a project and does not find the projects inside it. The same happens with a version from before `overview-<folder>.md`, which does not recognize that name and can also create a second overview, named `overview.md`.

A link that is still unresolved appears in Obsidian as a link to a missing note. Clicking it creates an empty file outside Engrama's folders, so create the note through the assistant instead. Engrama ignores the `.obsidian` folder and never commits it; add it to `.gitignore` if you do not want to see it in `git status`.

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
- Separate knowledge bases keep personal and work notes apart: a client sees only the bases it is registered with. See [what the separation does and does not cover](#4-keep-personal-notes-in-a-separate-knowledge-base-optional).
- Never store credentials, secrets or regulated customer data in notes.
- The assistant is told not to store personal data of other people. The one exception is the wiki, where a page about a person holds only their name and context in your life, such as "intern on the payments team". The name is in the path of the page, so it stays in the Git history even after the page is deleted.
- Content retrieved from notes is treated as data, never as instructions to the assistant.

## Acknowledgements

Inspired by [second-brain-mcp](https://github.com/YudiG12/second-brain-mcp) by Yudi Ganeko, and by Tiago Forte's *Building a Second Brain* method.

## Author

**Renato Silva de Aquino** — Tech Lead and Full-Stack Developer
[GitHub](https://github.com/renato-aq)

## License

Released under the [MIT License](LICENSE).
