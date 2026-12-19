using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using System.Net.Http.Json;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using Npgsql;
using PetSpa.Tests.Care;
using static PetSpa.Tests.Identity.EmployeeTestSupport;
namespace PetSpa.Tests.Identity;

public class EmployeePermissionConcurrencyTests
{
    // Holding the existing bootstrap lock lets both HTTP requests reach their
    // transaction before either can write. PostgreSQL waiters are the barrier.
    [Theory]
    [InlineData("different")]
    [InlineData("same-key")]
    [InlineData("role")]
    public async Task ConcurrentWrites_ShareOneVersionAndReplayAtomically(string mode)
    {
        await using var f=await CreateAsync(); using var a=await f.ClientAsync("manager"); using var b=await f.ClientAsync("manager2");
        var id=await f.IdAsync("staff");var v=await EtagAsync(a,id); var key=Guid.NewGuid();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));var ct=timeout.Token;
        await using var blocker=new NpgsqlConnection(f.Database.ConnectionString);await blocker.OpenAsync(ct);await using var tx=await blocker.BeginTransactionAsync(ct);
        await Sql(blocker,"SELECT pg_advisory_xact_lock(2026110302)",ct);
        var body=new{requestId=key,quyen=new[]{"PHOTO_UPLOAD"},lyDo="Concurrent change"};
        var first=PutAsync(a,id,"permissions",body,v,ct);
        // Same replay scope means the same actor, not merely the same UUID.
        var second=mode=="same-key"?PutAsync(a,id,"permissions",body,v,ct):mode=="role"?PutAsync(b,id,"role",new{requestId=Guid.NewGuid(),vaiTro="ADMIN",lyDo="Concurrent role"},v,ct):PutAsync(b,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"REPORT_READ"},lyDo="Other change"},v,ct);
        await CareTestSupport.WaitForLockWaitersAsync(f.Database.ConnectionString,"%pg_advisory_xact_lock%",2,ct);await tx.CommitAsync(ct);
        var responses=await Task.WhenAll(first,second);Assert.Equal(mode=="same-key"?new[]{200,200}:new[]{200,412},responses.Select(x=>(int)x.StatusCode).Order().ToArray());
        await using var db=f.Database.CreateContext();Assert.Equal(1,await db.AuditLogSet.CountAsync(ct));
        if(mode=="same-key"){Assert.Equal((await JsonAsync(responses[0])).GetProperty("data").GetRawText(),(await JsonAsync(responses[1])).GetProperty("data").GetRawText());Assert.Equal(responses[0].Headers.ETag,responses[1].Headers.ETag);}
        else {var grants=await db.NhanVienQuyenSet.Where(x=>x.NhanVienId==id).Select(x=>x.MaQuyen).ToArrayAsync(ct);Assert.True(grants.Length<=1);}
    }
    [Fact]
    public async Task TwoManagers_RevokeEachOther_OneSuccessOther403_OneManagerRemains()
    {
        await using var f=await CreateAsync();using var a=await f.ClientAsync("manager");using var b=await f.ClientAsync("manager2");var aid=await f.IdAsync("manager");var bid=await f.IdAsync("manager2");var av=await EtagAsync(a,aid);var bv=await EtagAsync(a,bid);
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));var ct=timeout.Token;
        await using var blocker=new NpgsqlConnection(f.Database.ConnectionString);await blocker.OpenAsync(ct);await using var tx=await blocker.BeginTransactionAsync(ct);await Sql(blocker,"SELECT pg_advisory_xact_lock(2026110302)",ct);
        var one=PutAsync(a,bid,"permissions",new{requestId=Guid.NewGuid(),quyen=Array.Empty<string>(),lyDo="Remove manager"},bv,ct);var two=PutAsync(b,aid,"permissions",new{requestId=Guid.NewGuid(),quyen=Array.Empty<string>(),lyDo="Remove manager"},av,ct);
        await CareTestSupport.WaitForLockWaitersAsync(f.Database.ConnectionString,"%pg_advisory_xact_lock%",2,ct);await tx.CommitAsync(ct);
        Assert.Equal(new[]{200,403},(await Task.WhenAll(one,two)).Select(x=>(int)x.StatusCode).Order().ToArray());
        await using var db=f.Database.CreateContext();Assert.Equal(1,await db.NhanVienSet.CountAsync(x=>x.IsActive&&x.VaiTro==PetSpa.Core.Enums.Role.ADMIN&&x.NhanVienQuyenNhanVienItems.Any(g=>g.MaQuyen=="PERMISSION_MANAGE"),ct));Assert.Equal(1,await db.AuditLogSet.CountAsync(ct));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RevokeCare_RechecksActorAfterResourceWait(bool slotLock)
    {
        await using var f=await CreateAsync();var shift=await f.SeedCareShiftAsync();using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");var actor=await f.IdAsync("manager");var v=await EtagAsync(c,id);
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));var ct=timeout.Token;
        await using var blocker=new NpgsqlConnection(f.Database.ConnectionString);await blocker.OpenAsync(ct);await using var tx=await blocker.BeginTransactionAsync(ct);
        await Sql(blocker,slotLock?$"SELECT id FROM khung_gio_dat_lich WHERE id={shift.SlotId} FOR UPDATE":$"SELECT pg_advisory_xact_lock({0x53434844},{id})",ct);
        var change=PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"SCHEDULE_REGISTER"},lyDo="Remove care"},v,ct);
        await CareTestSupport.WaitForLockWaitersAsync(f.Database.ConnectionString,slotLock?"%khung_gio_dat_lich%FOR UPDATE%":"%pg_advisory_xact_lock%",1,ct);
        await using(var db=f.Database.CreateContext())await db.NhanVienQuyenSet.Where(x=>x.NhanVienId==actor&&x.MaQuyen=="PERMISSION_MANAGE").ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);await AssertErrorAsync(await change,403,"FORBIDDEN");
        await using var verify=f.Database.CreateContext();Assert.True(await verify.NhanVienQuyenSet.AnyAsync(x=>x.NhanVienId==id&&x.MaQuyen=="CARE_UPDATE",ct));Assert.Equal(0,await verify.AuditLogSet.CountAsync(ct));
    }
    [Fact]
    public async Task RevokeCare_ConcurrentSlotCreation_RevalidatesResources()
    {
        await using var f=await CreateAsync();var shift=await f.SeedCareShiftAsync();await using(var db=f.Database.CreateContext())await db.KhungGioDatLichSet.Where(x=>x.Id==shift.SlotId).ExecuteDeleteAsync();
        using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");var v=await EtagAsync(c,id);using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));var ct=timeout.Token;
        await using var blocker=new NpgsqlConnection(f.Database.ConnectionString);await blocker.OpenAsync(ct);await using var tx=await blocker.BeginTransactionAsync(ct);await Sql(blocker,$"SELECT id FROM ca_lam_viec WHERE id={shift.ShiftId} FOR UPDATE",ct);
        var change=PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"SCHEDULE_REGISTER"},lyDo="Remove care"},v,ct);
        await CareTestSupport.WaitForLockWaitersAsync(f.Database.ConnectionString,"%ca_lam_viec%FOR UPDATE%",1,ct);
        await using(var insert=new NpgsqlCommand("INSERT INTO khung_gio_dat_lich (ngay,ca_lam_viec_id,tong_slot,slot_da_dat,tran_phut,phut_da_giu,mo_nhan_khach,created_at,updated_at) VALUES ($1,$2,10,1,480,60,true,now(),now())",blocker)){insert.Parameters.AddWithValue(shift.Day);insert.Parameters.AddWithValue(shift.ShiftId);await insert.ExecuteNonQueryAsync(ct);}
        await tx.CommitAsync(ct);await AssertErrorAsync(await change,409,"CAPACITY_EXCEEDED");
        await using var verify=f.Database.CreateContext();Assert.True(await verify.NhanVienQuyenSet.AnyAsync(x=>x.NhanVienId==id&&x.MaQuyen=="CARE_UPDATE",ct));Assert.Equal(0,await verify.AuditLogSet.CountAsync(ct));Assert.Equal(60,(await verify.KhungGioDatLichSet.SingleAsync(x=>x.CaLamViecId==shift.ShiftId,ct)).PhutDaGiu);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RevokeCare_ConcurrentReassignment_RespectsBothCommitOrders(bool assignmentFirst)
    {
        await using var f=await CreateAsync();var shift=await f.SeedCareShiftAsync(1,60,true);var pet=await f.SeedCarePetAsync(shift,PetCareState.WAITING);var id=await f.IdAsync("staff");var other=await f.IdAsync("manager2");
        await using(var db=f.Database.CreateContext())await db.ChiTietDonSet.Where(x=>x.Id==pet).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.NhanVienId,other));
        await f.SetGrantsAsync("manager","PERMISSION_MANAGE","CHECKIN_PERFORM");using var c=await f.ClientAsync("manager");var version=await EtagAsync(c,id);
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));var ct=timeout.Token;
        await using var blocker=new NpgsqlConnection(f.Database.ConnectionString);await blocker.OpenAsync(ct);await using var tx=await blocker.BeginTransactionAsync(ct);await Sql(blocker,$"SELECT pg_advisory_xact_lock({0x53434844},{id})",ct);
        Task<HttpResponseMessage> Assign()=>c.PutAsJsonAsync($"/api/internal/booking-pets/{pet}/assignment",new{requestId=Guid.NewGuid(),maNhanVien=id,lyDo="Reassign fixture"},ct);
        Task<HttpResponseMessage> Revoke()=>PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"SCHEDULE_REGISTER"},lyDo="Remove care"},version,ct);
        var first=assignmentFirst?Assign():Revoke();await CareTestSupport.WaitForLockWaitersAsync(f.Database.ConnectionString,"%pg_advisory_xact_lock%",1,ct);
        var second=assignmentFirst?Revoke():Assign();await CareTestSupport.WaitForLockWaitersAsync(f.Database.ConnectionString,"%pg_advisory_xact_lock%",2,ct);await tx.CommitAsync(ct);
        var r=await Task.WhenAll(first,second);Assert.Equal(200,(int)r[0].StatusCode);await AssertErrorAsync(r[1],409,assignmentFirst?"INVALID_TRANSITION":"ASSIGNMENT_UNAVAILABLE");
        await using var verify=f.Database.CreateContext();Assert.Equal(assignmentFirst?id:other,(await verify.ChiTietDonSet.SingleAsync(x=>x.Id==pet,ct)).NhanVienId);Assert.Equal(assignmentFirst,await verify.NhanVienQuyenSet.AnyAsync(x=>x.NhanVienId==id&&x.MaQuyen=="CARE_UPDATE",ct));Assert.Equal(60,(await verify.KhungGioDatLichSet.SingleAsync(x=>x.Id==shift.SlotId,ct)).PhutDaGiu);
    }
    [Theory]
    [InlineData(true,false)]
    [InlineData(false,false)]
    [InlineData(true,true)]
    [InlineData(false,true)]
    public async Task RevokeCare_ConcurrentApprovalOrTransfer_UsesCommittedStaffing(bool approveFirst,bool transfer)
    {
        await using var f=await CreateAsync();var shift=await f.SeedCareShiftAsync(1,60);await f.SetGrantsAsync("manager2","CARE_UPDATE");await f.SetGrantsAsync("manager","PERMISSION_MANAGE","SCHEDULE_APPROVE");var id=await f.IdAsync("staff");var other=await f.IdAsync("manager2");int pending;
        await using(var db=f.Database.CreateContext()){var row=new DangKyCa{NhanVienId=other,Ngay=transfer?shift.Day.AddDays(1):shift.Day,CaLamViecId=shift.ShiftId,DotId=shift.WindowId,TrangThai=transfer?ShiftRegistrationState.APPROVED:ShiftRegistrationState.PENDING};db.Add(row);await db.SaveChangesAsync();pending=row.Id;}
        using var c=await f.ClientAsync("manager");var version=await EtagAsync(c,id);using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));var ct=timeout.Token;
        await using var blocker=new NpgsqlConnection(f.Database.ConnectionString);await blocker.OpenAsync(ct);await using var tx=await blocker.BeginTransactionAsync(ct);await Sql(blocker,$"SELECT id FROM khung_gio_dat_lich WHERE id={shift.SlotId} FOR UPDATE",ct);
        Task<HttpResponseMessage> Approve()=>transfer?c.PostAsJsonAsync($"/api/admin/shift-registrations/{pending}/transfer",new{requestId=Guid.NewGuid(),ngay=shift.Day,maCa=shift.ShiftId,lyDo="Transfer staffing"},ct):c.PostAsJsonAsync($"/api/admin/shift-registrations/{pending}/decision",new{requestId=Guid.NewGuid(),quyetDinh="APPROVE",lyDo="More staffing"},ct);
        Task<HttpResponseMessage> Revoke()=>PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"SCHEDULE_REGISTER"},lyDo="Remove care"},version,ct);
        var first=approveFirst?Approve():Revoke();await CareTestSupport.WaitForLockWaitersAsync(f.Database.ConnectionString,"%",1,ct);var second=approveFirst?Revoke():Approve();await CareTestSupport.WaitForLockWaitersAsync(f.Database.ConnectionString,"%",2,ct);await tx.CommitAsync(ct);
        var results=await Task.WhenAll(first,second);Assert.Equal(approveFirst?200:409,(int)results[0].StatusCode);Assert.Equal(200,(int)results[1].StatusCode);
        await using var verify=f.Database.CreateContext();Assert.Equal(ShiftRegistrationState.APPROVED,(await verify.DangKyCaSet.SingleAsync(x=>x.Id==pending,ct)).TrangThai);Assert.Equal(!approveFirst,await verify.NhanVienQuyenSet.AnyAsync(x=>x.NhanVienId==id&&x.MaQuyen=="CARE_UPDATE",ct));Assert.Equal(60,(await verify.KhungGioDatLichSet.SingleAsync(x=>x.Id==shift.SlotId,ct)).PhutDaGiu);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RevokeCare_ConcurrentBooking_ProtectsCommittedCapacity(bool bookingFirst)
    {
        await using var f=await CreateAsync();var shift=await f.SeedCareShiftAsync(dayOffset:1);var service=await f.SeedServiceAsync();await f.SetGrantsAsync("manager","PERMISSION_MANAGE","BOOKING_CREATE");using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");var version=await EtagAsync(c,id);
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));var ct=timeout.Token;await using var blocker=new NpgsqlConnection(f.Database.ConnectionString);await blocker.OpenAsync(ct);await using var tx=await blocker.BeginTransactionAsync(ct);await Sql(blocker,$"SELECT id FROM khung_gio_dat_lich WHERE id={shift.SlotId} FOR UPDATE",ct);
        Task<HttpResponseMessage> Book()=>c.PostAsJsonAsync("/api/internal/bookings",new{requestId=Guid.NewGuid(),lienHe=new{hoTen="Fixture contact",soDienThoai="0912345678",email="booking@example.invalid"},maKhungGio=shift.SlotId,ngayTra=shift.Day,thuCung=new[]{new{tenThuCung="Milo",loaiPet="CHO",canNangKhaiBao=4,dichVu=new[]{new{maDichVu=service,maKhungGio=shift.SlotId}}}}},ct);
        Task<HttpResponseMessage> Revoke()=>PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"SCHEDULE_REGISTER"},lyDo="Remove care"},version,ct);
        var first=bookingFirst?Book():Revoke();await CareTestSupport.WaitForLockWaitersAsync(f.Database.ConnectionString,"%",1,ct);var second=bookingFirst?Revoke():Book();await CareTestSupport.WaitForLockWaitersAsync(f.Database.ConnectionString,"%",2,ct);await tx.CommitAsync(ct);
        var r=await Task.WhenAll(first,second);Assert.Equal(bookingFirst?201:200,(int)r[0].StatusCode);await AssertErrorAsync(r[1],409,"CAPACITY_EXCEEDED");
        await using var verify=f.Database.CreateContext();var slot=await verify.KhungGioDatLichSet.SingleAsync(x=>x.Id==shift.SlotId,ct);Assert.Equal(bookingFirst?60:0,slot.PhutDaGiu);Assert.Equal(bookingFirst?1:0,slot.SlotDaDat);Assert.Equal(bookingFirst?1:0,await verify.DonDatLichSet.CountAsync(ct));Assert.Equal(bookingFirst,await verify.NhanVienQuyenSet.AnyAsync(x=>x.NhanVienId==id&&x.MaQuyen=="CARE_UPDATE",ct));
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RevokeCare_ConcurrentDemoSeeder_DoesNotRegrant(bool seedFirst)
    {
        var now=new DateTimeOffset(2035,1,2,1,30,0,TimeSpan.Zero);await using var f=await PetSpa.Tests.Foundation.FoundationTestSupport.CreateAsync(now);using var c=await f.AdminClientAsync();int id;string[] desired;
        await using(var db=f.Database.CreateContext()){id=await db.NhanVienSet.Where(x=>x.TenDangNhap=="staff2").Select(x=>x.Id).SingleAsync();desired=await db.NhanVienQuyenSet.Where(x=>x.NhanVienId==id&&x.MaQuyen!="CARE_UPDATE").Select(x=>x.MaQuyen).ToArrayAsync();}
        var version=await EtagAsync(c,id);using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(15));var ct=timeout.Token;
        await using var blocker=new NpgsqlConnection(f.Database.ConnectionString);await blocker.OpenAsync(ct);await using var tx=await blocker.BeginTransactionAsync(ct);await Sql(blocker,"SELECT pg_advisory_xact_lock(2026110302)",ct);
        var config=new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["ConnectionStrings:DefaultConnection"]=f.Database.ConnectionString,["SeedData:Enabled"]="false"}).Build();
        using var output=new StringWriter();
        Task<int> Seed()=>PetSpa.Api.Data.Seeding.DemoScheduleCommand.RunAsync(config,"Testing",["--apply","--start-date","2035-01-03","--days","1"],now,output);
        Task<HttpResponseMessage> Revoke()=>PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=desired,lyDo="Remove care"},version,ct);
        Task<int> seeding;Task<HttpResponseMessage> revoking;
        if(seedFirst){seeding=Seed();await CareTestSupport.WaitForLockWaitersAsync(f.Database.ConnectionString,"%pg_advisory_xact_lock%",1,ct);revoking=Revoke();}
        else{revoking=Revoke();await CareTestSupport.WaitForLockWaitersAsync(f.Database.ConnectionString,"%pg_advisory_xact_lock%",1,ct);seeding=Seed();}
        await CareTestSupport.WaitForLockWaitersAsync(f.Database.ConnectionString,"%pg_advisory_xact_lock%",2,ct);await tx.CommitAsync(ct);Assert.Equal(200,(int)(await revoking).StatusCode);Assert.Equal(seedFirst?0:2,await seeding);
        Assert.Equal(2,await Seed());await using var verify=f.Database.CreateContext();Assert.False(await verify.NhanVienQuyenSet.AnyAsync(x=>x.NhanVienId==id&&x.MaQuyen=="CARE_UPDATE",ct));
    }

    [Fact]
    public async Task RevokeCare_HotelAndAddonCommitmentsRemainProtected()
    {
        await using var f=await CreateAsync();var shift=await f.SeedCareShiftAsync(dayOffset:1);var pet=await f.SeedCarePetAsync(shift,PetCareState.WAITING,hotel:true);var other=await f.IdAsync("manager2");
        await using(var db=f.Database.CreateContext())await db.ChiTietDonSet.Where(x=>x.Id==pet).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.NhanVienId,other).SetProperty(x=>x.SizeChot,SizeBand.S).SetProperty(x=>x.CanNangChot,4m));
        var service=await f.SeedServiceAsync();await f.SetGrantsAsync("manager","PERMISSION_MANAGE","INVOICE_CREATE");using var c=await f.ClientAsync("manager");var id=await f.IdAsync("staff");var version=await EtagAsync(c,id);
        var addon=await c.PostAsJsonAsync($"/api/internal/booking-pets/{pet}/extra-services",new{requestId=Guid.NewGuid(),maDichVu=service,maKhungGio=shift.SlotId,lyDo="Hotel bath"});
        Assert.True((int)addon.StatusCode==201,await addon.Content.ReadAsStringAsync());
        await AssertErrorAsync(await PutAsync(c,id,"permissions",new{requestId=Guid.NewGuid(),quyen=new[]{"SCHEDULE_REGISTER"},lyDo="Remove care"},version),409,"CAPACITY_EXCEEDED");
        await using var verify=f.Database.CreateContext();Assert.Equal(60,(await verify.KhungGioDatLichSet.SingleAsync()).PhutDaGiu);Assert.Equal(1,await verify.DichVuTrongDonSet.CountAsync());Assert.NotNull((await verify.ChiTietDonSet.SingleAsync()).LoaiPhongId);Assert.Equal(0,await verify.AuditLogSet.CountAsync(x=>x.HanhDong=="EMPLOYEE_PERMISSIONS_SET"));
    }
    internal static async Task Sql(NpgsqlConnection c,string sql,CancellationToken ct){await using var cmd=new NpgsqlCommand(sql,c);await cmd.ExecuteNonQueryAsync(ct);}
}
