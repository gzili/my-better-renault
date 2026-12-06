using MyBetterRenault.Api.Infrastructure.Renault;

namespace MyBetterRenault.Api.Tests.Renault;

public sealed class CliExecutableTests
{
    private static readonly string BaseDirectory = Path.Combine(Path.GetTempPath(), "app");

    [Fact]
    public void Command_name_is_left_for_the_path_lookup()
    {
        Assert.Equal("renault-api", CliExecutable.Resolve("renault-api", BaseDirectory));
    }

    [Fact]
    public void Absolute_path_is_used_as_is()
    {
        var absolute = Path.Combine(Path.GetTempPath(), "venv", "renault-api");

        Assert.Equal(absolute, CliExecutable.Resolve(absolute, BaseDirectory));
    }

    [Theory]
    [InlineData("fake-renault-cli/FakeRenaultCli")]
    [InlineData("./fake-renault-cli/FakeRenaultCli")]
    public void Relative_path_with_a_directory_resolves_next_to_the_app(string cliPath)
    {
        Assert.Equal(
            Path.Combine(BaseDirectory, "fake-renault-cli", "FakeRenaultCli"),
            CliExecutable.Resolve(cliPath, BaseDirectory));
    }
}
