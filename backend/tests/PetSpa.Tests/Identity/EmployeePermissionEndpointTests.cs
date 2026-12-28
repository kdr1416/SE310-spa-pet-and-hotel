using System.Text;
using Microsoft.EntityFrameworkCore;
using static PetSpa.Tests.Identity.EmployeeTestSupport;
namespace PetSpa.Tests.Identity;
public class EmployeePermissionEndpointTests
{
    [Fact]
    public async Task Permissions_ReplaceAllPreservesRetainedGrantMetadata()
    {
        await using var f=await CreateAsync();await f.SetGrantsAsync("staff","CARE_UPDATE","SCHEDULE_REGISTER");using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");
        await using var db=f.Database.CreateContext();var before=await db.NhanVienQuyenSet.AsNoTracking().SingleAsync(x=>x.NhanVienId==id&&x.MaQuyen=="CARE_UPDATE");f.Clock.UtcNow=f.Clock.UtcNow.AddMinutes(1);
        var r=await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"PHOTO_UPLOAD","CARE_UPDATE"},lyDo="Change duties"},await EtagAsync(c,id));Assert.Equal(200,(int)r.StatusCode);
        var grants=await db.NhanVienQuyenSet.AsNoTracking().Where(x=>x.NhanVienId==id).OrderBy(x=>x.MaQuyen).ToListAsync();Assert.Equal(new[]{"CARE_UPDATE","PHOTO_UPLOAD"},grants.Select(x=>x.MaQuyen));Assert.Equal(before.CapAt,grants[0].CapAt);Assert.Equal(before.CreatedAt,grants[0].CreatedAt);Assert.Equal(before.UpdatedAt,grants[0].UpdatedAt);Assert.Equal(before.CapBoiId,grants[0].CapBoiId);Assert.Equal(f.Clock.UtcNow,grants[1].CapAt);Assert.Equal(await f.IdAsync("manager"),grants[1].CapBoiId);
    }
    [Fact]
    public async Task Permissions_EmptyClearsAllowedSet_AndDoesNotInvokeBootstrap()
    {
        await using var f=await CreateAsync();await f.SetGrantsAsync("staff","SCHEDULE_REGISTER");using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");
        var r=await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=Array.Empty<string>(),lyDo="Remove grant"},await EtagAsync(c,id));Assert.Equal(200,(int)r.StatusCode);Assert.Empty((await JsonAsync(r)).GetProperty("data").GetProperty("quyen").EnumerateArray());
        await using var db=f.Database.CreateContext();Assert.Equal(6,await db.NhanVienSet.CountAsync());Assert.Empty(await db.NhanVienQuyenSet.Where(x=>x.NhanVienId==id).ToListAsync());Assert.Equal("EMPLOYEE_PERMISSIONS_SET",(await db.AuditLogSet.SingleAsync()).HanhDong);
    }
    public static IEnumerable<object[]> AdminOnlyCases()=>AdminOnly.Select(x=>new object[]{x});
    [Theory][MemberData(nameof(AdminOnlyCases))]
    public async Task StaffTarget_AdminOnlyGrant_Returns403(string code)
    {
        await using var f=await CreateAsync();using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");await AssertErrorAsync(await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{code},lyDo="Test policy"},await EtagAsync(c,id)),403,"FORBIDDEN");
        await using var db=f.Database.CreateContext();Assert.Equal(0,await db.AuditLogSet.CountAsync());Assert.Empty(await db.NhanVienQuyenSet.Where(x=>x.NhanVienId==id).ToListAsync());
    }
    // P1-03: legacy STAFF giữ grant Admin-only. Chỉ chặn Admin-only MỚI thêm; giữ nguyên hoặc gỡ vẫn hợp lệ.
    [Fact]
    public async Task LegacyStaff_RetainingAdminOnlyGrantWhileChangingOthers_Returns200AndKeepsMetadata()
    {
        await using var f=await CreateAsync();await f.SetGrantsAsync("staff","PERMISSION_MANAGE","SYSTEM_CONFIG");using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");
        await using var db=f.Database.CreateContext();var before=await db.NhanVienQuyenSet.AsNoTracking().Where(x=>x.NhanVienId==id).OrderBy(x=>x.MaQuyen).ToListAsync();f.Clock.UtcNow=f.Clock.UtcNow.AddMinutes(1);
        var r=await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"PERMISSION_MANAGE","SYSTEM_CONFIG","PHOTO_UPLOAD"},lyDo="Edit others only"},await EtagAsync(c,id));Assert.Equal(200,(int)r.StatusCode);
        var after=await db.NhanVienQuyenSet.AsNoTracking().Where(x=>x.NhanVienId==id).OrderBy(x=>x.MaQuyen).ToListAsync();Assert.Equal(new[]{"PERMISSION_MANAGE","PHOTO_UPLOAD","SYSTEM_CONFIG"},after.Select(x=>x.MaQuyen));
        foreach(var old in before){var kept=after.Single(x=>x.MaQuyen==old.MaQuyen);Assert.Equal(old.CapAt,kept.CapAt);Assert.Equal(old.CapBoiId,kept.CapBoiId);Assert.Equal(old.CreatedAt,kept.CreatedAt);}
        Assert.Equal("EMPLOYEE_PERMISSIONS_SET",(await db.AuditLogSet.SingleAsync()).HanhDong);
    }
    [Fact]
    public async Task LegacyStaff_RemovingAdminOnlyGrants_Returns200()
    {
        await using var f=await CreateAsync();await f.SetGrantsAsync("staff","PERMISSION_MANAGE","SYSTEM_CONFIG","PHOTO_UPLOAD");using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");
        var r=await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"PHOTO_UPLOAD","SYSTEM_CONFIG"},lyDo="Drop one admin-only"},await EtagAsync(c,id));Assert.Equal(200,(int)r.StatusCode);
        await using var db=f.Database.CreateContext();Assert.Equal(new[]{"PHOTO_UPLOAD","SYSTEM_CONFIG"},(await db.NhanVienQuyenSet.Where(x=>x.NhanVienId==id).Select(x=>x.MaQuyen).ToListAsync()).Order());
        var again=await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=Array.Empty<string>(),lyDo="Drop the rest"},r.Headers.ETag!.ToString());Assert.Equal(200,(int)again.StatusCode);Assert.Empty(await db.NhanVienQuyenSet.Where(x=>x.NhanVienId==id).ToListAsync());
    }
    [Fact]
    public async Task LegacyStaff_AddingAnotherAdminOnlyGrant_Returns403WithoutChange()
    {
        await using var f=await CreateAsync();await f.SetGrantsAsync("staff","PERMISSION_MANAGE");using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");
        await AssertErrorAsync(await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"PERMISSION_MANAGE","SYSTEM_CONFIG"},lyDo="Escalate"},await EtagAsync(c,id)),403,"FORBIDDEN");
        await using var db=f.Database.CreateContext();Assert.Equal(0,await db.AuditLogSet.CountAsync());Assert.Equal(new[]{"PERMISSION_MANAGE"},await db.NhanVienQuyenSet.Where(x=>x.NhanVienId==id).Select(x=>x.MaQuyen).ToListAsync());
    }
    [Fact]
    public async Task LegacyStaff_RemovedAdminOnlyGrantCannotBeReaddedLater()
    {
        await using var f=await CreateAsync();await f.SetGrantsAsync("staff","PERMISSION_MANAGE");using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");
        var r=await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=Array.Empty<string>(),lyDo="Drop"},await EtagAsync(c,id));Assert.Equal(200,(int)r.StatusCode);
        await AssertErrorAsync(await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"PERMISSION_MANAGE"},lyDo="Re-add"},r.Headers.ETag!.ToString()),403,"FORBIDDEN");
    }
    [Fact]
    public async Task ManagerCanGrantPermissionNotHeldByActor()
    {
        await using var f=await CreateAsync();using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");var r=await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"REPORT_READ","CUSTOMER_RISK_MANAGE"},lyDo="Delegate reports"},await EtagAsync(c,id));Assert.Equal(200,(int)r.StatusCode);
        await using var db=f.Database.CreateContext();Assert.Equal(2,await db.NhanVienQuyenSet.CountAsync(x=>x.NhanVienId==id));var actor=await f.IdAsync("manager");Assert.False(await db.NhanVienQuyenSet.AnyAsync(x=>x.NhanVienId==actor&&x.MaQuyen=="REPORT_READ"));
    }
    [Fact]
    public async Task Permissions_InvalidPayloadsReturn400WithoutPartialWrite()
    {
        await using var f=await CreateAsync();using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");var v=await EtagAsync(c,id);
        object[] invalid=[new{requestId=Guid.NewGuid(),lyDo="Missing set"},new{requestId=Guid.NewGuid(),quyen=(string[]?)null,lyDo="Null set"},new{requestId=Guid.NewGuid(),quyen=new object?[]{null},lyDo="Null code"},new{requestId=Guid.NewGuid(),quyen=new object[]{12},lyDo="Numeric code"},new{requestId=Guid.NewGuid(),quyen=new[]{"UNKNOWN_PERMISSION"},lyDo="Unknown"},new{requestId=Guid.NewGuid(),quyen=new[]{"CARE_UPDATE","CARE_UPDATE"},lyDo="Duplicate"},new{requestId=Guid.NewGuid(),quyen=new[]{"care_update"},lyDo="Case"},new{requestId=Guid.NewGuid(),quyen=new[]{" CARE_UPDATE"},lyDo="Whitespace"},new{requestId=Guid.NewGuid(),quyen=new[]{"CARE-UPDATE"},lyDo="Format"},new{requestId=Guid.NewGuid(),quyen=new[]{new string('A',61)},lyDo="Length"}];
        foreach(var body in invalid)await AssertErrorAsync(await PutAsync(c,id,"permissions",body,v),400,"VALIDATION_FAILED");await using var db=f.Database.CreateContext();Assert.Equal(0,await db.AuditLogSet.CountAsync());Assert.Empty(await db.NhanVienQuyenSet.Where(x=>x.NhanVienId==id).ToListAsync());
    }
    [Fact]
    public async Task Permissions_ReorderedSetReplays_AndDuplicateStillFails400()
    {
        await using var f=await CreateAsync();using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");var v=await EtagAsync(c,id);var key=Guid.NewGuid();
        var a=await PutAsync(c,id,"permissions",new{requestId=key,quyen=new[]{"PHOTO_UPLOAD","CARE_UPDATE"},lyDo="Grant care"},v);Assert.Equal(200,(int)a.StatusCode);
        var b=await PutAsync(c,id,"permissions",new{requestId=key,quyen=new[]{"CARE_UPDATE","PHOTO_UPLOAD"},lyDo="Grant care"},v);Assert.Equal(200,(int)b.StatusCode);Assert.Equal(a.Headers.ETag,b.Headers.ETag);
        await AssertErrorAsync(await PutAsync(c,id,"permissions",new{requestId=key,quyen=new[]{"CARE_UPDATE","CARE_UPDATE"},lyDo="Grant care"},v),400,"VALIDATION_FAILED");await using var db=f.Database.CreateContext();Assert.Equal(1,await db.AuditLogSet.CountAsync());
    }
    [Fact]
    public async Task Permissions_RegrantAfterRevoke_RejectsOriginalEtag()
    {
        await using var f=await CreateAsync();await f.SetGrantsAsync("staff","SCHEDULE_REGISTER");using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");var v=await EtagAsync(c,id);
        var a=await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=Array.Empty<string>(),lyDo="Remove"},v);Assert.Equal(200,(int)a.StatusCode);
        var b=await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"SCHEDULE_REGISTER"},lyDo="Restore"},a.Headers.ETag!.ToString());Assert.Equal(200,(int)b.StatusCode);Assert.NotEqual(v,b.Headers.ETag!.ToString());
        await AssertErrorAsync(await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=Array.Empty<string>(),lyDo="Stale"},v),412,"PRECONDITION_FAILED");
    }
    [Theory][InlineData("staff")][InlineData("staffLegacy")][InlineData("adminNoGrant")]
    public async Task Permissions_UnauthorizedMalformedBody_Returns403(string actor)
    {
        await using var f=await CreateAsync();using var c=await f.ClientAsync(actor);using var req=new HttpRequestMessage(HttpMethod.Put,"/api/admin/employees/not-an-id/permissions"){Content=new StringContent("{",Encoding.UTF8,"application/json")};await AssertErrorAsync(await c.SendAsync(req),403,"FORBIDDEN");
    }
    [Fact]
    public async Task Permissions_SelfInactiveAndMissingAreProtected()
    {
        await using var f=await CreateAsync();using var c=await f.ClientAsync("manager");foreach(var x in new[]{(await f.IdAsync("manager"),403,"FORBIDDEN"),(await f.IdAsync("inactive"),409,"INVALID_TRANSITION"),(999999,404,"NOT_FOUND")})await AssertErrorAsync(await PutAsync(c,x.Item1,"permissions",new{requestId=Guid.NewGuid(),quyen=Array.Empty<string>(),lyDo="Test target"},"\"opaque\""),x.Item2,x.Item3);
    }

    [Fact]
    public async Task Permissions_ChangedSetWithExistingKeyIsConflictBeforeCatalogGuard()
    {
        await using var f=await CreateAsync();using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");var v=await EtagAsync(c,id);var key=Guid.NewGuid();
        Assert.Equal(200,(int)(await PutAsync(c,id,"permissions",new{requestId=key,quyen=new[]{"PHOTO_UPLOAD"},lyDo="Grant"},v)).StatusCode);
        await AssertErrorAsync(await PutAsync(c,id,"permissions",new{requestId=key,quyen=new[]{"UNKNOWN_PERMISSION"},lyDo="Grant"},v),409,"IDEMPOTENCY_CONFLICT");
    }
}
