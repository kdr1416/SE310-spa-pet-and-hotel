using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using PetSpa.Api.Services.Identity;
using PetSpa.Core.Common;

namespace PetSpa.Api.Filters;

public sealed class EmployeeAdminAccessFilter(EmployeePermissionService service) : IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        context.HttpContext.Response.Headers.CacheControl = "no-store";
        if (!int.TryParse(context.HttpContext.User.FindFirst("id")?.Value, out var actorId) || actorId <= 0)
        {
            context.Result = Failure(context, 401, "UNAUTHENTICATED", "Phiên đăng nhập không hợp lệ."); return;
        }
        try
        {
            if (!await service.CanManageAsync(actorId, context.HttpContext.RequestAborted))
            { context.Result = Failure(context, 403, "FORBIDDEN", "Bạn không có quyền quản lý quyền nhân viên."); return; }
        }
        catch (Exception e) when (EmployeePermissionService.IsTransient(e))
        { context.Result = Failure(context, 503, "TEMPORARY_FAILURE", "Dịch vụ tạm thời không khả dụng."); return; }
        await next();
    }
    private static ObjectResult Failure(ResourceExecutingContext context, int status, string code, string message) =>
        new(ApiResponse<object>.Fail(message, code, traceId: context.HttpContext.TraceIdentifier)) { StatusCode = status };
}
