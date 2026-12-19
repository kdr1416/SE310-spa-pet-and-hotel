using System.Data.Common;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using PetSpa.Api.Data;
using Microsoft.EntityFrameworkCore;
using PetSpa.Core.Enums;
using static PetSpa.Tests.Identity.EmployeeTestSupport;
namespace PetSpa.Tests.Identity;

public class EmployeeReadEndpointTests
{
    [Fact]
    public async Task Directory_DefaultPageIncludesInactive_AndDoesNotLeakPrivateFields()
    {
        await using var f = await CreateAsync(); using var client = await f.ClientAsync("manager");
        var response = await client.GetAsync("/api/admin/employees"); Assert.Equal(200, (int)response.StatusCode);
        var data = (await JsonAsync(response)).GetProperty("data"); Assert.Equal(1, data.GetProperty("trang").GetInt32()); Assert.Equal(20, data.GetProperty("kichThuocTrang").GetInt32()); Assert.Equal(6, data.GetProperty("tongSo").GetInt32());
        var rows = data.GetProperty("items").EnumerateArray().ToArray(); Assert.Equal(6, rows.Length); Assert.Contains(rows, x => !x.GetProperty("dangHoatDong").GetBoolean());
        var ids = rows.Select(x => x.GetProperty("maNhanVien").GetInt32()).ToArray(); Assert.Equal(ids.Order(), ids);
        Assert.All(rows, x => Assert.Equal(new[] { "dangHoatDong", "maNhanVien", "quyen", "tenDangNhap", "tenNhanVien", "vaiTro" }, x.EnumerateObject().Select(p => p.Name).Order().ToArray()));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }
    [Theory]
    [InlineData("staff")][InlineData("staffLegacy")][InlineData("adminNoGrant")][InlineData("inactive")]
    public async Task AdminReads_RequireActiveAdminAndExplicitGrant(string actor)
    {
        await using var f = await CreateAsync(); using var client = await f.ClientAsync(actor);
        foreach (var route in new[] { "/api/admin/employees", "/api/admin/employees/1", "/api/admin/permissions" }) await AssertErrorAsync(await client.GetAsync(route),403,"FORBIDDEN");
    }
    [Fact]
    public async Task Detail_ProvidesStableStrongEtagAndAllowsReadingInactive()
    {
        await using var f = await CreateAsync(); using var client = await f.ClientAsync("manager"); var id = await f.IdAsync("inactive");
        var a = await client.GetAsync($"/api/admin/employees/{id}"); var b = await client.GetAsync($"/api/admin/employees/{id}"); Assert.Equal(200,(int)a.StatusCode); Assert.NotNull(a.Headers.ETag); Assert.False(a.Headers.ETag.IsWeak); Assert.Equal(a.Headers.ETag,b.Headers.ETag);
        Assert.False((await JsonAsync(a)).GetProperty("data").GetProperty("dangHoatDong").GetBoolean()); await AssertErrorAsync(await client.GetAsync("/api/admin/employees/999999"),404,"NOT_FOUND");
    }
    [Theory]
    [InlineData("trang=0")][InlineData("trang=oops")][InlineData("kichThuocTrang=101")][InlineData("kichThuocTrang=0")]
    public async Task Directory_InvalidPage_Returns400(string query)
    { await using var f = await CreateAsync(); using var c = await f.ClientAsync("manager"); await AssertErrorAsync(await c.GetAsync("/api/admin/employees?"+query),400,"VALIDATION_FAILED"); }
    [Fact]
    public async Task Catalog_ReflectsDatabaseAndMarksOnlyTheEightAdminGrants()
    {
        await using var f = await CreateAsync(); using var c = await f.ClientAsync("manager"); var response = await c.GetAsync("/api/admin/permissions"); Assert.Equal(200,(int)response.StatusCode);
        var rows = (await JsonAsync(response)).GetProperty("data").EnumerateArray().ToArray();
        Assert.Equal(AdminOnly.Order(), rows.Where(x => x.GetProperty("chiAdmin").GetBoolean()).Select(x => x.GetProperty("maQuyen").GetString()).Order());
        Assert.Contains(rows, x => x.GetProperty("maQuyen").GetString()=="CUSTOMER_RISK_MANAGE" && !x.GetProperty("chiAdmin").GetBoolean());
    }
    [Fact]
    public async Task Me_UsesDatabaseRoleAndGrantsWithOriginalJwt()
    {
        await using var f = await CreateAsync(); using var c = await f.ClientAsync("manager"); var first = await c.GetAsync("/api/auth/me"); Assert.Equal(200,(int)first.StatusCode);
        await using var db = f.Database.CreateContext(); var id = await f.IdAsync("manager"); await db.NhanVienSet.Where(x=>x.Id==id).ExecuteUpdateAsync(x=>x.SetProperty(e=>e.VaiTro,Role.STAFF)); await db.NhanVienQuyenSet.Where(x=>x.NhanVienId==id).ExecuteDeleteAsync();
        var current = (await JsonAsync(await c.GetAsync("/api/auth/me"))).GetProperty("data"); Assert.Equal("STAFF",current.GetProperty("vaiTro").GetString()); Assert.Empty(current.GetProperty("quyen").EnumerateArray());
        await db.NhanVienSet.Where(x=>x.Id==id).ExecuteUpdateAsync(x=>x.SetProperty(e=>e.IsActive,false)); await AssertErrorAsync(await c.GetAsync("/api/auth/me"),401,"UNAUTHENTICATED");
    }
    [Fact]
    public async Task Cors_ExposesEtagAndAllowsIfMatch()
    {
        await using var f = await CreateAsync(); using var c = await f.ClientAsync("manager"); c.DefaultRequestHeaders.Add("Origin","http://localhost:5173"); var r = await c.GetAsync($"/api/admin/employees/{await f.IdAsync("staff")}"); Assert.Equal(200,(int)r.StatusCode); Assert.Contains("ETag",r.Headers.GetValues("Access-Control-Expose-Headers").Single());
        using var req = new HttpRequestMessage(HttpMethod.Options,"/api/admin/employees/1/role"); req.Headers.Add("Access-Control-Request-Method","PUT"); req.Headers.Add("Access-Control-Request-Headers","if-match,authorization,content-type"); var p = await c.SendAsync(req); Assert.True(p.IsSuccessStatusCode); Assert.Contains("if-match",string.Join(",",p.Headers.GetValues("Access-Control-Allow-Headers")));
    }

