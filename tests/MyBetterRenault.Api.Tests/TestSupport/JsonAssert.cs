using System.Text.Encodings.Web;
using System.Text.Json;

namespace MyBetterRenault.Api.Tests.TestSupport;

internal static class JsonAssert
{
    private static readonly JsonDocumentOptions ParseOptions = new() { AllowDuplicateProperties = false };

    private static readonly JsonSerializerOptions IndentedOptions = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// Both texts hold the same JSON content. Whitespace, property order, escapes and number spelling
    /// (<c>1.0</c> and <c>1</c>) don't matter; where the exact text does, use <c>Assert.Equal</c>.
    /// </summary>
    public static void Equal(string expected, string? actual)
    {
        var expectedJson = Parse(expected, "expected");
        var actualJson = Parse(actual, "actual");
        if (!JsonElement.DeepEquals(expectedJson, actualJson))
        {
            Assert.Fail($"The JSON differs.\nExpected:\n{Indent(expectedJson)}\nActual:\n{Indent(actualJson)}");
        }
    }

    private static JsonElement Parse(string? json, string side)
    {
        try
        {
            return JsonElement.Parse(json ?? "", ParseOptions);
        }
        catch (JsonException exception)
        {
            Assert.Fail($"The {side} value is not valid JSON ({exception.Message}):\n{json ?? "(null)"}");
            throw;
        }
    }

    private static string Indent(JsonElement json) => JsonSerializer.Serialize(json, IndentedOptions);
}
