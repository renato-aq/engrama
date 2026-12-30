# ADR-012: Project groups

- **Status:** Accepted
- **Date:** 2026-12-30

## Context

Every project is a folder directly in `projects/` ([ADR-005](005-note-storage-with-the-git-command-line.md)). Projects of the same context, such as several systems of one company, are mixed with all the others. The user wants to see them together in the folder tree of Obsidian.

The forces at play:

- **The project's position is fixed today.** Saving, plans ([ADR-007](007-plans-and-specs.md)) and the `kind` filter ([ADR-010](010-project-kinds.md)) read the project as the folder right below `projects/`.
- **Existing projects must stay valid** where they are, including those without an overview.
- **Notes name their project** in the `project` field. That should not change when a project joins a group.
- **Paths are identities.** Links are stored by path ([ADR-008](008-links-between-notes.md)), and Engrama cannot move notes yet.

## Decision

Projects no longer have wiki pages, which changes rules 8 and 18 and the risk about moving a project to another group: see [ADR-013](013-wiki-layout.md).

The overview of a project is now `overview-<project>.md`, and `overview.md` is still recognized, which changes rules 4, 5, 12 and 13, the diagram and the consequences that name the file: see [ADR-014](014-overview-file-names.md).

### The group is a folder

1. **A group is a folder inside `projects/` that holds projects.** A project in a group is at `projects/<group>/<project>/`, and one without a group stays at `projects/<project>/`. There is one level only: no group inside a group.
2. **The group is read from the folder,** as a plan is identified by the folder that holds it (ADR-007, rule 7). No field records it, in the overview or in any other note, so nothing can drift from the folder.
3. **A group organizes; it does not isolate.** Searches and lists still return the notes of every group. Isolation is the job of separate bases ([ADR-009](009-separate-knowledge-bases.md)).

```text
projects/
  payments-gateway/
    overview.md
  acme/
    billing/
      overview.md
      references/  invoice-rules.md
      plans/
        migrate-to-ef-core/
          plan.md
          specs/   001-create-the-dbcontext.md
```

### Telling a group from a project

4. **Each folder directly inside `projects/` is classified by the first step that applies:**
   1. It has an `overview.md` directly inside: it is a **project**, and nothing below it is a project or a group.
   2. Otherwise, at least one of its direct subfolders has a name that is not reserved (rule 6) and an `overview.md` directly inside: it is a **group**. Its projects are exactly the subfolders that meet this condition. Any other subfolder is not a project.
   3. Otherwise, it is a **project without an overview**, as before this ADR.
5. **Only paths are used.** The content of an `overview.md` is not read to classify a folder. A folder exists when it holds a note, at any depth.
6. **Reserved names** are the folders of the note types and `wiki`: `adrs`, `runbooks`, `incidents`, `snippets`, `meetings`, `studies`, `references`, `notes`, `projects`, `plans`, `specs` and `wiki`. A new group or a new project cannot use one. A project directly inside `projects/` that already has one of these names stays valid, by step 1 or 3 of rule 4.

### Finding a project

7. **The name of a project is unique in the whole base,** with or without a group, and a name is never both a group and a project.
8. **Notes name the project and never the group:** `project: billing`. Engrama finds the project's folder by rule 4 and stores the note there, inside the same type folders. The exception is a wiki page, which goes to `wiki/projects/` ([ADR-011](011-global-wiki.md)).
9. **The name of a group is not a project.** `project: acme` fails as an unknown project. The message lists the existing projects, those in groups included, and never the groups.
10. **A project found in two folders stops the save.** Every `save_note` that names it, or that would create it, fails without writing, and the message shows both folders. This can only come from files moved or written by hand.

### Creating a project

11. **`save_note` takes an optional `group`,** accepted only with the type `project` and used only to create the project. It is validated like a project name: lowercase letters, digits and hyphens. It is not written in the front matter. Without it, the project is created in `projects/<project>/`.
12. **These are refused, without writing, and the message says what to correct:**
    - `group` with any other type;
    - a `group` that is not a valid name, such as `a/b`;
    - a reserved name for a new group or a new project;
    - a `group` with the name of a project, the one being created included;
    - a project with the name of an existing group;
    - a project that already has an overview anywhere in the base, in the same group, in another or in none. The message gives the path of the current overview.
