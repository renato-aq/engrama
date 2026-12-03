# ADR-001: Markdown in Git as the source of truth

- **Status:** Accepted
- **Date:** 2026-12-02

## Context

Engrama stores professional knowledge that is expected to outlive any single tool: architecture decisions, runbooks, incident post-mortems, snippets and study notes. The storage choice determines how durable, portable and trustworthy that knowledge is.

The forces at play:

- **Longevity.** Notes must stay readable in ten years, with or without Engrama.
- **Human access.** Notes are also read and edited outside the assistant, in an editor, in a code review or on a Git hosting site.
- **History.** Notes are written and changed by an AI assistant on the user's behalf. Every change must be reviewable and reversible.
- **Search needs an index.** Keyword and vector search require derived data (chunks, embeddings, full-text vectors) that is expensive to compute and tightly coupled to the chunking strategy and the embedding model, both of which will change often while the project evolves.
- **Experimentation.** The roadmap compares chunking strategies and embedding models. Rebuilding the index from scratch must be a routine operation, not a migration.

## Decision

Notes are plain Markdown files with YAML front matter, stored in a Git repository. That repository is the only source of truth.

1. **One note, one file.** A note is a `.md` file. Its path relative to the repository root is its identity, and it is what tools return as the citation.
2. **Front matter carries metadata.** `title`, `type`, `tags`, `project` and `created` live in the file itself, never only in the database.
3. **Every write is a commit.** `save_note`, `update_note`, `move_note` and `delete_note` change the working tree and create a commit. Engrama never writes a note without committing it.
4. **The database is a derived index.** PostgreSQL holds chunks, embeddings and search structures computed from the repository. It can be dropped and rebuilt at any time with a full reindex, and it never holds information that cannot be recomputed from the notes.
5. **One knowledge base, one repository.** Isolated knowledge bases (for example `personal` and `work`) are separate repositories, not folders inside one.

## Alternatives considered

### PostgreSQL as the source of truth

Notes stored as rows, with the index in the same database.

- One store, transactional writes, no reconciliation between notes and index.
- Rejected because notes become opaque to every other tool, history has to be reimplemented (revision tables, diffs, restore), and a schema or index mistake puts the knowledge itself at risk rather than just a cache of it.

### Markdown files without Git

The same file layout on a plain file system.

- Simpler: no commits, no repository state to manage.
- Rejected because it gives no history, no way to undo an edit made by the assistant, no built-in replication, and no cheap way to detect what changed since the last indexing run.

### An existing note application as the backend (Notion, Obsidian, Coda)

Engrama as a search layer over another product's storage.

- No storage code to write, and a ready-made editing UI.
- Rejected because it couples the project to a third-party API and its rate limits, sends note content to an external service (which conflicts with the private-by-default principle), and removes control over format and history. Importing from these tools stays on the roadmap as ingestion (Phase 6).

### Object storage (S3-compatible) with versioning

- Scales well and versions individual objects.
- Rejected because versioning is per object rather than per change set, there is no diff or review workflow, and it adds infrastructure that a personal knowledge base does not need.

## Consequences

### Positive

- Notes are portable and tool-independent. Leaving Engrama means keeping a folder of Markdown.
- Full history, diff, blame and revert for every change, including those made by an assistant.
- Backup and replication come from pushing to a private remote.
- The index is disposable, so chunking, embedding model and schema can change freely. This is what makes the benchmark work in Phase 5 practical.
- Git gives a cheap change-detection mechanism: the difference between the last indexed commit and `HEAD` is exactly the set of notes to reindex.

### Negative and risks

- **Two stores to keep consistent.** The index lags behind the repository. A note that was just saved may not be searchable for a moment, and a failed indexing job leaves the index stale until it is retried.
- **Out-of-band edits.** Notes changed directly in the repository (an editor, a `git pull`) bypass the write path. Engrama has to detect and reindex them.
- **Concurrent writes.** A Git working tree does not support parallel writers. Writes to one knowledge base have to be serialized.
- **Path as identity.** Moving or renaming a note changes its identity. The index has to follow moves, and links between notes can break.
- **History is permanent.** A secret committed to a note stays in history until it is rewritten. This reinforces the rule that credentials never go into notes.
- **Git is a poor fit for large binaries.** Attachments such as PDFs and images need a separate decision before ingestion (Phase 6).

### Follow-up work

- Record the last indexed commit per knowledge base and reconcile against `HEAD` on startup and on demand.
- Provide a full reindex command (Phase 2).
- Decide how Engrama talks to Git: a library such as LibGit2Sharp or the `git` command line.
- Define the commit message convention and the author identity used for commits made through MCP tools.
- Define the folder layout and file naming rules for new notes.
