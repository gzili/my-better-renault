namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>
/// A failed Renault call. <see cref="Code"/> is an <c>ApiErrorCodes</c> value; the message is for
/// logs only and never reaches the HTTP response.
/// </summary>
internal sealed class RenaultException(string code, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public string Code { get; } = code;
}
