# ADR-005: Note storage with the Git command line

- **Status:** Accepted
- **Date:** 2026-12-03

## Context

[ADR-001](001-markdown-in-git-as-source-of-truth.md) makes a Git repository of Markdown files the source of truth and requires every write to be a commit. It leaves open how Engrama talks to Git, where new notes go, how files are named, and what the commits look like.

The forces at play:

- **The repository is shared with a person.** The user also edits, stages and commits in it, with an editor or with `git`. Engrama must not interfere with that work.
- **The assistant supplies the input.** Titles and paths come from an LLM, so they are untrusted. They must not reach a shell or escape the repository.
- **Paths are identities.** A path is what tools return as a citation, so it should be readable and stable.
- **Few operations.** Phase 1 only needs to check the repository, write a file and commit it. Phase 2 adds moves, deletes and the difference between two commits.

## Decision

### Git access

1. **Engrama runs the `git` command line** behind the note repository port. No other part of the code knows about Git.
2. **No shell is involved.** Arguments are passed as a list, paths come after `--`, and commit messages go through standard input. Git never prompts, and every command has a timeout.
3. **A commit contains only the note being written.** Engrama commits with `--only` and the note's path, so changes staged by the user stay staged and out of the commit.
4. **Writes to one knowledge base are serialized** inside the MCP server, the only process that writes notes.
5. **A failed commit undoes the write.** The file goes back to its previous state, so the working tree never holds a note that Engrama failed to commit.

### Repository location

The path of the repository is configuration. At startup:

- a missing or empty folder is initialized as a new repository;
- an existing folder must be the root of a Git repository. Otherwise the server refuses to start. Without this check, a folder inside another repository would make Git commit notes to the outer one.

### Layout and file names

The type of a note defines its folder, and the title defines its file name. Notes that only make sense inside a project go to that project's folder, which repeats the same type folders. Knowledge that would be useful in any project stays at the root:

```text
projects/
  payments-gateway/
    overview.md
    runbooks/   rotating-mtls-certificates.md
    incidents/  api-outage-2026-11-20.md
runbooks/       restoring-a-postgresql-backup.md
studies/        rag-chunking-strategies.md
```

| Type | Folder |
|---|---|
| `adr` | `adrs/` |
| `runbook` | `runbooks/` |
| `incident` | `incidents/` |
| `snippet` | `snippets/` |
| `meeting` | `meetings/` |
| `study` | `studies/` |
| `reference` | `references/` |
| `note` | `notes/` |
| `project` | `projects/<project>/overview.md` |

Plans and specs, added later, are folders inside `plans/`: see [ADR-007](007-plans-and-specs.md).
`reference` was added in Phase 1.5, on 2026-12-20, for notes that describe how a system, domain or API works.
`wiki`, added later, has its own folder at the root, even for a page with a `project`, which changes rule 4 below: see [ADR-011](011-global-wiki.md).
The layout of the wiki changed later. The category tag of a wiki page defines its folder, and a new page has no `project`, so rule 4 below has no exception again: see [ADR-013](013-wiki-layout.md).
A project may also be inside a group, at `projects/<group>/<project>/`, which changes rules 3, 4 and 5 below: see [ADR-012](012-project-groups.md).
The overview of a project is now `overview-<project>.md`, which changes the diagram and the table above, rules 1 and 3 below and "Repeated titles": see [ADR-014](014-overview-file-names.md).

