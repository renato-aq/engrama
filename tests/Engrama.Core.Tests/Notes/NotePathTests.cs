using Engrama.Core.Notes;
using Xunit;

namespace Engrama.Core.Tests.Notes;

public class NotePathTests
{
    [Theory]
    [InlineData("notes/a.md")]
    [InlineData("projects/payments-gateway/runbooks/deploy.md")]
    [InlineData("README.md")]
    [InlineData("estudos/rotação.md")]
    public void Accepts_relative_markdown_paths(string path)
    {
        Assert.Equal(path, ResultAssert.Success(NotePath.Parse(path)).Value);
    }

    [Theory]
    [InlineData(null, "is required")]
    [InlineData("", "is required")]
    [InlineData("/etc/passwd.md", "must be relative")]
    [InlineData("C:/notes/a.md", "must be relative")]
    [InlineData("notes\\a.md", "must be relative")]
    [InlineData("../outside.md", "`..`")]
    [InlineData("notes/../../outside.md", "`..`")]
    [InlineData("notes/./a.md", "`.`")]
    [InlineData("notes//a.md", "empty segments")]
    [InlineData(".git/config.md", "start with a dot")]
    [InlineData("notes/.hidden.md", "start with a dot")]
    [InlineData("notes/a.txt", "`.md` file")]
    [InlineData("notes/a.MD", "`.md` file")]
    [InlineData("notes/", "`.md` file")]
    [InlineData("notes/a\n.md", "control characters")]
    public void Refuses_paths_outside_the_rules(string? path, string expected)
    {
        Assert.Contains(expected, ResultAssert.Invalid(NotePath.Parse(path)), StringComparison.Ordinal);
    }

    [Fact]
    public void Limits_the_length()
    {
        ResultAssert.Invalid(NotePath.Parse(new string('a', NotePath.MaxLength) + ".md"));
    }
}
