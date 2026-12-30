# ADR-014: Overview file names

- **Status:** Accepted
- **Date:** 2026-12-30

## Context

The overview of every project is called `overview.md` ([ADR-005](005-note-storage-with-the-git-command-line.md), rule 3), and so is the page of every subject of the wiki ([ADR-013](013-wiki-layout.md), rule 3). The folder tree, the tabs and the search of Obsidian show the name of the file, so all of them appear as "overview". The user wants to see which subject each file is about.

The forces at play:

- **The name of the file has a meaning.** It tells a project from a group ([ADR-012](012-project-groups.md), rule 4), chooses the overview that decides the kind of a project ([ADR-010](010-project-kinds.md), rule 12) and protects the category of a wiki page (ADR-013, rule 10).
- **Existing bases use `overview.md`.** They must keep working without a change. If only a new name were recognized, a group would be read as a project, and its projects would disappear.
- **Only the path stops a second overview.** Saving is refused when the exact file exists, so with two possible names one would not stop the other.
- **Paths are identities,** and links are stored by path ([ADR-008](008-links-between-notes.md)). A name should not depend on something that is often edited, such as the title.

## Decision

### The name

1. **The overview of a folder is `overview-<folder>.md`,** where `<folder>` is the name of the folder that directly holds it. This holds for projects, with or without a group, and for the subjects of the wiki inside a category:

   | Overview of | Path |
   |---|---|
   | A project | `projects/<project>/overview-<project>.md` |
   | A project in a group | `projects/<group>/<project>/overview-<project>.md` |
   | A subject of the wiki | `<category>/<subject>/overview-<subject>.md` |

2. **The name comes from the folder, not from the title.** Changing the title with `update_note` does not change the name of the file. The group is not part of the name.
3. **The name can have up to 89 characters plus `.md`:** the 9 of `overview-` and up to 80 of the folder. Every other file name keeps the limit of 80 (ADR-005, rule 1), and so do the names of folders.
4. **`wiki.md` and `plan.md` do not change.**

```text
wiki.md
empresas/
  acme/
    overview-acme.md
projects/
  payments-gateway/
    overview-payments-gateway.md
  acme/
    billing/
      overview-billing.md
      plans/
        migrate-to-ef-core/
          plan.md
```

### The old name

5. **`overview.md` is still recognized as the overview of its folder, but never created.** Wherever a rule depends on the file of an overview, both names count the same, except where rules 8 and 9 choose between them.
6. **No other name is recognized.** The comparison is exact, case included: `projects/billing/overview-payments.md` and `projects/billing/overview-billing-old.md` are ordinary notes. Such a note does not count as an overview when a folder is classified (ADR-012, rule 4), does not stop the overview from being created and does not protect the category of a page.
7. **Engrama does not rename files.** `update_note` writes an overview where it is, with the name that it has.

### Saving

