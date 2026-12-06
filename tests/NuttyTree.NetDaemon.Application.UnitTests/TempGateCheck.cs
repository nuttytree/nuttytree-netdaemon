using Xunit;

namespace NuttyTree.NetDaemon.Application.UnitTests;

public class TempGateCheck
{
    [Fact]
    public void ShouldFail() => Assert.Fail("Temporary failure to verify the test gate");
}