13. **A project without an overview can still receive it.** With only `projects/legacy-app/notes/ideas.md` in the base, saving the project "Legacy app" creates `projects/legacy-app/overview.md`. A `group` is refused there, because the project already exists and rule 7 would be broken.
14. **A group is created by its first project.** It has no overview, no notes and no creation step of its own. When the group is new, the answer says so and lists the groups that already existed, so that the user notices a typo.

### Plans, lists and searches

15. **Plans and specs follow the folder of the project:** `projects/<group>/<project>/plans/<plan>/plan.md` and `projects/<group>/<project>/plans/<plan>/specs/<slug of title>.md`. The plan of a spec is looked up in that folder.
16. **The `plan` filter recognizes both locations,** with and without a group, in `list_notes` and `search_notes`.
17. **The `kind` filter reads the overview in the project's folder,** with or without a group. When the project is in two folders, the first of their valid overviews in path order decides. When its folder has no valid overview, the first other overview of the project in path order does, as before (ADR-010). An overview written by hand without the `project` field belongs to the project whose folder holds it by rule 4, never to the group.
18. **There is no group filter.** `list_notes` with the folder `projects/<group>` returns the notes of all the projects of the group. Their wiki pages are not included, because they are in `wiki/projects/`.

### What this amends

| Rule | Change |
|---|---|
| ADR-005, rule 3 | The overview may be at `projects/<group>/<project>/overview.md` (rules 1 and 11) |
| ADR-005, rule 4 | The `project` field still holds the project's folder name, and that folder may be inside a group (rules 8 to 10) |
| ADR-005, rule 5 | `type` and `project` in the front matter stay authoritative. The group is read from the folder (rule 2) |
| ADR-007, rules 2 and 3 | Plans and specs may be inside a group (rule 15) |
| ADR-007, rule 7 | The `plan` filter recognizes a plan note inside a group (rule 16) |
| ADR-010, rule 12 | The overview that decides the kind may be inside a group (rule 17) |

### Groups are not areas

19. **A group is not one of the areas postponed by ADR-010.** An area is an ongoing responsibility without an end, such as health or finances, and may get its own type, overview and folder outside `projects/`. A group only keeps projects together and has no content of its own. This decision does not stand in the way of areas.

## Alternatives considered

### The group as a field in the overview

`group: acme` in the front matter, with every project still directly in `projects/`.

- No path changes, so no link breaks when a project changes group.
- Rejected by the user because the group would not show in the folder tree of Obsidian.

### The group as a tag

- No new field or parameter, and filtering by tag already works.
- Rejected because it does not show in the folder tree either, and tags are free text: a typo silently takes a project out of its group.

## Consequences

### Positive

- Projects of the same context are together in the folder tree.
- Existing projects and notes stay valid without a change.
- Notes do not mention the group, so they do not change when their project moves to another.

### Negative and risks

- **Moving a project to another group breaks the stored links** to its notes, because they hold the old path (ADR-008). Until `move_note` exists (Phase 2), the safe way is to move the folder inside Obsidian, with its link settings turned on so that it updates the links. The project's wiki page does not move.
- **An older server reads a group as a project.** It would accept `project: acme` and not find `billing`. It must not run on a base that has groups.
- **An `overview.md` written by hand can turn a project into a group.** If a project without an overview has a subfolder with a name that is not reserved and an `overview.md` inside, step 2 of rule 4 reads the project as a group. It is rare, and giving the project its own overview by hand fixes it.
- **A group exists only through the overviews of its projects.** If the last one is deleted by hand and other notes remain, step 3 of rule 4 reads the folder of the group as a project.
- **The name of a project cannot be repeated in two groups.** A second "Website" needs another name.

### Follow-up work

- Decide how `move_note` moves a project to another group and rewrites the links (Phase 2).

## Decided with the user

On 2026-12-30:

1. **The group is a folder,** not a field, because it shows in the folder tree of Obsidian (rules 1 and 2).
