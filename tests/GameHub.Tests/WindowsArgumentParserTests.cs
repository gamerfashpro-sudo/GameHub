using GameHub.Infrastructure.Launching;
using Xunit;

namespace GameHub.Tests;

public sealed class WindowsArgumentParserTests
{
    [Fact]
    public void Parse_ReturnsEmptyForNullOrWhitespace()
    {
        Assert.Empty(WindowsArgumentParser.Parse(null));
        Assert.Empty(WindowsArgumentParser.Parse("   \t  "));
    }

    [Fact]
    public void Parse_PreservesQuotedArgumentsAndPaths()
    {
        var result = WindowsArgumentParser.Parse("--mode \"Game Mode\" --path \"C:\\Program Files\\Example\\game.exe\"");

        Assert.Equal(new[] { "--mode", "Game Mode", "--path", "C:\\Program Files\\Example\\game.exe" }, result);
    }

    [Fact]
    public void Parse_HandlesEscapedQuotesAndBackslashes()
    {
        var result = WindowsArgumentParser.Parse("--title \"A \\\"quoted\\\" title\" --tail C:\\Games\\");

        Assert.Equal(new[] { "--title", "A \"quoted\" title", "--tail", "C:\\Games\\" }, result);
    }

    [Fact]
    public void Parse_UnescapesTrailingBackslashBeforeClosingQuote()
    {
        var result = WindowsArgumentParser.Parse("--directory \"C:\\Games\\\\\"");

        Assert.Equal(new[] { "--directory", "C:\\Games\\" }, result);
    }

    [Fact]
    public void Parse_PreservesExplicitEmptyArgument()
    {
        var result = WindowsArgumentParser.Parse("before \"\" after");

        Assert.Equal(new[] { "before", string.Empty, "after" }, result);
    }

    [Fact]
    public void Parse_DoesNotMergeArgumentsAfterQuotedSegment()
    {
        var result = WindowsArgumentParser.Parse("\"prefix\"suffix next");

        Assert.Equal(new[] { "prefixsuffix", "next" }, result);
    }
}
