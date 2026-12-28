using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Entities.Billing;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Identity;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Enums;
using PetSpa.Tests.Care;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Identity;

internal static class EmployeeTestSupport
{
    internal static readonly string[] AdminOnly = ["PERMISSION_MANAGE", "SYSTEM_CONFIG", "SCHEDULE_APPROVE", "DEPOSIT_REFUND", "EARLY_HANDOVER_APPROVE", "TRACKING_UNLOCK", "PHOTO_EXCEPTION_APPROVE", "REVIEW_READ"];
    internal static readonly string[] Catalog = [..AdminOnly, "CARE_UPDATE", "SCHEDULE_REGISTER", "PHOTO_UPLOAD", "REPORT_READ", "CUSTOMER_RISK_MANAGE", "BOOKING_CREATE", "BOOKING_APPROVE", "CUSTOMER_LOOKUP", "CHECKIN_PERFORM", "INVOICE_CREATE"];
    public static async Task<Fixture> CreateAsync(Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor? interceptor = null)
    {
        var database = await PostgresTestDatabase.CreateAsync();
        try
        {
            var clock = new CareTestSupport.Clock(new DateTimeOffset(2035, 1, 2, 1, 30, 0, TimeSpan.Zero));
            await using var db = database.CreateContext();
            var existing = await db.QuyenSet.Select(x => x.MaQuyen).ToListAsync();
            db.QuyenSet.AddRange(Catalog.Except(existing).Select(code => new Quyen { MaQuyen = code, TenQuyen = code }));
            var users = new[] { User("manager", Role.ADMIN), User("manager2", Role.ADMIN), User("staff", Role.STAFF), User("inactive", Role.STAFF, false), User("adminNoGrant", Role.ADMIN), User("staffLegacy", Role.STAFF) };
            db.NhanVienSet.AddRange(users); await db.SaveChangesAsync();
            foreach (var name in new[] { "manager", "manager2", "staffLegacy" })
                db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = users.Single(x => x.TenDangNhap == name).Id, MaQuyen = "PERMISSION_MANAGE", CapBoiId = users[0].Id, CapAt = clock.UtcNow, CreatedAt = clock.UtcNow, UpdatedAt = clock.UtcNow });
            await db.SaveChangesAsync();
            var factory = new PostgresWebApplicationFactory(database.ConnectionString).WithWebHostBuilder(builder => builder.ConfigureServices(services => { services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)); services.Replace(ServiceDescriptor.Singleton<PetSpa.Api.Services.Storage.IFileStorageService>(new CareTestSupport.Storage())); if (interceptor is not null) { services.RemoveAll<DbContextOptions<PetSpaDbContext>>(); services.RemoveAll<DbContextOptions>(); services.AddDbContext<PetSpaDbContext>(o => o.UseNpgsql(database.ConnectionString).AddInterceptors(interceptor)); } }));
            return new Fixture(database, factory, clock);
        }
        catch { await database.DisposeAsync(); throw; }
    }
    private static NhanVien User(string name, Role role, bool active = true) => new() { TenDangNhap = name, TenNhanVien = name, VaiTro = role, IsActive = active, MatKhauHash = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)), CreatedAt = new(2035,1,1,0,0,0,TimeSpan.Zero), UpdatedAt = new(2035,1,1,0,0,0,TimeSpan.Zero) };
    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response) => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();
    public static async Task<string> EtagAsync(HttpClient client, int id)
    {
        var response = await client.GetAsync($"/api/admin/employees/{id}"); Assert.Equal(200,(int)response.StatusCode);
        return response.Headers.ETag?.ToString() ?? throw new InvalidOperationException("Employee ETag missing.");
    }
    public static async Task<HttpResponseMessage> PutAsync(HttpClient client, int id, string operation, object body, string? etag, CancellationToken ct=default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put,$"/api/admin/employees/{id}/{operation}") { Content = System.Net.Http.Json.JsonContent.Create(body) };
        if (etag is not null) request.Headers.TryAddWithoutValidation("If-Match",etag);
        return await client.SendAsync(request,ct);
    }
    public static async Task AssertErrorAsync(HttpResponseMessage response, int status, string code)
    {
        Assert.Equal(status, (int)response.StatusCode);
        var json = await JsonAsync(response); Assert.False(json.GetProperty("success").GetBoolean()); Assert.Equal(code, json.GetProperty("errorCode").GetString()); Assert.True(json.TryGetProperty("traceId", out _));
    }
    internal sealed record CareShift(int ShiftId,int SlotId,int RegistrationId,int WindowId,DateOnly Day);

    internal sealed class Fixture(PostgresTestDatabase database, WebApplicationFactory<Program> factory, CareTestSupport.Clock clock) : IAsyncDisposable
    {
        public PostgresTestDatabase Database { get; } = database;
        public WebApplicationFactory<Program> Factory { get; } = factory;
        public CareTestSupport.Clock Clock { get; } = clock;
        public async Task<int> IdAsync(string name) { await using var db = Database.CreateContext(); return await db.NhanVienSet.Where(x => x.TenDangNhap == name).Select(x => x.Id).SingleAsync(); }
        public async Task SetGrantsAsync(string username, params string[] codes)
        {
            await using var db=Database.CreateContext(); var id=await IdAsync(username); var actor=await IdAsync("manager");
            await db.NhanVienQuyenSet.Where(x=>x.NhanVienId==id).ExecuteDeleteAsync();
            db.NhanVienQuyenSet.AddRange(codes.Select(code=>new NhanVienQuyen { NhanVienId=id,MaQuyen=code,CapBoiId=actor,CapAt=Clock.UtcNow,CreatedAt=Clock.UtcNow,UpdatedAt=Clock.UtcNow }));
            await db.SaveChangesAsync();
        }
        public async Task<CareShift> SeedCareShiftAsync(int petsHeld=0,int minutesHeld=0,bool otherWorker=false,int dayOffset=0)
        {
            await SetGrantsAsync("staff","CARE_UPDATE","SCHEDULE_REGISTER");
            if(otherWorker) await SetGrantsAsync("manager2","CARE_UPDATE");
            await using var db=Database.CreateContext(); var day=new DateOnly(2035,1,2).AddDays(dayOffset);
            var shift=new CaLamViec{TenCa="Care fixture",GioBatDau=new(7,0),GioKetThuc=new(11,0),SucChuaPet=10,TranPhut=480,IsActive=true};
            var dot=new DotDangKyCa{TuNgay=day.AddDays(-1),DenNgay=day.AddDays(14),MoAt=Clock.UtcNow.AddDays(-1),DongAt=Clock.UtcNow.AddDays(1),TaoBoiId=await IdAsync("manager")};
            var slot=new KhungGioDatLich{Ngay=day,CaLamViec=shift,TongSlot=10,SlotDaDat=petsHeld,TranPhut=480,PhutDaGiu=minutesHeld,MoNhanKhach=true};
            var registration=new DangKyCa{Ngay=day,CaLamViec=shift,Dot=dot,NhanVienId=await IdAsync("staff"),TrangThai=ShiftRegistrationState.APPROVED,DuyetAt=Clock.UtcNow};
            db.KhungGioDatLichSet.Add(slot);db.DangKyCaSet.Add(registration);
            if(otherWorker) db.DangKyCaSet.Add(new DangKyCa{Ngay=day,CaLamViec=shift,Dot=dot,NhanVienId=await IdAsync("manager2"),TrangThai=ShiftRegistrationState.APPROVED,DuyetAt=Clock.UtcNow});
            await db.SaveChangesAsync(); return new(shift.Id,slot.Id,registration.Id,dot.Id,day);
        }
        public async Task<int> SeedCarePetAsync(CareShift shift,PetCareState state,bool hotel=false)
        {
            await using var db=Database.CreateContext();var number=await db.KhachHangSet.CountAsync()+1;
            var customer=new KhachHang{HoTen="Fixture customer",SoDienThoai="09"+number.ToString("D8"),Email="fixture@example.invalid"};
            var pet=new ThuCung{KhachHang=customer,TenThuCung="Fixture pet",LoaiPet=PetType.CHO,CanNang=4};
            var booking=new DonDatLich{RequestId=Guid.NewGuid(),Fingerprint="fixture",TrackingCode=Guid.NewGuid().ToString("N")[..8].ToUpperInvariant(),TrangThai=BookingState.IN_PROGRESS,KhachHang=customer,KhungGioId=shift.SlotId,TenNguoiDat=customer.HoTen,SoDienThoaiSnapshot=customer.SoDienThoai,EmailSnapshot=customer.Email,BatDauDuKien=Clock.UtcNow.AddHours(-1),KetThucDuKien=Clock.UtcNow.AddDays(hotel?2:0).AddHours(1),MocCuoiCa=Clock.UtcNow.AddHours(3)};
            var line=new ChiTietDon{DonDatLich=booking,ThuCung=pet,NhanVienId=await IdAsync("staff"),TenPetSnapshot=pet.TenThuCung,CanNangKhaiBao=4,TrangThaiChamSoc=state,CheckInAt=state==PetCareState.NOT_ARRIVED?null:Clock.UtcNow.AddHours(-1)};
            if(hotel) line.LoaiPhong=new LoaiPhong{TenPhong="Fixture hotel",GiaMoiDem=100000,SoLuongPhong=2,IsActive=true};
            db.ChiTietDonSet.Add(line);await db.SaveChangesAsync();return line.Id;
        }
        public async Task<int> SeedWindowAsync()
        {
            await using var db=Database.CreateContext();var dot=new DotDangKyCa{TuNgay=new DateOnly(2035,1,1),DenNgay=new DateOnly(2035,2,28),MoAt=Clock.UtcNow.AddDays(-1),DongAt=Clock.UtcNow.AddDays(1),TaoBoiId=await IdAsync("manager")};
            db.DotDangKyCaSet.Add(dot);await db.SaveChangesAsync();return dot.Id;
        }
        public async Task<int> SeedShiftAsync(int startHour=7,int endHour=11,int capacityMinutes=480)
        {
            await using var db=Database.CreateContext();var shift=new CaLamViec{TenCa="Fixture shift "+Guid.NewGuid().ToString("N")[..6],GioBatDau=new(startHour,0),GioKetThuc=new(endHour,0),SucChuaPet=10,TranPhut=capacityMinutes,IsActive=true};
            db.CaLamViecSet.Add(shift);await db.SaveChangesAsync();return shift.Id;
        }
        public async Task<int> SeedSlotAsync(int shiftId,DateOnly day,int petsHeld=0,int minutesHeld=0,int capacityMinutes=480)
        {
            await using var db=Database.CreateContext();var slot=new KhungGioDatLich{Ngay=day,CaLamViecId=shiftId,TongSlot=10,SlotDaDat=petsHeld,TranPhut=capacityMinutes,PhutDaGiu=minutesHeld,MoNhanKhach=true};
            db.KhungGioDatLichSet.Add(slot);await db.SaveChangesAsync();return slot.Id;
        }
        public async Task<int> SeedRegistrationAsync(string username,int shiftId,DateOnly day,int windowId,ShiftRegistrationState state=ShiftRegistrationState.APPROVED)
        {
            await using var db=Database.CreateContext();var row=new DangKyCa{NhanVienId=await IdAsync(username),CaLamViecId=shiftId,Ngay=day,DotId=windowId,TrangThai=state,DuyetAt=state==ShiftRegistrationState.APPROVED?Clock.UtcNow:null};
            db.DangKyCaSet.Add(row);await db.SaveChangesAsync();return row.Id;
        }
        public async Task AddEmployeeAsync(string username,bool active,params string[] grants)
        {
            await using var db=Database.CreateContext();var user=User(username,Role.STAFF,active);db.NhanVienSet.Add(user);await db.SaveChangesAsync();
            db.NhanVienQuyenSet.AddRange(grants.Select(code=>new NhanVienQuyen{NhanVienId=user.Id,MaQuyen=code,CapBoiId=user.Id,CapAt=Clock.UtcNow,CreatedAt=Clock.UtcNow,UpdatedAt=Clock.UtcNow}));await db.SaveChangesAsync();
        }
        public async Task<int> SeedServiceAsync()
        {
            await using var db=Database.CreateContext();
            var service=new DichVu{TenDichVu="Fixture bath",LoaiDichVu="SPA",ThoiLuongPhut=60,IsActive=true};db.Add(service);
            (decimal From,decimal? To)[] bands=[(0,5),(5,15),(15,25),(25,null)];
            for(var i=0;i<bands.Length;i++)db.BangGiaSizeSet.Add(new BangGiaSize{DichVu=service,KhoangSize=new HeSoCanNang{MaSize=(SizeBand)i,CanNangTu=bands[i].From,CanNangDen=bands[i].To},DonGia=100000});
            db.CauHinhHeThongSet.Add(new CauHinhHeThong{Khoa="EXTENSION_SETTINGS",SuaBoiId=await IdAsync("manager"),PhienBan=1,GiaTri="{\"otpEmail\":false}"});
            await db.SaveChangesAsync();return service.Id;
        }
        public async Task<HttpClient> ClientAsync(string name)
        {
            var client = Factory.CreateClient(new() { BaseAddress = new("https://localhost"), AllowAutoRedirect = false });
            await using var scope = Factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var user = await db.NhanVienSet.SingleAsync(x => x.TenDangNhap == name);
            var token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(user).Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token); return client;
        }
        public async ValueTask DisposeAsync() { await Factory.DisposeAsync(); await Database.DisposeAsync(); }
    }
}
