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
    // What Claude Code shows of the server instructions (ADR-011).
    private const int VisibleInstructionsLength = 4096;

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

    // ADR-013, rules 3, 4 and 17, and ADR-014, rule 1.
    [Fact]
    public async Task The_tool_lists_the_wiki_type_and_says_where_its_pages_go()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var properties = Assert.Single(tools, tool => tool.Name == "save_note").JsonSchema.GetProperty("properties");
        var description = await DescriptionAsync();

        Assert.Contains("reference, note, wiki, project, plan, spec", properties.GetProperty("type").GetProperty("description").GetString(), StringComparison.Ordinal);
        Assert.Contains("Omit it for wiki pages", properties.GetProperty("project").GetProperty("description").GetString(), StringComparison.Ordinal);
        Assert.Contains("<category>/<subject>/overview-<subject>.md", description, StringComparison.Ordinal);
        Assert.DoesNotContain("wiki/projects", description, StringComparison.Ordinal);
    }

    // ADR-013, rules 6, 12 and 16, and ADR-014, rule 1.
    [Fact]
    public async Task The_tool_explains_the_main_page_of_the_wiki_and_its_links_to_projects()
    {
        var description = await DescriptionAsync();

        Assert.Contains("only when the user asks, use the title \"Wiki\" and none of those tags", description, StringComparison.Ordinal);
        Assert.Contains("Adding its entry to wiki.md is part of saving", description, StringComparison.Ordinal);
        Assert.Contains("A project has no wiki page", description, StringComparison.Ordinal);
        Assert.Contains("wiki.md links to its overview by path, such as [[projects/acme/billing/overview-billing|Billing]]", description, StringComparison.Ordinal);
    }

    // ADR-011, rule 16. The base of these tests has no name, so the text starts with no introduction.
    [Fact]
    public async Task The_line_of_reference_ends_before_the_client_cuts_the_instructions()
    {
        var line = LineOf("reference");
        var end = _client.ServerInstructions!.IndexOf(line, StringComparison.Ordinal) + line.Length;

        Assert.StartsWith("Engrama is the user's knowledge base", _client.ServerInstructions, StringComparison.Ordinal);
        Assert.InRange(end, line.Length, VisibleInstructionsLength);
    }

    // ADR-011, rule 14, and ADR-013, rule 17: the lines must be in the part of the instructions that reaches the assistant.
    [Fact]
    public async Task The_visible_instructions_explain_the_wiki_and_the_groups()
    {
        var wiki = VisibleLineStartingWith("The wiki ");
        var group = VisibleLineStartingWith("A group ");

        Assert.Contains("`wiki.md`", wiki, StringComparison.Ordinal);
        Assert.Contains("leads to the notes", wiki, StringComparison.Ordinal);
        Assert.Contains("only when the user asks", wiki, StringComparison.Ordinal);
        Assert.Contains("folder of projects", group, StringComparison.Ordinal);
        Assert.Contains("name the project, not the group", group, StringComparison.Ordinal);
    }

    // ADR-011, rule 12: the exception is for the wiki alone and does not weaken the rule.
    [Fact]
    public async Task The_visible_instructions_forbid_secrets_and_personal_data_except_a_name_and_context_in_the_wiki()
    {
        var parts = VisibleLineStartingWith("Never store ").Split("Exception:");

        Assert.Equal(2, parts.Length);
        Assert.Contains("credentials", parts[0], StringComparison.Ordinal);
        Assert.Contains("secrets", parts[0], StringComparison.Ordinal);
        Assert.Contains("personal data of other people", parts[0], StringComparison.Ordinal);
        Assert.Contains("in the wiki, only", parts[1], StringComparison.Ordinal);
        Assert.Contains("name and context", parts[1], StringComparison.Ordinal);
    }

    public static TheoryData<string, string> Categories
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (var category in WikiCategories.All)
            {
                data.Add(category.Tag, category.Folder);
            }

            return data;
        }
    }

    // ADR-013, rule 3: the text and the code must agree, or the assistant is refused or files the page elsewhere.
    [Theory]
    [MemberData(nameof(Categories))]
    public async Task The_tool_gives_the_tag_and_the_folder_of_each_wiki_category(string tag, string folder)
    {
        Assert.Matches($@"\b{tag} \([^)]*\b{folder}/\)", await DescriptionAsync());
    }

    // ADR-011, rule 12, and ADR-013, rule 17.
    [Fact]
    public async Task The_tool_explains_the_tag_the_sections_and_the_people_of_a_wiki_page()
    {
        var description = await DescriptionAsync();

        Assert.Contains("exactly one of these tags", description, StringComparison.Ordinal);
        Assert.Contains("Summary, What we know, Related notes and Open questions", description, StringComparison.Ordinal);
        Assert.Contains("only the name and the context of that person", description, StringComparison.Ordinal);
        Assert.Contains("never contact details, documents or sensitive matters", description, StringComparison.Ordinal);
        Assert.DoesNotContain("title different", description, StringComparison.Ordinal);
    }

    // ADR-013, rule 17.
    [Fact]
    public async Task The_description_of_the_tool_stays_under_2000_characters()
    {
        Assert.InRange((await DescriptionAsync()).Length, 1, 1999);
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
            "Add references/oauth-2-0-authorization-code-flow.md\nAdd projects/dirf/references/dirfapp-front-end-architecture.md\nAdd projects/dirf/overview-dirf.md\n",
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

    // ADR-013, rule 1.
    [Fact]
    public async Task Saves_the_main_page_of_the_wiki_at_the_root_in_one_commit()
    {
        var result = await SaveAsync(new() { ["title"] = "Wiki", ["type"] = "wiki", ["body"] = "## Summary\n" });

        Assert.NotEqual(true, result.IsError);
        Assert.Contains("`wiki.md`", Text(result), StringComparison.Ordinal);
        Assert.StartsWith("---\ntitle: Wiki\ntype: wiki\n", File.ReadAllText(Path.Combine(_factory.NotesPath, "wiki.md")), StringComparison.Ordinal);
        Assert.Equal("Add wiki.md\n", _factory.Git("log", "--format=%s"));
        Assert.Equal("wiki.md\n", _factory.Git("ls-files"));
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

        Assert.True(File.Exists(Path.Combine(_factory.NotesPath, "projects/acme/billing/overview-billing.md")));
        Assert.Contains("The group `acme` is new", first, StringComparison.Ordinal);
        Assert.Contains("There were no groups before it.", first, StringComparison.Ordinal);
        Assert.Contains("`projects/acme/payroll/overview-payroll.md`", sameGroup, StringComparison.Ordinal);
        Assert.DoesNotContain("is new", sameGroup, StringComparison.Ordinal);
        Assert.Contains("The group `acmee` is new", typo, StringComparison.Ordinal);
        Assert.Contains("already existed are: `acme`.", typo, StringComparison.Ordinal);
    }

    // ADR-013, rules 12, 13 and 15.
    [Fact]
    public async Task Saving_a_wiki_page_gives_the_link_to_add_to_the_main_page()
    {
        await SaveAsync(new() { ["title"] = "Wiki", ["type"] = "wiki", ["body"] = "## Summary\n" });
        var main = File.ReadAllText(Path.Combine(_factory.NotesPath, "wiki.md"));

        var text = await SaveCompanyPageAsync();

        Assert.Contains("`wiki.md`", text, StringComparison.Ordinal);
        Assert.Contains("update_note", text, StringComparison.Ordinal);
        Assert.Contains("\n- [[empresas/acme/overview-acme|Acme]]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("do not create", text, StringComparison.Ordinal);
        Assert.Equal(main, File.ReadAllText(Path.Combine(_factory.NotesPath, "wiki.md")));
    }

    // ADR-013, rule 14.
    [Fact]
    public async Task Saving_a_wiki_page_without_a_main_page_says_to_tell_the_user_and_not_to_create_it()
    {
        var text = await SaveCompanyPageAsync();

        Assert.Contains("Tell the user", text, StringComparison.Ordinal);
        Assert.Contains("do not create `wiki.md` unless the user asks", text, StringComparison.Ordinal);
        Assert.DoesNotContain("[[", text, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(_factory.NotesPath, "wiki.md")));
    }

    private async Task<string> SaveCompanyPageAsync()
    {
        string[] tags = ["empresa"];
        return Text(await SaveAsync(new() { ["title"] = "Acme", ["type"] = "wiki", ["body"] = "x", ["tags"] = tags }));
    }

    private Task<CallToolResult> SaveAsync(Dictionary<string, object?> arguments) =>
        _client.CallToolAsync("save_note", arguments, cancellationToken: TestContext.Current.CancellationToken).AsTask();

    // The line of a type in the server instructions, which must have exactly one.
    private string LineOf(string type) =>
        Assert.Single(_client.ServerInstructions!.Split('\n'), line => line.StartsWith($"- {type}: ", StringComparison.Ordinal));

    private string VisibleLineStartingWith(string start)
    {
        var instructions = _client.ServerInstructions!;
        var visible = instructions[..Math.Min(instructions.Length, VisibleInstructionsLength)];
        return Assert.Single(visible.Split('\n'), line => line.StartsWith($"- {start}", StringComparison.Ordinal));
    }

    // In one line, because the source wraps the text and its line endings depend on the checkout.
    private async Task<string> DescriptionAsync()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        return Assert.Single(tools, tool => tool.Name == "save_note").Description.ReplaceLineEndings(" ");
    }

    private static string Text(CallToolResult result) => Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;

    private sealed class FailingNoteRepository : INoteRepository
    {
        public Task<IReadOnlyList<NotePath>> ListAsync(CancellationToken cancellationToken) => throw new IOException("Disk /secret/path is full.");

        public Task<Result<StoredNote>> ReadAsync(NotePath path, CancellationToken cancellationToken) => throw new IOException("Disk /secret/path is full.");

        public Task<Result<StoredNote>> CreateAsync(NotePath path, string content, string title, CancellationToken cancellationToken) => throw new IOException("Disk /secret/path is full.");

        public Task<Result<StoredNote>> UpdateAsync(NotePath path, string content, string expectedRevision, string title, CancellationToken cancellationToken) => throw new IOException("Disk /secret/path is full.");
    }
}
