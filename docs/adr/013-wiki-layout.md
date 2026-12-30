# ADR-013: Wiki layout

- **Status:** Accepted
- **Date:** 2026-12-30

## Context

[ADR-011](011-global-wiki.md) put the wiki in a `wiki/` folder, with general subjects at `wiki/<slug of title>.md` and one page per project at `wiki/projects/<project>.md`. After using it, the user wants another layout: one main page that leads to everything, companies and other subjects in folders of their own, and no page that repeats the overview of a project.

The forces at play:

- **The wiki is read in Obsidian,** where the folder tree shows how the base is organized. The five category tags of ADR-011 do not show in it.
- **The categories are only guidance today.** No code checks the tags, so a page can have none, or several.
- **The server cannot create the main page.** A note titled "Wiki" goes to `wiki/wiki.md`. A `wiki.md` written by hand at the root can already be read, listed, searched, linked and updated, because notes are valid anywhere ([ADR-005](005-note-storage-with-the-git-command-line.md), rule 5).
- **A page that nothing links to is hard to find,** but ADR-011 says that the wiki changes only when the user asks.
- **Paths are identities,** and Engrama cannot move notes yet. If the path depends on a tag, changing the tag leaves the page in the wrong folder.
- **Some bases already have pages in the old layout.** They must stay valid.

## Decision

The page of a subject is now `overview-<subject>.md`, and `overview.md` is still recognized, which changes rules 3, 5, 6, 7, 10, 13 and 16, the diagram and the consequences that name the file: see [ADR-014](014-overview-file-names.md).

### The layout

1. **`wiki.md`, at the root of the base, is the wiki:** a summary, with links to everything else. There is one per base.
2. **There is no `wiki/` folder.** The categories are folders at the root, beside `projects/`.
3. **Each subject is a folder inside its category, with an `overview.md`:** `<category>/<subject>/overview.md`, where `<subject>` is the slug of the title. The tag of the page says its category:

   | Tag | Folder | What it is about |
   |---|---|---|
   | `conceito` | `conceitos/` | Technical concepts |
   | `pessoa` | `pessoas/` | People |
   | `empresa` | `empresas/` | Companies |
   | `ferramenta` | `ferramentas/` | Tools |
   | `processo` | `processos/` | Processes |

   Tags and folders are in Portuguese, the language of the user's notes. Every other tag stays free.
4. **A project has no wiki page.** Its overview, in the folder of the project, already says what it is and where it stands, and `wiki.md` links to it.

```text
wiki.md
empresas/
  acme/
    overview.md
conceitos/
  mtls/
    overview.md
projects/
  payments-gateway/
    overview.md
```

### Saving

