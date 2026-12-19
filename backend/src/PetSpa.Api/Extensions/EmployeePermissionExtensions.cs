using PetSpa.Api.Filters;
using PetSpa.Api.Services.Identity;
namespace PetSpa.Api.Extensions;
public static class EmployeePermissionExtensions
{
    public static IServiceCollection AddEmployeePermissions(this IServiceCollection services) => services
        .AddScoped<EmployeePermissionService>().AddScoped<EmployeeAdminAccessFilter>();
}
