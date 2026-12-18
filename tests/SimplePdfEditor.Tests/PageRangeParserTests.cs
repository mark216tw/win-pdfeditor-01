using Com.Mark.SimplePdfEditor.Helpers;

namespace Com.Mark.SimplePdfEditor.Tests;

public sealed class PageRangeParserTests
{
    [Theory]
    [InlineData("1", 5, "1")]
    [InlineData("1,3,5", 5, "1,3,5")]
    [InlineData("5, 1-3, 3", 5, "1,2,3,5")]
    [InlineData("1-3, 5, 8-10", 10, "1,2,3,5,8,9,10")]
    [InlineData("1，3、5；6", 6, "1,3,5,6")]
    [InlineData(" 1 - 3 ", 3, "1,2,3")]
    [InlineData("1－3", 3, "1,2,3")]
    [InlineData("1-1", 3, "1")]
    [InlineData("1,,3", 3, "1,3")]
    public void TryParse_ValidInput_ReturnsSortedDistinctPageNumbers(
        string input,
        int pageCount,
        string expectedCsv)
    {
        var expected = expectedCsv.Split(',').Select(int.Parse).ToArray();

        var success = PageRangeParser.TryParse(input, pageCount, out var pageNumbers);

        Assert.True(success);
        Assert.Equal(expected, pageNumbers);
    }

    [Theory]
    [InlineData(null, 5)]
    [InlineData("", 5)]
    [InlineData("   ", 5)]
    [InlineData("0", 5)]
    [InlineData("-1", 5)]
    [InlineData("6", 5)]
    [InlineData("1-6", 5)]
    [InlineData("3-1", 5)]
    [InlineData("abc", 5)]
    [InlineData("1-", 5)]
    [InlineData("-3", 5)]
    [InlineData("1-2-3", 5)]
    [InlineData("1, abc", 5)]
    [InlineData("0-2", 5)]
    [InlineData(" , ", 5)]
    [InlineData("1", 0)]
    [InlineData("1", -2)]
    public void TryParse_InvalidInput_ReturnsFalse(string? input, int pageCount)
    {
        var success = PageRangeParser.TryParse(input, pageCount, out var pageNumbers);

        Assert.False(success);
        Assert.Empty(pageNumbers);
    }
}
