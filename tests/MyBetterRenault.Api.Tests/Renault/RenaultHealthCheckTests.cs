using MyBetterRenault.Api.Infrastructure.Renault;

namespace MyBetterRenault.Api.Tests.Renault;

public sealed class RenaultHealthCheckTests
{
    [Theory]
    [InlineData("http://127.0.0.1:5090", "http://127.0.0.1:5090", "simulated")]
    [InlineData("http://localhost:5090", "http://[::1]:5090", "simulated")]
    [InlineData("https://gigya.example.test", "https://kamereon.example.test", "real")]
    [InlineData("http://127.0.0.1:5090", "https://kamereon.example.test", "real")]
    [InlineData("https://gigya.example.test", "http://127.0.0.1:5090", "real")]
    public void Target_is_simulated_only_when_both_root_urls_are_loopback(
        string gigyaRootUrl,
        string kamereonRootUrl,
        string expected
    )
    {
        Assert.Equal(expected, RenaultHealthCheck.TargetOf(gigyaRootUrl, kamereonRootUrl));
    }
}
