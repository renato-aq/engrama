using Engrama.Core.Notes;
using Engrama.Infrastructure.Git;
using Microsoft.Extensions.Configuration;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Engrama.Mcp.Tests;

// ADR-009: the name and description of a knowledge base, and what a server shows of them.
public sealed class KnowledgeBaseTests : IDisposable
{
    private const string Description = "Personal goals and private matters.";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "engrama-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Without_a_name_the_base_behaves_as_before()
    {
        var knowledgeBase = From(name: null, description: null);

        Assert.Equal(new KnowledgeBase(null, null), knowledgeBase);
        Assert.Equal("Engrama", knowledgeBase.Title);
        Assert.Null(knowledgeBase.Introduction);
    }

    [Fact]
    public void A_name_and_description_introduce_the_base()
    {
        var knowledgeBase = From(" personal ", $"  {Description} ");

        Assert.Equal(new KnowledgeBase("personal", Description), knowledgeBase);
        Assert.Equal("Engrama: personal", knowledgeBase.Title);
        Assert.Equal(
            "This is the `personal` knowledge base: Personal goals and private matters. Save here only notes that "
            + "belong to it. If a note does not belong here, do not save it: tell the user that it belongs in another "
            + "knowledge base.",
            knowledgeBase.Introduction);
    }

    [Fact]
    public void A_name_without_a_description_still_introduces_the_base()
    {
        var knowledgeBase = From("work", " ");

        Assert.Null(knowledgeBase.Description);
        Assert.StartsWith("This is the `work` knowledge base. Save here only notes that belong to it.", knowledgeBase.Introduction, StringComparison.Ordinal);
    }

