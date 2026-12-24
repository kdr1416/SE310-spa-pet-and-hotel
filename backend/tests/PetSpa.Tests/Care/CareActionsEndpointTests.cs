using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Identity;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Care;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Care;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;
using Xunit;

namespace PetSpa.Tests.Care;

public class CareActionsEndpointTests
{
    [Theory]
    [InlineData(2, false, HttpStatusCode.Conflict)]
    [InlineData(0, false, HttpStatusCode.OK)]
    [InlineData(0, true, HttpStatusCode.Conflict)]
    public async Task C10_C11_C36_ReadyHonorsHotelDateAndOtherSessions(int days, bool pending, HttpStatusCode expected)
    {
        using var host = CareTestSupport.Create(db =>
        {
            FinalCarePostgresTests.Hotel(db, days);
            foreach (var line in db.DichVuTrongDonSet.Where(x => !pending || x.Id != 101))
                line.TrangThai = OrderServiceState.HOAN_TAT;
            db.SaveChanges();
        });
        using var client = FinalCarePostgresTests.Client(host);
        using var form = BuildCareActionForm(new CareAction { RequestId = Guid.NewGuid(), HanhDong = CareActionType.READY }, ValidPngBytes);
        using var response = await client.PostAsync(FinalCarePostgresTests.PetUrl + "care-actions", form);
        response.StatusCode.Should().Be(expected);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        if (pending) body!.Message.Should().Contain("Tắm buổi 2");
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        db.ChiTietDonSet.Single().TrangThaiChamSoc.Should().Be(expected == HttpStatusCode.OK ? PetCareState.READY : PetCareState.IN_PROGRESS);
        if (pending) db.DichVuTrongDonSet.Single(x => x.Id == 101).TrangThai.Should().Be(OrderServiceState.CHO_THUC_HIEN);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task C12_SingleShiftSpaStillAllowsLateReady(int hours)
    {
        using var host = CareTestSupport.Create(db => SeedCareScenario(db, PetCareState.IN_PROGRESS),
            clock: new CareTestSupport.Clock(CareTestSupport.Now.AddHours(hours)));
        using var client = FinalCarePostgresTests.Client(host, hours == 0 ? 202 : 200);
        using var form = BuildCareActionForm(new CareAction { RequestId = Guid.NewGuid(), HanhDong = CareActionType.READY }, ValidPngBytes);
        (await client.PostAsync(FinalCarePostgresTests.PetUrl + "care-actions", form)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async Task<int> CreateEarlyProofAsync(HttpClient ktvClient, int[] doneIds)
    {
        using var form = new MultipartFormDataContent();
        var raw = $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":true,"maDichVuDaLam":{{JsonSerializer.Serialize(doneIds)}}}""";
        form.Add(new StringContent(raw, Encoding.UTF8, "application/json"), "payload");
        var file = new ByteArrayContent(ValidPngBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "anh", "proof.png");
        using var res = await ktvClient.PostAsync(FinalCarePostgresTests.PetUrl + "care-logs", form);
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await res.Content.ReadFromJsonAsync<ApiResponse<CareLog>>();
        return body!.Data!.MaNhatKy;
    }

    [Fact]
    public async Task C22_C28_C38_EarlyReadySuccess_CancelsPendingSessionsReturnsCapacityKeepsRoomPriceAndSendsOneEmail()
    {
        using var host = CareTestSupport.Create(db => FinalCarePostgresTests.Hotel(db));
        using var ktv = FinalCarePostgresTests.Client(host, 202);
        using var desk = FinalCarePostgresTests.Client(host, 200);
        var logId = await CreateEarlyProofAsync(ktv, [100]);

        using var response = await desk.PostAsJsonAsync(FinalCarePostgresTests.PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Khách đón sớm", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        body!.Data!.TrangThai.Should().Be("READY");
        body.Data.BanGiaoAt.Should().BeNull();

        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        var pet = db.ChiTietDonSet.Single(x => x.Id == 10);
        pet.TrangThaiChamSoc.Should().Be(PetCareState.READY);
        pet.ReadyAt.Should().NotBeNull();
        pet.BanGiaoAt.Should().BeNull();
        // Room 600k + session 1 (200k) = 800k (dropped 101 & 102 = 400k)
        db.DonDatLichSet.Single().TongTamTinh.Should().Be(800000m);
        foreach (var id in new[] { 101, 102 })
        {
            var line = db.DichVuTrongDonSet.Single(x => x.Id == id);
            line.TrangThai.Should().Be(OrderServiceState.HUY);
            line.HuyAt.Should().NotBeNull();
            line.LyDo.Should().Be("Khách đón sớm");
        }
        // Slot 2 & 3 had 1 slot / 60 mins -> now 0 / 0; Slot 1 untouched (1 / 60)
        db.KhungGioDatLichSet.Single(x => x.Id == 1).SlotDaDat.Should().Be(1);
        db.KhungGioDatLichSet.Single(x => x.Id == 2).SlotDaDat.Should().Be(0);
        db.KhungGioDatLichSet.Single(x => x.Id == 2).PhutDaGiu.Should().Be(0);
        db.KhungGioDatLichSet.Single(x => x.Id == 3).SlotDaDat.Should().Be(0);
        db.KhungGioDatLichSet.Single(x => x.Id == 3).PhutDaGiu.Should().Be(0);

        var audit = db.AuditLogSet.Single(x => x.HanhDong == "CARE_EARLY_READY");
        audit.ActorId.Should().Be(200);
        audit.LyDo.Should().Be("Khách đón sớm");
        audit.Sau.Should().Contain($"\"maNhatKy\":{logId}");
        audit.Sau.Should().Contain("101");
        audit.Sau.Should().Contain("102");
        db.EmailOutboxSet.Count(x => x.Loai == "SERVICES_CHANGED").Should().Be(1);
    }

    [Fact]
    public async Task C28_EarlyReadyWithNoDroppedSessions_KeepsBookingTotalUnchanged()
    {
        using var host = CareTestSupport.Create(db => FinalCarePostgresTests.Hotel(db, days: 2, multiple: false));
        using var ktv = FinalCarePostgresTests.Client(host, 202);
        using var desk = FinalCarePostgresTests.Client(host, 200);
        var logId = await CreateEarlyProofAsync(ktv, [100]);

        using var response = await desk.PostAsJsonAsync(FinalCarePostgresTests.PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Khách đón sớm", maNhatKy = logId, maDichVuBo = Array.Empty<int>() });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        db.DonDatLichSet.Single().TongTamTinh.Should().Be(800000m);
    }

    [Theory]
    [InlineData("CHECKIN_PERFORM")]
    [InlineData("BOOKING_APPROVE")]
    public async Task C23_EarlyReadyMissingEitherGrant_EvenForAdmin_Returns403(string missingGrant)
    {
        using var host = CareTestSupport.Create(db =>
        {
            FinalCarePostgresTests.Hotel(db);
            db.NhanVienQuyenSet.RemoveRange(db.NhanVienQuyenSet.Where(x => x.NhanVienId == 200 && x.MaQuyen == missingGrant));
            db.SaveChanges();
        });
        using var ktv = FinalCarePostgresTests.Client(host, 202);
        using var admin = FinalCarePostgresTests.Client(host, 200);
        var logId = await CreateEarlyProofAsync(ktv, [100]);

        using var response = await admin.PostAsJsonAsync(FinalCarePostgresTests.PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Khách đón sớm", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task C24_EarlyReady_401Unauthenticated_400Validation_404NotFound()
    {
        using var host = CareTestSupport.Create(db => FinalCarePostgresTests.Hotel(db));
        using var anon = host.CreateClient();
        using var desk = FinalCarePostgresTests.Client(host, 200);

        (await anon.PostAsJsonAsync(FinalCarePostgresTests.PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Lý do", maNhatKy = 1, maDichVuBo = Array.Empty<int>() }))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Missing lyDo, maNhatKy, maDichVuBo
        (await desk.PostAsJsonAsync(FinalCarePostgresTests.PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "   ", maNhatKy = 1, maDichVuBo = Array.Empty<int>() }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await desk.PostAsJsonAsync(FinalCarePostgresTests.PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Lý do", maNhatKy = 0, maDichVuBo = Array.Empty<int>() }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using (var missingArr = new StringContent($$"""{"requestId":"{{Guid.NewGuid()}}","lyDo":"Lý do","maNhatKy":1}""", Encoding.UTF8, "application/json"))
            (await desk.PostAsync(FinalCarePostgresTests.PetUrl + "early-ready", missingArr))
                .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Unknown pet -> 404
        (await desk.PostAsJsonAsync("/api/internal/booking-pets/9999/early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Lý do", maNhatKy = 1, maDichVuBo = Array.Empty<int>() }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("normal_log")]
    [InlineData("other_pet_log")]
    [InlineData("stale_proof")]
    public async Task C25_EarlyReadyInvalidOrStaleLog_Returns409(string scenario)
    {
        using var host = CareTestSupport.Create(db => FinalCarePostgresTests.Hotel(db));
        using var ktv = FinalCarePostgresTests.Client(host, 202);
        using var desk = FinalCarePostgresTests.Client(host, 200);

        int logId;
        if (scenario == "normal_log")
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent($$"""{"requestId":"{{Guid.NewGuid()}}","ghiChu":"Log thường"}""", Encoding.UTF8, "application/json"), "payload");
            using var res = await ktv.PostAsync(FinalCarePostgresTests.PetUrl + "care-logs", form);
            logId = (await res.Content.ReadFromJsonAsync<ApiResponse<CareLog>>())!.Data!.MaNhatKy;
        }
        else if (scenario == "other_pet_log")
        {
            logId = 99999;
        }
        else
        {
            logId = await CreateEarlyProofAsync(ktv, [100]);
            // Create a newer proof so logId is stale
            _ = await CreateEarlyProofAsync(ktv, []);
        }

        using var response = await desk.PostAsJsonAsync(FinalCarePostgresTests.PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Khách đón sớm", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("paused")]
    [InlineData("ready")]
    [InlineData("cancelled")]
    [InlineData("has_invoice")]
    public async Task C26_EarlyReadyBlockedByPetStateOrActiveInvoice_Returns409(string scenario)
    {
        using var host = CareTestSupport.Create(db => FinalCarePostgresTests.Hotel(db));
        using var ktv = FinalCarePostgresTests.Client(host, 202);
        using var desk = FinalCarePostgresTests.Client(host, 200);
        var logId = await CreateEarlyProofAsync(ktv, [100]);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var pet = db.ChiTietDonSet.Single(x => x.Id == 10);
            if (scenario == "paused") pet.TrangThaiChamSoc = PetCareState.PAUSED;
            if (scenario == "ready") pet.TrangThaiChamSoc = PetCareState.READY;
            if (scenario == "cancelled") pet.TrangThaiChamSoc = PetCareState.CANCELLED;
            if (scenario == "has_invoice")
            {
                db.HoaDonSet.Add(new HoaDon
                {
                    Id = 1, DonDatLichId = 1, MaHoaDon = "HD-001", TrangThai = InvoiceState.UNPAID,
                    TongTien = 800000m, CocKhauTru = 0m, ConPhaiTra = 800000m, TaoBoiId = 200,
                    CreatedAt = CareTestSupport.Now, UpdatedAt = CareTestSupport.Now
                });
            }
            await db.SaveChangesAsync();
        }

        using var response = await desk.PostAsJsonAsync(FinalCarePostgresTests.PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Khách đón sớm", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task C27_EarlyReadyReplay_200NoDoubleRelease_And403AfterGrantRevoked()
    {
        using var host = CareTestSupport.Create(db => FinalCarePostgresTests.Hotel(db));
        using var ktv = FinalCarePostgresTests.Client(host, 202);
        using var desk = FinalCarePostgresTests.Client(host, 200);
        var logId = await CreateEarlyProofAsync(ktv, [100]);
        var requestId = Guid.NewGuid();

        using (var r1 = await desk.PostAsJsonAsync(FinalCarePostgresTests.PetUrl + "early-ready",
            new { requestId, lyDo = "Khách đón sớm", maNhatKy = logId, maDichVuBo = new[] { 102, 101 } }))
            r1.StatusCode.Should().Be(HttpStatusCode.OK);

        // Replay with same set in different order -> 200, no double slot release
        using (var r2 = await desk.PostAsJsonAsync(FinalCarePostgresTests.PetUrl + "early-ready",
            new { requestId, lyDo = "Khách đón sớm", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } }))
            r2.StatusCode.Should().Be(HttpStatusCode.OK);

        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            db.KhungGioDatLichSet.Single(x => x.Id == 2).SlotDaDat.Should().Be(0);
            db.AuditLogSet.Count(x => x.HanhDong == "CARE_EARLY_READY").Should().Be(1);
            db.NhanVienQuyenSet.RemoveRange(db.NhanVienQuyenSet.Where(x => x.NhanVienId == 200 && x.MaQuyen == "BOOKING_APPROVE"));
            await db.SaveChangesAsync();
        }

        using var r3 = await desk.PostAsJsonAsync(FinalCarePostgresTests.PetUrl + "early-ready",
            new { requestId, lyDo = "Khách đón sớm", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } });
        r3.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("missing_session")]
    [InlineData("extra_session")]
    [InlineData("includes_completed")]
    public async Task C40_EarlyReadyMismatchedMaDichVuBo_Returns409AndNoMutation(string scenario)
    {
        using var host = CareTestSupport.Create(db => FinalCarePostgresTests.Hotel(db));
        using var ktv = FinalCarePostgresTests.Client(host, 202);
        using var desk = FinalCarePostgresTests.Client(host, 200);
        var logId = await CreateEarlyProofAsync(ktv, [100]);

        var dropIds = scenario switch
        {
            "missing_session" => new[] { 101 },
            "extra_session" => new[] { 101, 102, 999 },
            "includes_completed" => new[] { 100, 101, 102 },
            _ => throw new ArgumentOutOfRangeException(nameof(scenario))
        };

        using var response = await desk.PostAsJsonAsync(FinalCarePostgresTests.PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Khách đón sớm", maNhatKy = logId, maDichVuBo = dropIds });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        db.ChiTietDonSet.Single(x => x.Id == 10).TrangThaiChamSoc.Should().Be(PetCareState.IN_PROGRESS);
        db.DichVuTrongDonSet.Single(x => x.Id == 101).TrangThai.Should().Be(OrderServiceState.CHO_THUC_HIEN);
    }

    [Theory]
    [InlineData(true, HttpStatusCode.Conflict)]
    [InlineData(false, HttpStatusCode.OK)]
    public async Task C44_EarlyReady_PartialCombo409_UnstartedComboCancelsComponents200(bool partialCombo, HttpStatusCode expected)
    {
        using var host = CareTestSupport.Create(db =>
        {
            FinalCarePostgresTests.Hotel(db, days: 2, multiple: false);
            db.KhungGioDatLichSet.Add(new KhungGioDatLich
            {
                Id = 2, Ngay = new DateOnly(2026, 11, 21), CaLamViecId = 1,
                MoNhanKhach = true, TongSlot = 10, TranPhut = 240, SlotDaDat = 1, PhutDaGiu = 90
            });
            db.ComboSet.Add(new Combo { Id = 1, TenCombo = "Combo Spa", IsActive = true });
            db.DichVuSet.Add(new DichVu { Id = 2, TenDichVu = "Cắt tỉa", LoaiDichVu = "SPA", ThoiLuongPhut = 45, IsActive = true });
            db.DichVuTrongDonSet.Add(new DichVuTrongDon
            {
                Id = 110, RequestId = Guid.NewGuid(), ChiTietDonId = 10, ComboId = 1, KhungGioId = 2,
                TenSnapshot = "Combo Spa", ThoiLuongSnapshot = 90, GiaChot = 350000, SizeChot = SizeBand.M,
                TrangThai = OrderServiceState.CHO_THUC_HIEN
            });
            db.ThanhPhanDichVuTrongDonSet.AddRange(
                new ThanhPhanDichVuTrongDon { Id = 1, DichVuTrongDonId = 110, DichVuId = 1, TrangThai = OrderServiceState.CHO_THUC_HIEN },
                new ThanhPhanDichVuTrongDon { Id = 2, DichVuTrongDonId = 110, DichVuId = 2, TrangThai = OrderServiceState.CHO_THUC_HIEN });
            db.DonDatLichSet.Single().TongTamTinh = 1150000m;
            db.SaveChanges();
        });
        using var ktv = FinalCarePostgresTests.Client(host, 202);
        using var desk = FinalCarePostgresTests.Client(host, 200);
        var logId = await CreateEarlyProofAsync(ktv, [100]);

        if (partialCombo)
        {
            using var scope = host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            db.ThanhPhanDichVuTrongDonSet.Single(x => x.Id == 1).TrangThai = OrderServiceState.HOAN_TAT;
            await db.SaveChangesAsync();
        }

        using var response = await desk.PostAsJsonAsync(FinalCarePostgresTests.PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Khách đón sớm", maNhatKy = logId, maDichVuBo = new[] { 110 } });

        response.StatusCode.Should().Be(expected);
        if (expected == HttpStatusCode.OK)
        {
            using var scope = host.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            db.DichVuTrongDonSet.Single(x => x.Id == 110).TrangThai.Should().Be(OrderServiceState.HUY);
            db.ThanhPhanDichVuTrongDonSet.Where(x => x.DichVuTrongDonId == 110)
                .All(x => x.TrangThai == OrderServiceState.HUY).Should().BeTrue();
            db.DonDatLichSet.Single().TongTamTinh.Should().Be(800000m);
        }
    }

    [Theory]
    [InlineData(true, HttpStatusCode.OK)]
    [InlineData(false, HttpStatusCode.Conflict)]
    public async Task C45_CheckoutDay_EarlyReadyAllowedWhenPendingSessionsExist_BlockedWhenNoneRemain(bool hasPending, HttpStatusCode expected)
    {
        using var host = CareTestSupport.Create(db => FinalCarePostgresTests.Hotel(db, days: 0, multiple: hasPending));
        using var ktv = FinalCarePostgresTests.Client(host, 202);
        using var desk = FinalCarePostgresTests.Client(host, 200);

        if (!hasPending)
        {
            // On checkout day with 0 pending sessions after maDichVuDaLam -> E18 itself returns 409 (use normal READY)
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent($$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":true,"maDichVuDaLam":[100]}""", Encoding.UTF8, "application/json"), "payload");
            var file = new ByteArrayContent(ValidPngBytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(file, "anh", "proof.png");
            (await ktv.PostAsync(FinalCarePostgresTests.PetUrl + "care-logs", form)).StatusCode.Should().Be(expected);
            return;
        }

        var logId = await CreateEarlyProofAsync(ktv, [100]);
        using var response = await desk.PostAsJsonAsync(FinalCarePostgresTests.PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Khách bỏ buổi còn lại", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } });
        response.StatusCode.Should().Be(expected);
    }

    private static readonly byte[] ValidPngBytes =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52
    ];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static string GenerateJwtFor(NhanVien nhanVien)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SecretKey"] = AuthApplicationFactory.TestJwtSecret,
                ["Jwt:Issuer"] = "PetSpaApi",
                ["Jwt:Audience"] = "PetSpaClient",
                ["Jwt:ExpiryMinutes"] = "480"
            })
            .Build();

        return new TokenService(config).GenerateToken(nhanVien).Token;
    }

    private static MultipartFormDataContent BuildCareActionForm(
        CareAction payload,
        byte[]? photoBytes = null,
        string fileName = "result.png",
        string contentType = "image/png")
    {
        var form = new MultipartFormDataContent();
        form.Add(new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json"), "payload");

        if (photoBytes is not null)
        {
            var fileContent = new ByteArrayContent(photoBytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            form.Add(fileContent, "anhThanhPham", fileName);
        }

        return form;
    }

    internal static void SeedCareScenario(
        PetSpaDbContext db,
        PetCareState petState = PetCareState.WAITING,
        BookingState bookingState = BookingState.IN_PROGRESS,
        bool grantCarePermission = true,
        bool assigneeHasApprovedShift = true,
        bool seedComboIncomplete = false,
        bool seedPhotoException = false)
    {
        var today = new DateOnly(2026, 11, 20);
        var now = CareTestSupport.Now;

        var careUpdatePerm = new Quyen { MaQuyen = "CARE_UPDATE", TenQuyen = "CARE_UPDATE" };
        db.QuyenSet.Add(careUpdatePerm);

        var admin = new NhanVien
        {
            Id = 200,
            TenDangNhap = "admin",
            TenNhanVien = "Quản Trị Viên",
            VaiTro = Role.ADMIN,
            IsActive = true
        };
        admin.MatKhauHash = new PasswordHasher<NhanVien>().HashPassword(admin, "Password123@");

        var careStaff = new NhanVien
        {
            Id = 202,
            TenDangNhap = "care1",
            TenNhanVien = "KTV Spa",
            VaiTro = Role.STAFF,
            IsActive = true
        };
        careStaff.MatKhauHash = new PasswordHasher<NhanVien>().HashPassword(careStaff, "Password123@");

        var otherStaff = new NhanVien
        {
            Id = 203,
            TenDangNhap = "care2",
            TenNhanVien = "KTV Khác",
            VaiTro = Role.STAFF,
            IsActive = true
        };
        otherStaff.MatKhauHash = new PasswordHasher<NhanVien>().HashPassword(otherStaff, "Password123@");

        db.NhanVienSet.AddRange(admin, careStaff, otherStaff);

        db.NhanVienQuyenSet.Add(new NhanVienQuyen
        {
            NhanVienId = admin.Id,
            MaQuyen = "CARE_UPDATE",
            CapBoiId = admin.Id,
            CapAt = now
        });

        if (grantCarePermission)
        {
            db.NhanVienQuyenSet.AddRange(
                new NhanVienQuyen
                {
                    NhanVienId = careStaff.Id,
                    MaQuyen = "CARE_UPDATE",
                    CapBoiId = admin.Id,
                    CapAt = now
                },
                new NhanVienQuyen
                {
                    NhanVienId = otherStaff.Id,
                    MaQuyen = "CARE_UPDATE",
                    CapBoiId = admin.Id,
                    CapAt = now
                });
        }

        var shift = new CaLamViec
        {
            Id = 1,
            TenCa = "Ca Sáng",
            GioBatDau = new TimeOnly(8, 0),
            GioKetThuc = new TimeOnly(12, 0),
            SucChuaPet = 10,
            TranPhut = 240,
            IsActive = true
        };
        db.CaLamViecSet.Add(shift);

        var slot = new KhungGioDatLich
        {
            Id = 1,
            Ngay = today,
            CaLamViecId = shift.Id,
            MoNhanKhach = true,
            TongSlot = 10,
            TranPhut = 240
        };
        db.KhungGioDatLichSet.Add(slot);

        var window = new DotDangKyCa
        {
            Id = 1,
            TuNgay = today,
            DenNgay = today,
            MoAt = now.AddDays(-7),
            DongAt = now.AddDays(-1),
            TaoBoiId = admin.Id
        };
        db.DotDangKyCaSet.Add(window);

        if (assigneeHasApprovedShift)
        {
            db.DangKyCaSet.Add(new DangKyCa
            {
                Id = 1,
                Ngay = today,
                CaLamViecId = shift.Id,
                DotId = window.Id,
                NhanVienId = careStaff.Id,
                TrangThai = ShiftRegistrationState.APPROVED,
                DuyetBoiId = admin.Id,
                DuyetAt = now
            });
        }

        var dichVu = new DichVu
        {
            Id = 1,
            TenDichVu = "Tắm sấy vệ sinh",
            LoaiDichVu = "SPA",
            ThoiLuongPhut = 60,
            IsActive = true,
            YeuCauTiemChung = false
        };
        db.DichVuSet.Add(dichVu);

        var customer = new KhachHang
        {
            Id = 1,
            HoTen = "Nguyễn Văn A",
            SoDienThoai = "0912345678",
            Email = "khach@example.com"
        };
        db.KhachHangSet.Add(customer);

        var pet = new ThuCung
        {
            Id = 1,
            KhachHangId = customer.Id,
            TenThuCung = "Mochi",
            LoaiPet = PetType.CHO,
            CanNang = 7.50m
        };
        db.ThuCungSet.Add(pet);

        var booking = new DonDatLich
        {
            Id = 1,
            RequestId = Guid.NewGuid(),
            Fingerprint = "seed",
            TrackingCode = "TRK-8X2A",
            TrangThai = bookingState,
            TenNguoiDat = customer.HoTen,
            SoDienThoaiSnapshot = customer.SoDienThoai,
            EmailSnapshot = customer.Email,
            BatDauDuKien = now,
            KetThucDuKien = now.AddHours(1),
            MocCuoiCa = now.AddHours(4),
            TongTamTinh = 200000m,
            ChinhSachSnapshot = "{}",
            KhachHangId = customer.Id,
            KhungGioId = slot.Id
        };
        db.DonDatLichSet.Add(booking);

        var chiTietDon = new ChiTietDon
        {
            Id = 10,
            DonDatLichId = booking.Id,
            ThuCungId = pet.Id,
            TenPetSnapshot = pet.TenThuCung,
            CanNangKhaiBao = 4.50m,
            CanNangChot = 7.50m,
            SizeThucTe = SizeBand.M,
            SizeChot = SizeBand.M,
            TinhTrangLong = "[\"BINH_THUONG\"]",
            GhiChuSucKhoe = "Bé khỏe mạnh",
            NhanVienId = careStaff.Id,
            CheckInAt = now.AddMinutes(-15),
            CheckInBoiId = admin.Id,
            TrangThaiChamSoc = petState
        };
        db.ChiTietDonSet.Add(chiTietDon);

        db.NhatKyChamSocSet.Add(new NhatKyChamSoc
        {
            Id = 1,
            ChiTietDonId = chiTietDon.Id,
            NhanVienId = admin.Id,
            LoaiNhatKy = "CHECK_IN",
            GhiNhanAt = now.AddMinutes(-15),
            ObjectPath = "check-in/seed.png",
            GhiChu = "Ảnh tiếp nhận",
            CanNangGhiNhan = 7.50m
        });

        if (seedComboIncomplete)
        {
            var combo = new Combo
            {
                Id = 1,
                TenCombo = "Combo Tắm Cắt",
                IsActive = true
            };
            db.ComboSet.Add(combo);

            var orderCombo = new DichVuTrongDon
            {
                Id = 101,
                RequestId = Guid.NewGuid(),
                ChiTietDonId = chiTietDon.Id,
                ComboId = combo.Id,
                KhungGioId = slot.Id,
                TenSnapshot = combo.TenCombo,
                BangGiaSizeSnapshot = "{}",
                ThoiLuongSnapshot = 90,
                TrangThai = OrderServiceState.CHO_THUC_HIEN,
                SizeChot = SizeBand.M,
                GiaChot = 350000m
            };
            db.DichVuTrongDonSet.Add(orderCombo);

            db.ThanhPhanDichVuTrongDonSet.Add(new ThanhPhanDichVuTrongDon
            {
                Id = 201,
                DichVuTrongDonId = orderCombo.Id,
                DichVuId = dichVu.Id,
                TenSnapshot = dichVu.TenDichVu,
                GiaLeSizeSnapshot = "{}",
                ThoiLuongSnapshot = 60,
                TrangThai = OrderServiceState.CHO_THUC_HIEN
            });
        }
        else
        {
            db.DichVuTrongDonSet.Add(new DichVuTrongDon
            {
                Id = 100,
                RequestId = Guid.NewGuid(),
                ChiTietDonId = chiTietDon.Id,
                DichVuId = dichVu.Id,
                KhungGioId = slot.Id,
                TenSnapshot = dichVu.TenDichVu,
                BangGiaSizeSnapshot = "{\"S\":150000,\"M\":200000,\"L\":250000,\"XL\":300000}",
                ThoiLuongSnapshot = 60,
                TrangThai = OrderServiceState.CHO_THUC_HIEN,
                SizeChot = SizeBand.M,
                GiaChot = 200000m
            });
        }

        if (seedPhotoException)
        {
            db.AuditLogSet.Add(new AuditLog
            {
                Id = 501,
                ActorLoai = Role.ADMIN.ToString(),
                ActorId = admin.Id,
                HanhDong = "PHOTO_EXCEPTION_APPROVE",
                LoaiDoiTuong = "ChiTietDon",
                DoiTuongId = chiTietDon.Id,
                LyDo = "Bé hoảng sợ khi chụp ảnh",
                TraceId = "seed-trace",
                CreatedAt = now
            });
        }

        db.SaveChanges();
    }

    [Fact]
    public async Task CareActions_ReadyReplayRedactsPhotoAfterShiftEnds()
    {
        var clock = new CareTestSupport.Clock(CareTestSupport.Now);
        var storage = new CareTestSupport.Storage();
        using var factory = CareTestSupport.Create(db => SeedCareScenario(db, petState: PetCareState.IN_PROGRESS), storage, clock);
        using var client = factory.CreateClient();
        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var request = new CareAction { RequestId = Guid.NewGuid(), HanhDong = CareActionType.READY };
        using var form = BuildCareActionForm(request, ValidPngBytes);
        using var first = await client.PostAsync("/api/internal/booking-pets/10/care-actions", form);
        first.StatusCode.Should().Be(HttpStatusCode.OK);
        var committed = (await first.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>())!.Data!;
        committed.NhatKy.Single(log => log.LoaiNhatKy == "CARE_READY").AnhUrl.Should().StartWith("https://photo.test/");

        clock.UtcNow = new DateTimeOffset(2026, 11, 20, 5, 0, 0, TimeSpan.Zero);
        using var retryForm = BuildCareActionForm(request, ValidPngBytes);
        using var retry = await client.PostAsync("/api/internal/booking-pets/10/care-actions", retryForm);

        retry.StatusCode.Should().Be(HttpStatusCode.OK);
        var replay = (await retry.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>())!.Data!;
        replay.TrangThai.Should().Be("READY");
        replay.NhatKy.Should().OnlyContain(log => log.AnhUrl == null);
        storage.Reads.Should().ContainSingle();
        storage.Uploads.Should().ContainSingle();
    }

    [Fact]
    public async Task CareActions_ApprovedReservationShiftDoesNotAuthorizeOutsideActualShiftHours()
    {
        using var factory = CareTestSupport.Create(db => SeedCareScenario(db),
            clock: new CareTestSupport.Clock(new DateTimeOffset(2026, 11, 20, 5, 0, 0, TimeSpan.Zero)));
        using var client = factory.CreateClient();
        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var form = BuildCareActionForm(new CareAction { RequestId = Guid.NewGuid(), HanhDong = CareActionType.START });

        using var response = await client.PostAsync("/api/internal/booking-pets/10/care-actions", form);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CareActions_SequentialStartThenReadyWithPhoto_SucceedsAndKeepsBookingInProgress()
    {
        using var factory = CareTestSupport.Create(db => SeedCareScenario(db, petState: PetCareState.WAITING));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var startPayload = new CareAction
        {
            RequestId = Guid.NewGuid(),
            HanhDong = CareActionType.START
        };
        using var startForm = BuildCareActionForm(startPayload);
        var startResponse = await client.PostAsync("/api/internal/booking-pets/10/care-actions", startForm);

        startResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var startBody = await startResponse.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        startBody!.Success.Should().BeTrue();
        startBody.Data!.TrangThai.Should().Be("IN_PROGRESS");

        var readyPayload = new CareAction
        {
            RequestId = Guid.NewGuid(),
            HanhDong = CareActionType.READY,
            GhiChu = "Đã tắm sấy thơm tho"
        };
        using var readyForm = BuildCareActionForm(readyPayload, ValidPngBytes, "done.png");
        var readyResponse = await client.PostAsync("/api/internal/booking-pets/10/care-actions", readyForm);

        readyResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var readyBody = await readyResponse.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        readyBody!.Success.Should().BeTrue();
        readyBody.Data!.TrangThai.Should().Be("READY");
        readyBody.Data.DichVu.Should().ContainSingle(d => d.TrangThai == "HOAN_TAT");
        readyBody.Data.NhatKy.Should().Contain(nk => nk.LoaiNhatKy == "CARE_READY" && nk.AnhUrl != null && nk.AnhUrl.StartsWith("https://photo.test/"));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        var savedPet = await db.ChiTietDonSet
            .Include(c => c.DonDatLich)
            .Include(c => c.DichVuTrongDonChiTietDonItems)
            .FirstAsync(c => c.Id == 10);

        savedPet.TrangThaiChamSoc.Should().Be(PetCareState.READY);
        savedPet.ReadyAt.Should().NotBeNull();
        savedPet.DonDatLich.TrangThai.Should().Be(BookingState.IN_PROGRESS);
        savedPet.DichVuTrongDonChiTietDonItems.Should().OnlyContain(d => d.TrangThai == OrderServiceState.HOAN_TAT && d.HoanTatAt != null);
    }

    [Fact]
    public async Task CareActions_PauseAndResume_RequiresReasonOnPause_AndTransitionsProperly()
    {
        using var factory = CareTestSupport.Create(db => SeedCareScenario(db, petState: PetCareState.IN_PROGRESS));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var pauseWithoutReason = new CareAction
        {
            RequestId = Guid.NewGuid(),
            HanhDong = CareActionType.PAUSE
        };
        using var badPauseForm = BuildCareActionForm(pauseWithoutReason);
        var badPauseResponse = await client.PostAsync("/api/internal/booking-pets/10/care-actions", badPauseForm);
        badPauseResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var badPauseBody = await badPauseResponse.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        badPauseBody!.ErrorCode.Should().Be("VALIDATION_FAILED");

        var validPause = new CareAction
        {
            RequestId = Guid.NewGuid(),
            HanhDong = CareActionType.PAUSE,
            GhiChu = "Chờ khách xác nhận phụ phí gỡ rối"
        };
        using var pauseForm = BuildCareActionForm(validPause);
        var pauseResponse = await client.PostAsync("/api/internal/booking-pets/10/care-actions", pauseForm);
        pauseResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var pauseBody = await pauseResponse.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        pauseBody!.Data!.TrangThai.Should().Be("PAUSED");
        pauseBody.Data.NhatKy.Should().Contain(nk => nk.LoaiNhatKy == "CARE_PAUSE" && nk.GhiChu == "Chờ khách xác nhận phụ phí gỡ rối");

        var resumePayload = new CareAction
        {
            RequestId = Guid.NewGuid(),
            HanhDong = CareActionType.RESUME
        };
        using var resumeForm = BuildCareActionForm(resumePayload);
        var resumeResponse = await client.PostAsync("/api/internal/booking-pets/10/care-actions", resumeForm);
        resumeResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var resumeBody = await resumeResponse.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        resumeBody!.Data!.TrangThai.Should().Be("IN_PROGRESS");
    }

    [Fact]
    public async Task CareActions_PausedDirectlyToReady_Returns409InvalidTransition()
    {
        using var factory = CareTestSupport.Create(db => SeedCareScenario(db, petState: PetCareState.PAUSED));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CareAction
        {
            RequestId = Guid.NewGuid(),
            HanhDong = CareActionType.READY
        };
        using var form = BuildCareActionForm(payload, ValidPngBytes);
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-actions", form);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        body!.Success.Should().BeFalse();
        body.ErrorCode.Should().Be("INVALID_TRANSITION");
    }

    [Fact]
    public async Task CareActions_ReadyWithoutPhotoOrException_Returns409InvalidTransition()
    {
        using var factory = CareTestSupport.Create(db => SeedCareScenario(db, petState: PetCareState.IN_PROGRESS));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CareAction
        {
            RequestId = Guid.NewGuid(),
            HanhDong = CareActionType.READY
        };
        using var form = BuildCareActionForm(payload);
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-actions", form);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        body!.ErrorCode.Should().Be("INVALID_TRANSITION");
    }

    [Fact]
    public async Task CareActions_ReadyWithValidPhotoException_SucceedsWithoutPhoto()
    {
        using var factory = CareTestSupport.Create(db => SeedCareScenario(
            db,
            petState: PetCareState.IN_PROGRESS,
            seedPhotoException: true));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CareAction
        {
            RequestId = Guid.NewGuid(),
            HanhDong = CareActionType.READY,
            MaNgoaiLeAnh = 501
        };
        using var form = BuildCareActionForm(payload);
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-actions", form);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        body!.Data!.TrangThai.Should().Be("READY");
        body.Data.NhatKy.Should().Contain(nk => nk.LoaiNhatKy == "CARE_READY" && nk.AnhUrl == null && nk.GhiChu == "Bé hoảng sợ khi chụp ảnh");
    }

    [Fact]
    public async Task CareActions_ReadyWithInvalidPhotoException_Returns409InvalidTransition()
    {
        using var factory = CareTestSupport.Create(db => SeedCareScenario(db, petState: PetCareState.IN_PROGRESS));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CareAction
        {
            RequestId = Guid.NewGuid(),
            HanhDong = CareActionType.READY,
            MaNgoaiLeAnh = 999
        };
        using var form = BuildCareActionForm(payload);
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-actions", form);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        body!.ErrorCode.Should().Be("INVALID_TRANSITION");
    }

    [Fact]
    public async Task CareActions_ReadyWithIncompleteComboComponents_Returns409InvalidTransition()
    {
        using var factory = CareTestSupport.Create(db => SeedCareScenario(
            db,
            petState: PetCareState.IN_PROGRESS,
            seedComboIncomplete: true));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CareAction
        {
            RequestId = Guid.NewGuid(),
            HanhDong = CareActionType.READY
        };
        using var form = BuildCareActionForm(payload, ValidPngBytes);
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-actions", form);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        body!.ErrorCode.Should().Be("INVALID_TRANSITION");
    }

    [Fact]
    public async Task CareActions_WrongActorOrMissingShiftOrMissingPermission_Returns403Forbidden()
    {
        using var factory1 = CareTestSupport.Create(db => SeedCareScenario(db));
        using var client1 = factory1.CreateClient();
        var wrongActorToken = GenerateJwtFor(new NhanVien { Id = 203, TenDangNhap = "care2", VaiTro = Role.STAFF });
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", wrongActorToken);
        using var form1 = BuildCareActionForm(new CareAction { RequestId = Guid.NewGuid(), HanhDong = CareActionType.START });
        var res1 = await client1.PostAsync("/api/internal/booking-pets/10/care-actions", form1);
        res1.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var factory2 = CareTestSupport.Create(db => SeedCareScenario(db, assigneeHasApprovedShift: false));
        using var client2 = factory2.CreateClient();
        var staffToken = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffToken);
        using var form2 = BuildCareActionForm(new CareAction { RequestId = Guid.NewGuid(), HanhDong = CareActionType.START });
        var res2 = await client2.PostAsync("/api/internal/booking-pets/10/care-actions", form2);
        res2.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var factory3 = CareTestSupport.Create(db => SeedCareScenario(db, grantCarePermission: false));
        using var client3 = factory3.CreateClient();
        client3.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffToken);
        using var form3 = BuildCareActionForm(new CareAction { RequestId = Guid.NewGuid(), HanhDong = CareActionType.START });
        var res3 = await client3.PostAsync("/api/internal/booking-pets/10/care-actions", form3);
        res3.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CareActions_AdminOverrideActor_Succeeds()
    {
        using var factory = CareTestSupport.Create(db => SeedCareScenario(db, petState: PetCareState.WAITING));
        using var client = factory.CreateClient();

        var adminToken = GenerateJwtFor(new NhanVien { Id = 200, TenDangNhap = "admin", VaiTro = Role.ADMIN });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var payload = new CareAction
        {
            RequestId = Guid.NewGuid(),
            HanhDong = CareActionType.START,
            GhiChu = "Admin xử lý thay ca"
        };
        using var form = BuildCareActionForm(payload);
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-actions", form);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        body!.Data!.TrangThai.Should().Be("IN_PROGRESS");
    }

    [Fact]
    public async Task CareActions_MissingJwt_Returns401Unauthorized()
    {
        using var factory = CareTestSupport.Create(db => SeedCareScenario(db));
        using var client = factory.CreateClient();

        using var form = BuildCareActionForm(new CareAction { RequestId = Guid.NewGuid(), HanhDong = CareActionType.START });
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-actions", form);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CareActions_PetNotFound_Returns404NotFound()
    {
        using var factory = CareTestSupport.Create(db => SeedCareScenario(db));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var form = BuildCareActionForm(new CareAction { RequestId = Guid.NewGuid(), HanhDong = CareActionType.START });
        var response = await client.PostAsync("/api/internal/booking-pets/9999/care-actions", form);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CareActions_DuplicateRequestId_SamePayloadReturns200_DifferentPayloadReturns409()
    {
        using var factory = CareTestSupport.Create(db => SeedCareScenario(db, petState: PetCareState.WAITING));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CareAction
        {
            RequestId = Guid.NewGuid(),
            HanhDong = CareActionType.START
        };

        using var form1 = BuildCareActionForm(payload);
        var res1 = await client.PostAsync("/api/internal/booking-pets/10/care-actions", form1);
        res1.StatusCode.Should().Be(HttpStatusCode.OK);

        using var form2 = BuildCareActionForm(payload);
        var res2 = await client.PostAsync("/api/internal/booking-pets/10/care-actions", form2);
        res2.StatusCode.Should().Be(HttpStatusCode.OK);
        var body2 = await res2.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        body2!.Data!.TrangThai.Should().Be("IN_PROGRESS");

        payload.HanhDong = CareActionType.PAUSE;
        payload.GhiChu = "Đổi hành động cùng requestId";
        using var form3 = BuildCareActionForm(payload);
        var res3 = await client.PostAsync("/api/internal/booking-pets/10/care-actions", form3);
        res3.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body3 = await res3.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        body3!.ErrorCode.Should().Be("IDEMPOTENCY_CONFLICT");
    }

    [Fact]
    public async Task CareActions_UnsupportedFileSignature_Returns415UnsupportedFile()
    {
        using var factory = CareTestSupport.Create(db => SeedCareScenario(db, petState: PetCareState.IN_PROGRESS));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CareAction
        {
            RequestId = Guid.NewGuid(),
            HanhDong = CareActionType.READY
        };
        var invalidBytes = Encoding.UTF8.GetBytes("not-an-image");
        using var form = BuildCareActionForm(payload, invalidBytes, "fake.txt", "text/plain");
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-actions", form);

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<BookingPet>>();
        body!.ErrorCode.Should().Be("UNSUPPORTED_FILE");
    }
}
