using Microsoft.Extensions.Configuration;
using Xunit;

namespace Engrama.Mcp.Tests;

// The home folder is a parameter, so these tests never read or write the user's real notes.
public class NotesPathTests
{
    private const string Home = "/home/someone";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Without_a_configured_path_the_notes_are_in_the_home_folder(string? configured)
    {
        var options = McpServerSetup.NoteRepositoryOptionsFrom(Configuration(configured), Home);

        Assert.Equal("/home/someone/engrama-notes", options.Path);
    }

    [Theory]
    [InlineData("/data/notes", "/data/notes")]
    [InlineData("~/work-notes", "/home/someone/work-notes")]
    [InlineData("~", "/home/someone")]
    [InlineData("relative/notes", "relative/notes")]
    [InlineData("~other/notes", "~other/notes")]
    [InlineData("~/", "/home/someone")]
    public void A_configured_path_is_used_with_the_home_folder_for_a_leading_tilde(string configured, string expected)
    {
        var options = McpServerSetup.NoteRepositoryOptionsFrom(Configuration(configured), Home);

        Assert.Equal(expected, options.Path);
    }

    [Fact]
    public void A_home_folder_with_a_trailing_slash_adds_no_double_slash()
    {
        var options = McpServerSetup.NoteRepositoryOptionsFrom(Configuration(null), "/root/");

        Assert.Equal("/root/engrama-notes", options.Path);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("~/work-notes", " ")]
    [InlineData("~", "")]
    public void Without_a_home_folder_a_path_with_a_tilde_is_a_configuration_error(string? configured, string home)
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => McpServerSetup.NoteRepositoryOptionsFrom(Configuration(configured), home));

        Assert.Contains("the user has no home folder", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Engrama__Notes__Path", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_a_home_folder_a_full_path_still_works()
    {
        Assert.Equal("/data/notes", McpServerSetup.NoteRepositoryOptionsFrom(Configuration("/data/notes"), "").Path);
    }

    // ADR-009: a name is recorded only in a folder set explicitly.
    [Fact]
    public void Only_an_explicit_path_may_record_the_name_of_a_knowledge_base()
    {
        Assert.False(McpServerSetup.NoteRepositoryOptionsFrom(Configuration(null), Home).CanRecordBaseName);
        Assert.True(McpServerSetup.NoteRepositoryOptionsFrom(Configuration("~/engrama-notes"), Home).CanRecordBaseName);
    }

    [Fact]
    public void The_author_is_engrama_unless_configured()
    {
        var configured = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Engrama:Notes:AuthorName"] = "Bot",
                ["Engrama:Notes:AuthorEmail"] = "bot@example.com",
            })
            .Build();

        var defaults = McpServerSetup.NoteRepositoryOptionsFrom(Configuration(null), Home);
        var custom = McpServerSetup.NoteRepositoryOptionsFrom(configured, Home);

        Assert.Equal(("Engrama", "engrama@localhost"), (defaults.AuthorName, defaults.AuthorEmail));
        Assert.Equal(("Bot", "bot@example.com"), (custom.AuthorName, custom.AuthorEmail));
        Assert.Equal("/home/someone/engrama-notes", custom.Path);
    }

    private static IConfiguration Configuration(string? path) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Engrama:Notes:Path"] = path })
            .Build();
}