    [Fact]
    public void Invalid_values_are_reported_at_once()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => From("Personal Base", new string('a', KnowledgeBase.MaxDescriptionLength + 1) + "\nmore"));

        Assert.Contains("Engrama:Notes:Name must be the name of the knowledge base", exception.Message, StringComparison.Ordinal);
        Assert.Contains("such as `personal-base`", exception.Message, StringComparison.Ordinal);
        Assert.Contains("The maximum is 300.", exception.Message, StringComparison.Ordinal);
        Assert.Contains("must be a single line", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_description_of_up_to_300_characters_is_accepted()
    {
        Assert.Equal(300, From("work", new string('a', 300)).Description!.Length);
    }

    // ADR-010, rule 7: the default kind of the base's new projects.
    [Theory]
    [InlineData(null, null)]
    [InlineData(" ", null)]
    [InlineData("goal", ProjectKind.Goal)]
    [InlineData(" software ", ProjectKind.Software)]
    public void The_default_project_kind_is_optional_and_validated(string? configured, ProjectKind? expected)
    {
        Assert.Equal(expected, From("personal", null, configured).DefaultProjectKind);
    }

    [Fact]
    public void An_unknown_default_project_kind_stops_the_start()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => From("personal", null, "personal"));

        Assert.Contains("Engrama:Notes:DefaultProjectKind must be one of: `software`, `goal`.", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_base_with_a_default_kind_says_so_once_and_gives_it_to_new_projects()
    {
        await using var factory = new EngramaFactory { Settings = new Dictionary<string, string?> { ["Engrama:Notes:Name"] = "personal", ["Engrama:Notes:DefaultProjectKind"] = "goal" } };
        await using var client = await factory.ConnectAsync();

        await CallAsync(client, "save_note", new() { ["title"] = "Run a marathon", ["type"] = "project", ["body"] = "## Goal" });
        await CallAsync(client, "save_note", new() { ["title"] = "Engrama", ["type"] = "project", ["body"] = "## Overview", ["kind"] = "software" });

        Assert.Equal(KindsLine + "In this base `kind` defaults to `goal`: pass `software` for a software project.", KindsLineOf(client));
        Assert.DoesNotContain("the default", client.ServerInstructions, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(client.ServerInstructions!, "such as a personal goal"));
        Assert.Contains("\nkind: goal\n", File.ReadAllText(Path.Combine(factory.NotesPath, "projects/run-a-marathon/overview-run-a-marathon.md")), StringComparison.Ordinal);
        Assert.Contains("\nkind: software\n", File.ReadAllText(Path.Combine(factory.NotesPath, "projects/engrama/overview-engrama.md")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_base_without_a_default_kind_has_no_such_clause_and_saves_software_projects()
    {
        await using var factory = new EngramaFactory();
        await using var client = await factory.ConnectAsync();

        await CallAsync(client, "save_note", new() { ["title"] = "Payments", ["type"] = "project", ["body"] = "## Overview" });

        Assert.Equal(KindsLine + "Omit `kind` for a software project.", KindsLineOf(client));
        Assert.DoesNotContain("defaults to", client.ServerInstructions, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(client.ServerInstructions!, "such as a personal goal"));
        Assert.Contains("\nkind: software\n", File.ReadAllText(Path.Combine(factory.NotesPath, "projects/payments/overview-payments.md")), StringComparison.Ordinal);
    }

    [Fact]
    public void A_description_needs_a_name()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => From(null, Description));

        Assert.Contains("Engrama:Notes:Description needs Engrama:Notes:Name", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unnamed_server_adopts_the_recorded_name()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, BaseNameFile.FileName), BaseNameFile.Content("personal"));

        Assert.Equal("personal", From(null, Description).Name);
        Assert.Equal("work", From("work", null).Name);
    }

    [Fact]
    public async Task A_named_server_shows_its_base_and_records_it()
    {
        await using var factory = Named();
        await using var client = await factory.ConnectAsync();

        Assert.Equal("Engrama: personal", client.ServerInfo?.Title);
        Assert.Equal("engrama", client.ServerInfo?.Name);
        Assert.StartsWith(
            "This is the `personal` knowledge base: Personal goals and private matters. Save here only notes that belong to it. "
            + "If a note does not belong here, do not save it: tell the user that it belongs in another knowledge base.\n"
            + "Engrama is the user's knowledge base",
            client.ServerInstructions,
            StringComparison.Ordinal);
        Assert.Equal("Add .engrama.yml\n", factory.Git("log", "--format=%s"));
    }

    [Fact]
    public async Task An_unnamed_server_shows_no_base()
    {
        await using var factory = new EngramaFactory();
        await using var client = await factory.ConnectAsync();

        Assert.Equal("Engrama", client.ServerInfo?.Title);
        Assert.StartsWith("Engrama is the user's knowledge base", client.ServerInstructions, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(factory.NotesPath, BaseNameFile.FileName)));
    }

    [Fact]
    public async Task An_unnamed_server_on_a_named_repository_shows_the_recorded_name()
    {
        await using var factory = new EngramaFactory();
        Directory.CreateDirectory(factory.NotesPath);
        factory.Git("init", "--quiet");
        File.WriteAllText(Path.Combine(factory.NotesPath, BaseNameFile.FileName), BaseNameFile.Content("personal"));

        await using var client = await factory.ConnectAsync();

        Assert.Equal("Engrama: personal", client.ServerInfo?.Title);
        Assert.StartsWith("This is the `personal` knowledge base. Save here", client.ServerInstructions, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_invalid_name_stops_the_server()
    {
        await using var factory = new EngramaFactory { Settings = new Dictionary<string, string?> { ["Engrama:Notes:Name"] = "Personal Base" } };

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(factory.ConnectAsync);

        Assert.Contains("Engrama:Notes:Name", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_tools_cannot_reach_the_file_with_the_name()
    {
        await using var factory = Named();
        await using var client = await factory.ConnectAsync();
        var file = Path.Combine(factory.NotesPath, BaseNameFile.FileName);
        var before = File.ReadAllText(file);

        var read = await CallAsync(client, "read_note", new() { ["path"] = BaseNameFile.FileName });
        var update = await CallAsync(client, "update_note", new() { ["path"] = BaseNameFile.FileName, ["content"] = "---\ntitle: x\ntype: note\ncreated: 2026-12-21\n---\n\nbase: work\n", ["revision"] = "x" });
        var list = await CallAsync(client, "list_notes", []);
        var search = await CallAsync(client, "search_notes", new() { ["query"] = "base personal engrama" });

        Assert.True(read.IsError);
        Assert.Contains("start with a dot", Text(read), StringComparison.Ordinal);
        Assert.True(update.IsError);
        Assert.Equal(before, File.ReadAllText(file));
        Assert.Equal("No notes match.", Text(list));
        Assert.StartsWith("No notes match.", Text(search), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_servers_with_different_folders_do_not_see_each_other()
    {
        await using var personalFactory = Named();
        await using var workFactory = new EngramaFactory { Settings = new Dictionary<string, string?> { ["Engrama:Notes:Name"] = "work" } };
        await using var personal = await personalFactory.ConnectAsync();
        await using var work = await workFactory.ConnectAsync();

        await CallAsync(personal, "save_note", new() { ["title"] = "Run a marathon", ["type"] = "plan", ["body"] = "## Goal" });

        Assert.Equal("No notes match.", Text(await CallAsync(work, "list_notes", [])));
        Assert.StartsWith("No notes match.", Text(await CallAsync(work, "search_notes", new() { ["query"] = "marathon" })), StringComparison.Ordinal);
        Assert.StartsWith("1 note matches.", Text(await CallAsync(personal, "list_notes", [])), StringComparison.Ordinal);
    }

    private static EngramaFactory Named() =>
        new() { Settings = new Dictionary<string, string?> { ["Engrama:Notes:Name"] = "personal", ["Engrama:Notes:Description"] = Description } };

    // The line on project kinds, up to the ending that depends on the default of the base (ADR-010, rule 11).
    private const string KindsLine =
        "- A project has a kind: `software`, or `goal` for a project that is not software, such as a personal goal. "
        + "Any type fits either kind. adr, runbook, incident and snippet are mostly for software projects; "
        + "in a goal project, a study or reference only when it serves that goal alone. This is guidance, not a rule. ";

    private static string KindsLineOf(McpClient client) =>
        Assert.Single(client.ServerInstructions!.Split('\n'), line => line.StartsWith("- A project has a kind", StringComparison.Ordinal));

    private KnowledgeBase From(string? name, string? description, string? defaultProjectKind = null) =>
        KnowledgeBase.From(
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Engrama:Notes:Name"] = name,
                    ["Engrama:Notes:Description"] = description,
                    ["Engrama:Notes:DefaultProjectKind"] = defaultProjectKind,
                })
                .Build(),
            _folder);

    private static Task<CallToolResult> CallAsync(McpClient client, string tool, Dictionary<string, object?> arguments) =>
        client.CallToolAsync(tool, arguments, cancellationToken: TestContext.Current.CancellationToken).AsTask();

    private static string Text(CallToolResult result) =>
        Assert.IsType<TextContentBlock>(Assert.Single(result.Content)).Text;
}
