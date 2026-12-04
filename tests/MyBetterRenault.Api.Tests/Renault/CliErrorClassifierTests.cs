using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;

namespace MyBetterRenault.Api.Tests.Renault;

// Until M1 captures real error stderr, every non-zero exit is upstream_error whatever stderr says.
// The stderr strings below are arbitrary on purpose: the test asserts that they are ignored.
// When error fixtures land, add one case per fixture here.
public sealed class CliErrorClassifierTests
{
    [Theory]
    [InlineData(1, "")]
    [InlineData(1, "Error: something went wrong")]
    [InlineData(2, "Usage: renault-api [OPTIONS] COMMAND [ARGS]...")]
    [InlineData(-1, "Traceback (most recent call last):")]
    [InlineData(137, "")]
    public void Non_zero_exit_is_upstream_error(int exitCode, string stderr) =>
        Assert.Equal(ApiErrorCodes.UpstreamError, CliErrorClassifier.Classify(exitCode, stderr));

    [Fact]
    public void Exit_code_zero_is_rejected() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => CliErrorClassifier.Classify(0, ""));
}
