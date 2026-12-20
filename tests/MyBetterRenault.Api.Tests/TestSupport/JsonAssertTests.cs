using Xunit.Sdk;

namespace MyBetterRenault.Api.Tests.TestSupport;

public sealed class JsonAssertTests
{
    [Theory]
    [InlineData("""{"a":1,"b":[1,2]}""", """{ "b": [ 1, 2 ], "a": 1 }""")]
    [InlineData("""{"a":1.0}""", """{"a":1}""")]
    [InlineData("""{"a":"\u002B"}""", """{"a":"+"}""")]
    [InlineData("null", " null ")]
    public void Layout_property_order_and_spelling_do_not_matter(string expected, string actual) =>
        JsonAssert.Equal(expected, actual);

    [Theory]
    [InlineData("[1,2]", "[2,1]")]
    [InlineData("""{"a":null}""", "{}")]
    [InlineData("{}", """{"a":null}""")]
    [InlineData("""{"a":1}""", """{"a":"1"}""")]
    [InlineData("""{"a":{"b":1}}""", """{"a":{"b":2}}""")]
    public void Different_content_fails(string expected, string actual) =>
        Assert.Throws<FailException>(() => JsonAssert.Equal(expected, actual));

    [Fact]
    public void A_failure_shows_both_sides_indented()
    {
        var exception = Assert.Throws<FailException>(() => JsonAssert.Equal("""{"a":1}""", """{"a":"é"}"""));

        Assert.Equal(
            """
            The JSON differs.
            Expected:
            {
              "a": 1
            }
            Actual:
            {
              "a": "é"
            }
            """,
            exception.Message
        );
    }

    [Theory]
    [InlineData("{", "{}", "expected")]
    [InlineData("{}", "oops", "actual")]
    [InlineData("{}", "", "actual")]
    [InlineData("{}", null, "actual")]
    [InlineData("""{"a":2}""", """{"a":1,"a":2}""", "actual")]
    public void Invalid_json_fails_naming_the_side_and_its_text(string expected, string? actual, string side)
    {
        var exception = Assert.Throws<FailException>(() => JsonAssert.Equal(expected, actual));

        Assert.StartsWith($"The {side} value is not valid JSON", exception.Message, StringComparison.Ordinal);
        Assert.EndsWith(
            (side == "expected" ? expected : actual) ?? "(null)",
            exception.Message,
            StringComparison.Ordinal
        );
    }
}