8. **Creating an overview in a folder that already has one, with either name, is refused without writing.** The answer is that of [Repeated titles](005-note-storage-with-the-git-command-line.md#repeated-titles) in ADR-005, with the path of the existing file. When the folder has both, the message names `overview-<folder>.md`. A project that has other notes but neither file still receives its overview (ADR-012, rule 13), with the new name.

### The kind of a project

9. **When the folder of a project has both files, `overview-<folder>.md` decides the kind if it is a valid overview,** that is, a note of type `project` with valid front matter that belongs to the project (ADR-010, rule 12). Otherwise `overview.md` decides, if it is valid. When neither is, the first other overview of the project in path order does, as before. This agrees with ADR-012, rule 17, for a project in two folders: the first valid overview in path order decides, and in each folder the new name sorts before the old one.

### What this amends

| Rule | Change |
|---|---|
| ADR-005, rule 1 | The name of an overview can have up to 89 characters plus `.md` (rule 3) |
| ADR-005, rule 3 | Saving a project creates `projects/<project>/overview-<project>.md` (rule 1) |
| ADR-005, table of types and folders | The path of `project` is `projects/<project>/overview-<project>.md` (rule 1) |
| ADR-005, "Repeated titles" | For an overview, the path is also taken when the folder has an overview with the other name (rule 8) |
| ADR-008, context | A new overview is no longer `overview.md`. Its name is still not its title, so a link stored by title would still not resolve in Obsidian (rule 1) |
| ADR-008, decision | `[[Payments Gateway]]` is stored as `[[projects/payments-gateway/overview-payments-gateway\|Payments Gateway]]` (rule 1) |
| ADR-008, rule 5 | A path to an overview is not all slugs when its folder has more than 71 characters, because the file name passes 80. If the note does not exist, the link is read as a title (rule 3) |
| ADR-008, "Obsidian" | A link by file name alone is now `[[overview-payments-gateway\|Payments Gateway]]`. It is still read as a title, so it may stay unresolved (rule 1) |
| ADR-008, alternative "File names that are the titles" | The name of an overview is no longer fixed, but it follows the folder, not the title. The alternative is still rejected (rule 2) |
| ADR-010, rule 12 | The overview that Engrama writes is `overview-<project>.md`. It decides the kind before `overview.md`, and both come before the others (rules 1 and 9) |
| ADR-012, rule 4 | Steps 1 and 2 look for an overview with either name (rules 5 and 6) |
| ADR-012, rule 5 | Still only paths are used. The content of an overview is not read, whichever name it has (rule 5) |
| ADR-012, rule 12 | A project already has an overview when its folder has either file (rule 8) |
| ADR-012, rule 13 | "Legacy app" is created at `projects/legacy-app/overview-legacy-app.md` (rules 1 and 8) |
| ADR-013, rule 3 | A subject is at `<category>/<subject>/overview-<subject>.md` (rule 1) |
| ADR-013, rule 5 | "Acme" with the tag `empresa` goes to `empresas/acme/overview-acme.md` (rule 1) |
| ADR-013, rule 6 | "Wiki" with the tag `conceito` goes to `conceitos/wiki/overview-wiki.md`. The main page is still `wiki.md` (rules 1 and 4) |
| ADR-013, rule 7 | A subject is repeated in its category when its folder has an overview with either name (rule 8) |
| ADR-013, rule 10 | The category is protected in a page with either name (rules 5 and 6) |
| ADR-013, rule 13 | The link given ready is `[[empresas/acme/overview-acme\|Acme]]` (rule 1) |
| ADR-013, rule 16 | Projects are linked by path as `[[projects/acme/billing/overview-billing\|Billing]]`, and `[[Acme]]` would lead to `empresas/acme/overview-acme.md` (rule 1) |

These consequences change with the rules:

| Consequence | Change |
|---|---|
| ADR-012, an older server reads a group as a project | So does a server that has groups but not this ADR, when the overviews have the new name |
| ADR-012, an `overview.md` written by hand can turn a project into a group | So can an `overview-<subfolder>.md` in the subfolder |
| ADR-013, pages in the old layout are not migrated | `wiki/mtls.md` does not stop `conceitos/mtls/overview-mtls.md` |
| ADR-013, many files are called `overview.md` | It holds only for overviews with the old name |

The diagrams of ADR-005, 007, 011, 012 and 013 show the old name. The rest of these ADRs holds.

## Alternatives considered

### Keeping `overview.md`

- One fixed name, nothing to recognize twice, and renaming a folder is enough.
- Rejected because every overview looks the same in the tree, the tabs and the search of Obsidian, which is the problem to solve.

### The name of the subject without the prefix

`empresas/acme/acme.md`.

- Shorter, and it also shows the subject.
- Rejected because the name does not say that the file is the overview, and an ordinary note with the name of its folder would be taken for one.

### Recognizing only the new name

- A single name in the code, and no order between two files.
- Rejected because it breaks existing bases: their groups would be read as projects, and saving an existing project again would create a second overview.

## Consequences

### Positive

- Obsidian shows the subject of each overview in the tree, the tabs and the search.
- Existing bases stay valid without a change, and can hold both names.
- An overview with one name stops Engrama from creating another with the other name.

### Negative and risks

- **Renaming the folder of a project or subject requires renaming the file too.** Otherwise the file is an ordinary note: its folder can stop being read as a project, the category of the page is no longer protected, and Engrama can create a second overview.
- **Stored links do not follow a rename by themselves.** Whoever renames `overview.md` to the new name should do it inside Obsidian, with its link settings turned on, or correct the links by hand.
- **Paths are longer,** because the name of the folder appears twice. With very long names of groups and projects, this can matter for the limit of 260 characters of Windows.
- **An older server does not recognize the new name.** It reads a group as a project and can create an `overview.md` beside the new file. It must not run on a base that has the new name.
- **An overview written by hand in the wrong place changes what the folder is.** `projects/acme/overview-acme.md` turns the group `acme` into a project and hides the projects inside it, as `overview.md` there already does.
- **A link to an overview that does not exist, in a folder whose name has more than 71 characters, is read as a title** (ADR-008, rule 5). It normally stays unresolved, as a path would, but could find a note whose title has the same words. A link to an overview that exists is not affected.

## Decided with the user

On 2026-12-30:

1. **The name is `overview-<folder>.md`,** for projects and for the pages of the wiki (rule 1).
2. **Both names are recognized,** as in the plan approved on that date (rule 5).
