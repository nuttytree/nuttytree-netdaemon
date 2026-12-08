using System;
using Xunit;

namespace NuttyTree.NetDaemon.Infrastructure.UnitTests.Extensions;

public class StringExtensions_Tests
{
    [Theory]
    [InlineData("abc", "ABC", true)]
    [InlineData("abc", "abd", false)]
    [InlineData(null, null, true)]
    [InlineData(null, "abc", false)]
    [InlineData("abc", null, false)]
    public void CaseInsensitiveEquals_ReturnsExpected(string? left, string? right, bool expected)
    {
        Assert.Equal(expected, left.CaseInsensitiveEquals(right));
    }

    [Fact]
    public void PickRandom_ReturnsOneOfTheValues()
    {
        string[] values = ["a", "b", "c"];

        Assert.Contains(values.PickRandom(), values);
    }

    [Fact]
    public void PickRandom_NoValues_Throws()
    {
        Assert.Throws<InvalidOperationException>(() => Array.Empty<string>().PickRandom());
    }
}
