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

A project overview is now `overview-<project>.md`, which changes the context, the example below, rule 5, "Obsidian" and the alternative about file names: see [ADR-014](014-overview-file-names.md).

**The assistant writes links by title. Engrama resolves each one when the note is written and stores it by path, with the title as the shown text.** `[[Payments Gateway]]` is stored as `[[projects/payments-gateway/overview|Payments Gateway]]`.

### What the assistant writes

1. **A link is `[[target]]` or `[[target|shown text]]` in the body of a note.** The target is on one line and not empty, and the first `|` ends it. The separator may also be written `\|`, as a table cell needs. The target is trimmed. The shown text is kept as written, and a blank one counts as none. In `[[a [[b]]` the link is the innermost one, as in Obsidian. The front matter is not scanned.
   - **Not links:** a link escaped as `\[[...]]`, and a link followed by `(`, which is the text of a Markdown link such as `[[1]](https://example.com)`.
   - **A target that starts with `#`,** such as `[[#Rollback]]` or `[[#^block]]`, points inside the note that holds it. It is left as written and not reported.
   - **Embeds.** `![[target]]` of a note is a link like any other and keeps its `!`, in the stored text and in the reports. An embed whose target has a file extension other than `.md`, such as `![[diagram.png]]`, is an attachment: it is left as written and not reported.
