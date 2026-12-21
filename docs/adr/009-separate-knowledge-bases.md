# ADR-009: Separate knowledge bases

- **Status:** Accepted
- **Date:** 2026-12-20, accepted 2026-12-21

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
2. **The base has an optional name and description.** `Engrama:Notes:Name` is a lowercase slug, such as `work` or `personal`, validated like a project name. `Engrama:Notes:Description` is one line of up to 300 characters that says what belongs in the base. They are optional, so a single unnamed base keeps working as today. Only the name is recorded in the repository (rule 10). The description is configuration, given on every start.
3. **The server tells the assistant which base it is.** When a name is set:
   - the server info title becomes `Engrama: <name>`. The server info name stays `engrama`, because it names the implementation;
   - the server instructions start with a line such as: "This is the `personal` knowledge base: personal goals and private matters. Save here only notes that belong to it. If a note does not belong here, do not save it: tell the user that it belongs in another knowledge base."

### Clients

4. **Clients register each server under its own name,** such as `engrama-work` on `http://localhost:5180/mcp` and `engrama-personal` on `http://localhost:5181/mcp` in Claude Code. The client prefixes the tools with that name, so the assistant calls `mcp__engrama-personal__save_note` or `mcp__engrama-work__save_note`.
5. **Connected to both,** the assistant chooses by the instructions of each server, and the description is what makes that choice reliable. Connected to one, it can only save to that one. The instruction above tells it to refuse a note that does not belong there and to tell the user.

### Ports and processes

6. **The port comes from the launch profile,** as today. The existing `http` profile keeps `http://localhost:5180` for the default base. A second profile, `personal`, uses `http://localhost:5181` and sets `Engrama__Notes__Name`, but not the path: the user supplies `Engrama__Notes__Path` from the environment, as in `Engrama__Notes__Path=~/engrama-notes-personal dotnet run --project src/Engrama.Mcp --launch-profile personal`. A profile with a fixed path would create a repository in the user's home folder the first time anyone ran it. Without a path, the profile fails at startup by rule 10 and creates nothing. `ASPNETCORE_URLS` or `--urls` still override the port, for running the server outside `dotnet run`.
7. **The Aspire AppHost starts one instance:** the default base, passing on its path, name and description when they are set. It exists to develop and run the whole stack (ADR-003). Starting the personal base with it would put private notes into every development session. The personal base is started on its own when it is used.

### Folders

8. **A name does not change the default folder.** An unnamed or named server without `Engrama:Notes:Path` uses `~/engrama-notes`. Deriving `~/engrama-notes-<name>` was rejected: naming the existing work base `work` would silently start an empty repository in a new folder. Every base other than the default must set its path.
9. **Two processes cannot share a repository.** At startup the server takes an exclusive lock on a file inside the repository's `.git` folder and holds it until it stops. A second server on the same folder fails to start, with a message naming the folder. A lock that cannot be taken for another reason, such as a full disk, fails the same way, with the cause in the message. A lock held by the operating system is released when the process dies, so a crash leaves no stale lock.
10. **A repository records the name of its base in a committed file,** so that the protection survives clones and restored backups.
    - **The file** is `.engrama.yml` at the root of the repository. It holds one field, `base: <name>`, after a comment line that says what the file is for. Blank lines and lines that start with `#` are ignored.
    - **Engrama writes it.** The first named server to open a repository without the file writes it and commits it on its own, as Engrama (ADR-005), with the subject `Add .engrama.yml`. The commit holds only that file, even when the user has other changes staged, and a `.gitignore` that ignores dot files does not stop it. A file with the server's name that is there but not committed, such as after a crash between the write and the commit, is committed at the next start, with `Update .engrama.yml` when it changes a name already committed.
    - **It records a name only into a folder set explicitly** with `Engrama:Notes:Path`. A named server that falls back to the default folder, where no name is recorded yet, refuses to start and asks for the path. It refuses before changing anything: a missing or empty default folder stays as it was, and not even the lock file of rule 9 is created. Otherwise a `personal` server started without a path would claim the work repository while the work server was stopped.
    - **A named server refuses a repository recorded with another name,** with a message naming both. The same name is accepted.
    - **An unnamed server adopts the recorded name,** and shows it in its server info and instructions as if it had been configured.
    - **No tool can reach the file.** `NotePath` refuses every path segment that starts with a dot and every path that does not end in `.md`, so `read_note` and `update_note` refuse `.engrama.yml`, and `save_note` never produces such a path. Listing only enumerates `.md` files, skips hidden files and validates each path with `NotePath`, so `list_notes` and `search_notes` never return it.
    - **If the user changes it by hand,** the file in the working tree is what counts. Another valid name is taken as a deliberate rename, and the server of the new name commits it. A file that does not hold exactly one valid `base` line, or that is a symbolic link, stops the server, with a message that names the file and says how to fix or restore it.
    - **A deletion that is not committed** is undone from the last commit, which still records the base: the server of that name restores the file, and a server of another name is refused. Only a deletion that is committed removes the protection, until a named server records the name again.

    Without this rule, a `personal` server misconfigured with the work folder would write private notes into the work history while the work server was stopped, and the lock alone would not detect it.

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
- **The base name is a file in the history.** `.engrama.yml` adds one commit to each named repository. Anyone with write access to the folder can edit or delete it: a malformed file stops the server, and a deleted one removes the protection until a named server records the name again.
- **The lock is advisory on Unix.** .NET takes it with `flock`, which `DOTNET_SYSTEM_IO_DISABLEFILELOCKING=1` turns off and some filesystems, such as network mounts, may not honour. There, two servers on one folder are not stopped, and rule 10 only catches two different names.
- **Naming the default base needs its path once.** The first time a name is recorded in `~/engrama-notes`, the path must be set explicitly. Afterwards the name is found in the file.
- **Phase 2 has to keep the bases apart in the index.** Each base needs its own index database and worker. A shared index would undo this isolation.

### Follow-up work

- Implement the name and description, the server info title, the first line of the instructions, the repository lock and the recorded name.
- Add the `personal` launch profile and document how to register both servers in Claude Code.
- Create the personal repository and move the user's private notes out of the work base. Their copies stay in the work history unless it is rewritten.
- Give each base its own index and worker in Phase 2.
- Replace one process per base with several bases in one authenticated server in Phase 7. The name becomes the base's identifier there, so configurations stay compatible.

## Decided with the user

On 2026-12-21 the user answered the open questions of the proposal:

1. **Default folder:** a name does not change the default folder. Every base other than the default sets `Engrama:Notes:Path` (rule 8).
2. **Where the name is recorded:** in a committed file, not in the local Git configuration, so that the protection survives clones and restored backups (rule 10).
3. **A note that does not belong:** the assistant refuses to save it and tells the user (rules 3 and 5).
4. **Aspire:** the AppHost starts only the default base (rule 7).
5. **Port:** `5181` for the personal base (rule 6).
