# ADR-009: Separate knowledge bases

- **Status:** Proposed
- **Date:** 2026-12-20

## Context

[ADR-001](001-markdown-in-git-as-source-of-truth.md) decided that isolated knowledge bases, such as `personal` and `work`, are separate repositories, not folders inside one. Until now Engrama has served exactly one repository, and [ADR-005](005-note-storage-with-the-git-command-line.md) accepted that personal and work notes share it until a later phase. The README puts "several isolated knowledge bases served by one authenticated server" in Phase 7.

In daily use the user wants personal content, such as personal goals and private matters, kept apart from work now. The user decided:

- **Real isolation.** A client connected to one base cannot see the other.
- **General knowledge stays in the work base.** Studies, snippets and references that are useful in any project go to `work`. The personal base holds only what is private, because notes in different bases cannot link to or be related to each other.
- **No change to the protocol or the tools in the first version.** One server instance per base, each with its own Git repository and port. Several bases in one authenticated server stays in Phase 7.

The forces at play:

- **The assistant chooses where to save.** With two servers connected, it sees two sets of identical tools. Only the names under which the client registered them, and what each server says about itself, tell them apart.
- **A server only knows its own base.** It cannot check whether a note belongs in another one.
- **Writes are serialized inside one process** (ADR-005). Nothing coordinates two processes.
- **The default notes folder is `~/engrama-notes`,** and the user's work notes are already there.
- **There is no authentication until Phase 7.** The server only accepts local connections.

## Decision

### One server process per base

1. **Each base is one MCP server process** with its own repository, port and configuration. The protocol and the tools do not change. A client that connects to one server sees only that base's notes.
2. **The base has an optional name and description.** `Engrama:Notes:Name` is a lowercase slug, such as `work` or `personal`, validated like a project name. `Engrama:Notes:Description` is one line of up to 300 characters that says what belongs in the base. They are optional, so a single unnamed base keeps working as today.
3. **The server tells the assistant which base it is.** When a name is set:
   - the server info title becomes `Engrama: <name>`. The server info name stays `engrama`, because it names the implementation;
   - the server instructions start with a line such as: "This is the `personal` knowledge base: personal goals and private matters. Save here only notes that belong to it. If a note belongs elsewhere, do not save it here: say so to the user."

### Clients

4. **Clients register each server under its own name,** such as `engrama-work` on `http://localhost:5180/mcp` and `engrama-personal` on `http://localhost:5181/mcp` in Claude Code. The client prefixes the tools with that name, so the assistant calls `mcp__engrama-personal__save_note` or `mcp__engrama-work__save_note`.
5. **Connected to both,** the assistant chooses by the instructions of each server, and the description is what makes that choice reliable. Connected to one, it can only save to that one. The instruction above tells it not to save there a note that does not belong.

### Ports and processes

6. **The port comes from the launch profile,** as today. The existing `http` profile keeps `http://localhost:5180` for the default base. A second profile, `personal`, uses `http://localhost:5181` and sets `Engrama__Notes__Name` and `Engrama__Notes__Path`. It is started with `dotnet run --project src/Engrama.Mcp --launch-profile personal`. `ASPNETCORE_URLS` or `--urls` still override the port, for running the server outside `dotnet run`.
7. **The Aspire AppHost starts one instance:** the default base. It exists to develop and run the whole stack (ADR-003). Starting the personal base with it would put private notes into every development session. The personal base is started on its own when it is used.

### Folders

8. **A name does not change the default folder.** An unnamed or named server without `Engrama:Notes:Path` uses `~/engrama-notes`. Deriving `~/engrama-notes-<name>` was rejected: naming the existing work base `work` would silently start an empty repository in a new folder. Every base other than the default must set its path.
9. **Two processes cannot share a repository.** At startup the server takes an exclusive lock on a file inside the repository's `.git` folder and holds it until it stops. A second server on the same folder fails to start, with a message naming the folder. A lock held by the operating system is released when the process dies, so a crash leaves no stale lock.
10. **A repository records the name of its base.** The first named server to open a repository stores its name in the repository's local Git configuration, under `engrama.base`. A named server refuses to start on a repository recorded with another name. An unnamed server adopts the recorded name. Without this rule, a `personal` server misconfigured with the work folder would write private notes into the work history while the work server was stopped, and the lock alone would not detect it.

