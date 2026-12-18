#nullable enable

using Moq;
using NetDaemon.HassModel;
using NetDaemon.HassModel.Entities;
using NuttyTree.NetDaemon.Application.People;
using Xunit;

namespace NuttyTree.NetDaemon.Application.UnitTests.People;

public class PeopleList_Tests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData(" , ; ")]
    public void Parse_NoPeople_IsEmpty(string? people)
    {
        Assert.Empty(PeopleList.Parse(people));
    }

    [Theory]
    [InlineData("Chris", new[] { "Chris" })]
    [InlineData("Chris,Melissa", new[] { "Chris", "Melissa" })]
    [InlineData(" Chris ,  Melissa ", new[] { "Chris", "Melissa" })]
    [InlineData("Chris and Melissa", new[] { "Chris", "Melissa" })]
    [InlineData("Chris AND Melissa & Mayson; Grandma", new[] { "Chris", "Melissa", "Mayson", "Grandma" })]
    [InlineData("chris, Chris, CHRIS", new[] { "chris" })]
    [InlineData("Sandy", new[] { "Sandy" })]
    [InlineData("Alexander", new[] { "Alexander" })]
    public void Parse_SplitsOnCommasAmpersandsAndAnd(string people, string[] expected)
    {
        Assert.Equal(expected, PeopleList.Parse(people));
    }

    [Fact]
    public void Join_PeopleAreSeparatedByCommas_AndNoPeopleIsNull()
    {
        Assert.Equal("Chris,Melissa", PeopleList.Join(["Chris", "Melissa"]));
        Assert.Null(PeopleList.Join([]));
    }

    [Theory]
    [InlineData(new string[0], "")]
    [InlineData(new[] { "Chris" }, "Chris")]
    [InlineData(new[] { "Chris", "Melissa" }, "Chris and Melissa")]
    [InlineData(new[] { "Chris", "Melissa", "Mayson" }, "Chris, Melissa and Mayson")]
    public void ToSentence_ListsThePeopleNaturally(string[] people, string expected)
    {
        Assert.Equal(expected, PeopleList.ToSentence(people));
    }

    [Fact]
    public void GetPeopleAtHome_ReturnsOnlyThePeopleWhoseStateIsHome()
    {
        var haContext = new Mock<IHaContext>();
        haContext.Setup(x => x.GetState("person.chris")).Returns(new EntityState { State = "home" });
        haContext.Setup(x => x.GetState("person.melissa")).Returns(new EntityState { State = "not_home" });
        haContext.Setup(x => x.GetState("person.mayson")).Returns(new EntityState { State = "HOME" });

        var atHome = haContext.Object.GetPeopleAtHome(["Chris", "Melissa", "Mayson", "Unknown"]);

        Assert.Equal(["Chris", "Mayson"], atHome);
    }

    [Theory]
    [InlineData(new[] { "Mayson", "Chris", "Melissa" }, new[] { "Melissa", "Chris", "Mayson" })]
    [InlineData(new[] { "chris", "MELISSA" }, new[] { "MELISSA", "chris" })]
    [InlineData(new[] { "Zoe", "Mayson", "Grandma", "Chris" }, new[] { "Chris", "Mayson", "Grandma", "Zoe" })]
    [InlineData(new string[0], new string[0])]
    public void Order_IsMelissaChrisAndMaysonThenEveryoneElseAlphabetically(string[] people, string[] expected)
    {
        Assert.Equal(expected, PeopleList.Order(people));
    }
}
