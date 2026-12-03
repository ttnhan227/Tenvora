using System.ComponentModel.DataAnnotations;

namespace Tenvora.Api.Common;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class OptionalEmailAddressAttribute : ValidationAttribute
{
    private static readonly EmailAddressAttribute EmailValidator = new();

    public OptionalEmailAddressAttribute()
        : base("The Email field is not a valid e-mail address.")
    {
    }

    public override bool IsValid(object? value)
    {
        if (value is null)
            return true;

        if (value is not string str)
            return false;

        var trimmed = str.Trim();
        if (trimmed.Length == 0)
            return true;

        return EmailValidator.IsValid(trimmed);
    }
}
