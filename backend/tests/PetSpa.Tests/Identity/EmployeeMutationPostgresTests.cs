using System.Data.Common;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using PetSpa.Api.Data;
using PetSpa.Core.Enums;
using static PetSpa.Tests.Identity.EmployeeTestSupport;
namespace PetSpa.Tests.Identity;

public class EmployeeMutationPostgresTests
{
    [Fact]
    public async Task Role_SameKeyReplaysOriginalSnapshotAndEtag_AfterLaterMutation()
    {
        await using var f=await CreateAsync(); using var c=await f.ClientAsync("manager"); var id=await f.IdAsync("staff"); var original=await EtagAsync(c,id); var key=Guid.NewGuid(); var body=new{requestId=key,vaiTro="ADMIN",lyDo="Promote"};
        var a=await PutAsync(c,id,"role",body,original); Assert.Equal(200,(int)a.StatusCode); var version=a.Headers.ETag!.ToString();
        var b=await PutAsync(c,id,"role",new{requestId=Guid.NewGuid(),vaiTro="STAFF",lyDo="Demote"},version); Assert.Equal(200,(int)b.StatusCode);
        var replay=await PutAsync(c,id,"role",body,original); Assert.Equal(200,(int)replay.StatusCode); Assert.Equal(version,replay.Headers.ETag!.ToString()); Assert.Equal("ADMIN",(await JsonAsync(replay)).GetProperty("data").GetProperty("vaiTro").GetString());
        await using var db=f.Database.CreateContext(); Assert.Equal(2,await db.AuditLogSet.CountAsync()); Assert.Equal(Role.STAFF,(await db.NhanVienSet.SingleAsync(x=>x.Id==id)).VaiTro);
    }
    [Fact]
    public async Task Role_RequestKeyConflictsOnTargetReasonRoleOrExpectedVersion()
    {
        await using var f=await CreateAsync(); using var c=await f.ClientAsync("manager"); var id=await f.IdAsync("staff"); var v=await EtagAsync(c,id); var key=Guid.NewGuid();
        Assert.Equal(200,(int)(await PutAsync(c,id,"role",new{requestId=key,vaiTro="ADMIN",lyDo="Promote"},v)).StatusCode);
        foreach(var command in new[]{(id,"STAFF","Promote",v),(id,"ADMIN","Other reason",v),(id,"ADMIN","Promote","\"different\""),(999999,"ADMIN","Promote",v)})
            await AssertErrorAsync(await PutAsync(c,command.Item1,"role",new{requestId=key,vaiTro=command.Item2,lyDo=command.Item3},command.Item4),409,"IDEMPOTENCY_CONFLICT");
    }
    [Fact]
    public async Task Role_ChangesWithinOneClockTick_ProduceDistinctPersistedEtags()
    {
        await using var f=await CreateAsync(); using var c=await f.ClientAsync("manager"); var id=await f.IdAsync("staff"); var zero=await EtagAsync(c,id);
        var one=await PutAsync(c,id,"role",new{requestId=Guid.NewGuid(),vaiTro="ADMIN",lyDo="Promote"},zero); Assert.Equal(200,(int)one.StatusCode);
        var v1=one.Headers.ETag!.ToString(); var two=await PutAsync(c,id,"role",new{requestId=Guid.NewGuid(),vaiTro="STAFF",lyDo="Demote"},v1); Assert.Equal(200,(int)two.StatusCode); var v2=two.Headers.ETag!.ToString();
        Assert.NotEqual(zero,v1); Assert.NotEqual(v1,v2); Assert.NotEqual(zero,v2); Assert.Equal(v2,await EtagAsync(c,id));
        await using var db=f.Database.CreateContext(); Assert.Equal(f.Clock.UtcNow.AddTicks(10),(await db.NhanVienSet.SingleAsync(x=>x.Id==id)).UpdatedAt);
    }
    [Fact]
    public async Task Role_NoOpAuditsOnceAndPreservesVersion_WithActorReasonAndBeforeAfter()
    {
        await using var f=await CreateAsync(); using var c=await f.ClientAsync("manager"); var id=await f.IdAsync("staff"); var v=await EtagAsync(c,id); var key=Guid.NewGuid(); var body=new{requestId=key,vaiTro="STAFF",lyDo="  Keep existing duties  "};
        var r=await PutAsync(c,id,"role",body,v); Assert.Equal(200,(int)r.StatusCode); Assert.Equal(v,r.Headers.ETag!.ToString()); Assert.Equal(200,(int)(await PutAsync(c,id,"role",body,v)).StatusCode);
        await using var db=f.Database.CreateContext(); var audit=await db.AuditLogSet.SingleAsync(); Assert.Equal("EMPLOYEE_ROLE_SET",audit.HanhDong); Assert.Equal(await f.IdAsync("manager"),audit.ActorId); Assert.Equal("ADMIN",audit.ActorLoai); Assert.Equal(id,audit.DoiTuongId); Assert.Equal("Keep existing duties",audit.LyDo); Assert.Equal(key,audit.RequestId); Assert.Equal(audit.Truoc,audit.Sau); Assert.Equal(f.Clock.UtcNow,audit.CreatedAt); Assert.NotEmpty(audit.Fingerprint!); Assert.NotEmpty(audit.TraceId); Assert.True(audit.TraceId.Length<=40); Assert.Contains("employee",audit.KetQua!); Assert.Contains("etag",audit.KetQua!);
    }
    [Fact]
    public async Task Role_AuditFailureRollsBackRoleAndVersion()
    {
        await using var f=await CreateAsync(); using var authorized=await f.ClientAsync("manager"); var id=await f.IdAsync("staff"); var v=await EtagAsync(authorized,id);
        await using var broken=f.Factory.WithWebHostBuilder(b=>b.ConfigureTestServices(services=>services.AddDbContext<PetSpaDbContext>(o=>o.AddInterceptors(new FailAuditWrite())))); using var c=broken.CreateClient(new(){BaseAddress=new("https://localhost")}); c.DefaultRequestHeaders.Authorization=authorized.DefaultRequestHeaders.Authorization;
        var failed=await PutAsync(c,id,"role",new{requestId=Guid.NewGuid(),vaiTro="ADMIN",lyDo="Will roll back"},v);
        await AssertErrorAsync(failed,503,"TEMPORARY_FAILURE");
        await using var db=f.Database.CreateContext(); Assert.Equal(Role.STAFF,(await db.NhanVienSet.SingleAsync(x=>x.Id==id)).VaiTro); Assert.Equal(0,await db.AuditLogSet.CountAsync()); Assert.Equal(v,await EtagAsync(authorized,id));
    }
    [Fact]
    public async Task Permissions_AuditFailureRollsBackEntireGrantDeltaAndVersion()
    {
        await using var f=await CreateAsync();await f.SetGrantsAsync("staff","SCHEDULE_REGISTER");using var authorized=await f.ClientAsync("manager");var id=await f.IdAsync("staff");var version=await EtagAsync(authorized,id);
        await using var broken=f.Factory.WithWebHostBuilder(b=>b.ConfigureTestServices(services=>services.AddDbContext<PetSpaDbContext>(o=>o.AddInterceptors(new FailAuditWrite()))));using var c=broken.CreateClient(new(){BaseAddress=new("https://localhost")});c.DefaultRequestHeaders.Authorization=authorized.DefaultRequestHeaders.Authorization;
        await AssertErrorAsync(await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"PHOTO_UPLOAD"},lyDo="Rollback delta"},version),503,"TEMPORARY_FAILURE");
        await using var db=f.Database.CreateContext();Assert.Equal(new[]{"SCHEDULE_REGISTER"},await db.NhanVienQuyenSet.Where(x=>x.NhanVienId==id).Select(x=>x.MaQuyen).ToArrayAsync());Assert.Equal(0,await db.AuditLogSet.CountAsync());Assert.Equal(version,await EtagAsync(authorized,id));
    }
    private sealed class FailAuditWrite : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,CommandEventData eventData,InterceptionResult<DbDataReader> result,CancellationToken cancellationToken=default)
        {
            if(command.CommandText.Contains("INSERT INTO audit_log",StringComparison.OrdinalIgnoreCase)) throw new TimeoutException("synthetic audit timeout");
            return base.ReaderExecutingAsync(command,eventData,result,cancellationToken);
        }
    }
}