    [Fact]
    public async Task Directory_RespectsPageBoundariesAndAcceptsMaximumPageSize()
    {
        await using var f=await CreateAsync(); using var c=await f.ClientAsync("manager");
        var response=await c.GetAsync("/api/admin/employees?trang=2&kichThuocTrang=2"); Assert.Equal(200,(int)response.StatusCode);
        var data=(await JsonAsync(response)).GetProperty("data"); Assert.Equal(6,data.GetProperty("tongSo").GetInt32());
        Assert.Equal(new[]{"staff","inactive"},data.GetProperty("items").EnumerateArray().Select(x=>x.GetProperty("tenDangNhap").GetString()).ToArray());
        Assert.Equal(200,(int)(await c.GetAsync("/api/admin/employees?kichThuocTrang=100")).StatusCode);
    }
    [Theory][InlineData("/api/admin/employees")][InlineData("/api/auth/me")]
    public async Task DatabaseTimeout_Returns503WithoutLeakingException(string route)
    {
        await using var f=await CreateAsync(); using var authorized=await f.ClientAsync("manager");
        await using var broken=f.Factory.WithWebHostBuilder(b=>b.ConfigureTestServices(services=>services.AddDbContext<PetSpaDbContext>(o=>o.AddInterceptors(new TimeoutReads()))));
        using var c=broken.CreateClient(new(){BaseAddress=new("https://localhost")}); c.DefaultRequestHeaders.Authorization=authorized.DefaultRequestHeaders.Authorization;
        var response=await c.GetAsync(route);
        await AssertErrorAsync(response,503,"TEMPORARY_FAILURE");
        Assert.DoesNotContain("test database timeout",await response.Content.ReadAsStringAsync());
    }
    private sealed class TimeoutReads : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,CommandEventData eventData,InterceptionResult<DbDataReader> result,CancellationToken cancellationToken=default) => throw new TimeoutException("test database timeout");
    }
}
