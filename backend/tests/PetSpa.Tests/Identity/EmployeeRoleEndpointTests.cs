using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PetSpa.Core.Enums;
using static PetSpa.Tests.Identity.EmployeeTestSupport;
namespace PetSpa.Tests.Identity;

public class EmployeeRoleEndpointTests
{
    [Fact]
    public async Task Role_PromoteDoesNotGrant()
    {
        await using var f=await CreateAsync(); using var c=await f.ClientAsync("manager"); var id=await f.IdAsync("staff"); var version=await EtagAsync(c,id);
        var response=await PutAsync(c,id,"role",new{requestId=Guid.NewGuid(),vaiTro="ADMIN",lyDo="Promote test account"},version);
        Assert.Equal(200,(int)response.StatusCode); var data=(await JsonAsync(response)).GetProperty("data"); Assert.Equal("ADMIN",data.GetProperty("vaiTro").GetString()); Assert.Empty(data.GetProperty("quyen").EnumerateArray()); Assert.NotEqual(version,response.Headers.ETag?.ToString());
        Assert.Equal(new[]{"dangHoatDong","maNhanVien","quyen","tenDangNhap","tenNhanVien","vaiTro"},data.EnumerateObject().Select(x=>x.Name).Order().ToArray());
    }
    [Fact]
    public async Task Role_DemoteKeepsOperationalGrants()
    {
        await using var f=await CreateAsync(); await f.SetGrantsAsync("manager2","CARE_UPDATE","SCHEDULE_REGISTER"); using var c=await f.ClientAsync("manager"); var id=await f.IdAsync("manager2");
        var response=await PutAsync(c,id,"role",new{requestId=Guid.NewGuid(),vaiTro="STAFF",lyDo="Change duties"},await EtagAsync(c,id)); Assert.Equal(200,(int)response.StatusCode);
        var data=(await JsonAsync(response)).GetProperty("data"); Assert.Equal("STAFF",data.GetProperty("vaiTro").GetString()); Assert.Equal(new[]{"CARE_UPDATE","SCHEDULE_REGISTER"},data.GetProperty("quyen").EnumerateArray().Select(x=>x.GetString()).ToArray());
    }
    public static IEnumerable<object[]> AdminOnlyCases()=>AdminOnly.Select(x=>new object[]{x});
    [Theory][MemberData(nameof(AdminOnlyCases))]
    public async Task Role_DemoteWithAdminOnlyGrant_Returns409(string code)
    {
        await using var f=await CreateAsync(); await f.SetGrantsAsync("manager2",code); using var c=await f.ClientAsync("manager"); var id=await f.IdAsync("manager2");
        await AssertErrorAsync(await PutAsync(c,id,"role",new{requestId=Guid.NewGuid(),vaiTro="STAFF",lyDo="Change duties"},await EtagAsync(c,id)),409,"INVALID_TRANSITION");
        await using var db=f.Database.CreateContext(); Assert.Equal(Role.ADMIN,(await db.NhanVienSet.SingleAsync(x=>x.Id==id)).VaiTro); Assert.Empty(await db.AuditLogSet.ToListAsync());
    }
    [Fact]
    public async Task Role_SelfInactiveMissingGuards_DoNotWriteAudit()
    {
        await using var f=await CreateAsync(); using var c=await f.ClientAsync("manager");
        foreach(var item in new[]{(await f.IdAsync("manager"),403,"FORBIDDEN"),(await f.IdAsync("inactive"),409,"INVALID_TRANSITION"),(999999,404,"NOT_FOUND")})
            await AssertErrorAsync(await PutAsync(c,item.Item1,"role",new{requestId=Guid.NewGuid(),vaiTro="ADMIN",lyDo="Test guard"},"\"opaque\""),item.Item2,item.Item3);
        await using var db=f.Database.CreateContext(); Assert.Equal(0,await db.AuditLogSet.CountAsync());
    }
    [Theory][InlineData(null,428,"PRECONDITION_REQUIRED")][InlineData("W/\"old\"",400,"VALIDATION_FAILED")][InlineData("*",400,"VALIDATION_FAILED")][InlineData("unquoted",400,"VALIDATION_FAILED")][InlineData("\"a\", \"b\"",400,"VALIDATION_FAILED")][InlineData("\"stale\"",412,"PRECONDITION_FAILED")]
    public async Task Role_RequiresOneCurrentStrongIfMatch(string? version,int status,string code)
    {
        await using var f=await CreateAsync(); using var c=await f.ClientAsync("manager");
        await AssertErrorAsync(await PutAsync(c,await f.IdAsync("staff"),"role",new{requestId=Guid.NewGuid(),vaiTro="ADMIN",lyDo="Test version"},version),status,code);
    }
    [Fact]
    public async Task Role_InvalidBodies_Return400WithoutMutation()
    {
        await using var f=await CreateAsync(); using var c=await f.ClientAsync("manager"); var id=await f.IdAsync("staff"); var version=await EtagAsync(c,id);
        object[] invalid = [new{vaiTro="ADMIN",lyDo="Missing key"},new{requestId=Guid.Empty,vaiTro="ADMIN",lyDo="Empty key"},new{requestId=Guid.NewGuid(),vaiTro="admin",lyDo="Bad role"},new{requestId=Guid.NewGuid(),vaiTro=0,lyDo="Numeric role"},new{requestId=Guid.NewGuid(),vaiTro="ADMIN",lyDo="   "},new{requestId=Guid.NewGuid(),vaiTro="ADMIN",lyDo=new string('a',1001)},new{requestId=Guid.NewGuid(),vaiTro="ADMIN",lyDo="No actor override",actorId=999}];
        foreach(var body in invalid) await AssertErrorAsync(await PutAsync(c,id,"role",body,version),400,"VALIDATION_FAILED");
        await using var db=f.Database.CreateContext(); Assert.Equal(Role.STAFF,(await db.NhanVienSet.SingleAsync(x=>x.Id==id)).VaiTro); Assert.Equal(0,await db.AuditLogSet.CountAsync());
    }
    [Theory][InlineData("staff")][InlineData("staffLegacy")][InlineData("adminNoGrant")]
    public async Task Role_UnauthorizedMalformedBody_Returns403BeforeBinding(string actor)
    {
        await using var f=await CreateAsync(); using var c=await f.ClientAsync(actor); using var req=new HttpRequestMessage(HttpMethod.Put,"/api/admin/employees/not-an-id/role"){Content=new StringContent("{",Encoding.UTF8,"application/json")}; await AssertErrorAsync(await c.SendAsync(req),403,"FORBIDDEN");
    }
    [Fact]
    public async Task Role_TrimmedReasonAtBoundary_IsAccepted()
    {
        await using var f=await CreateAsync(); using var c=await f.ClientAsync("manager"); var id=await f.IdAsync("staff");
        var r=await PutAsync(c,id,"role",new{requestId=Guid.NewGuid(),vaiTro="ADMIN",lyDo="  "+new string('a',1000)+"  "},await EtagAsync(c,id)); Assert.Equal(200,(int)r.StatusCode);
        await using var db=f.Database.CreateContext(); Assert.Equal(new string('a',1000),(await db.AuditLogSet.SingleAsync()).LyDo);
    }
}
