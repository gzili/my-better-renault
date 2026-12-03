using System.ComponentModel.DataAnnotations;

namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>
/// The app's only Renault setting. The CLI owns locale, account, VIN and auth (ADR 0002).
/// </summary>
internal sealed class RenaultOptions
{
    public const string SectionName = "Renault";

    /// <summary>Path to the renault-api executable (or a command name resolved via PATH).</summary>
    [Required(AllowEmptyStrings = false)]
    public string CliPath { get; set; } = "";
}
