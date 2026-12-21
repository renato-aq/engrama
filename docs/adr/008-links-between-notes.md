# ADR-008: Links between notes

- **Status:** Proposed
- **Date:** 2026-12-20

## Context

Phase 1.5 is about organizing and correlating notes. Today a note can only refer to another in prose, or by a path copied from a tool result, and nothing checks that the other note exists. A plan cannot point to the ADR behind it, and a runbook cannot point to the incident that led to it, in a way that Engrama understands.

The user decided that notes link to each other with `[[Note title]]` and `[[Note title|shown text]]` in the body, and that the target is the note's **title**, not its path. Titles read better in the raw file, knowing that a path would be unambiguous.

The forces at play:

- **Titles are not identities.** Paths are ([ADR-005](005-note-storage-with-the-git-command-line.md)), and titles repeat: two projects can each have a "Deploy" runbook, and one project can have a "Deploy" runbook and a "Deploy" ADR. `update_note` can also change a title without changing the path.
- **Links are written before their targets exist.** A plan lists its specs before they are saved ([ADR-007](007-plans-and-specs.md)), and an assistant may link to a note it is about to write.
- **Engrama has no LLM.** It can detect a problem, but only the assistant can fix the text, and bulk edits by the server are out of scope.
- **Reading is permissive** (ADR-005). Hand-written notes, notes without valid front matter and titles without Latin letters all exist.
- **There is no index until Phase 2** ([ADR-004](004-hexagonal-architecture-with-lightweight-cqrs.md)). Listing and searching already read every file.

## Decision

### Syntax

