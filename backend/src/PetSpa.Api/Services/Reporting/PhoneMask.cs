namespace PetSpa.Api.Services.Reporting;

public static class PhoneMask
{
    public static string? Mask(string? phone)
    {
        if (phone is null)
            return null;

        var digits = new string(phone.Where(char.IsAsciiDigit).ToArray());
        if (digits.Length == 11 && digits.StartsWith("84", StringComparison.Ordinal))
            digits = "0" + digits[2..];

        return digits.Length >= 9 ? digits[..3] + "****" + digits[^3..] : "****";
    }
}
