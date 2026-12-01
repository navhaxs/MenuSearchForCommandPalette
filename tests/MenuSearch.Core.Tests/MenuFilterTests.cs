using Xunit;

namespace MenuSearch.Core.Tests;

public class MenuFilterTests
{
    private static MenuCommand Command(params string[] path) => new(path, null, () => true);

    private static readonly MenuCommand[] Commands =
    [
        Command("File", "Open"),
        Command("File", "Save As..."),
        Command("Edit", "Find"),
        Command("Edit", "Select All"),
    ];

    [Fact]
    public void Empty_query_returns_all_in_menu_order()
    {
        var result = MenuFilter.Apply(Commands, "", max: 10);

        Assert.Equal(Commands, result);
    }

    [Fact]
    public void Whitespace_only_query_counts_as_empty()
    {
        Assert.Equal(Commands, MenuFilter.Apply(Commands, "   ", max: 10));
    }

    [Fact]
    public void Query_filters_out_non_matches_and_ranks_best_first()
    {
        var result = MenuFilter.Apply(Commands, "sa", max: 10);

        Assert.Equal(["File > Save As...", "Edit > Select All"], result.Select(c => c.DisplayPath).ToArray());
    }

    [Fact]
    public void Query_with_no_match_returns_empty()
        => Assert.Empty(MenuFilter.Apply(Commands, "zzz", max: 10));

    [Fact]
    public void Result_is_capped_at_max()
        => Assert.Equal(2, MenuFilter.Apply(Commands, "", max: 2).Count);
}
