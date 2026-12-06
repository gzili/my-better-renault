using System.ComponentModel.DataAnnotations;

namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>
/// The app's only Renault setting. The CLI owns locale, account, VIN and auth (ADR 0002).
/// </summary>
internal sealed class RenaultOptions
{
    public const string SectionName = "Renault";

    /// <summary>
    /// The renault-api executable: a command name (PATH lookup), an absolute path, or a path
    /// relative to the app's base directory (<see cref="CliExecutable"/>). No default: Development
    /// sets the fake, production sets the real CLI (ADR 0008).
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string CliPath { get; set; } = "";
}
