using System.ComponentModel.DataAnnotations;

namespace MyBetterRenault.Api.Infrastructure.Validation;

/// <remarks>Unlike <c>[Range]</c>, not exported to <c>openapi.json</c>: document the step where the endpoint is described (docs/architecture.md).</remarks>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class MultipleOfAttribute(int step)
    : ValidationAttribute($"The field {{0}} must be a multiple of {step}.")
{
    public int Step { get; } = step;

    public override bool IsValid(object? value) => value is int number && number % Step == 0;
}
