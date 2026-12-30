using Engrama.Core.Notes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class ProjectFoldersTests
{
    [Fact]
    public void Finds_a_project_without_a_group()
    {
        var folders = From("projects/billing/overview.md");

        Assert.Equal([new ProjectFolder("billing", null)], folders.Projects);
        Assert.Empty(folders.Groups);
    }

    [Fact]
    public void Finds_a_project_in_a_group_and_the_group_is_not_a_project()
    {
        var folders = From("projects/acme/billing/overview.md");

        Assert.Equal([new ProjectFolder("billing", "acme")], folders.Projects);
        Assert.Equal(["acme"], folders.Groups);
        Assert.Empty(folders.FoldersOf("acme"));
    }

    [Fact]
    public void Finds_nothing_below_a_project_with_an_overview()
    {
        // The overview of the project comes last: the order of the paths must not matter.
        var folders = From("projects/acme/billing/overview.md", "projects/acme/overview.md");

        Assert.Equal([new ProjectFolder("acme", null)], folders.Projects);
        Assert.Empty(folders.Groups);
    }

    [Theory]
    [InlineData("projects/legacy-app/references/overview.md")]
    [InlineData("projects/legacy-app/wiki/overview.md")]
    [InlineData("projects/legacy-app/notes/ideas.md")]
    [InlineData("projects/legacy-app/plans/migrate/overview.md")]
    public void Finds_a_project_without_an_overview(string path)
    {
        var folders = From(path);

        Assert.Equal([new ProjectFolder("legacy-app", null)], folders.Projects);
        Assert.Empty(folders.Groups);
    }

    [Fact]
    public void Takes_as_projects_of_a_group_only_the_subfolders_with_an_overview_and_no_reserved_name()
    {
        var folders = From(
            "projects/acme/billing/overview.md",
            "projects/acme/legacy/notes/x.md",
            "projects/acme/references/overview.md",
            "projects/acme/website/overview.md");

        Assert.Equal([new ProjectFolder("billing", "acme"), new ProjectFolder("website", "acme")], folders.Projects);
        Assert.Equal(["acme"], folders.Groups);
    }

    // ADR-014, rule 5: `overview-<folder>.md` counts the same as `overview.md`.
    [Fact]
    public void Finds_a_project_in_a_group_by_an_overview_with_the_name_of_its_folder()
    {
        var folders = From("projects/acme/billing/overview-billing.md");

        Assert.Equal([new ProjectFolder("billing", "acme")], folders.Projects);
        Assert.Equal(["acme"], folders.Groups);
    }

    [Theory]
    [InlineData("projects/acme/billing/overview-billing.md")]
    [InlineData("projects/acme/billing/overview.md")]
    public void Finds_nothing_below_a_project_whose_overview_has_the_name_of_its_folder(string below)
    {
        var folders = From(below, "projects/acme/overview-acme.md");

        Assert.Equal([new ProjectFolder("acme", null)], folders.Projects);
        Assert.Empty(folders.Groups);
    }

    [Fact]
    public void Finds_the_projects_of_a_group_with_either_name_of_overview()
    {
        var folders = From("projects/acme/billing/overview.md", "projects/acme/website/overview-website.md");

        Assert.Equal([new ProjectFolder("billing", "acme"), new ProjectFolder("website", "acme")], folders.Projects);
        Assert.Equal(["acme"], folders.Groups);
    }

    [Fact]
    public void Finds_a_project_in_a_group_once_when_it_has_both_overviews()
    {
        var folders = From("projects/acme/billing/overview-billing.md", "projects/acme/billing/overview.md");

        Assert.Equal([new ProjectFolder("billing", "acme")], folders.Projects);
    }

    // Beside a real project of the group, none of these paths is an overview.
    [Theory]
    [InlineData("projects/acme/overview-other.md")]
    [InlineData("projects/acme/overview-billing.md")]
    [InlineData("projects/acme/website/overview-other.md")]
    [InlineData("projects/acme/website/overview-acme.md")]
    [InlineData("projects/acme/plans/overview-plans.md")]
    public void Ignores_an_overview_with_another_name_or_in_a_reserved_folder(string path)
    {
        var folders = From("projects/acme/billing/overview-billing.md", path);

        Assert.Equal([new ProjectFolder("billing", "acme")], folders.Projects);
        Assert.Equal(["acme"], folders.Groups);
    }

    [Fact]
    public void Finds_every_folder_of_a_repeated_project()
    {
        var folders = From(
            "projects/billing/overview.md",
            "projects/acme/billing/overview.md",
            "projects/website/overview.md");

        Assert.Equal(
            ["projects/acme/billing", "projects/billing"],
            folders.FoldersOf("billing").Select(folder => folder.Path));
    }

    [Fact]
    public void Keeps_an_existing_project_with_a_reserved_name()
    {
        var folders = From("projects/notes/overview.md");

        Assert.Equal([new ProjectFolder("notes", null)], folders.Projects);
    }

    [Fact]
    public void Ignores_notes_outside_the_project_folders()
    {
        var folders = From("projects/readme.md", "projects/overview.md", "notes/billing/overview.md", "wiki/projects/billing.md");

        Assert.Empty(folders.Projects);
        Assert.Empty(folders.Groups);
    }

    [Fact]
    public void Lists_projects_in_the_order_of_the_paths_of_their_notes()
    {
        var folders = From(
            "projects/website/overview.md",
            "projects/app/overview.md",
            "projects/app-admin/overview.md",
            "projects/beta/billing/overview.md",
            "projects/acme/website/overview.md");

        // '-' comes before '/', so app-admin comes before app.
        Assert.Equal(
            ["projects/acme/website", "projects/app-admin", "projects/app", "projects/beta/billing", "projects/website"],
            folders.Projects.Select(project => project.Path));
        Assert.Equal(["acme", "beta"], folders.Groups);
    }

    [Theory]
    [InlineData("projects/app/overview.md", "projects/app", null)]
    [InlineData("projects/app/plans/migrate/specs/001-a.md", "projects/app", null)]
    [InlineData("projects/app-admin/notes/a.md", "projects/app-admin", null)]
    [InlineData("projects/acme/billing/references/rules.md", "projects/acme/billing", "acme")]
    [InlineData("projects/acme/legacy/notes/x.md", null, "acme")]
    [InlineData("projects/acme/readme.md", null, "acme")]
    [InlineData("projects/unknown/notes/a.md", null, null)]
    [InlineData("projects/acme.md", null, null)]
    [InlineData("notes/acme/a.md", null, null)]
    [InlineData("runbooks/deploy.md", null, null)]
    public void Finds_the_project_and_the_group_of_a_path(string path, string? project, string? group)
    {
        var folders = From(
            "projects/app/overview.md",
            "projects/app-admin/overview.md",
            "projects/acme/billing/overview.md",
            "projects/acme/legacy/notes/x.md");

        Assert.Equal(project, folders.ProjectOf(Parse(path))?.Path);
        Assert.Equal(group, folders.GroupOf(Parse(path)));
    }

    [Theory]
    [InlineData("adrs", true)]
    [InlineData("runbooks", true)]
    [InlineData("incidents", true)]
    [InlineData("snippets", true)]
    [InlineData("meetings", true)]
    [InlineData("studies", true)]
    [InlineData("references", true)]
    [InlineData("notes", true)]
    [InlineData("projects", true)]
    [InlineData("plans", true)]
    [InlineData("specs", true)]
    [InlineData("wiki", true)]
    [InlineData("billing", false)]
    [InlineData("note", false)]
    public void Reserves_the_folders_of_the_note_types_and_the_wiki(string name, bool expected)
    {
        Assert.Equal(expected, ProjectFolders.IsReserved(name));
    }

    private static ProjectFolders From(params string[] paths) => ProjectFolders.From(paths.Select(Parse));

    private static NotePath Parse(string path) => ResultAssert.Success(NotePath.Parse(path));
}
