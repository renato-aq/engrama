# ADR-008: Links between notes

- **Status:** Accepted
- **Date:** 2026-12-21

## Context

Phase 1.5 is about organizing and correlating notes. Today a note can only refer to another in prose, or by a path copied from a tool result, and nothing checks that the other note exists. A plan cannot point to the ADR behind it, and a runbook cannot point to the incident that led to it, in a way that Engrama understands.

The user decided two things:

- **Notes are linked by title.** The assistant writes `[[Note title]]`, because a title reads better than a path and is what the assistant and the user know.
- **Links must work in Obsidian,** so that the notes repository can be opened there as a vault.

These two pull against each other. Obsidian resolves `[[target]]` to a file, by its name or by its path from the root of the vault. It does not resolve a target by the `title` of the front matter, and an alias only feeds the autocomplete, which inserts `[[file|alias]]`: the Obsidian documentation says the alias is deliberately not used as the link destination. Engrama's file names are slugs ([ADR-005](005-note-storage-with-the-git-command-line.md)), every plan is `plan.md` and every project overview is `overview.md` ([ADR-007](007-plans-and-specs.md)), so a `[[Note title]]` stored as written never resolves in Obsidian.

The other forces at play:

- **Titles are not identities.** Paths are (ADR-005), and titles repeat: two projects can each have a "Deploy" runbook. `update_note` can also change a title without changing the path.
- **Links are written before their targets exist.** A plan lists its specs before they are saved.
- **Engrama has no LLM.** It cannot rewrite prose, but resolving a title to a path is deterministic.
- **Reading is permissive** (ADR-005). Hand-written notes and notes without valid front matter exist.
- **There is no index until Phase 2** ([ADR-004](004-hexagonal-architecture-with-lightweight-cqrs.md)). Listing and searching already read every file.

## Decision

**The assistant writes links by title. Engrama resolves each one when the note is written and stores it by path, with the title as the shown text.** `[[Payments Gateway]]` is stored as `[[projects/payments-gateway/overview|Payments Gateway]]`.

### What the assistant writes

