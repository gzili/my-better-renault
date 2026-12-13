using System.ComponentModel.DataAnnotations;

namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>
/// The app's only Renault setting. Everything else (URLs, API keys, account, VIN, login token) is
/// read from the CLI's credential file (ADR 0009).
/// </summary>
internal sealed class RenaultOptions
{
    public const string SectionName = "Renault";

    /// <summary>
    /// The renault-api CLI's credential file, absolute or relative to the content root. No default
    /// on purpose: a dev machine must never silently pick up the real file from the user's home.
    /// Development sets the simulator's fake file, production the real one (ADR 0010).
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    public string CredentialFile { get; set; } = "";
}