5. **The tag decides the folder when the page is saved.** `save_note` has no parameter for the category. "Acme" with the tag `empresa` goes to `empresas/acme/overview.md`.
6. **The main page is saved with the title "Wiki" and no category tag.** What counts is the slug of the title, which must be `wiki`. With a category tag, "Wiki" is a subject like any other: with `conceito`, it goes to `conceitos/wiki/overview.md`.
7. **These are refused, without writing, and the message says what to correct:**
   - a page with no category tag and another title, or with more than one category tag. The message shows the five tags and how to save the main page;
   - a page with a `project`, whether or not that project exists. The message says that a project has no wiki page and that `wiki.md` links to its overview;
   - a second `wiki.md`. The message says to read the existing one and update it. It does not suggest another title, because the main page has only one.

   The first two do not depend on what the base holds, so they are reported together with the other problems of the call ([ADR-006](006-expected-failures-as-results.md), rule 3). A subject repeated in the same category follows the [repeated titles](005-note-storage-with-the-git-command-line.md#repeated-titles) of ADR-005.
8. **These are rules for saving, not for what a valid wiki page is.** Reading does not apply them, so pages in the old layout and pages written by hand stay valid.

### Updating

9. **After the page is saved, the folder decides.** When the tag and the folder disagree, the folder is right, because Engrama does not move notes.
10. **A note of type `wiki` at `<category>/<subject>/overview.md` must end each update with exactly one category tag, that of its folder.** Otherwise `update_note` refuses the change without writing, and the message says which tag to use and that Engrama does not move notes. Only the new text is checked, so a page written by hand with the wrong tag, or with invalid front matter, can be corrected.
11. **Any other wiki page is updated as before:** `wiki.md`, pages in the old layout, with or without a `project`, and pages written by hand elsewhere. Notes of other types are not affected, wherever they are.

### The main page

12. **The entry of a new page in `wiki.md` is part of the page that the user asked for.** The assistant adds it with `update_note`, without a separate request. In every other case, the wiki still changes only when the user asks.
13. **`save_note` says when the entry is missing.** When no link in `wiki.md` leads to the new page, the answer asks the assistant to add one and gives it ready, by path: `[[empresas/acme/overview|Acme]]`. When `wiki.md` is already listed among the notes waiting for the page ([ADR-008](008-links-between-notes.md), rule 15), that list says what to do and this notice is left out.
14. **`wiki.md` is never created without a request.** When it does not exist, the answer tells the assistant to let the user know, and not to create it on its own.
15. **The server never writes in `wiki.md` on its own.** It writes only the note that it was asked to save or update, as ADR-008 decides in rule 13.
16. **In `wiki.md`, projects are linked by path,** such as `[[projects/acme/billing/overview|Billing]]`. `wiki.md` has no project, so by rule 8 of ADR-008 a title shared by a company and a project goes to the company: `[[Acme]]` would lead to `empresas/acme/overview.md`, and nothing would say that the overview of the project "Acme" was left out. This is guidance for the assistant: the code does not check it.

### What the assistant is told

17. **The detail stays in the tool descriptions,** as in ADR-011:
    - the line about the wiki in the server instructions names `wiki.md`, says that it leads to the notes and changes only when the user asks, and does not get longer;
    - the description of `save_note` says where each page goes and with which tag, how to create the main page, that a project has no page and is linked by path in `wiki.md`, the four sections of a page and the rule about people. It stays under 2,000 characters;
    - the description of `update_note` says that the category of a wiki page does not change;
    - the guidance of the type `wiki` no longer names a project as a subject, and still says that the overview of a project has the type `project`.

### The name `wiki`

18. **`wiki` stays reserved for new projects and groups** ([ADR-012](012-project-groups.md), rule 6), although no new note goes to a folder with that name, because bases in the old layout still have one. The names of the categories are not reserved: those folders exist only at the root.

### What this amends

| Rule | Change |
|---|---|
| ADR-005, "The type of a note defines its folder" | For a wiki page, the category tag defines the folder and the title names it. The main page is always `wiki.md` (rules 1, 3 and 5) |
| ADR-005, rule 4 | A new wiki page has no `project`, so the exception made by ADR-011 ends: every new note with a `project` goes to the folder of that project (rules 4 and 7) |
| ADR-011, rule 2 | There is still one wiki per base, but it is `wiki.md` and the category folders, not `wiki/` (rules 1 and 2) |
| ADR-011, rule 3 | The category tag decides the path, and a `project` is refused (rules 3, 5 and 7) |
| ADR-011, rule 4 | A wiki page still never creates a project. Nothing new goes to `wiki/projects/` (rule 4) |
| ADR-011, rule 5 | A project has no wiki page, so the rule of one per project and its message no longer apply. The page with a message of its own is now `wiki.md` (rules 4 and 7) |
| ADR-011, rule 6 | No page counts as the wiki page of a project. One in `wiki/projects/` is an ordinary page in the old layout (rules 4 and 11) |
| ADR-011, rule 8 | A wiki page summarizes a subject, not a project. The overview is the only page about the project as a whole (rule 4) |
| ADR-011, rule 9 | The five tags are the same, but they define the folder, and the code checks them (rules 3, 7 and 10) |
| ADR-011, rule 10 | It no longer applies: there is no wiki page of a project whose title could repeat that of the overview. Projects are linked by path instead (rule 16) |
| ADR-011, rule 11 | The start page is `wiki.md`, and the server knows its path. What it holds is still up to the user (rules 1, 6 and 13) |
| ADR-011, rule 13 | The entry of a new page in `wiki.md` is part of the request for that page (rule 12) |
| ADR-011, rule 14 | The instructions name `wiki.md`, and the descriptions of `save_note` and `update_note` explain the new layout, without the advice on the title (rule 17) |
| ADR-012, rule 8 | The exception for wiki pages ends: a new one has no `project` (rules 4 and 7) |
| ADR-012, rule 18 | The projects of a group have no wiki pages to leave out of the list, except those in the old layout (rule 4) |

These consequences change with the rules:

| Consequence | Change |
|---|---|
| ADR-011, one place to start reading, about a subject or a project | The place is `wiki.md`, which leads to the subjects and to the overviews of the projects |
| ADR-011, no two competing pages of a project | There is none. The overview is the only one |
| ADR-011, moving a project to another group does not move its wiki page | There is no page to move, but the link in `wiki.md` is by path and must follow the overview |
| ADR-011, the page is not listed with the folder of its project | It holds only for pages in the old layout |
| ADR-011, renaming a project requires moving its wiki page | It holds only for pages in the old layout. The link in `wiki.md` must follow the new path |
| ADR-011, tags and titles can be wrong | The category tag is checked when a page is saved and updated. The code still cannot tell whether the category suits the subject |
| ADR-012, the risk of moving a project to another group, "The project's wiki page does not move" | There is no page. The link in `wiki.md` breaks like any other stored link to the notes of the project |

The rest of the three ADRs holds, including what a wiki page may say about a person (ADR-011, rule 12).

## Alternatives considered

### Keeping the `wiki/` folder

`wiki/empresas/acme/overview.md`, with the categories inside `wiki/`.

- The whole wiki stays in one folder, which can be listed by path, and the root has fewer folders.
- Rejected by the user, who wants the categories at the root, beside `projects/`, and `wiki.md` as the wiki.

### A field or a parameter for the category

`category: empresa` in the front matter, or a `category` parameter in `save_note`.

- The category is explicit, and tags stay entirely free.
- Rejected because the five tags already exist and say the same thing. A second place for the category could disagree with the tag, and adds one more thing for the assistant to fill in.

### The server writing in `wiki.md` on its own

- No page would ever be missing from it, with no work for the assistant.
- Rejected because `wiki.md` is text organized by the user, and Engrama has no LLM to tell where an entry belongs or what to say about it. It would also break the rule that Engrama never edits a note other than the one being written (ADR-008, rule 13).

## Consequences

### Positive

- The folder tree in Obsidian shows the subjects by category, beside the projects.
- A page saved by Engrama is always in the folder of its tag, and an update through Engrama cannot separate them.
- The overview is the only page to keep up to date about a project.
- A new page is not forgotten outside `wiki.md` without the assistant being told.

### Negative and risks

- **Pages in the old layout are not migrated.** They can still be read and updated where they are. Saving the same subject again creates a second page, because the path is another: `wiki/mtls.md` does not stop `conceitos/mtls/overview.md`. Whoever has such pages should move them by hand, and correct their tags and the links to them, before saving the same subjects.
- **No folder holds the whole wiki.** Listing by folder shows one category at a time. Only the filter `type: wiki` shows all of it.
- **Many files are called `overview.md`.** Links show the title, but the tree and the tabs of Obsidian show "overview", as they already do for projects.
- **The root has more folders,** with names in Portuguese beside names in English, such as `projects` and `runbooks`.
- **The same subject can have a page in two categories,** because the paths are different. A link by title between them can be ambiguous.
- **Changing the category of a page is manual work.** The user has to move the folder and change the tag, and the stored links to the page follow only if the move is made in Obsidian with its link settings turned on.
- **The entry in `wiki.md` depends on the assistant,** which can ignore the notice. The page is saved all the same.
- **A link by title to a project in `wiki.md` can lead to a company without a warning,** when the assistant does not follow rule 16.

## Decided with the user

On 2026-12-30:

1. **`wiki.md`, at the root, is the wiki,** and there is no `wiki/` folder (rules 1 and 2).
2. **The categories are at the root, beside `projects/`,** and each subject is a folder with an `overview.md` (rules 2 and 3).
3. **Projects have no wiki page.** `wiki.md` links straight to their overviews (rule 4).
4. **The other four categories follow the format of the companies,** such as `pessoas/<name>/overview.md` (rule 3).
