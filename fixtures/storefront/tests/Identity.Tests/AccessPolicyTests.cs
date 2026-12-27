using Identity;
using Xunit;

namespace IdentityTests;

public sealed class AccessPolicyTests
{
    [Theory]
    [InlineData("ada", true)]
    [InlineData(" ", false)]
    public void Only_named_users_can_buy(string userName, bool expected) =>
        Assert.Equal(expected, AccessPolicy.CanBuy(userName));
}
