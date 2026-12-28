using PetSpa.Api.Services.Reporting;

namespace PetSpa.Api.Extensions;

public static class ReportingExtensions
{
    public static IServiceCollection AddReporting(this IServiceCollection services) =>
        services
            .AddScoped<StaffKpiService>()
            .AddScoped<RevenueReportService>()
            .AddScoped<OperationsReportService>()
            .AddScoped<CustomerReportService>();
}
