# ADR-010: Project kinds

- **Status:** Accepted
- **Date:** 2026-12-21

## Context

A project is created by a note of type `project`, its overview, at `projects/<project>/overview.md` ([ADR-005](005-note-storage-with-the-git-command-line.md)). The notes of the project live in its folder and name it in their `project` field. Its suggested sections are about software: Overview, My role, Stack, Links, Current status. The server instructions list one set of sections per type.

Engrama is a second brain for software work, but the user also wants it to hold personal projects, such as personal goals, and to tell the two kinds apart. The user decided:

- **Personal content lives in its own knowledge base** ([ADR-009](009-separate-knowledge-bases.md)): a `personal` server next to the `work` one. Most personal projects will be in the personal base, and most software projects in the work base, but a base can hold both.
- **Areas are postponed.** Ongoing responsibilities without an end, such as health, finances or career, are not designed here. They must stay possible later.

The forces at play:

- **Two axes, not one.** ADR-009 separates notes by who may see them. A project kind would separate projects by what they are. A personal software side project and a work goal, such as hiring a team, both exist.
- **The assistant chooses.** It has to pick the kind without being told, and the rule must be easy to apply the same way in every session.
- **The front matter is authoritative** (ADR-005). A file must say what it is when it is read without the server that wrote it, in Obsidian or in another base after a move.
- **Existing projects must stay valid** without editing them.
- **The instructions are sent to every client on connect,** so they must stay compact and must not say the same thing twice or two different things.

## Decision

### The kind of a project

1. **A project has a kind, recorded in the front matter of its overview** as `kind`. It describes what the project is, not who may see it, which is the base's job (ADR-009).
2. **The set of kinds is closed:** `software`, and `goal` for projects that are not software, such as personal goals. `goal` says what the project is; `personal` would repeat the base of ADR-009 and confuse the two axes. An unknown value is refused, as an unknown type is. A new kind is added by an ADR, with its template and guidance, as a new type is.
3. **Without the field, the project is `software`.** Every existing overview stays valid, with the meaning it has today.
4. **The kind lives only in the overview.** The other notes of a project already name it in `project`, and its kind is read from its overview. Copying the kind onto every note would add a field that can drift from the overview.
5. **`kind` is accepted only on a note of type `project`,** on save and on read, as `plan` is only accepted on a spec ([ADR-007](007-plans-and-specs.md)). Elsewhere it is refused with a message that says so.

### Saving

6. **`save_note` takes an optional `kind`,** accepted only with the type `project`. Without it, the kind is the default of the base (rule 7). The overview is always saved with its kind written, so that the file says what it is.
7. **A base may set a default kind for its new projects** with `Engrama:Notes:DefaultProjectKind`, validated at startup like the other settings of ADR-009. Without it the default is `software`. The `personal` launch profile of ADR-009 sets it, so that in the personal base the assistant does not have to name the kind of every project, and a goal project there does not get the software template by mistake.
8. **`update_note` may change the kind,** because no folder depends on it, unlike `type`, `project`, `plan` and `created`, which stay locked. A project can change nature, such as a side project that becomes a product. An update that removes `kind` from an overview that had it is refused, with a message that says to keep it or write another kind: the project would otherwise turn `software` silently, even in a base whose default is `goal`. An overview that never had the field may stay without it.

### Templates and guidance

9. **Each kind has its own overview template.** `software` keeps the current one: Overview, My role, Stack, Links, Current status. `goal` gets: Goal, Why it matters, Milestones, Current status, Links.
10. **The server instructions give the project line both sets of sections,** and say which note types usually serve each kind, as guidance, not as a rule, in one line: "Any type fits either kind. adr, runbook, incident and snippet are mostly for software projects; in a goal project, a study or reference only when it serves that goal alone. This is guidance, not a rule."

    The guidance is not enforced: a goal project may need a runbook, such as the steps to renew a passport, and a software project has meetings. Refusing a note because of the kind of its project would be wrong exactly in those cases, and every save would have to read the overview of its project.
11. **The base description and the kind say different things, once each.** The first line of the instructions, from the base (ADR-009), says what belongs in the base. The project line says what each kind looks like. The kind itself is explained once, in a line of "Saving notes", and not again in the guidance of the `project` type. That line ends with what to pass, which depends on the default of the base: without one, "Omit `kind` for a software project."; with one, such as in the personal base, "In this base `kind` defaults to `goal`: pass `software` for a software project." It never calls `software` "the default" where the base's default is another kind, and it is not a second description of the base. Where the two could disagree, the base wins: the kind never makes a note belong in a base whose description excludes it. The description of the `personal` launch profile therefore says that general knowledge useful in any project belongs in the work base, and that what serves only a personal goal stays in the personal base, so that the base and the guidance on goal projects agree.

