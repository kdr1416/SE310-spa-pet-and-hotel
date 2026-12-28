using PetSpa.Core.DTOs.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PetSpa.Api.Filters;
using PetSpa.Api.Services.Identity;
using PetSpa.Core.Common;

namespace PetSpa.Api.Controllers.Identity;

[ApiController, Authorize, Route("api/admin/employees")]
[ServiceFilter(typeof(EmployeeAdminAccessFilter))]
public sealed class EmployeesController(EmployeePermissionService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int? trang, [FromQuery] int? kichThuocTrang, CancellationToken ct)
    {
        if ((Request.Query.ContainsKey("trang") && !trang.HasValue) || (Request.Query.ContainsKey("kichThuocTrang") && !kichThuocTrang.HasValue))
            return BadRequest(ApiResponse<object>.Fail("Dữ liệu phân trang không hợp lệ.", "VALIDATION_FAILED", traceId: HttpContext.TraceIdentifier));
        return Respond(await service.ListAsync(ActorId, trang, kichThuocTrang, ct));
    }
    [HttpGet("{id}")]
    public async Task<IActionResult> Get(int id, CancellationToken ct) => Respond(await service.GetAsync(ActorId, id, ct));
    [HttpGet("/api/admin/permissions")]
    public async Task<IActionResult> Permissions(CancellationToken ct) => Respond(await service.GetPermissionsAsync(ActorId, ct));

    [HttpPut("{id}/role")]
    public async Task<IActionResult> SetRole(int id, [FromBody] RoleWriteRequest request, CancellationToken ct) =>
        Respond(await service.SetRoleAsync(ActorId, id, request, Request.Headers.IfMatch.ToString(), HttpContext.TraceIdentifier, ct));

    [HttpPut("{id}/permissions")]
    public async Task<IActionResult> SetPermissions(int id, [FromBody] PermissionsWriteRequest request, CancellationToken ct) =>
        Respond(await service.SetPermissionsAsync(ActorId, id, request, Request.Headers.IfMatch.ToString(), HttpContext.TraceIdentifier, ct));

    private int ActorId => int.Parse(User.FindFirst("id")!.Value);
    private IActionResult Respond<T>(EmployeeResult<T> result) where T : class
    {
        Response.Headers.CacheControl = "no-store";
        if (result.Data is null) return StatusCode(result.StatusCode, ApiResponse<T>.Fail(result.Message, result.ErrorCode!, result.Errors, HttpContext.TraceIdentifier));
        if (result.ETag is { } version) Response.Headers.ETag = version;
        return StatusCode(result.StatusCode, ApiResponse<T>.Ok(result.Data, result.Message));
    }
}