1. **A link is `[[target]]` or `[[target|shown text]]` in the body of a note.** The target is a title, or a path as the way out of ambiguity (rule 6). It is on one line and not empty, and the first `|` ends it. The front matter is not scanned.
2. **Code is not linked.** Text inside fenced code blocks (between ```` ``` ```` or `~~~` lines) and inline code spans is ignored, so notes can document the syntax itself. Indented code blocks are not detected: telling them apart from indented list text needs a Markdown parser.

### Matching a target to a note

3. **Titles are compared by a key built like a slug:** case, accents and punctuation do not matter, so `[[restoring a PostgreSQL backup!]]` finds "Restoring a PostgreSQL backup". The key differs from the slug of the file name (`Slug`) in two ways:
   - **The key is not truncated.** Slugs stop at 80 characters, so two long titles that differ only after that point would match each other.
   - **The key keeps letters of every script.** Slugs drop letters outside the Latin alphabet, so `[[API 日本]]` would match "API 中国", and a title written only in such letters would have an empty slug. `save_note` refuses those titles, but `update_note` and hand-written notes do not.
4. **Every note is a candidate.** Its title is the `title` of its front matter or, without valid front matter, its file name, as `list_notes` shows it.
5. **Resolution:**
   - one candidate: the link points to it;
   - several: the candidates in the same project as the linking note win, by the `project` field. A note without a project prefers notes without a project;
   - still several: the link is **ambiguous**;
   - none: the link is **broken**.
6. **A target that ends in `.md` is a path,** relative to the root of the knowledge base, such as `[[projects/payments/runbooks/deploy.md|Deploy]]`. It is the way to make an ambiguous link exact without renaming a note. It is validated like every path received from a client (ADR-005) and is broken when no note is there. The assistant should use it only for ambiguous titles: unlike a title link, it breaks when the note moves.
7. **A heading after `#` is ignored.** `[[Restoring a PostgreSQL backup#Rollback]]` finds the note by the title before the `#`. Engrama does not check that the heading exists. A title that itself contains `#` is still found, because the whole target is tried first.
8. **Cases that need no special rule:**
   - **A project overview** is found by its title, which is the project name: `[[Payments Gateway]]`. If the title of the overview changes, links follow the title, not the folder name.
   - **A note linking to itself** resolves to itself, without a warning. Backlinks will leave it out.
   - **Two notes of one project with the same title in different type folders**, such as a "Deploy" runbook and a "Deploy" ADR, are ambiguous. The fix is a more specific title, or a link by path (rule 6).
   - **A `|` inside a title** cannot be typed in a link, because it ends the target. Punctuation does not count, so `[[A B]]` finds "A | B".
   - **A target whose key is empty,** such as `[[!!!]]`, matches nothing and is reported as broken, even when some titles also have an empty key.

### Writing

9. **`save_note` and `update_note` always write the note.** Broken and ambiguous links only add warnings to the successful result. They are not failures ([ADR-006](006-expected-failures-as-results.md)). Each warning says what to do: create the missing note, correct the target, or use a more specific title. An ambiguous link lists the paths of its candidates.
10. **A rename lists the notes that linked to the old title.** When `update_note` changes the key of a title, its response lists the notes whose links resolved to this note under the old title. Engrama does not rewrite them. The assistant can update them with `read_note` and `update_note` if the user wants. A change of case or punctuation keeps the key, so nothing is listed.
11. **No link index yet.** Links are resolved by scanning the files, as `list_notes` and `search_notes` do (ADR-004). The index of Phase 2 can take over.

### Moves

ADR-005 left open how links follow a move (Phase 2). With title links, a move does not break them, because the path is not in the link. Two cases remain:

- **A move between projects** can change which candidate wins under rule 5. `move_note` should report the links it changes, as `update_note` does for renames.
- **Renames** are the case that breaks links, and rule 10 covers them.

## Alternatives considered

### Links by path

`[[runbooks/deploy.md]]` or `[[projects/payments/runbooks/deploy.md]]`.

- Never ambiguous, and resolving it is a file lookup with no scan.
- Rejected by the user as the normal form, for readability: paths are long and repeat the type folder. They also break on every move, which would make `move_note` rewrite other notes. A path is accepted only as the way out of an ambiguous title (rule 6).

### Standard Markdown links

`[Restoring a backup](../runbooks/restoring-a-postgresql-backup.md)`.

- Work on GitHub, in every Markdown viewer and in editors, with no Engrama involved.
- Rejected because they are links by path, with the same problems, and relative paths depend on the folder of the linking note, so moving the linking note breaks them too. They are also the most verbose to write.

### A `related:` list in the front matter

`related: [Restoring a PostgreSQL backup, API outage on 2026-11-20]`.

- Structured: no scanning of the body and no code blocks to skip.
- Rejected because a link loses its context: the sentence that says why two notes are related. The list also drifts from the text, and the assistant has to maintain it on every update.

### Note identifiers

An `id:` field on every note, with links such as `[[n-7f3a2c]]`, or titles with a hidden identifier.

- Links survive renames and moves, and are never ambiguous.
- Rejected because the raw text becomes unreadable, which ADR-005 already refused for file names. Every note, hand-written ones included, would also need an identifier before it could be linked.

## Consequences

### Positive

- Links read naturally in the raw file and in the assistant's answers.
- Moving a note does not break its links.
- Saving never fails because of a link, so a plan can list specs that do not exist yet.
- A typo or a missing note is reported when it is written, not found months later.

### Negative and risks

- **Titles are not unique, so links can be ambiguous.** The warning lists the candidates, and the assistant either chooses a more specific title or writes the link by path (rule 6).
- **A new note can change where a link points without any warning.** A general note linking to `[[Deploy]]` resolves to the only "Deploy", in a project. Saving a general "Deploy" makes the link point to it instead, and saving a second "Deploy" in the same project makes links from that project ambiguous. Neither is reported to the note that holds the link. Reporting it would mean resolving every link of the knowledge base on each save, so it waits for the index of Phase 2.
- **Renames still break links.** They are listed, but fixing them is up to the assistant, one note at a time.
- **Every save and update reads every note**, where `save_note` only listed paths before. This is fine for a personal knowledge base and is what the Phase 2 index is for.
- **Indented code blocks are scanned for links.** A `[[...]]` inside one may produce a false warning.
- **Editors that resolve `[[...]]` by file name, such as Obsidian, will not find most targets,** because file names are slugs and links use titles.

### Follow-up work

- Implement link parsing and resolution in the core, and the warnings of `save_note` and `update_note`.
- Backlinks in `read_note`.
- Related notes suggested when saving.
- Report changed links in `move_note` and broken links in `delete_note` (Phase 2).
- Move link resolution to the index (Phase 2).
- With the index, report the links in other notes that a new note makes ambiguous or makes point elsewhere (Phase 2).

## Decided with the user

On 2026-12-20:

- **A path is the way out of ambiguity** (rule 6).
- **A heading in a link is ignored** (rule 7).
- **The matching key is not the slug:** it is not truncated and keeps letters of every script (rule 3).
- **Links changed by a new note are not reported until Phase 2,** when the index makes it cheap.

## Open questions

1. **Obsidian.** Should links resolve in Obsidian too? File names are slugs and links use titles, so that would need something extra, such as writing the title as an alias in the front matter.
