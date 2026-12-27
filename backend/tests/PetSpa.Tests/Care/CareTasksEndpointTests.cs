using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.TestHost;
using PetSpa.Api.Services.Booking;
using PetSpa.Api.Services.Identity;
using PetSpa.Api.Services.Storage;
using PetSpa.Core.DTOs.Availability;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Care;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Care;

public class CareTasksEndpointTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2035-01-01T02:00:00Z");

    [Fact]
    public async Task SignsOnlyAuthorizedPageAndNeverReturnsPrivatePaths()
    {
        await using var f = await FoundationTestSupport.CreateAsync(Now);
        await using var db = f.Database.CreateContext();
        var staff = await db.NhanVienSet.Where(x => x.VaiTro == Role.STAFF)
            .OrderByDescending(x => x.NhanVienQuyenNhanVienItems.Any(grant => grant.MaQuyen == "CARE_UPDATE")).ThenBy(x => x.Id).ToListAsync();
        for (var i = 0; i < 3; i++)
        {
            var booking = await f.AddBookingAsync(db, deposit: false);
            booking.TrangThai = BookingState.IN_PROGRESS;
            var pet = booking.ChiTietDonDonDatLichItems.Single();
            pet.NhanVienId = staff[i == 2 ? 1 : 0].Id;
            pet.TrangThaiChamSoc = PetCareState.WAITING;
            pet.NhatKyChamSocChiTietDonItems.Add(new NhatKyChamSoc {
                NhanVienId = staff[0].Id, ObjectPath = $"private-{i}.jpg", LoaiNhatKy = "PHOTO",
                GhiNhanAt = Now
            });
            await db.SaveChangesAsync();
        }
        var storage = new RecordingStorage();
        await using var host = f.Host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IFileStorageService>(storage))));
        using var scope = host.Services.CreateScope();
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(staff[0]).Token);
        var response = await client.GetAsync("/api/internal/care-tasks?trang=2&kichThuocTrang=1");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        storage.Paths.Should().Equal("private-1.jpg");
        var body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain("objectPath").And.NotContain("private-0").And.NotContain("private-2");
        body.Should().Contain("https://media.example.test/signed");
    }

    private sealed class RecordingStorage : IFileStorageService
    {
        public List<string> Paths { get; } = [];
        public Task<string> UploadPhotoAsync(byte[] content, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteAsync(string objectPath, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Uri> CreateReadUrlAsync(string objectPath, CancellationToken cancellationToken = default)
        {
            Paths.Add(objectPath);
            return Task.FromResult(new Uri("https://media.example.test/signed"));
        }
    }

    [Fact]
    public async Task StaffSeesOnlyCurrentAssignmentsAndCountBeforePagingWhileAdminSeesAll()
    {
        await using var f = await FoundationTestSupport.CreateAsync(Now);
        await using var db = f.Database.CreateContext();
        var staff = await db.NhanVienSet.Where(x => x.VaiTro == Role.STAFF)
            .OrderByDescending(x => x.NhanVienQuyenNhanVienItems.Any(grant => grant.MaQuyen == "CARE_UPDATE")).ThenBy(x => x.Id).ToListAsync();
        var slot = await db.KhungGioDatLichSet.OrderBy(x => x.Id).FirstAsync();
        slot.TranPhut = 1000;
        slot.TongSlot = 20;
        await db.SaveChangesAsync();
        var expected = new List<int>();
        for (var i = 0; i < 8; i++)
        {
            var booking = await f.AddBookingAsync(db, deposit: false);
            booking.TrangThai = i == 7 ? BookingState.CONFIRMED : BookingState.IN_PROGRESS;
            var pet = booking.ChiTietDonDonDatLichItems.Single();
            pet.NhanVienId = staff[i == 6 ? 1 : 0].Id;
            pet.TrangThaiChamSoc = i < 4 ? (PetCareState)(i + 1) : i == 4 ? PetCareState.DONE : PetCareState.WAITING;
            if (i == 5) pet.TrangThaiChamSoc = PetCareState.NOT_ARRIVED;
            await db.SaveChangesAsync();
            if (i < 4) expected.Add(pet.Id);
        }
        using var scope = f.Host.Services.CreateScope();
        using var client = f.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(staff[0]).Token);
        var response = await client.GetAsync("/api/internal/care-tasks?trang=2&kichThuocTrang=2");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var data = json.RootElement.GetProperty("data");
        data.GetProperty("tongSo").GetInt32().Should().Be(4);
        data.GetProperty("items").EnumerateArray().Select(x => x.GetProperty("maChiTietDon").GetInt32())
            .Should().Equal(expected.Skip(2));
        using var admin = await f.AdminClientAsync();
        using var all = JsonDocument.Parse(await admin.GetStringAsync("/api/internal/care-tasks"));
        all.RootElement.GetProperty("data").GetProperty("tongSo").GetInt32().Should().Be(5);
        using var ready = JsonDocument.Parse(await client.GetStringAsync("/api/internal/care-tasks?trangThai=READY"));
        ready.RootElement.GetProperty("data").GetProperty("tongSo").GetInt32().Should().Be(1);
        using var empty = JsonDocument.Parse(await client.GetStringAsync("/api/internal/care-tasks?tuNgay=2035-01-02"));
        empty.RootElement.GetProperty("data").GetProperty("tongSo").GetInt32().Should().Be(0);
        await db.NhanVienQuyenSet.Where(x => x.NhanVienId == staff[0].Id && x.MaQuyen == "CARE_UPDATE").ExecuteDeleteAsync();
        (await client.GetAsync("/api/internal/care-tasks")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("trangThai=DONE")]
    [InlineData("trangThai=1")]
    [InlineData("tuNgay=2035-02-01&denNgay=2035-01-01")]
    [InlineData("tuNgay=2035-01-01&denNgay=2035-05-01")]
    [InlineData("kichThuocTrang=101")]
    [InlineData("trang=0")]
    public async Task InvalidQueryIsRejected(string query)
    {
        await using var f = await FoundationTestSupport.CreateAsync(Now);
        using var client = await f.AdminClientAsync();
        (await client.GetAsync("/api/internal/care-tasks?" + query)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AnonymousCannotReadTasks()
    {
        await using var f = await FoundationTestSupport.CreateAsync(Now);
        using var client = f.Host.CreateClient();
        (await client.GetAsync("/api/internal/care-tasks")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task E38_ReturnsR54AndSafeCareFields_ForSpaAndHotel_WithoutExposingFullPhone_OrLeakingToPublicBookingPet()
    {
        const string sentinelReason = "SENTINEL-U1-E38-RISK-7721";
        await using var f = await FoundationTestSupport.CreateAsync(Now);
        await using var db = f.Database.CreateContext();
        var staff = await db.NhanVienSet.Where(x => x.VaiTro == Role.STAFF)
            .OrderByDescending(x => x.NhanVienQuyenNhanVienItems.Any(grant => grant.MaQuyen == "CARE_UPDATE"))
            .ThenBy(x => x.Id)
            .ToListAsync();

        var vipRoom = new LoaiPhong
        {
            TenPhong = "Phòng VIP",
            GiaMoiDem = 350000m,
            SoLuongPhong = 3,
            IsActive = true
        };
        db.LoaiPhongSet.Add(vipRoom);
        await db.SaveChangesAsync();

        var spaBooking = await f.AddBookingAsync(db, spa: true, roomId: null, deposit: false);
        spaBooking.TrangThai = BookingState.IN_PROGRESS;
        spaBooking.KhachHang.HoTen = "Nguyễn Văn Spa";
        spaBooking.KhachHang.SoDienThoai = "0901234567";
        spaBooking.KhachHang.MucCanhBao = CustomerRiskLevel.WARNING;
        spaBooking.KhachHang.LyDoCanhBao = sentinelReason;
        spaBooking.TenNguoiDat = spaBooking.KhachHang.HoTen;
        spaBooking.SoDienThoaiSnapshot = spaBooking.KhachHang.SoDienThoai;
        var spaPet = spaBooking.ChiTietDonDonDatLichItems.Single();
        spaPet.NhanVienId = staff[0].Id;
        spaPet.TrangThaiChamSoc = PetCareState.WAITING;
        spaPet.ThuCung.LoaiPet = PetType.CHO;

        var hotelBooking = await f.AddBookingAsync(db, spa: false, roomId: vipRoom.Id, deposit: false);
        hotelBooking.TrangThai = BookingState.IN_PROGRESS;
        hotelBooking.KhachHang.HoTen = "Trần Thị Hotel";
        hotelBooking.KhachHang.SoDienThoai = "0988777666";
        hotelBooking.TenNguoiDat = hotelBooking.KhachHang.HoTen;
        hotelBooking.SoDienThoaiSnapshot = hotelBooking.KhachHang.SoDienThoai;
        var hotelPet = hotelBooking.ChiTietDonDonDatLichItems.Single();
        hotelPet.NhanVienId = staff[1].Id;
        hotelPet.TrangThaiChamSoc = PetCareState.IN_PROGRESS;
        hotelPet.ThuCung.LoaiPet = PetType.MEO;
        await db.SaveChangesAsync();

        // 1. Admin E38 sees both Spa & Hotel pets with all 11 CareTaskBookingPet fields and no raw phone
        using var admin = await f.AdminClientAsync();
        var adminRes = await admin.GetAsync("/api/internal/care-tasks");
        adminRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var adminBody = await adminRes.Content.ReadAsStringAsync();
        adminBody.Should().NotContain("0901234567").And.NotContain("0988777666");

        using var adminJson = JsonDocument.Parse(adminBody);
        var items = adminJson.RootElement.GetProperty("data").GetProperty("items").EnumerateArray().ToList();
        var spaItem = items.Single(x => x.GetProperty("maChiTietDon").GetInt32() == spaPet.Id);
        spaItem.GetProperty("tenLoaiPhong").ValueKind.Should().Be(JsonValueKind.Null);
        spaItem.GetProperty("tenCa").GetString().Should().NotBeNullOrWhiteSpace();
        spaItem.GetProperty("gioBatDauCa").GetString().Should().NotBeNullOrWhiteSpace();
        spaItem.GetProperty("gioKetThucCa").GetString().Should().NotBeNullOrWhiteSpace();
        spaItem.GetProperty("mocCuoiCa").GetDateTimeOffset().Should().Be(spaBooking.MocCuoiCa);
        spaItem.GetProperty("canhBao").GetProperty("muc").GetString().Should().Be("WARNING");
        spaItem.GetProperty("canhBao").GetProperty("lyDo").GetString().Should().Be(sentinelReason);
        spaItem.GetProperty("loaiPet").GetString().Should().Be("CHO");
        spaItem.GetProperty("tenKhachHang").GetString().Should().Be("Nguyễn Văn Spa");
        spaItem.GetProperty("soDienThoaiCuoi4").GetString().Should().Be("4567");
        spaItem.GetProperty("trackingCode").GetString().Should().Be(spaBooking.TrackingCode);
        spaItem.GetProperty("maNhanVienPhuTrach").GetInt32().Should().Be(staff[0].Id);

        var hotelItem = items.Single(x => x.GetProperty("maChiTietDon").GetInt32() == hotelPet.Id);
        hotelItem.GetProperty("tenLoaiPhong").GetString().Should().Be("Phòng VIP");
        hotelItem.GetProperty("soDienThoaiCuoi4").GetString().Should().Be("7666");
        hotelItem.GetProperty("maNhanVienPhuTrach").GetInt32().Should().Be(staff[1].Id);

        // 2. Staff A E38 sees only Staff A's pet
        using var scope = f.Host.Services.CreateScope();
        using var staffClient = f.Host.CreateClient();
        staffClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(staff[0]).Token);
        using var staffJson = JsonDocument.Parse(await staffClient.GetStringAsync("/api/internal/care-tasks"));
        staffJson.RootElement.GetProperty("data").GetProperty("tongSo").GetInt32().Should().Be(1);
        staffJson.RootElement.GetProperty("data").GetProperty("items").EnumerateArray().Single()
            .GetProperty("maChiTietDon").GetInt32().Should().Be(spaPet.Id);

        // 3. Public E08 keeps root data.trackingCode but never leaks any CareTaskBookingPet field on data.thuCung[i] or canhBao
        using var publicClient = f.Host.CreateClient();
        var lookupRes = await publicClient.PostAsJsonAsync("/api/tracking/lookup", new
        {
            soDienThoai = spaBooking.KhachHang.SoDienThoai,
            trackingCode = spaBooking.TrackingCode
        });
        lookupRes.StatusCode.Should().Be(HttpStatusCode.OK);
        using var lookupJson = JsonDocument.Parse(await lookupRes.Content.ReadAsStringAsync());
        lookupJson.RootElement.GetProperty("data").GetProperty("maDon").GetInt32().Should().Be(spaBooking.Id);
        AssertPublicBookingPetIsolation(lookupJson.RootElement, spaBooking.TrackingCode, sentinelReason, expectContact: false);
    }

    [Fact]
    public async Task PublicEndpoints_E04_E08_E09_NeverExposeCareTaskBookingPetFieldsOrRiskSentinel()
    {
        const string sentinelReason = "SENTINEL-PUBLIC-ISOLATION-9914";
        const string phone = "0903334455";
        var testNow = DateTimeOffset.Parse("2034-12-31T02:00:00Z");

        await using var f = await FoundationTestSupport.CreateAsync(testNow);
        int slotId;
        DateOnly slotDate;
        int serviceId;
        await using (var db = f.Database.CreateContext())
        {
            var slot = await db.KhungGioDatLichSet.OrderBy(x => x.Id).FirstAsync();
            slot.TongSlot = 20;
            slot.TranPhut = 2000;
            slot.MoNhanKhach = true;
            slotId = slot.Id;
            slotDate = slot.Ngay;
            serviceId = (await db.DichVuSet.SingleAsync(x => x.TenDichVu == "Tắm sấy vệ sinh")).Id;

            db.KhachHangSet.Add(new KhachHang
            {
                HoTen = "Khách Warning Public",
                SoDienThoai = phone,
                Email = "warning-public@example.test",
                MucCanhBao = CustomerRiskLevel.WARNING,
                LyDoCanhBao = sentinelReason
            });
            await db.SaveChangesAsync();
        }

        await using var host = f.Host.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IEmailSender>(new SilentEmail()))));
        using var publicClient = host.CreateClient();
        var wireJson = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        // 1. E04 (POST /api/bookings) with WARNING customer
        var requestId = Guid.NewGuid();
        var createPayload = new BookingCreate(
            RequestId: requestId,
            LienHe: new Contact("Khách Warning Public", phone, "warning-public@example.test"),
            MaKhungGio: slotId,
            NgayTra: slotDate,
            ThuCung:
            [
                new PetSelection(
                    CanNangKhaiBao: 4m,
                    DichVu: [new ServiceSelection { MaDichVu = serviceId, MaKhungGio = slotId }],
                    TenThuCung: "Cún Public",
                    LoaiPet: "CHO")
            ]);

        using var e04Res = await publicClient.PostAsJsonAsync("/api/bookings", createPayload, wireJson);
        e04Res.StatusCode.Should().Be(HttpStatusCode.Created);
        using var e04Json = JsonDocument.Parse(await e04Res.Content.ReadAsStringAsync());
        var e04Data = e04Json.RootElement.GetProperty("data");
        var bookingId = e04Data.GetProperty("maDon").GetInt32();
        var trackingCode = e04Data.GetProperty("trackingCode").GetString()!;
        AssertPublicBookingPetIsolation(e04Json.RootElement, trackingCode, sentinelReason, expectContact: true);

        await using (var dbCheck = f.Database.CreateContext())
        {
            var created = await dbCheck.DonDatLichSet.SingleAsync(x => x.RequestId == requestId);
            created.Id.Should().Be(bookingId);
            created.TrangThai.Should().Be(BookingState.PENDING);
            (created.BatDauDuKien - testNow).Should().BeGreaterThanOrEqualTo(TimeSpan.FromHours(2));
        }

        // 2. E08 (POST /api/tracking/lookup) with valid pair
        using var e08Res = await publicClient.PostAsJsonAsync("/api/tracking/lookup", new
        {
            soDienThoai = phone,
            trackingCode
        });
        e08Res.StatusCode.Should().Be(HttpStatusCode.OK);
        using var e08Json = JsonDocument.Parse(await e08Res.Content.ReadAsStringAsync());
        e08Json.RootElement.GetProperty("data").GetProperty("maDon").GetInt32().Should().Be(bookingId);
        AssertPublicBookingPetIsolation(e08Json.RootElement, trackingCode, sentinelReason, expectContact: false);

        // 3. E09 (POST /api/tracking/cancel) with eligible PENDING booking (>= 2h before shift)
        using var e09Res = await publicClient.PostAsJsonAsync("/api/tracking/cancel", new
        {
            soDienThoai = phone,
            trackingCode,
            requestId = Guid.NewGuid(),
            lyDo = "Khách đổi lịch"
        });
        e09Res.StatusCode.Should().Be(HttpStatusCode.OK);
        using var e09Json = JsonDocument.Parse(await e09Res.Content.ReadAsStringAsync());
        e09Json.RootElement.GetProperty("data").GetProperty("maDon").GetInt32().Should().Be(bookingId);
        AssertPublicBookingPetIsolation(e09Json.RootElement, trackingCode, sentinelReason, expectContact: true);

        await using (var dbAfter = f.Database.CreateContext())
        {
            var cancelled = await dbAfter.DonDatLichSet.SingleAsync(x => x.Id == bookingId);
            cancelled.TrangThai.Should().Be(BookingState.CANCELLED);
        }
    }

    [Fact]
    public async Task C30_C31_C32_E38ReturnsSessionFieldsAndScopedHealthNotes_AndPublicNeverLeaksInternalFieldsOrProofLog()
    {
        await using var f = await FoundationTestSupport.CreateAsync(Now);
        await using var db = f.Database.CreateContext();
        var staff = await db.NhanVienSet.Where(x => x.VaiTro == Role.STAFF)
            .OrderByDescending(x => x.NhanVienQuyenNhanVienItems.Any(grant => grant.MaQuyen == "CARE_UPDATE"))
            .ThenBy(x => x.Id)
            .ToListAsync();
        var room = new LoaiPhong { TenPhong = "Phòng Standard", GiaMoiDem = 300000m, SoLuongPhong = 3, IsActive = true };
        db.LoaiPhongSet.Add(room);
        await db.SaveChangesAsync();

        var booking = await f.AddBookingAsync(db, spa: true, roomId: room.Id, deposit: false);
        booking.TrangThai = BookingState.IN_PROGRESS;
        booking.KetThucDuKien = Now.AddDays(2);
        var pet = booking.ChiTietDonDonDatLichItems.Single();
        pet.NhanVienId = staff[0].Id;
        pet.TrangThaiChamSoc = PetCareState.IN_PROGRESS;
        pet.ThuCung.GhiChuDiUng = "Dị ứng sữa tắm hương đào";
        pet.GhiChuSucKhoe = "Cần lau khô kỹ tai";
        pet.DichVuTrongDonChiTietDonItems.First().GiaChot = 200000m;
        pet.NhatKyChamSocChiTietDonItems.Add(new NhatKyChamSoc
        {
            NhanVienId = staff[0].Id, LoaiNhatKy = "CHECK_IN", GhiChu = "Cần lau khô kỹ tai",
            GhiNhanAt = Now.AddMinutes(-5)
        });
        pet.NhatKyChamSocChiTietDonItems.Add(new NhatKyChamSoc
        {
            NhanVienId = staff[0].Id, LoaiNhatKy = "CARE_EARLY_PROOF", GhiChu = "Proof nội bộ",
            ObjectPath = "proof-secret.png", GhiNhanAt = Now
        });
        await db.SaveChangesAsync();

        // C30: Assigned KTV sees ngay, tenCa, trangThai, laPhatSinh, ghiChuDiUng, ghiChuSucKhoe, ngayTraHotel, trackingCode, giaChot
        using var scope = f.Host.Services.CreateScope();
        using var assignedClient = f.Host.CreateClient();
        assignedClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(staff[0]).Token);
        using var assignedJson = JsonDocument.Parse(await assignedClient.GetStringAsync("/api/internal/care-tasks"));
        var item = assignedJson.RootElement.GetProperty("data").GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("maChiTietDon").GetInt32() == pet.Id);
        item.GetProperty("ghiChuDiUng").GetString().Should().Be("Dị ứng sữa tắm hương đào");
        item.GetProperty("ghiChuSucKhoe").GetString().Should().Be("Cần lau khô kỹ tai");
        item.GetProperty("nhatKy").EnumerateArray()
            .Single(log => log.GetProperty("loaiNhatKy").GetString() == "CHECK_IN")
            .GetProperty("ghiChu").GetString().Should().Be("Cần lau khô kỹ tai");
        item.GetProperty("ngayTraHotel").GetString().Should().Be("2035-01-03");
        item.GetProperty("trackingCode").GetString().Should().Be(booking.TrackingCode);
        var svc = item.GetProperty("dichVu").EnumerateArray().First();
        svc.GetProperty("laPhatSinh").GetBoolean().Should().BeFalse();
        svc.GetProperty("ngay").GetString().Should().NotBeNullOrWhiteSpace();
        svc.GetProperty("tenCa").GetString().Should().NotBeNullOrWhiteSpace();
        svc.GetProperty("trangThai").GetString().Should().NotBeNullOrWhiteSpace();
        svc.GetProperty("giaChot").GetDecimal().Should().BeGreaterThan(0);

        // C31: Admin outside assignment does NOT see ghiChuDiUng or ghiChuSucKhoe
        using var admin = await f.AdminClientAsync();
        using var adminJson = JsonDocument.Parse(await admin.GetStringAsync("/api/internal/care-tasks"));
        var adminItem = adminJson.RootElement.GetProperty("data").GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("maChiTietDon").GetInt32() == pet.Id);
        adminItem.GetProperty("ghiChuDiUng").ValueKind.Should().Be(JsonValueKind.Null);
        adminItem.GetProperty("ghiChuSucKhoe").ValueKind.Should().Be(JsonValueKind.Null);
        adminItem.GetProperty("nhatKy").EnumerateArray()
            .Single(log => log.GetProperty("loaiNhatKy").GetString() == "CHECK_IN")
            .GetProperty("ghiChu").ValueKind.Should().Be(JsonValueKind.Null);
        adminItem.GetRawText().Should().NotContain("Cần lau khô kỹ tai");

        // C31: Former KTV (after reassigning to staff[1]) does NOT see the pet or its notes
        pet.NhanVienId = staff[1].Id;
        await db.SaveChangesAsync();
        using var formerJson = JsonDocument.Parse(await assignedClient.GetStringAsync("/api/internal/care-tasks"));
        formerJson.RootElement.GetProperty("data").GetProperty("items").EnumerateArray()
            .Any(x => x.GetProperty("maChiTietDon").GetInt32() == pet.Id).Should().BeFalse();

        // C32: Public E08 never exposes new internal fields (even null) or CARE_EARLY_PROOF logs
        using var publicClient = f.Host.CreateClient();
        var lookupRes = await publicClient.PostAsJsonAsync("/api/tracking/lookup", new
        {
            soDienThoai = booking.SoDienThoaiSnapshot,
            trackingCode = booking.TrackingCode
        });
        lookupRes.StatusCode.Should().Be(HttpStatusCode.OK);
        var lookupBody = await lookupRes.Content.ReadAsStringAsync();
        lookupBody.Should().NotContain("CARE_EARLY_PROOF").And.NotContain("ghiChuDiUng")
            .And.NotContain("ghiChuSucKhoe").And.NotContain("ngayTraHotel").And.NotContain("laPhatSinh");
    }

    private static readonly string[] CareTaskOnlyProps =
    [
        "canhBao", "tenLoaiPhong", "tenCa", "gioBatDauCa", "gioKetThucCa",
        "mocCuoiCa", "loaiPet", "tenKhachHang", "soDienThoaiCuoi4", "trackingCode", "maNhanVienPhuTrach",
        "ghiChuDiUng", "ghiChuSucKhoe", "ngayTraHotel"
    ];

    private static void AssertPublicBookingPetIsolation(
        JsonElement root, string expectedTrackingCode, string sentinelReason, bool expectContact)
    {
        root.GetProperty("success").GetBoolean().Should().BeTrue();
        var raw = root.GetRawText();
        raw.Should().NotContain(sentinelReason);
        AssertNoPropertyNamedCanhBao(root);

        var data = root.GetProperty("data");
        data.GetProperty("trackingCode").GetString().Should().Be(expectedTrackingCode);

        if (expectContact)
        {
            data.TryGetProperty("lienHe", out var contact).Should().BeTrue("Booking DTO must include lienHe");
            contact.ValueKind.Should().Be(JsonValueKind.Object);
            contact.GetProperty("hoTen").GetString().Should().NotBeNullOrWhiteSpace();
            contact.GetProperty("soDienThoai").GetString().Should().NotBeNullOrWhiteSpace();
            contact.GetProperty("email").GetString().Should().NotBeNullOrWhiteSpace();
        }

        data.TryGetProperty("thuCung", out var pets).Should().BeTrue("Public response must include data.thuCung");
        pets.ValueKind.Should().Be(JsonValueKind.Array);
        pets.GetArrayLength().Should().BeGreaterThan(0);

        foreach (var petEl in pets.EnumerateArray())
        {
            foreach (var prop in CareTaskOnlyProps)
                petEl.TryGetProperty(prop, out _).Should().BeFalse($"Public data.thuCung must not expose {prop}");
        }
    }

    private static void AssertNoPropertyNamedCanhBao(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in node.EnumerateObject())
            {
                prop.Name.Should().NotBe("canhBao");
                AssertNoPropertyNamedCanhBao(prop.Value);
            }
        }
        else if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in node.EnumerateArray())
                AssertNoPropertyNamedCanhBao(item);
        }
    }

    private sealed class SilentEmail : IEmailSender
    {
        public Task SendTrackingCodeAsync(string recipient, string trackingCode, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SendBookingConfirmedAsync(string recipient, string trackingCode, CancellationToken cancellationToken) => Task.CompletedTask;
        public Task SendTrackingResendAsync(string recipient, string trackingCode, CancellationToken ct) => Task.CompletedTask;
        public Task SendRefundConfirmedAsync(string recipient, string trackingCode, int refundId, decimal amount, DateTimeOffset refundedAt, CancellationToken ct) => Task.CompletedTask;
    }
}
