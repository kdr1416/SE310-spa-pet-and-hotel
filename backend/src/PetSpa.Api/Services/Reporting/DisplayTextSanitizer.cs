using System.Text.RegularExpressions;

namespace PetSpa.Api.Services.Reporting;

public static partial class DisplayTextSanitizer
{
    private const string RedactedToken = "[đã ẩn]";
    private const string LocalChar = @"[\p{L}\p{M}\p{N}!#$%&*+/=?^_`{|}~-]";
    private const string DomainLabel = @"[\p{L}\p{N}](?:[\p{L}\p{M}\p{N}-]*[\p{L}\p{M}\p{N}])?";

    public static string MaskEmails(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        if (!value.Contains('@', StringComparison.Ordinal))
            return value;

        var sanitized = EmailAddressRegex().Replace(value, RedactedToken);
        return AtTokenRegex().Replace(sanitized, RedactedToken);
    }

    [GeneratedRegex(LocalChar + @"(?:(?:\.|'+)?" + LocalChar + ")*@" + DomainLabel + @"(?:\." + DomainLabel + ")+")]
    private static partial Regex EmailAddressRegex();

    [GeneratedRegex(@"[^\s()\[\]{}<>,;:""']*@(?:[^\s()\[\]{}<>,;:""']*[^\s()\[\]{}<>,;:""'.!?])?")]
    private static partial Regex AtTokenRegex();
}
