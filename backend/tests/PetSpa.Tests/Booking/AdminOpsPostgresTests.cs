using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PetSpa.Api.Services.Identity;
using PetSpa.Api.Services.Storage;
using PetSpa.Tests.Care;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.DTOs.Care;
using PetSpa.Core.DTOs.Scheduling;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Enums;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Booking;

public sealed class AdminOpsPostgresTests
{
    private static readonly DateTimeOffset BaseNow = new(2035, 1, 1, 1, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static async Task<HttpClient> CreateClientForAsync(FoundationFixture fixture, string username)
    {
        await using var db = fixture.Database.CreateContext();
        var user = await db.NhanVienSet.SingleAsync(x => x.TenDangNhap == username);
        using var scope = fixture.Host.Services.CreateScope();
        var token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(user).Token;
        var client = fixture.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    [Fact]
    public async Task E57_And_E63_UpdateSettingsValidateAllInactiveAndSupportIdempotencyOnPostgres()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);
        using var admin = await fixture.AdminClientAsync();
        using var staff = await CreateClientForAsync(fixture, "staff1");

        // E57: cocHotel=true without giuCho=true -> 400
        var invalidExt = await admin.PutAsJsonAsync("/api/admin/extension-settings", new
        {
            requestId = Guid.NewGuid(), otpEmail = false, cocHotel = true, giuCho = false
        }, JsonOptions);
        invalidExt.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var extReq = Guid.NewGuid();
        var extBody = new { requestId = extReq, otpEmail = true, cocHotel = true, giuCho = true };
        var extOk = await admin.PutAsJsonAsync("/api/admin/extension-settings", extBody, JsonOptions);
        extOk.StatusCode.Should().Be(HttpStatusCode.OK);
        var extDto = (await extOk.Content.ReadFromJsonAsync<ApiResponse<ExtensionSettingsDto>>(JsonOptions))!.Data!;
        extDto.PhienBan.Should().Be(2);
        (await admin.PutAsJsonAsync("/api/admin/extension-settings", extBody, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PutAsJsonAsync("/api/admin/extension-settings",
            new { requestId = extReq, otpEmail = false, cocHotel = false, giuCho = false }, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        // E63: all inactive items -> 400 VALIDATION_FAILED
        var allInactive = await admin.PutAsJsonAsync("/api/admin/fur-conditions", new
        {
            requestId = Guid.NewGuid(),
            items = new[] { new { ma = "BINH_THUONG", ten = "Bình thường", dangHoatDong = false, choPhepPhuPhiGoRoi = false } }
        }, JsonOptions);
        allInactive.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var furReq = Guid.NewGuid();
        var furBody = new
        {
            requestId = furReq,
            items = new[]
            {
                new { ma = "BINH_THUONG", ten = "Bình thường", dangHoatDong = true, choPhepPhuPhiGoRoi = false },
                new { ma = "ROI_NANG", ten = "Rối nặng", dangHoatDong = true, choPhepPhuPhiGoRoi = true },
                new { ma = "DA_AN", ten = "Đã ẩn", dangHoatDong = false, choPhepPhuPhiGoRoi = false }
            }
        };
        (await admin.PutAsJsonAsync("/api/admin/fur-conditions", furBody, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PutAsJsonAsync("/api/admin/fur-conditions", furBody, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PutAsJsonAsync("/api/admin/fur-conditions", new
        {
            requestId = furReq,
            items = new[] { new { ma = "KHAC", ten = "Khác", dangHoatDong = true, choPhepPhuPhiGoRoi = false } }
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var e62 = await staff.GetAsync("/api/internal/fur-conditions");
        e62.StatusCode.Should().Be(HttpStatusCode.OK);
        var e62Items = (await e62.Content.ReadFromJsonAsync<ApiResponse<List<FurConditionItem>>>(JsonOptions))!.Data!;
        e62Items.Select(x => x.Ma).Should().BeEquivalentTo(["BINH_THUONG", "ROI_NANG"]);
    }

    [Fact]
    public async Task E58_PreservesSnapshotForUnselectedServicesDespiteLiveCatalogChanges_AndAllowsCheckin()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);

        int bookingId;
        int petDetailId;
        int lineAId;
        int lineBId;
        int staffId;

        await using (var db = fixture.Database.CreateContext())
        {
            var booking = await fixture.AddBookingAsync(db, spa: true, roomId: null, deposit: false);
            booking.TrangThai = BookingState.CONFIRMED;
            var pet = booking.ChiTietDonDonDatLichItems.Single();
            var lineA = pet.DichVuTrongDonChiTietDonItems.Single();
            var secondService = await db.DichVuSet.Where(s => s.Id != lineA.DichVuId).OrderBy(s => s.Id).FirstAsync();

            var lineB = new DichVuTrongDon
            {
                ChiTietDonId = pet.Id,
                DichVuId = secondService.Id,
                KhungGioId = booking.KhungGioId,
                TenSnapshot = secondService.TenDichVu,
                BangGiaSizeSnapshot = "{\"S\":100000,\"M\":150000,\"L\":200000,\"XL\":250000}",
                ThoiLuongSnapshot = 30,
                TrangThai = OrderServiceState.CHO_THUC_HIEN
            };
            pet.DichVuTrongDonChiTietDonItems.Add(lineB);
            await db.SaveChangesAsync();

            // Snapshot at booking time had yeuCauTiemChung = false for both A and B.
            booking.ChinhSachSnapshot = JsonSerializer.Serialize(new
            {
                ghiChu = "M2-08 snapshot",
                thuCung = new[]
                {
                    new { maChiTietDon = pet.Id, yeuCauTiemChung = false, sizeCamKet = "S" }
                }
            }, JsonOptions);

            // Simulate live catalog later changing Service A to YeuCauTiemChung = true.
            var liveServiceA = await db.DichVuSet.SingleAsync(s => s.Id == lineA.DichVuId!.Value);
            liveServiceA.YeuCauTiemChung = true;

            staffId = await db.NhanVienSet.Where(n => n.TenDangNhap == "staff2").Select(n => n.Id).SingleAsync();
            await db.SaveChangesAsync();

            bookingId = booking.Id;
            petDetailId = pet.Id;
            lineAId = lineA.Id;
            lineBId = lineB.Id;
        }

        await using var storageHost = fixture.Host.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.Replace(ServiceDescriptor.Singleton<IFileStorageService>(new CareTestSupport.Storage()))));

        using var admin = await fixture.AdminClientAsync();
        using var staff1Auth = await CreateClientForAsync(fixture, "staff1");
        using var care = storageHost.CreateClient();
        care.DefaultRequestHeaders.Authorization = staff1Auth.DefaultRequestHeaders.Authorization;

        // Overriding ONLY lineB = false must NOT read live catalog flag of lineA (which is now true)!
        var overrideFalseB = await admin.PostAsJsonAsync($"/api/admin/bookings/{bookingId}/vaccination-policy", new
        {
            requestId = Guid.NewGuid(),
            maDichVuTrongDon = new[] { lineBId },
            yeuCau = false,
            lyDo = "Giữ nguyên snapshot cũ cho dịch vụ khác",
            xacNhanDaThongBao = true
        }, JsonOptions);
        overrideFalseB.StatusCode.Should().Be(HttpStatusCode.OK);

        await using (var checkDb = fixture.Database.CreateContext())
        {
            var saved = await checkDb.DonDatLichSet.AsNoTracking().SingleAsync(b => b.Id == bookingId);
            using var snap = JsonDocument.Parse(saved.ChinhSachSnapshot);
            snap.RootElement.GetProperty("thuCung").EnumerateArray().Single()
                .GetProperty("yeuCauTiemChung").GetBoolean().Should().BeFalse();
        }

        // Now override lineA = true -> check-in without proof fails with 400 xacNhanGiayHopLe
        (await admin.PostAsJsonAsync($"/api/admin/bookings/{bookingId}/vaccination-policy", new
        {
            requestId = Guid.NewGuid(),
            maDichVuTrongDon = new[] { lineAId },
            yeuCau = true,
            lyDo = "Bật yêu cầu tiêm cho dịch vụ A",
            xacNhanDaThongBao = true
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.OK);

        MultipartFormDataContent BuildCheckinForm(Guid reqId)
        {
            var payload = new
            {
                requestId = reqId,
                canNangThucTe = 4m,
                tinhTrangLong = new[] { "BINH_THUONG" },
                maNhanVien = staffId,
                ghiChuSucKhoe = "Khỏe mạnh",
                quyetDinhGia = "SIZE_THUC_TE",
                xacNhanKhach = true
            };
            var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52 };
            var form = new MultipartFormDataContent();
            form.Add(new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json"), "payload");
            var image = new ByteArrayContent(png);
            image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(image, "anhTiepNhan", "checkin.png");
            return form;
        }

        using (var formBlocked = BuildCheckinForm(Guid.NewGuid()))
        {
            var blocked = await care.PostAsync($"/api/internal/booking-pets/{petDetailId}/check-in", formBlocked);
            blocked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }

        // Override lineA back to false (now both lineA and lineB are false) -> check-in succeeds without vaccination proof
        (await admin.PostAsJsonAsync($"/api/admin/bookings/{bookingId}/vaccination-policy", new
        {
            requestId = Guid.NewGuid(),
            maDichVuTrongDon = new[] { lineAId },
            yeuCau = false,
            lyDo = "Miễn tiêm sau khi xác minh với khách",
            xacNhanDaThongBao = true
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.OK);

        using (var formOk = BuildCheckinForm(Guid.NewGuid()))
        {
            var ok = await care.PostAsync($"/api/internal/booking-pets/{petDetailId}/check-in", formOk);
            ok.StatusCode.Should().Be(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task E59_RequiresInProgressPaidAndPendingPet_RecordsAuditWithoutMutatingInvoiceOrFeesOnPostgres()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(BaseNow);

        int confirmedPaidId;
        int donePaidId;
        int validInProgressPaidId;

        await using (var db = fixture.Database.CreateContext())
        {
            var actorId = await db.NhanVienSet.Where(n => n.TenDangNhap == "admin").Select(n => n.Id).SingleAsync();

            async Task<int> AddPaidBookingAsync(BookingState state, PetCareState petState)
            {
                var booking = await fixture.AddBookingAsync(db, spa: true, roomId: null, deposit: false);
                booking.TrangThai = state;
                var pet = booking.ChiTietDonDonDatLichItems.Single();
                pet.TrangThaiChamSoc = petState;
                db.HoaDonSet.Add(new HoaDon
                {
                    DonDatLich = booking,
                    MaHoaDon = $"HD-{booking.TrackingCode}",
                    TrangThai = InvoiceState.PAID,
                    TongTien = 100_000m,
                    CocKhauTru = 0m,
                    ConPhaiTra = 100_000m,
                    PaidAt = BaseNow,
                    TaoBoiId = actorId,
                    ThuBoiId = actorId,
                    KhachSnapshot = "{}"
                });
                await db.SaveChangesAsync();
                return booking.Id;
            }

            confirmedPaidId = await AddPaidBookingAsync(BookingState.CONFIRMED, PetCareState.NOT_ARRIVED);
            donePaidId = await AddPaidBookingAsync(BookingState.IN_PROGRESS, PetCareState.DONE);
            validInProgressPaidId = await AddPaidBookingAsync(BookingState.IN_PROGRESS, PetCareState.READY);
        }

        using var admin = await fixture.AdminClientAsync();

        // CONFIRMED -> 409 INVALID_TRANSITION
        (await admin.PostAsJsonAsync($"/api/internal/bookings/{confirmedPaidId}/late-fee-waiver", new
        {
            requestId = Guid.NewGuid(), soTienDuKien = 50_000m, lyDo = "Chưa check-in"
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // IN_PROGRESS + PAID but all pets DONE -> 409 INVALID_TRANSITION
        (await admin.PostAsJsonAsync($"/api/internal/bookings/{donePaidId}/late-fee-waiver", new
        {
            requestId = Guid.NewGuid(), soTienDuKien = 50_000m, lyDo = "Đã bàn giao hết"
        }, JsonOptions)).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // IN_PROGRESS + PAID + pet not DONE -> 201, replay 200, conflict 409
        var reqId = Guid.NewGuid();
        var body = new { requestId = reqId, soTienDuKien = 50_000m, lyDo = "Miễn đón trễ hợp lệ theo M2-03" };
        (await admin.PostAsJsonAsync($"/api/internal/bookings/{validInProgressPaidId}/late-fee-waiver", body, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await admin.PostAsJsonAsync($"/api/internal/bookings/{validInProgressPaidId}/late-fee-waiver", body, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.PostAsJsonAsync($"/api/internal/bookings/{validInProgressPaidId}/late-fee-waiver",
            new { requestId = reqId, soTienDuKien = 75_000m, lyDo = "Khác" }, JsonOptions))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        await using var verifyDb = fixture.Database.CreateContext();
        (await verifyDb.HoaDonSet.CountAsync(h => h.DonDatLichId == validInProgressPaidId)).Should().Be(1);
        (await verifyDb.PhuPhiSet.CountAsync(p => p.DonDatLichId == validInProgressPaidId)).Should().Be(0);
    }
}
