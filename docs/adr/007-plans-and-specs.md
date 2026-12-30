# ADR-007: Plans and specs

- **Status:** Accepted
- **Date:** 2026-12-20

## Context

[ADR-005](005-note-storage-with-the-git-command-line.md) gives every type of note a folder and leaves loose notes in `notes/`. In daily use, a plan of work and its specs had no type of their own. A migration plan, its 13 specs in one file and an unrelated architecture note all ended up side by side in `projects/dirf/notes/`, so the plan could not be told apart from loose notes, and one spec could not be read, cited or updated on its own.

The forces at play:

- **A plan is read as a unit.** The user and the assistant want the plan and all its specs together, in order, and nothing else.
- **A spec is worked on alone.** Each spec is implemented, reviewed and updated on its own, so it needs its own path and revision.
- **Paths are identities** (ADR-005). A spec's path should show which plan it belongs to.
- **The front matter is authoritative** (ADR-005). Reading stays permissive, and existing notes must keep parsing.
- **The assistant chooses where notes go.** The rule must be simple enough to follow the same way in every session.

## Decision

1. **Two new types: `plan` and `spec`.** A plan describes a piece of work: its goal, context, steps, risks and the list of its specs. A spec is one step of a plan: its goal, scope, acceptance criteria and dependencies.
2. **A plan is a folder.** `plans/` is a sibling of the other type folders, at the root and inside each project. Saving a note of type `plan` creates `[projects/<project>/]plans/<plan>/plan.md`, where `<plan>` is the slug of the title. The plan exists when its `plan.md` exists.
3. **Specs go inside their plan:** `[projects/<project>/]plans/<plan>/specs/<slug of title>.md`. Titles start with a number, such as "001 Create the DbContext", so that the files sort in order.
4. **The `plan` field holds the plan's folder name.** It is required for a spec and refused for every other type, the plan note included, which is named after its title. It is validated like `project`.
5. **A spec's plan must exist in the same scope:** the same project, or the root when the spec has no project. Otherwise `save_note` fails without writing and lists the existing plans of that scope, as it does for an unknown project.
6. **`update_note` keeps `plan`,** as it keeps `type`, `project` and `created`, because the folder of the note depends on it.
7. **`list_notes` and `search_notes` filter by plan.** The filter returns the plan note and its specs, and it combines with `project`. A spec matches by its `plan` field. A plan note has no such field, so it matches by the folder that holds it, when it is where the layout puts plans.
8. **A repeated plan or spec title is merged,** as for any other note (ADR-005).

Project groups, added later, change the paths of rules 2 and 3 and the filter of rule 7 for a project inside a group: see [ADR-012](012-project-groups.md).

The overview in the diagram below is now `overview-<project>.md`. `plan.md` does not change: see [ADR-014](014-overview-file-names.md).

```text
projects/
  dirf/
    overview.md
    notes/   dirfapp-front-end-architecture.md
    plans/
      migrate-to-ef-core/
        plan.md
        specs/
          000-prepare-the-solution.md
          001-create-the-dbcontext.md
plans/
  learn-rag/
    plan.md
    specs/   001-chunking-strategies.md
```

## Alternatives considered

### Plans under `notes/`

A `plan` type whose notes go to `notes/<plan>/`, or plans as ordinary notes with a convention in the title.

- No new top-level folder.
- Rejected because it keeps plans mixed with loose notes, which is the problem to solve, and `notes/` would be the only type folder with subfolders.

### Specs as sections of one note

The plan and its specs in a single file, one heading per spec.

- One note to read, and nothing to keep in sync.
- Rejected because a spec could not be cited, read or updated alone. Every update rewrites the whole plan, which makes merges by the assistant riskier, and a long plan reaches the body limit.

### Specs linked only by a tag

Specs as separate notes in a flat folder, with a tag such as `plan-migrate-to-ef-core`.

- No new field, and filtering by tag already works.
- Rejected because tags are free text: a typo silently detaches a spec from its plan, nothing checks that the plan exists, the plan's specs are scattered when browsing, and two plans could not have specs with the same title.

## Consequences

### Positive

- A plan and its specs are in one folder, in order, and separate from loose notes.
- Each spec has its own path, revision and history.
- A typo in the plan's name fails instead of creating a second plan.

### Negative and risks

- **Plans and specs are a judgment call** made by the assistant, guided by the description of `save_note`.
- **A plan note is identified by its folder,** not its front matter. A plan note moved by hand outside `plans/<plan>/plan.md` is not returned by the plan filter, and specs cannot be saved for it.
- **A hand-written note that already used a field called `plan` for something else** no longer parses when its type is not `spec`. It is still listed and searched, as notes without valid front matter are.
- **Renaming a plan means moving every spec and editing their `plan` field.** Moving notes is not supported yet.
- **The numeric prefix is a convention.** Nothing enforces it, so specs saved without it sort by title.

### Follow-up work

- Decide how `move_note` renames a plan and its specs (Phase 2).
- Migrate the existing plans and specs of the user's knowledge base by hand.