Without rule 9, two processes on one repository would each hold their own write lock, so nothing would serialize their writes:

- their commits would race for Git's index lock, and one would fail;
- a failed commit undoes its write (ADR-005), which could restore a file that the other process had just changed;
- two updates could both pass the revision check before either one writes, so one would silently overwrite the other.

### Privacy

This design isolates:

- the files and the Git history of each base, which can have different backups and remotes;
- what a client sees: a client registered only with the work server cannot read or search personal notes.

It does not isolate:

- **The LLM provider.** Every note the assistant reads is sent to the provider of the client that reads it, whichever base it comes from.
- **The assistant's context.** A client connected to both servers can read a personal note and save its content into the work base. The isolation is between servers, not inside one conversation.
- **Other local processes.** There is no authentication until Phase 7. Any process on the machine can connect to either port.
- **History.** A note saved to the wrong base stays in that base's Git history after it is moved or deleted. Removing it requires rewriting the history.

## Alternatives considered

### One server with a `base` parameter on every tool

- One process, one registration in the client, and links or search across bases would become possible later.
- Rejected because it changes every tool, and every call depends on the assistant passing the right base. A client could not be limited to one base without authentication, so there would be no isolation. It is the shape Phase 7 can take once authentication decides which bases a client may use.

### One server with one MCP endpoint per base

`/mcp/work` and `/mcp/personal` in one process.

- One process to run, and each endpoint looks like a separate server to clients.
- Rejected for now because the process would need a repository, a write lock and a configuration per endpoint, and a mistake in that routing would leak notes across bases. Separate processes give that separation for free. Without authentication, either URL is as reachable as either port. This is a candidate design for Phase 7.

### Folders inside one repository

`personal/` and `work/` at the root of one repository.

- Already rejected by ADR-001 and ADR-005: a folder organizes but does not isolate. A search returns both, the history is shared, and a client cannot be given only one.

### One base with a `private` flag on notes

A `private: true` field, with tools that hide private notes from some clients.

- No second repository or process.
- Rejected because one forgotten flag leaks a note, the history is shared, and without authentication nothing tells the server which client may see private notes.

## Consequences

### Positive

- Personal notes are out of reach of any client that is not registered with the personal server.
- No change to the protocol, the tools or the clients beyond a second registration.
- Each base can have its own backup and remote, and the personal one can stay on the machine.
- Starting two servers on one folder, or a named server on another base's folder, fails at startup instead of mixing notes.

### Negative and risks

- **Two processes and two ports to run.** The personal base is not started by Aspire and must be started on its own.
- **The assistant can still save to the wrong base** when it is connected to both, or when a note's place is unclear. The description reduces this but does not prevent it, and a mistake stays in the history.
- **No links or related notes across bases.** This is why general knowledge stays in the work base.
- **The base name lives in the local Git configuration,** so a clone of the repository does not carry it. The first named server to open the clone records it again.
- **Phase 2 has to keep the bases apart in the index.** Each base needs its own index database and worker. A shared index would undo this isolation.

### Follow-up work

- Implement the name and description, the server info title, the first line of the instructions, the repository lock and the recorded name.
- Add the `personal` launch profile and document how to register both servers in Claude Code.
- Create the personal repository and move the user's private notes out of the work base. Their copies stay in the work history unless it is rewritten.
- Give each base its own index and worker in Phase 2.
- Replace one process per base with several bases in one authenticated server in Phase 7. The name becomes the base's identifier there, so configurations stay compatible.

## Open questions

1. **Default folder.** Confirm that a name does not change the default folder, so every base other than the default must set `Engrama:Notes:Path`.
2. **Where the name is recorded.** In the local Git configuration (`engrama.base`), which a clone does not carry, or in a committed hidden file, which travels with clones and backups but adds a file to the history?
3. **A note that does not belong.** Should the assistant refuse to save it and tell the user, as proposed, or save it and warn?
4. **Aspire.** Confirm that the AppHost starts only the default base.
5. **Port.** Is `5181` right for the personal base?
