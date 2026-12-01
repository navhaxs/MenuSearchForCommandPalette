using Xunit;

namespace MenuSearch.Core.Tests;

public class FuzzyMatcherTests
{
    [Fact]
    public void Subsequence_query_matches_with_positive_score()
        => Assert.True(FuzzyMatcher.Score("fsa", "File > Save As...") > 0);

    [Fact]
    public void Non_matching_query_returns_minus_one()
        => Assert.Equal(-1, FuzzyMatcher.Score("xyz", "File > Save As..."));

    [Fact]
    public void Matching_is_case_insensitive()
        => Assert.Equal(FuzzyMatcher.Score("save", "File > Save"), FuzzyMatcher.Score("SAVE", "File > Save"));

    [Fact]
    public void Word_start_match_beats_mid_word_match()
        => Assert.True(FuzzyMatcher.Score("op", "File > Open") > FuzzyMatcher.Score("op", "File > Stop"));

    [Fact]
    public void Shorter_text_beats_longer_text_for_same_match()
        => Assert.True(FuzzyMatcher.Score("save", "File > Save") > FuzzyMatcher.Score("save", "File > Save All Open Files"));

    [Fact]
    public void Empty_query_matches_everything_with_neutral_score()
        => Assert.Equal(0, FuzzyMatcher.Score("", "anything"));

    [Fact]
    public void MenuCommand_DisplayPath_joins_segments_with_arrow()
    {
        var command = new MenuCommand(["File", "Save As..."], "Ctrl+Shift+S", () => true);

        Assert.Equal("File > Save As...", command.DisplayPath);
    }
}