1. **File names are slugs:** lowercase ASCII letters, digits and hyphens, without accents, up to 80 characters plus `.md`. "Restoring a PostgreSQL backup" becomes `runbooks/restoring-a-postgresql-backup.md`.
2. **A repeated title improves the existing note.** See [Repeated titles](#repeated-titles).
3. **A project is created by its overview.** Saving a note of type `project` creates `projects/<project>/overview.md`, where `<project>` is the slug of the title. It describes what the project is, the user's role, the stack, links and current status.
4. **The `project` field holds the project's folder name.** When it is present, the note goes to that project's folder. If the project does not exist, `save_note` fails and lists the existing ones, so a typo does not create a second folder for the same project.
5. **The layout is a convention for new notes, not a rule for reading.** Markdown files anywhere in the repository are valid notes. The `type` and `project` in the front matter are authoritative, not the folder.
6. **Paths received from clients are validated.** They are relative to the repository root, use `/`, end in `.md`, and cannot leave the repository or enter `.git`, including through symbolic links.

### Repeated titles

When the path of a new note is already taken, the new content is merged into the existing note instead of creating a second one. Engrama has no LLM of its own, so the assistant does the merging:

1. `save_note` writes nothing and answers that the note exists, with its path and the next steps.
2. The assistant calls `read_note`, which returns the note and its **revision**, a hash of the file content.
3. The assistant combines the old and the new content and calls `update_note` with the complete text and the revision.
4. `update_note` refuses the change if the revision is no longer current, so an edit made in the meantime is not lost.

The path and `created` do not change. The previous version stays in the Git history. This brings `update_note` forward from Phase 2 to Phase 1.

### Commits

1. **The subject is a verb and the path:** `Add runbooks/rotating-mtls-certificates.md`. The verbs are `Add`, `Update`, `Move` and `Delete`. The body holds the note title.
2. **The author and committer are Engrama:** `Engrama <engrama@localhost>` by default, and configurable. This separates the assistant's changes from the user's in `git log` and `git blame`.
3. **Engrama's commits are not signed,** because a signing prompt would block the server.

## Alternatives considered

### LibGit2Sharp

- An in-process API with typed results and no process to start for each operation.
- Rejected because it adds a native dependency for each platform, and libgit2 does not run hooks or support every Git feature and configuration. Starting a process is cheap at the rate a person saves notes.

### A flat folder, or folders chosen by the assistant

- A flat folder needs no rule, and free folders allow a richer organization.
- Rejected because a flat folder becomes hard to browse, and an assistant left to choose creates inconsistent folders between sessions. Notes can still be moved by hand.

### Projects only in the front matter

All notes in the type folders, with the project as a field.

- A single rule for every note.
- Rejected because a project's notes would be scattered when browsing, and two projects could not have notes with the same title, such as a "Deploy" runbook. With the repeated title rule, they would be merged.

### Separate folders for personal and work projects

- Makes the distinction visible.
- Rejected because a folder organizes but does not isolate: a search would still return both. ADR-001 uses separate repositories for that.

### Identifiers or dates in file names

Names such as `2026-12-03-weekly-sync.md` or a generated identifier.

- Names never collide.
- Rejected because they make citations harder to read, and `created` already holds the date. For recurring notes, such as weekly meetings, the title should carry the date.

### A numeric suffix when the path is taken

- Saving always succeeds.
- Rejected because it silently creates near-duplicate notes, which hurts search quality later.

### Appending or overwriting automatically when the path is taken

- A single call, with no work for the assistant.
- Rejected because appending piles up repeated and contradictory text, and overwriting drops what the old note had. Improving a note requires understanding both versions.

### The user's own Git identity

- No configuration, and commits look like the rest of the history.
- Rejected because it hides which changes were made by the assistant, which is the reason ADR-001 wants a history.

## Consequences

### Positive

- The behavior matches what the user sees when running `git` in the same repository.
- The user can work in the repository while Engrama is running.
- Citations are readable, and the type and project of most notes are visible in the path.
- Everything about a project is in one folder.

### Negative and risks

- **`git` is a runtime dependency.** It must be installed on the development machine and in the container image.
- **Output has to be parsed.** Engrama must use Git's machine-readable formats and not depend on messages meant for people.
- **Lock contention.** A `git` command run by the user at the same moment can make a write fail. The write is undone and can be retried.
- **Repository hooks run.** A hook that rejects a commit makes the write fail.
- **Personal and work projects share one repository until Phase 7** brings multiple knowledge bases. Moving a project out later does not remove it from the Git history, so content that may have to be erased belongs in its own repository from the start.
- **Project or general knowledge is a judgment call** made by the assistant. A note in the wrong place can be moved.
- **Merge quality depends on the assistant.** It can drop details from the old note. The history allows comparing and restoring.
- **Unrelated notes can share a title.** The message must tell the assistant to choose a more specific title when the subject is different, and to put the date in the title of recurring meetings.
- **Titles that differ only in punctuation or accents share a path** and are treated as the same note.
- **Titles without Latin letters or digits produce an empty slug** and are refused.

### Follow-up work

- Implement the port and its adapter, with integration tests against real repositories.
- Add `git` to the MCP server image when it is created.
- Decide how links between notes follow a move (Phase 2).
