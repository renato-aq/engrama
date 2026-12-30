# ADR-011: Global wiki

- **Status:** Accepted
- **Date:** 2026-12-30

## Context

Each note holds one thing: a decision, a runbook, a study. Nothing sums up what the knowledge base knows about a subject, such as a technology, a company or a project, or shows where to start reading. The user wants a wiki: a summary of the base and a guide for moving around it, read in Obsidian.

The forces at play:

- **The layout has no place for it.** The type defines the folder, and a note with a `project` goes to that project's folder ([ADR-005](005-note-storage-with-the-git-command-line.md), rule 4). Wiki pages about projects should be together with the rest of the wiki.
- **It must not compete with existing types.** `reference` and `study` already hold detail, and the overview already describes a project.
- **Links are the way to the notes.** They are stored by path and work in Obsidian ([ADR-008](008-links-between-notes.md)).
- **A wiki talks about people,** and the server instructions forbid storing personal data of other people.
- **The server instructions have a limit in practice.** Measured in Claude Code, only the first 4,096 characters reach the assistant. They have about 4,850 today, so the lines of `plan` and `spec` are already cut, and only about 230 characters are left before the line of `reference` is cut too. Tool descriptions of more than 2,000 characters arrive whole.

## Decision

The layout of the wiki changed later. It amends rules 2 to 6, 8 to 11, 13 and 14 and the consequences that follow from them: see [ADR-013](013-wiki-layout.md).

The project overview in the diagram below is now `overview-<project>.md`: see [ADR-014](014-overview-file-names.md).

### The type and its paths

1. **A new type, `wiki`.** A wiki page summarizes what is known about a subject and leads to the notes that hold the detail.
2. **There is one wiki per knowledge base,** in `wiki/` at the root. Bases are isolated ([ADR-009](009-separate-knowledge-bases.md)), so each has its own wiki.
3. **The `project` field decides the path:**
   - without it, the page is about a general subject and goes to `wiki/<slug of title>.md`;
   - with it, the page is the wiki page of that project and goes to `wiki/projects/<project>.md`, whatever its title is and whether or not the project is in a group ([ADR-012](012-project-groups.md)).

   This amends rule 4 of ADR-005: a wiki page is the only note with a `project` that is not stored in the folder of its project. The rest of that rule holds: the project must exist, otherwise `save_note` fails and lists the existing ones.
4. **A wiki page never creates a project.** `wiki/projects/` is not read as a folder of projects.

```text
projects/
  payments-gateway/
    overview.md
wiki/
  mtls.md
  projects/
    payments-gateway.md
```

### One page per project

5. **A project has one wiki page, guaranteed by its path.** Saving a second one is refused, whatever its title, and nothing is written. The message is its own: it gives the path of the existing page and says to read it with `read_note` and update it with `update_note`. It does not suggest a more specific title, as the message for repeated titles does, because another title would lead to the same path. A repeated title of a general subject follows the rules of ADR-005.
6. **The page in `wiki/projects/` is the one that counts** when another wiki page of the same project was written by hand elsewhere.

### Content

7. **The template has four sections:** Summary, What we know, Related notes, Open questions.
8. **The wiki summarizes and points; it does not hold the detail:**

   | Type | What it holds |
   |---|---|
   | `wiki` | A summary of what is known about a subject or project, with links to the notes |
   | `project` (the overview) | What the project is and where it stands |
   | `reference` | How a system, module or domain works, in detail, to consult |
   | `study` | What the user learned from a source, written up |

9. **A page about a general subject has one of five fixed tags:** `conceito` (technical concepts), `pessoa` (people), `empresa` (companies), `ferramenta` (tools) and `processo` (processes). They are written exactly like this, in Portuguese, the language of the user's notes. This is guidance: the code does not validate them.
10. **The title of a project's page differs from the title of its overview,** such as "Payments Gateway wiki" for the project "Payments Gateway". With the same title, `[[Payments Gateway]]` would be ambiguous (ADR-008, rule 8). This is guidance too: the code does not validate it.
11. **A start page is content, not a rule of the server.** The user can keep a page that lists the subjects by category and the projects by group. The code does not know about it.
12. **About a person, a wiki page may hold only the name and the context of that person in the user's life,** such as "intern on the payments team". Contact details, documents and sensitive matters stay forbidden, and in every other type personal data of other people stays forbidden as before.
13. **The wiki changes only when the user asks.** Neither the server nor the assistant updates it on its own.

### What the assistant is told

14. **The detail goes in the tool descriptions, not in the server instructions:**
    - the instructions get one line about the wiki (it summarizes and leads to the notes, and changes only when the user asks), one line about groups (ADR-012) and the exception for people (rule 12). Together they add at most 230 characters;
    - the description of `save_note` holds the five tags (rule 9) and the advice on the title (rule 10), and stays under 2,000 characters.
15. **`wiki` is declared between `note` and `project`,** so its line comes after that of `note` in the list of types. The guidance of `wiki` tells it apart from `reference`, `study` and `project`. The guidance of the other types does not change, because it would use up the space.
16. **In a base without a name, the instructions up to the end of the line of `reference` fit in 4,096 characters.** A test checks it.

## Alternatives considered

### A wiki inside each project

`projects/<project>/wiki/`, next to the project's other notes.

- Everything about the project stays in one folder, with no exception to ADR-005.
- Rejected because the user wants one wiki to move around the whole base. General subjects, such as a company or a tool, belong to no project and would need a second place.

### A wiki that is only an index

Pages made only of links.

- Little to write, and little to go stale.
- Rejected because it would not say what is known: the user wants a summary as well as a guide, and folders and `list_notes` already list notes.

### A wiki generated by the server

- Always up to date, with no work for the user.
- Rejected because Engrama has no LLM of its own, so it could list notes but not summarize them.

## Consequences

### Positive

- There is one place to start reading, about a subject or about a project.
- A project cannot end up with two competing pages in the wiki folder.
- Moving a project to another group does not move its wiki page.

### Negative and risks

- **Pages can go stale** while updates depend on the user asking.
- **A person's name is in the path of the page and in the Git history.** It stays in the history after the page is deleted, unless the history is rewritten.
- **The page is not listed with the folder of its project.** `list_notes` with the folder `projects/payments-gateway` does not return it. The filter `project: payments-gateway` does.
- **Renaming a project requires moving its wiki page** to the new name, besides the folder of the project.
- **Tags and titles can be wrong,** because only guidance protects them.
- **The space in the instructions is nearly used up.** The lines of the types after `reference` can be cut, that of `wiki` included, and a base with a name or description has even less room, because its introduction comes first. The limit belongs to the client and can change.

### Follow-up work

- Decide how the wiki could be updated automatically, after the user has used it for a while.

## Decided with the user

On 2026-12-30:

1. **The wiki is global only:** one per base, not one per project folder (rule 2).
2. **One page per project** (rule 5).
3. **It summarizes and points,** without competing with `reference` and `study` (rule 8).
4. **People: only the name and the context** (rule 12).
5. **It is read only in Obsidian.** There is no web page.
