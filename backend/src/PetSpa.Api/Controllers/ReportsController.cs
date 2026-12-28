using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PetSpa.Api.Services.Reporting;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Reporting;

namespace PetSpa.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/admin/reports")]
public sealed class ReportsController(
    StaffKpiService staffKpiService,
    RevenueReportService revenueReportService,
    OperationsReportService operationsReportService,
    CustomerReportService customerReportService) : ControllerBase
{
    [HttpGet("staff-kpi")]
    public async Task<ActionResult<ApiResponse<StaffKpiReport>>> StaffKpi(
        [FromQuery] string? tuNgay, [FromQuery] string? denNgay, [FromQuery] string? nhom, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirst("id")?.Value, out var actorId) || actorId <= 0)
            return Unauthorized(ApiResponse<StaffKpiReport>.Fail(
                "Phiên đăng nhập không hợp lệ.", "UNAUTHENTICATED", traceId: HttpContext.TraceIdentifier));

        var grouping = nhom ?? (Request.Query.ContainsKey("nhom") ? string.Empty : null);
        var result = await staffKpiService.GetAsync(actorId, new ReportPeriodQuery(tuNgay, denNgay, grouping), ct);
        if (result.Data is null)
            return StatusCode(result.StatusCode, ApiResponse<StaffKpiReport>.Fail(
                result.Message, result.ErrorCode!, result.Errors, HttpContext.TraceIdentifier));

        return Ok(ApiResponse<StaffKpiReport>.Ok(result.Data, result.Message));
    }

    [HttpGet("revenue")]
    public async Task<ActionResult<ApiResponse<RevenueReport>>> Revenue(
        [FromQuery] string? tuNgay, [FromQuery] string? denNgay, [FromQuery] string? nhom, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirst("id")?.Value, out var actorId) || actorId <= 0)
            return Unauthorized(ApiResponse<RevenueReport>.Fail(
                "Phiên đăng nhập không hợp lệ.", "UNAUTHENTICATED", traceId: HttpContext.TraceIdentifier));

        var result = await revenueReportService.GetAsync(actorId, new ReportPeriodQuery(tuNgay, denNgay, nhom), ct);
        if (result.Data is null)
            return StatusCode(result.StatusCode, ApiResponse<RevenueReport>.Fail(
                result.Message, result.ErrorCode!, result.Errors, HttpContext.TraceIdentifier));

        return Ok(ApiResponse<RevenueReport>.Ok(result.Data, result.Message));
    }

    [HttpGet("operations")]
    public async Task<ActionResult<ApiResponse<OperationsReport>>> Operations(
        [FromQuery] string? tuNgay, [FromQuery] string? denNgay, [FromQuery] string? nhom, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirst("id")?.Value, out var actorId) || actorId <= 0)
            return Unauthorized(ApiResponse<OperationsReport>.Fail(
                "Phiên đăng nhập không hợp lệ.", "UNAUTHENTICATED", traceId: HttpContext.TraceIdentifier));

        var result = await operationsReportService.GetAsync(actorId, new ReportPeriodQuery(tuNgay, denNgay, nhom), ct);
        if (result.Data is null)
            return StatusCode(result.StatusCode, ApiResponse<OperationsReport>.Fail(
                result.Message, result.ErrorCode!, result.Errors, HttpContext.TraceIdentifier));

        return Ok(ApiResponse<OperationsReport>.Ok(result.Data, result.Message));
    }

    [HttpGet("customers")]
    public async Task<ActionResult<ApiResponse<CustomersReport>>> Customers(
        [FromQuery] string? tuNgay, [FromQuery] string? denNgay, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirst("id")?.Value, out var actorId) || actorId <= 0)
            return Unauthorized(ApiResponse<CustomersReport>.Fail(
                "Phiên đăng nhập không hợp lệ.", "UNAUTHENTICATED", traceId: HttpContext.TraceIdentifier));

        var result = await customerReportService.GetAsync(actorId, new CustomerReportQuery(tuNgay, denNgay), ct);
        if (result.Data is null)
            return StatusCode(result.StatusCode, ApiResponse<CustomersReport>.Fail(
                result.Message, result.ErrorCode!, result.Errors, HttpContext.TraceIdentifier));

        return Ok(ApiResponse<CustomersReport>.Ok(result.Data, result.Message));
    }
}
