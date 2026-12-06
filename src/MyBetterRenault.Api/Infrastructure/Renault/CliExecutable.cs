namespace MyBetterRenault.Api.Infrastructure.Renault;

internal static class CliExecutable
{
    /// <summary>
    /// A bare command name is left for the PATH lookup; a relative path with a directory part
    /// resolves against the app's base directory, not the working directory, which differs between
    /// Rider, <c>dotnet watch</c> and agents (Development runs bin/…/fake-renault-cli/).
    /// </summary>
    public static string Resolve(string cliPath, string baseDirectory) =>
        Path.IsPathRooted(cliPath) || Path.GetFileName(cliPath) == cliPath
            ? cliPath
            : Path.GetFullPath(Path.Combine(baseDirectory, cliPath));
}
