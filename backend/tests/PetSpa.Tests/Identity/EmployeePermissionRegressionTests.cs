using Microsoft.EntityFrameworkCore;
using static PetSpa.Tests.Identity.EmployeeTestSupport;
namespace PetSpa.Tests.Identity;
public class EmployeePermissionRegressionTests
{
    [Fact]
    public async Task OriginalJwt_UsesNewRoleAndGrantsWithoutRelogin_AndCannotReplayAfterRevocation()
    {
        await using var f=await CreateAsync();using var root=await f.ClientAsync("manager");using var employee=await f.ClientAsync("staff");var id=await f.IdAsync("staff");
        await AssertErrorAsync(await employee.GetAsync("/api/admin/employees"),403,"FORBIDDEN");
        var promoted=await PutAsync(root,id,"role",new{requestId=Guid.NewGuid(),vaiTro="ADMIN",lyDo="Promote"},await EtagAsync(root,id));Assert.Equal(200,(int)promoted.StatusCode);
        Assert.Equal(200,(int)(await PutAsync(root,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"PERMISSION_MANAGE"},lyDo="Delegate"},promoted.Headers.ETag!.ToString())).StatusCode);
        Assert.Equal(200,(int)(await employee.GetAsync("/api/admin/employees")).StatusCode);
        var target=await f.IdAsync("adminNoGrant");var v=await EtagAsync(employee,target);var body=new{requestId=Guid.NewGuid(),vaiTro="STAFF",lyDo="Demote target"};
        Assert.Equal(200,(int)(await PutAsync(employee,target,"role",body,v)).StatusCode);
        var removed=await PutAsync(root,id,"permissions",new{requestId=Guid.NewGuid(),quyen=Array.Empty<string>(),lyDo="Remove manager"},await EtagAsync(root,id));Assert.Equal(200,(int)removed.StatusCode);
        Assert.Equal(200,(int)(await PutAsync(root,id,"role",new{requestId=Guid.NewGuid(),vaiTro="STAFF",lyDo="Demote"},removed.Headers.ETag!.ToString())).StatusCode);
        await AssertErrorAsync(await employee.GetAsync("/api/admin/employees"),403,"FORBIDDEN");await AssertErrorAsync(await PutAsync(employee,target,"role",body,v),403,"FORBIDDEN");
        Assert.Equal("STAFF",(await JsonAsync(await employee.GetAsync("/api/auth/me"))).GetProperty("data").GetProperty("vaiTro").GetString());
    }
    [Theory]
    [InlineData("REPORT_READ","/api/admin/reports/staff-kpi?tuNgay=2035-01-01&denNgay=2035-01-02")]
    [InlineData("SYSTEM_CONFIG","/api/admin/catalog")]
    [InlineData("CARE_UPDATE","/api/internal/care-tasks")]
    public async Task OriginalAdminJwt_GrantRevoked_NextDependentRequest403(string grant,string route)
    {
        await using var f=await CreateAsync();await f.SetGrantsAsync("manager2",grant);using var root=await f.ClientAsync("manager");using var c=await f.ClientAsync("manager2");var id=await f.IdAsync("manager2");
        Assert.Equal(200,(int)(await c.GetAsync(route)).StatusCode);
        Assert.Equal(200,(int)(await PutAsync(root,id,"permissions",new{requestId=Guid.NewGuid(),quyen=Array.Empty<string>(),lyDo="Revoke capability"},await EtagAsync(root,id))).StatusCode);
        await AssertErrorAsync(await c.GetAsync(route),403,"FORBIDDEN");
    }
    [Fact]
    public async Task AdminOverridesOutsideP1_RemainAvailableWithoutExplicitBookingOrLookupGrants()
    {
        await using var f=await CreateAsync();using var c=await f.ClientAsync("adminNoGrant");
        // An existing Admin override reaches business validation instead of permission403.
        var lookup=await c.GetAsync("/api/internal/customers/lookup?soDienThoai=0912345678");Assert.Equal(200,(int)lookup.StatusCode);
        var bookings=await c.GetAsync("/api/internal/bookings");Assert.Equal(200,(int)bookings.StatusCode);
    }
}