### Listing

12. **`list_notes` takes a `kind` filter** that returns the notes of the projects of that kind, their overviews included, as the `plan` filter returns a plan and its specs. Combined with `type: project`, it lists the projects of that kind. Notes without a project never match. The kind of each project is read from its overview in the same scan. `search_notes` does not take the filter yet.
    - **The overview** is a note of type `project` with valid front matter that belongs to the project, by its `project` field; an overview written by hand without that field belongs to the project whose folder holds it.
    - **Several overviews:** `projects/<project>/overview.md`, the one Engrama writes, decides the kind when it is a valid overview; otherwise the first overview in path order does. The other overviews are notes of that project and are listed with it.
    - **No readable overview:** a project whose overview is missing or has invalid front matter has no kind, and its notes match neither kind. Guessing `software` would be worse than leaving them out.

    Project groups, added later, change where the overview of a project may be: see [ADR-012](012-project-groups.md).

    The overview that Engrama writes is now `overview-<project>.md`, and `overview.md` is still recognized: see [ADR-014](014-overview-file-names.md).

### What stays possible

13. **Areas** can be added later as their own type and folder, such as `areas/<area>/overview.md`, because an area has no end and is not a project. They are not a kind of project, so this decision does not stand in their way.

## Alternatives considered

### No field: the base decides

A `personal` base uses the goal template for every project, and a `work` base the software one.

- No new field, and nothing for the assistant to choose.
- Rejected as the only mechanism because a base can hold both kinds, which the user wants possible, and the meaning of a file would depend on the configuration of the server that reads it: an overview moved to another base, cloned, or opened in Obsidian would no longer say what it is. Kept in part: the base gives the default kind (rule 7), and the kind is written in the file.

### A separate note type, such as `goal`

A note of type `goal` instead of a project of kind goal.

- It fits the type machinery as it is: its own template, guidance and folder.
- Rejected because a personal goal needs everything a project has: a folder, notes that belong to it, plans and specs inside it, the `project` filter. A new type would either duplicate all of that under `goals/` or leave goals as loose notes with no children.

### A tag, such as `personal`

- No new field, and filtering by tag already works.
- Rejected because tags are free text: a typo silently changes the kind, nothing chooses the template from a tag, and a tag says nothing about what the project is rather than what it is about.

### An open set of kinds

Any text as the kind, such as `hobby`, `health` or `learning`.

- The user names projects freely.
- Rejected because each kind needs a template and guidance; free values would fall back to one of two templates anyway, and typos would split one kind into several.

### The kind on every note of the project

- Filtering a note by kind would not need its overview.
- Rejected because the kind would drift between the overview and its notes, every note would need validating against its overview, and the scan already reads the overview.

## Consequences

### Positive

- Personal goals get an overview that fits them, without touching any existing project.
- A file says what kind of project it is, whatever server reads it.
- In the personal base, the assistant gets the right template without naming the kind.
- The privacy axis (the base) and the nature axis (the kind) stay separate, so a personal software project and a work goal are both possible.

### Negative and risks

- **The assistant still chooses the kind** outside the default of the base, and can choose wrong. The kind can be corrected with `update_note`.
- **A hand-written note with a `kind` field of its own** stops parsing when its type is not `project`, as happened with `plan` (ADR-007). It is still listed and searched as a note without valid front matter.
- **The instructions grow** by one set of sections and a few words of guidance.
- **Plans and specs are shaped for software work.** A spec has acceptance criteria and dependencies; a milestone of a personal goal fits, but loosely.
- **Two templates for one type** break the rule "one template per type" that `NoteTemplates` follows today.

### Follow-up work

- Implement the field, its validation, the second template, the `save_note` parameter, the base default, the instructions and the `list_notes` filter, with tests.
- Watch how personal projects are written for a while. If progress is recorded again and again in loose notes, consider a dated review note type (a check-in with what was done, what blocked and what comes next), in its own ADR.
- Areas, in their own ADR, when the user wants them.

## Decided with the user

On 2026-12-21 the user answered the open questions of the proposal:

1. **The second kind is `goal`** (rule 2).
2. **A base has a default kind,** `Engrama:Notes:DefaultProjectKind`, set to `goal` by the `personal` launch profile, and the kind is always written in the overview (rules 6 and 7).
3. **`update_note` may change the kind** (rule 8).
4. **The note types of each kind are guidance only,** not enforced (rule 10).
5. **The `kind` filter is on `list_notes` only** for now (rule 12).
6. **The description of the personal base is reworded:** general knowledge useful in any project belongs in the work base; what serves only a personal goal stays in the personal base (rule 11).
