using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PetSpa.Api.Services.Billing;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Billing;

namespace PetSpa.Api.Controllers.Billing;

[ApiController]
[Authorize]
public sealed class AdminCatalogController(ICatalogService catalogService) : ControllerBase
{
    /// <summary>
    /// E30r (S3-C4a): Catalog quản trị, gồm cả mục đã tắt
    /// </summary>
    [HttpGet("/api/admin/catalog")]
    public async Task<IActionResult> GetAdminCatalog(CancellationToken ct)
    {
        if (!TryActor(out var actorId)) return Unauthenticated();
        return Respond(await catalogService.GetAdminCatalogAsync(actorId, ct));
    }

    /// <summary>
    /// E30a: Tạo dịch vụ mới kèm bảng giá 4 size
    /// </summary>
    [HttpPost("/api/admin/services")]
    public async Task<IActionResult> CreateService([FromBody] ServiceWriteRequest request, CancellationToken ct)
    {
        if (!TryActor(out var actorId)) return Unauthenticated();
        return Respond(await catalogService.CreateServiceAsync(actorId, request, HttpContext.TraceIdentifier, ct));
    }

    /// <summary>
    /// E30b: Cập nhật thông tin hoặc bảng giá dịch vụ
    /// </summary>
    [HttpPatch("/api/admin/services/{id:int}")]
    public async Task<IActionResult> UpdateService([FromRoute] int id, [FromBody] ServicePatchRequest request, CancellationToken ct)
    {
        if (!TryActor(out var actorId)) return Unauthenticated();
        if (id <= 0) return InvalidId();
        return Respond(await catalogService.UpdateServiceAsync(actorId, id, request, HttpContext.TraceIdentifier, ct));
    }

    /// <summary>
    /// E31a: Tạo combo dịch vụ kèm bảng giá 4 size
    /// </summary>
    [HttpPost("/api/admin/combos")]
    public async Task<IActionResult> CreateCombo([FromBody] ComboWriteRequest request, CancellationToken ct)
    {
        if (!TryActor(out var actorId)) return Unauthenticated();
        return Respond(await catalogService.CreateComboAsync(actorId, request, HttpContext.TraceIdentifier, ct));
    }

    /// <summary>
    /// E31b: Cập nhật combo dịch vụ hoặc bảng giá
    /// </summary>
    [HttpPatch("/api/admin/combos/{id:int}")]
    public async Task<IActionResult> UpdateCombo([FromRoute] int id, [FromBody] ComboPatchRequest request, CancellationToken ct)
    {
        if (!TryActor(out var actorId)) return Unauthenticated();
        if (id <= 0) return InvalidId();
        return Respond(await catalogService.UpdateComboAsync(actorId, id, request, HttpContext.TraceIdentifier, ct));
    }

    /// <summary>
    /// E32: Cập nhật 4 khoảng cân nặng chuẩn S/M/L/XL
    /// </summary>
    [HttpPut("/api/admin/weight-coefficients")]
    public async Task<IActionResult> UpdateWeightCoefficients([FromBody] SizeWriteRequest request, CancellationToken ct)
    {
        if (!TryActor(out var actorId)) return Unauthenticated();
        return Respond(await catalogService.UpdateWeightCoefficientsAsync(actorId, request, HttpContext.TraceIdentifier, ct));
    }

    private bool TryActor(out int id) => int.TryParse(User.FindFirst("id")?.Value, out id) && id > 0;

    private IActionResult Unauthenticated() => Unauthorized(ApiResponse<object>.Fail(
        "Phiên đăng nhập không hợp lệ.", "UNAUTHENTICATED", traceId: HttpContext.TraceIdentifier));

    private IActionResult InvalidId() => Respond(new CatalogMutationResult<object>(400, Message: "ID phải lớn hơn 0.",
        ErrorCode: "VALIDATION_FAILED", Errors: [new() { Field = "id", Message = "ID phải lớn hơn 0." }]));

    private IActionResult Respond<T>(CatalogMutationResult<T> result) => StatusCode(result.StatusCode,
        result.StatusCode is >= 200 and < 300
            ? ApiResponse<T>.Ok(result.Data!, result.Message)
            : ApiResponse<T>.Fail(result.Message, result.ErrorCode!, result.Errors, HttpContext.TraceIdentifier));
}
