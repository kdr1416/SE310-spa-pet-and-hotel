namespace PetSpa.Api.Services.Notification;

/// <summary>Masks recipients for admin screens: n***@g***.com. Anything unusual becomes "***".</summary>
public static class EmailAddressMasker
{
    private const string Hidden = "***";

    public static string Mask(string? email)
    {
        var value = email?.Trim();
        if (string.IsNullOrEmpty(value)) return Hidden;
        var at = value.IndexOf('@');
        if (at <= 0 || at != value.LastIndexOf('@') || at == value.Length - 1) return Hidden;

        var domain = value[(at + 1)..];
        var dot = domain.IndexOf('.');
        if (dot <= 0 || dot == domain.Length - 1) return Hidden;

        return $"{value[0]}***@{domain[0]}***{domain[dot..]}";
    }
}