1. **A link is `[[target]]` or `[[target|shown text]]` in the body of a note.** The target is on one line and not empty, and the first `|` ends it. The front matter is not scanned.
2. **The target is normally a title.** It may also be the path of a note, with or without `.md`, which is how stored links look and how an ambiguous title is made exact.
3. **A heading may follow `#`,** as in `[[Restoring a PostgreSQL backup#Rollback]]`. It is kept in the stored link. Engrama does not check that the heading exists.
4. **Code is not linked.** Text inside fenced code blocks (between ```` ``` ```` or `~~~` lines) and inline code spans is ignored, so notes can document the syntax itself. Indented code blocks are not detected: telling them apart from indented list text needs a Markdown parser.

### Resolving a target

5. **A path wins.** If the target, without its heading and with `.md` added when missing, is the path of an existing note, the link points to that note. The path is validated like every path received from a client (ADR-005).
6. **Otherwise the target is a title, compared by a key:** case, accents and punctuation do not matter, so `[[restoring a postgresql backup!]]` finds "Restoring a PostgreSQL backup". The key is not the slug of the file name (`Slug`):
   - **it is not truncated.** Slugs stop at 80 characters, so two long titles that differ only after that point would match each other;
   - **it keeps letters of every script.** Slugs drop letters outside the Latin alphabet, so `[[API 日本]]` would match "API 中国".
7. **Every note is a candidate.** Its title is the `title` of its front matter or, without valid front matter, its file name, as `list_notes` shows it.
8. **Choosing among candidates:**
   - one candidate: the link points to it;
   - several: the candidates in the same project as the linking note win, by the `project` field. A note without a project prefers notes without a project;
   - still several: the link is **ambiguous**;
   - none: the link is **unresolved**.

### What is stored

9. **A resolved link is stored as `[[path|shown text]]`,** where the path is relative to the root of the knowledge base, without `.md`, and the heading, if any, follows the path: `[[runbooks/restoring-a-postgresql-backup#Rollback|Restoring a PostgreSQL backup]]`.
10. **The shown text** is the one the assistant gave after `|`. Without it, it is the title of the target note as it is when the link is resolved, not the text that was typed. A title that cannot be written inside a link, because it contains `]]` or a line break, is replaced by the typed target.
11. **A link that is already stored by path is left as it is,** with its shown text. Writing the same note again changes nothing, so the rewrite is idempotent.
12. **An ambiguous or unresolved link is stored as written,** and resolved the next time the note is written, if by then it has exactly one target.
13. **Only `save_note` and `update_note` rewrite links, and only in the note being written.** Engrama never edits another note, and `read_note` returns the file as it is. A note edited by hand keeps its links as typed until it is written through Engrama.

### What the tools answer

14. **Writing never fails because of a link.** The note is saved, and the successful result adds, when there is something to say:
    - the links that were resolved and rewritten, so that the assistant knows the stored text differs from what it sent;
    - the unresolved links, with what to do: create the missing note or correct the title;
    - the ambiguous links, with the paths of the candidates, so that the assistant can write the link by path.
    These are not failures ([ADR-006](006-expected-failures-as-results.md)).
15. **Saving a note reports the notes that were waiting for it.** When other notes hold unresolved links whose key matches the title of the note just saved, the result lists them. The assistant can write them again with `read_note` and `update_note`, which resolves the links. This is what makes "save the plan, then its specs" end with working links.
16. **No link index yet.** Titles and pending links are found by scanning the files, as `list_notes` and `search_notes` do (ADR-004). The index of Phase 2 can take over.

### Renames and moves

- **Changing the title of a note does not break links to it,** because they hold its path. Their shown text keeps the old title until the linking note is edited. Engrama does not refresh it.
- **Moving a note breaks the links to it,** because they hold its old path. ADR-005 left open how links follow a move: `move_note` (Phase 2) rewrites the stored links in the other notes, which is a mechanical change of path, and `delete_note` reports the links it breaks. A note moved by hand leaves broken links, which are reported as unresolved the next time the linking note is written. Obsidian updates links itself when the move is made inside it.

### Obsidian

- Stored links are vault-relative paths with shown text, a form Obsidian documents and renders as the title.
- Obsidian should be set to create new links as **absolute paths in the vault**, so that links created or updated there keep the stored form. A link by shortest path, such as `[[overview|Payments Gateway]]`, is not a path from the root, so Engrama reports it as unresolved.
- Links that are still unresolved or ambiguous appear in Obsidian as links to notes that do not exist. Clicking one there creates an empty file named after the title, outside the layout of ADR-005.

## Alternatives considered

### Store the link as written, by title

`[[Restoring a PostgreSQL backup]]` in the file, resolved every time it is read. This was the first version of this decision.

- The raw file is the most readable, and moving a note never breaks a link.
- Rejected because it cannot work in Obsidian, which resolves by file name and path. It also had two problems that storing the path removes: a rename broke every link to the note, and a new note with the same title could silently change where an old link pointed.

### The title as an alias in the front matter

`aliases: [Restoring a PostgreSQL backup]` in every note, with links stored by title.

- Would keep title links in the file.
- Rejected because it does not work: Obsidian uses aliases only for autocomplete and inserts `[[file|alias]]`. A raw `[[alias]]` is not resolved to the note. It would also add a field to every note, the existing ones included.

### File names that are the titles

`Restoring a PostgreSQL backup.md`, so that `[[Restoring a PostgreSQL backup]]` resolves in Obsidian as written.

- Title links work in both without any rewrite.
- Rejected because it undoes ADR-005: slugs keep paths safe, stable and readable in citations, and titles from an LLM would become file names. Every existing note would be renamed, plans and overviews would lose their fixed names, and repeated titles would still be ambiguous.

### The assistant writes the path

`[[projects/payments/runbooks/deploy|Deploy]]` typed by the assistant.

- Nothing to rewrite, and never ambiguous.
- Rejected as the normal form because the assistant thinks in titles and would have to look up or guess every path. It stays available, and it is how an ambiguous title is made exact.

### Standard Markdown links

`[Restoring a backup](../runbooks/restoring-a-postgresql-backup.md)`.

- Work on GitHub and in every Markdown viewer.
- Rejected because relative paths depend on the folder of the linking note, so moving the linking note breaks them too, and they are the most verbose to write.

### A `related:` list in the front matter

- Structured: no scanning of the body and no code blocks to skip.
- Rejected because a link loses its context: the sentence that says why two notes are related. The list also drifts from the text.

### Note identifiers

An `id:` field on every note, with links such as `[[n-7f3a2c]]`.

- Links survive renames and moves.
- Rejected because the raw text becomes unreadable, which ADR-005 already refused for file names, and Obsidian would not resolve them either.

## Consequences

### Positive

- The assistant links by title, without knowing paths.
- Links work in Obsidian and render as titles.
- A stored link points to one note for good: a rename does not break it, and a new note with the same title does not redirect it.
- Backlinks become a comparison of paths, with no title to resolve.
- Saving never fails because of a link, so a plan can list specs that do not exist yet, and saving each spec says which notes were waiting for it.

### Negative and risks

- **The stored text differs from what the assistant sent.** Engrama rewrites part of a note's body, which it did not do before. The result says so, and the revision check of `update_note` still protects against lost changes.
- **The raw file is less readable** than with title links: each link carries a path.
- **Moving a note by hand breaks the links to it** until `move_note` exists. Renaming the folder of a plan or a project breaks the links to every note inside it.
- **Shown text goes stale** when the target is renamed.
- **Unresolved links stay unresolved until their note is written again.** Rule 15 tells the assistant, but nothing forces the update.
- **Every save and update reads every note,** where `save_note` only listed paths before. This is fine for a personal knowledge base and is what the Phase 2 index is for.
- **A title that is also the path of a note is read as the path.** A note titled `runbooks/deploy` cannot be linked by title while `runbooks/deploy.md` exists.
- **Indented code blocks are scanned for links.** A `[[...]]` inside one may be rewritten or reported.
- **Obsidian needs one setting** to keep creating links in the stored form.

### Follow-up work

- Implement link parsing, resolution and rewriting in the core, and the additions to the results of `save_note` and `update_note`.
- Backlinks in `read_note`.
- Related notes suggested when saving.
- Rewrite links in `move_note` and report broken links in `delete_note` (Phase 2).
- Move link resolution to the index (Phase 2).
- A command that resolves the pending links of every note, for notes edited by hand (later).

## Decided with the user

On 2026-12-20 and 2026-12-21:

- **Links are written by title.**
- **Links work in Obsidian:** Engrama stores them by path with the title as shown text.
- **A path is accepted as a target,** which is the way out of an ambiguous title.
- **A heading in a link is kept and not checked.**
- **The matching key is not the slug:** it is not truncated and keeps letters of every script.
- **Reporting links that a new note makes ambiguous waits for Phase 2.** With stored paths this only concerns links that are still unresolved.
