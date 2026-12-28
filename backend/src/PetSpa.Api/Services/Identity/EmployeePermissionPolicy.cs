namespace PetSpa.Api.Services.Identity;

internal static class EmployeePermissionPolicy
{
    private static readonly HashSet<string> AdminOnly = new(StringComparer.Ordinal)
    {
        "PERMISSION_MANAGE", "SYSTEM_CONFIG", "SCHEDULE_APPROVE", "DEPOSIT_REFUND",
        "EARLY_HANDOVER_APPROVE", "TRACKING_UNLOCK", "PHOTO_EXCEPTION_APPROVE", "REVIEW_READ"
    };
    internal static bool IsAdminOnly(string code) => AdminOnly.Contains(code);
}
