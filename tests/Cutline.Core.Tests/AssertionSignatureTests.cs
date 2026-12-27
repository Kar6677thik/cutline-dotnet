using Cutline.Core.Domain;

namespace Cutline.Core.Tests;

public sealed class AssertionSignatureTests
{
    [Theory]
    [InlineData("Assert.Equal() Failure: Values differ\nExpected: 0.00\nActual:   5.00")]
    [InlineData("Assert.Equal() Failure: Values differ\r\nExpected: 0.00\r\nActual:   5.00\r\n")]
    [InlineData("Assert.Equal() Failure: Values differ  \nExpected: 0.00 \nActual:   5.00\n\n")]
    public void Line_endings_and_trailing_space_do_not_matter(string message) =>
        Assert.Equal(new AssertionSignature("Assert.Equal", "0.00", "5.00"), AssertionSignature.Parse(message));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("System.NullReferenceException : Object reference not set to an instance of an object.")]
    [InlineData("Assert.True() Failure\nExpected: True\nActual:   False")]
    [InlineData("Assert.NotEqual() Failure: Values are equal\nExpected: Not 1\nActual:   1")]
    [InlineData("Assert.Equal() Failure: Strings differ\n           ↓ (pos 0)\nExpected: \"a\"\nActual:   \"b\"\n           ↑ (pos 0)")]
    [InlineData("Assert.Equal() Failure: Values differ\nExpected: 0.00")]
    [InlineData("Assert.Equal() Failure: Values differ\nExpected: 0.00\nActual:   5.00\nmore")]
    [InlineData("Shipping is wrong\nAssert.Equal() Failure: Values differ\nExpected: 0.00\nActual:   5.00")]
    [InlineData("Assert.Equal() Failure: Values differ\nExpected: Cart { Name = \"a···\" }\nActual:   Cart { Name = \"a···\" }")]
    public void Unknown_formats_have_no_signature(string? message) => Assert.Null(AssertionSignature.Parse(message));

    [Fact]
    public void Values_are_compared_as_text() => Assert.NotEqual(
        AssertionSignature.Parse("Assert.Equal() Failure: Values differ\nExpected: 0.00\nActual:   5.0"),
        AssertionSignature.Parse("Assert.Equal() Failure: Values differ\nExpected: 0.00\nActual:   5.00"));
}