2. **The target is normally a title.** It may also be the path of a note, with or without `.md`, which is how stored links look and how an ambiguous title is made exact.
3. **A heading may follow `#`,** as in `[[Restoring a PostgreSQL backup#Rollback]]`. It is kept in the stored link. Engrama does not check that the heading exists. Because `#` can also be part of a title, as in "C# tips", the whole target is tried as a title first, then the target cut at each `#`, from the last one; the first cut that matches a title wins. So `[[Deploy#Rollback]]` goes to a note titled "Deploy rollback" if one exists, and `[[C# tips]]` goes to the heading "tips" of a note titled "C" when no note is titled "C# tips". A path is cut at its first `#`.
4. **Code is not linked.** Text inside fenced code blocks (between ```` ``` ```` or `~~~` lines) and inline code spans is ignored, so notes can document the syntax itself.
   - A fence is detected at any indentation, after spaces, tabs and block quote markers (`>`), so fences inside list items and quotes count. Erring towards "this is code" only leaves text untouched.
   - A backtick line whose rest holds a backtick, such as ```` ```[[Note]]``` is the syntax ````, is inline code, not a fence.
   - A fence that is never closed hides the rest of the body.
   - An inline code span is recognized within one line.
   - Not detected: indented code blocks without a fence, HTML comments and code spans that cross lines. Telling them apart needs a Markdown parser.

### Resolving a target

5. **A path wins.** If the target, without its heading and with `.md` added when missing, is the path of an existing note, the link points to that note. The path is validated like every path received from a client (ADR-005), so a target that would leave the knowledge base is read as a title. Paths are compared exactly, case included.
   - **A target with folders whose segments are all slugs,** such as `runbooks/old-deploy`, optionally ending in `.md`, is a path and only a path: when no note is there, the link is unresolved, and it is never read as a title. This keeps a stored link whose note was moved or deleted from finding another note by its words. Titles with a slash, such as "CI/CD pipeline", are not all slugs and are read as titles.
   - **A target of one segment** with no note at that path, such as `[[overview]]`, is read as a title.
6. **Otherwise the target is a title, compared by a key:** case, accents and punctuation do not matter, so `[[restoring a postgresql backup!]]` finds "Restoring a PostgreSQL backup". The key is not the slug of the file name (`Slug`):
   - **it is not truncated.** Slugs stop at 80 characters, so two long titles that differ only after that point would match each other;
   - **it keeps letters of every script.** Slugs drop letters outside the Latin alphabet, so `[[API 日本]]` would match "API 中国". Only the combining accents of Latin, Greek and Cyrillic (U+0300 to U+036F) are dropped; marks of other scripts, such as the Japanese voicing marks, change the letter and are kept.
7. **Every note is a candidate.** Its title is the `title` of its front matter or, without valid front matter, its file name, as `list_notes` shows it. A note without valid front matter has no project, as for the `project` filter of `list_notes`, even when it sits in a project's folder.
8. **Choosing among candidates:**
   - one candidate: the link points to it, even when its title differs from the typed one in punctuation (rule 6);
   - several: a title equal to the typed target, ignoring case, wins first. Among what is left, the candidates in the same project as the linking note win, by the `project` field. A note without a project prefers notes without a project;
   - still several: the link is **ambiguous**. The candidates listed are those of the same project when several of them tie, and all of them otherwise;
   - none: the link is **unresolved**.

### What is stored

9. **A resolved link is stored as `[[path|shown text]]`,** where the path is relative to the root of the knowledge base, without `.md`, and the heading, if any, follows the path: `[[runbooks/restoring-a-postgresql-backup#Rollback|Restoring a PostgreSQL backup]]`. The separator is `\|` when the link was written with it, or when the link is in a row of a Markdown table, so that the cell is not split: a row that starts with `|`, or a line of a block that holds a delimiter row such as `|---|---|`, also inside a block quote or an Obsidian callout.
10. **The shown text** is the one the assistant gave after the separator. Without it, it is the title of the target note as it is when the link is resolved, not the text that was typed. A title that cannot be written inside a link, because it contains `]]`, `[[` or a line break, ends with `]`, or contains `|` in a table, is replaced by the typed target.
11. **A link that is already stored by path is left as it is,** with its shown text. Writing the same note again changes nothing, so the rewrite is idempotent. A link written by path but not in the stored form, such as `[[runbooks/deploy.md]]` or `[[runbooks/deploy]]` without shown text, is rewritten to the stored form.
12. **An ambiguous or unresolved link is stored as written,** and resolved the next time the note is written, if by then it has exactly one target.
13. **Only `save_note` and `update_note` rewrite links, and only in the note being written.** Engrama never edits another note, and `read_note` returns the file as it is. A note edited by hand keeps its links as typed until it is written through Engrama. `update_note` rewrites only the body: the front matter is kept byte for byte.

### What the tools answer

14. **Writing never fails because of a link.** The note is saved, and the successful result adds, when there is something to say:
    - the links that were resolved and rewritten, so that the assistant knows the stored text differs from what it sent;
    - the unresolved links, with what to do: create the missing note or correct the title;
    - the ambiguous links, with each candidate written as a stored link, so that the assistant can write the link by path.
    These are not failures ([ADR-006](006-expected-failures-as-results.md)). Each link is listed once, and only when its text changed or it could not be resolved.

    **The length limit holds for the stored body.** A body that the stored paths push over 100,000 characters is refused, with a message that says how many characters the stored links add. Otherwise a note could be saved and then never be written again with its own text.
15. **Saving a note reports the notes that were waiting for it.** A note was waiting when one of its links, resolved with that note's own project, now points to the note just saved and is not yet in its stored form. The result lists such notes. The assistant can write them again with `read_note` and `update_note`, which resolves the links. This is what makes "save the plan, then its specs" end with working links. `update_note` reports waiting notes too, but only when the key of the title changes; with the same title it would repeat the same list on every update.
16. **No link index yet.** Titles, pending links and backlinks are found by scanning the files once per write and once per `read_note`, as `list_notes` and `search_notes` do (ADR-004). The index of Phase 2 can take over.

### Backlinks

`read_note` also lists the notes that link to the note read, by path and title, in path order, at most 50 with the total beyond that. A backlink is a link whose target, without its heading and with `.md` added when missing, is the path of the note read: a comparison of paths, with no title resolved. A heading or an embed of the note still counts. The note itself, links still written by title (which `save_note` reports as waiting, rule 15), and whatever the extraction skips do not count. The list comes in the header of the result, before the blank line after which the note's text starts, so that it is never passed back to `update_note`. Links are read in the body; for a note with invalid front matter, after that front matter.

When another note cannot be read, `read_note` still returns the note read and says that its backlinks could not be listed. A path spelled in another case, which reads the note on a file system that ignores case, is answered for the note's real path, backlinks included.

### Related notes

After a successful write, `save_note` and `update_note` suggest at most five existing notes that may be related to the one written, best match first, so that the assistant can link those it knows nothing about. The result says to add a link only where the relation is real. Related notes come last, after the link reports.

- **A port.** The similarity is behind `IRelatedNotes` in the core. Its only implementation, `KeywordRelatedNotes`, is pure and uses the matching of `search_notes`. Phase 2 replaces it with a semantic similarity that reads the index, across the process boundary (ADR-004), without touching the tools. It is given the notes of the write's single scan (rule 16), and the query carries the body for such an adapter. An adapter that crosses a process boundary must enforce its own time limit, because the write waits for it.
- **The query** is the title and the tags of the note. The body is left out: its headings are mostly the sections of the template, shared by every note of a type, and its words would make long notes look related to everything. Common words of English and Portuguese (articles, prepositions, pronouns, and verbs such as "use" or "usar"), and terms made only of digits, such as spec numbers and dates, are left out too. Terms shorter than four letters match only whole words, so "ci" does not find "circuit".
- **Similar enough** means one of:
  - containing at least two terms of the query, at least one of them in the title or tags;
  - sharing one term with the note in the title or tags of both, when that term is rare in the base: in the title or tags of at most three notes or a tenth of them, whichever is more, counted on the scan in memory. A rare word, such as "mTLS" in an English and a Portuguese note on the same subject, is the strongest sign a keyword method has.

  A single word common in the base, or words shared only in the body or the path, give no suggestion.
- **Order:** more terms, then a higher score (title and tags weigh more than the path and the body), then the same project, then the path. The project only breaks ties.
- **Left out:** the note itself, and the notes it already links to by path.
- **`update_note`** suggests again only when the words of the title and the tags changed, compared as a set, or when the note had no valid front matter before, because they are the whole query: otherwise every edit would repeat the same list. Reordered tags or a change of case do not count.
- **A failure never hides the write.** The note is already saved; the result simply has no related notes, and the MCP server logs the cause, so that a similarity that keeps failing does not look like "nothing is related". Catching the failure departs from [ADR-006](006-expected-failures-as-results.md), under which handlers do not catch exceptions to turn them into results, because the write has already happened. `read_note` departs from it the same way when the backlinks cannot be listed. A cancellation requested by the caller still ends the call, although the note is stored.
- **Limits:** words match by their start, as in search, with no stemming, so "rotating" does not find "rotation", and a subject written in two languages is found only through a word they share.

### Renames and moves

- **Changing the title of a note does not break links to it,** because they hold its path. Their shown text keeps the old title until the linking note is edited. Engrama does not refresh it.
- **Moving a note breaks the links to it,** because they hold its old path. ADR-005 left open how links follow a move: `move_note` (Phase 2) rewrites the stored links in the other notes, which is a mechanical change of path, and `delete_note` reports the links it breaks. A note moved by hand leaves broken links, which are reported as unresolved the next time the linking note is written. Obsidian updates links itself when the move is made inside it.

### Obsidian

- Stored links are vault-relative paths with shown text, a form Obsidian documents and renders as the title.
- Obsidian should be set to create new links as **absolute paths in the vault**, so that links created or updated there keep the stored form. The other formats are not paths from the root. A relative link with folders, such as `[[runbooks/deploy|Deploy]]` inside a project, is read as a path from the root (rule 5): unresolved, or a link to the note at that path from the root if there is one. A link by file name alone, such as `[[overview|Payments Gateway]]`, is read as a title (rule 5), so it may point to a different note than in Obsidian.
- Links in tables are stored with `\|`, which Obsidian and GitHub both read as the separator inside a table cell.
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
- **Every save, update and `read_note` reads every note,** where `save_note` only listed paths and `read_note` read one file before. This is fine for a personal knowledge base and is what the Phase 2 index is for.
- **A title that is also the path of a note is read as the path.** A note titled `runbooks/deploy` cannot be linked by title while `runbooks/deploy.md` exists, and a title made only of slugs and slashes, such as "and/or", can never be linked by title (rule 5).
- **Titles that differ only in punctuation share a key.** "C#" and "C++" both give `c`, and ".NET" gives `net`. Between several candidates the exact title wins (rule 8), but a single candidate is accepted: with only "C++ guide" in the base, `[[C# guide]]` points to it. The result shows the rewrite.
- **Case is not fully ignored outside ASCII.** The key lowercases each letter, which is not case folding: `[[ΟΔΟΣ]]` does not find "Οδός", because of the final sigma, and "Straße" and "STRASSE" differ.
- **Some text is scanned although it is not prose:** indented code blocks without a fence, HTML comments such as `<!-- [[Deploy]] -->`, and code spans that cross a line. A `[[...]]` in them may be rewritten or reported.
- **An attachment is told apart by its extension:** one to five letters or digits after the last dot, other than `md`. An embed of a note whose title ends that way, such as `![[Release v1.2]]`, is left as an attachment.
- **Obsidian needs one setting** to keep creating links in the stored form.

### Follow-up work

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

## Decided during implementation

On 2026-12-21, after the review of the implementation:

- **Tables:** `\|` is a separator, and stored links use it when they had it or sit in a table row (rules 1 and 9).
- **Fences:** detected at any indentation and in block quotes; a backtick line with a backtick after the marker is inline code (rule 4).
- **Links inside the note,** `[[#Heading]]`, are left as written and not reported (rule 1).
- **The length limit applies to the stored body,** with the characters added by the stored links in the message (rule 14).
- **A target with folders, all slugs, is a path and only a path;** one segment with no note is read as a title (rule 5).
- **Waiting notes** are those whose link now resolves to the new note and is not yet stored (rule 15).
- **Not links:** an escaped `\[[...]]` and a link followed by `(`. An embed of a note is resolved and keeps its `!`; an embed of an attachment is left alone (rule 1).
- **Between several candidates, the exact title wins,** ignoring case, before the project decides. The key does not change, nor does its case handling (rules 6 and 8).
- **Smaller choices of the first implementation:** `#` in titles (rule 3), the candidates listed for an ambiguous link (rule 8), notes without front matter having no project (rule 7), path links normalized to the stored form (rule 11), the innermost link winning and trimming (rule 1), the extra titles that cannot be shown (rule 10), and `update_note` reporting waiting notes only when the key of its title changes (rule 15).
