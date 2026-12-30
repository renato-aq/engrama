using Engrama.Core;
using Engrama.Core.Notes;
using Engrama.Mcp.Tools;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Engrama.Mcp.Tests;

public sealed class SaveNoteToolTests : IAsyncLifetime
{
    private readonly EngramaFactory _factory = new();
    private McpClient _client = null!;

    public async ValueTask InitializeAsync() => _client = await _factory.ConnectAsync();

    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task The_tool_is_listed_as_a_non_destructive_write()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var tool = Assert.Single(tools, tool => tool.Name == "save_note");

        Assert.NotEqual(true, tool.ProtocolTool.Annotations?.ReadOnlyHint);
        Assert.False(tool.ProtocolTool.Annotations?.DestructiveHint);
        Assert.False(tool.ProtocolTool.Annotations?.OpenWorldHint);
        Assert.Contains("\"title\"", tool.JsonSchema.GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("adr", "Status, Context, Decision, Alternatives considered, Consequences")]
    [InlineData("note", "free-form")]
    [InlineData("plan", "Goal, Context, Steps, Risks, Specs")]
    [InlineData("spec", "Goal, Scope, Acceptance criteria, Dependencies")]
    public async Task The_instructions_suggest_the_sections_of_each_type(string type, string sections)
    {
        Assert.EndsWith($"Sections: {sections}.", LineOf(type), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_instructions_say_when_to_use_every_type_in_one_line_each()
    {
        foreach (var type in Enum.GetValues<NoteType>())
        {
            var guidance = NoteTypes.GuidanceOf(type);
            var sections = NoteTemplates.SectionsOf(type);
            var line = LineOf(NoteTypes.NameOf(type));

            Assert.Contains(guidance.WhenToUse, line, StringComparison.Ordinal);
            Assert.Contains($"Example: \"{guidance.Example}\".", line, StringComparison.Ordinal);
            if (type != NoteType.Project)
            {
                Assert.EndsWith($"Sections: {(sections.Count > 0 ? string.Join(", ", sections) : "free-form")}.", line, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public async Task Saving_a_kind_with_another_type_is_refused()
    {
        var result = await SaveAsync(new() { ["title"] = "Deploy", ["type"] = "runbook", ["body"] = "x", ["kind"] = "goal" });

        Assert.True(result.IsError);
        Assert.Contains("`kind` is only for notes of type `project`", Text(result), StringComparison.Ordinal);
    }

    // ADR-010, rule 9: the project line gives the sections of each kind.
    [Fact]
    public async Task The_project_line_gives_the_sections_of_each_kind()
    {
        Assert.EndsWith(
            "Sections: software projects: Overview, My role, Stack, Links, Current status; goal projects: Goal, Why it matters, Milestones, Current status, Links.",
            LineOf("project"),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_instructions_end_every_line_with_a_line_feed()
    {
        Assert.DoesNotContain("\r", _client.ServerInstructions, StringComparison.Ordinal);
        Assert.EndsWith(".\n", _client.ServerInstructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_instructions_make_note_the_last_resort_and_plans_hold_one_spec_per_note()
    {
        Assert.Contains("`note` is the last resort, only when no other type fits.", _client.ServerInstructions, StringComparison.Ordinal);
        Assert.Contains("Planned work is a `plan`, saved first, then one `spec` per note", _client.ServerInstructions, StringComparison.Ordinal);
        Assert.Contains("Knowledge that is useful in any project has no project.", _client.ServerInstructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_tool_explains_plans_and_specs()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var tool = Assert.Single(tools, tool => tool.Name == "save_note");
        var schema = tool.JsonSchema.GetRawText();

        Assert.Contains("\"plan\"", schema, StringComparison.Ordinal);
        Assert.Contains("plan, spec", schema, StringComparison.Ordinal);
        Assert.Contains("study, reference, note", schema, StringComparison.Ordinal);
        Assert.Contains("or without a project when project is omitted", schema, StringComparison.Ordinal);
        Assert.Contains("001 Create the DbContext", tool.Description, StringComparison.Ordinal);
        Assert.Contains("server instructions, which say when to use each type; note is the last resort", schema, StringComparison.Ordinal);
    }

    // ADR-011, rule 3: the description must not say that every note of a project is in its folder.
    [Fact]
    public async Task The_tool_lists_the_wiki_type_and_says_where_its_pages_go()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var tool = Assert.Single(tools, tool => tool.Name == "save_note");

        var type = tool.JsonSchema.GetProperty("properties").GetProperty("type").GetProperty("description").GetString();

        Assert.Contains("reference, note, wiki, project, plan, spec", type, StringComparison.Ordinal);
        Assert.Contains("wiki/projects/<project>.md", tool.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saves_a_plan_and_its_specs()
    {
        await SaveAsync(new() { ["title"] = "dirf", ["type"] = "project", ["body"] = "## Overview" });

        var plan = await SaveAsync(new() { ["title"] = "Migração para EF Core", ["type"] = "plan", ["body"] = "## Goal", ["project"] = "dirf" });
        var spec = await SaveAsync(new() { ["title"] = "001 Criar o DbContext", ["type"] = "spec", ["body"] = "## Goal", ["project"] = "dirf", ["plan"] = "migracao-para-ef-core" });
        var missing = await SaveAsync(new() { ["title"] = "002 Other", ["type"] = "spec", ["body"] = "## Goal", ["project"] = "dirf", ["plan"] = "nope" });
        var withoutPlan = await SaveAsync(new() { ["title"] = "002 Other", ["type"] = "spec", ["body"] = "## Goal", ["project"] = "dirf" });

        Assert.Contains("`projects/dirf/plans/migracao-para-ef-core/plan.md`", Text(plan), StringComparison.Ordinal);
        Assert.Contains("`projects/dirf/plans/migracao-para-ef-core/specs/001-criar-o-dbcontext.md`", Text(spec), StringComparison.Ordinal);
        Assert.Contains("plan: migracao-para-ef-core\n", File.ReadAllText(Path.Combine(_factory.NotesPath, "projects/dirf/plans/migracao-para-ef-core/specs/001-criar-o-dbcontext.md")), StringComparison.Ordinal);
        Assert.True(missing.IsError);
        Assert.Contains("The existing plans of the project `dirf` are: `migracao-para-ef-core`.", Text(missing), StringComparison.Ordinal);
        Assert.True(withoutPlan.IsError);
        Assert.Contains("`plan` is required", Text(withoutPlan), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saves_references_with_and_without_a_project()
    {
        await SaveAsync(new() { ["title"] = "dirf", ["type"] = "project", ["body"] = "## Overview" });

        var inProject = await SaveAsync(new() { ["title"] = "DirfApp front-end architecture", ["type"] = "reference", ["body"] = "## Summary", ["project"] = "dirf" });
        var general = await SaveAsync(new() { ["title"] = "OAuth 2.0 authorization code flow", ["type"] = "reference", ["body"] = "## Summary" });

        Assert.Contains("`projects/dirf/references/dirfapp-front-end-architecture.md`", Text(inProject), StringComparison.Ordinal);
        Assert.Contains("`references/oauth-2-0-authorization-code-flow.md`", Text(general), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(_factory.NotesPath, "references/oauth-2-0-authorization-code-flow.md")));
        Assert.Equal(
            "Add references/oauth-2-0-authorization-code-flow.md\nAdd projects/dirf/references/dirfapp-front-end-architecture.md\nAdd projects/dirf/overview.md\n",
            _factory.Git("log", "--format=%s"));
    }

    [Fact]
    public async Task Saves_and_commits_a_note()
    {
        var result = await SaveAsync(new() { ["title"] = "Restoring a backup", ["type"] = "runbook", ["body"] = "## Steps\n", ["tags"] = new List<string> { "postgresql" } });

        Assert.NotEqual(true, result.IsError);
        Assert.Contains("`runbooks/restoring-a-backup.md`", Text(result), StringComparison.Ordinal);
        Assert.StartsWith("---\ntitle: Restoring a backup\n", File.ReadAllText(Path.Combine(_factory.NotesPath, "runbooks/restoring-a-backup.md")), StringComparison.Ordinal);
        Assert.Equal("Add runbooks/restoring-a-backup.md\n", _factory.Git("log", "--format=%s"));
    }

    [Fact]
    public async Task Expected_failures_reach_the_assistant_with_their_message()
    {
        await SaveAsync(new() { ["title"] = "Deploy", ["type"] = "runbook", ["body"] = "v1" });

        var conflict = await SaveAsync(new() { ["title"] = "Deploy", ["type"] = "runbook", ["body"] = "v2" });
        var invalid = await SaveAsync(new() { ["title"] = "Deploy", ["type"] = "recipe", ["body"] = "v2" });
        var notFound = await SaveAsync(new() { ["title"] = "Deploy", ["type"] = "runbook", ["body"] = "v2", ["project"] = "nope" });

        Assert.True(conflict.IsError);
        Assert.Contains("`update_note`", Text(conflict), StringComparison.Ordinal);
        Assert.True(invalid.IsError);
        Assert.Contains("`type` has an unknown value", Text(invalid), StringComparison.Ordinal);
        Assert.True(notFound.IsError);
        Assert.Contains("The project `nope` does not exist", Text(notFound), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Exceptions_reach_the_assistant_as_a_generic_message()
    {
        // A folder of its own: the server of this class already holds the folder of _factory (ADR-009).
        await using var other = new EngramaFactory();
        await using var failing = other.WithWebHostBuilder(builder => builder.ConfigureTestServices(
            services => services.AddSingleton<INoteRepository, FailingNoteRepository>()));
        await using var client = await EngramaFactory.ConnectAsync(failing);

        var result = await client.CallToolAsync(
            "save_note",
            new Dictionary<string, object?> { ["title"] = "Deploy", ["type"] = "runbook", ["body"] = "v1" },
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.IsError);
        Assert.Equal(ToolResults.InternalErrorMessage, Text(result));
    }

    [Fact]
    public async Task The_group_parameter_is_optional_and_explains_what_a_group_is()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var schema = Assert.Single(tools, tool => tool.Name == "save_note").JsonSchema;

        var description = schema.GetProperty("properties").GetProperty("group").GetProperty("description").GetString();

        Assert.Contains("Only for type project", description, StringComparison.Ordinal);
        Assert.Contains("a folder that keeps related projects together", description, StringComparison.Ordinal);
        Assert.DoesNotContain(schema.GetProperty("required").EnumerateArray(), name => name.GetString() == "group");
    }

    // ADR-012, rule 14.
    [Fact]
    public async Task Saving_the_first_project_of_a_group_says_that_the_group_is_new()
    {
        var first = Text(await SaveAsync(new() { ["title"] = "Billing", ["type"] = "project", ["body"] = "x", ["group"] = "acme" }));
        var sameGroup = Text(await SaveAsync(new() { ["title"] = "Payroll", ["type"] = "project", ["body"] = "x", ["group"] = "acme" }));
        var typo = Text(await SaveAsync(new() { ["title"] = "Website", ["type"] = "project", ["body"] = "x", ["group"] = "acmee" }));

        Assert.True(File.Exists(Path.Combine(_factory.NotesPath, "projects/acme/billing/overview.md")));
        Assert.Contains("The group `acme` is new", first, StringComparison.Ordinal);
        Assert.Contains("There were no groups before it.", first, StringComparison.Ordinal);
        Assert.Contains("`projects/acme/payroll/overview.md`", sameGroup, StringComparison.Ordinal);
        Assert.DoesNotContain("is new", sameGroup, StringComparison.Ordinal);
        Assert.Contains("The group `acmee` is new", typo, StringComparison.Ordinal);
        Assert.Contains("already existed are: `acme`.", typo, StringComparison.Ordinal);
    }

    private Task<CallToolResult> SaveAsync(Dictionary<string, object?> arguments) =>
        _client.CallToolAsync("save_note", arguments, cancellationToken: TestContext.Current.CancellationToken).AsTask();

    // The line of a type in the server instructions, which must have exactly one.
    private string LineOf(string type) =>
        Assert.Single(_client.ServerInstructions!.Split('\n'), line => line.StartsWith($"- {type}: ", StringComparison.Ordinal));

    private static string Text(CallToolResult result) => Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

    private sealed class FailingNoteRepository : INoteRepository
    {
        public Task<IReadOnlyList<NotePath>> ListAsync(CancellationToken cancellationToken) => throw new IOException("Disk /secret/path is full.");

        public Task<Result<StoredNote>> ReadAsync(NotePath path, CancellationToken cancellationToken) => throw new IOException("Disk /secret/path is full.");

        public Task<Result<StoredNote>> CreateAsync(NotePath path, string content, string title, CancellationToken cancellationToken) => throw new IOException("Disk /secret/path is full.");

        public Task<Result<StoredNote>> UpdateAsync(NotePath path, string content, string expectedRevision, string title, CancellationToken cancellationToken) => throw new IOException("Disk /secret/path is full.");
    }
}
