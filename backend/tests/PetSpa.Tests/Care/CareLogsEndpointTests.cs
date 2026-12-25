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
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;
using Xunit;

namespace PetSpa.Tests.Care;

public class CareLogsEndpointTests
{
    private static MultipartFormDataContent BuildRawCareLogForm(
        string rawPayload,
        byte[]? photoBytes = null,
        string fileName = "log.png",
        string contentType = "image/png")
    {
        var form = new MultipartFormDataContent();
        form.Add(new StringContent(rawPayload, Encoding.UTF8, "application/json"), "payload");
        if (photoBytes is not null)
        {
            var fileContent = new ByteArrayContent(photoBytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            form.Add(fileContent, "anh", fileName);
        }
        return form;
    }

    private static int SeedPhotoException(PetSpaDbContext db, int petId = 10)
    {
        var audit = new PetSpa.Core.Entities.Identity.AuditLog
        {
            ActorId = 200,
            ActorLoai = "ADMIN",
            HanhDong = "PHOTO_EXCEPTION_APPROVE",
            LoaiDoiTuong = "ChiTietDon",
            DoiTuongId = petId,
            RequestId = Guid.NewGuid(),
            TraceId = "seed-e52",
            LyDo = "Bé khó chụp ảnh",
            CreatedAt = CareTestSupport.Now.AddMinutes(-5)
        };
        db.AuditLogSet.Add(audit);
        db.SaveChanges();
        return audit.Id;
    }

    [Fact]
    public async Task C13_EarlyProofWithPhoto_MarksOnlySelectedSessionAndKeepsPetInProgress()
    {
        using var factory = CareTestSupport.Create(db => FinalCarePostgresTests.Hotel(db));
        using var client = FinalCarePostgresTests.Client(factory, 202);
        var raw = $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":true,"maDichVuDaLam":[100],"ghiChu":"Đã tắm buổi 1"}""";
        using var form = BuildRawCareLogForm(raw, ValidPngBytes);

        using var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<CareLog>>(JsonOptions);
        body!.Data!.LoaiNhatKy.Should().Be("CARE_EARLY_PROOF");
        body.Data.AnhUrl.Should().StartWith("https://photo.test/");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        db.ChiTietDonSet.Single(x => x.Id == 10).TrangThaiChamSoc.Should().Be(PetCareState.IN_PROGRESS);
        db.DichVuTrongDonSet.Single(x => x.Id == 100).TrangThai.Should().Be(OrderServiceState.HOAN_TAT);
        db.DichVuTrongDonSet.Single(x => x.Id == 101).TrangThai.Should().Be(OrderServiceState.CHO_THUC_HIEN);
        db.DichVuTrongDonSet.Single(x => x.Id == 102).TrangThai.Should().Be(OrderServiceState.CHO_THUC_HIEN);
        var proof = await PetSpa.Api.Services.Care.EarlyReadyEvidence.LatestAsync(db, 10, CancellationToken.None);
        proof.Should().NotBeNull();
        proof!.MaNhatKy.Should().Be(body.Data.MaNhatKy);
        proof.MaDichVuConCho.Should().Equal(101, 102);
    }

    [Fact]
    public async Task C14_EarlyProofWithApprovedPhotoException_Returns201()
    {
        int exceptionId = 0;
        using var factory = CareTestSupport.Create(db =>
        {
            FinalCarePostgresTests.Hotel(db);
            exceptionId = SeedPhotoException(db, 10);
        });
        using var client = FinalCarePostgresTests.Client(factory, 202);
        var raw = $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":true,"maNgoaiLeAnh":{{exceptionId}},"maDichVuDaLam":[100]}""";
        using var form = BuildRawCareLogForm(raw);

        using var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<CareLog>>(JsonOptions);
        body!.Data!.LoaiNhatKy.Should().Be("CARE_EARLY_PROOF");
        body.Data.GhiChu.Should().NotBeNullOrWhiteSpace();
        body.Data.AnhUrl.Should().BeNull();
    }

    [Fact]
    public async Task C15_EarlyProofMissingPhotoAndException_400_AndWrongPetException_409()
    {
        int otherPetExceptionId = 0;
        using var factory = CareTestSupport.Create(db =>
        {
            FinalCarePostgresTests.Hotel(db);
            otherPetExceptionId = SeedPhotoException(db, 999);
        });
        using var client = FinalCarePostgresTests.Client(factory, 202);

        var missingRaw = $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":true,"maDichVuDaLam":[100]}""";
        using var form1 = BuildRawCareLogForm(missingRaw);
        using var res1 = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form1);
        res1.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await res1.Content.ReadFromJsonAsync<ApiResponse<CareLog>>(JsonOptions))!.ErrorCode.Should().Be("VALIDATION_FAILED");

        var wrongPetRaw = $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":true,"maNgoaiLeAnh":{{otherPetExceptionId}},"maDichVuDaLam":[100]}""";
        using var form2 = BuildRawCareLogForm(wrongPetRaw);
        using var res2 = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form2);
        res2.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await res2.Content.ReadFromJsonAsync<ApiResponse<CareLog>>(JsonOptions))!.ErrorCode.Should().Be("INVALID_TRANSITION");
    }

    [Theory]
    [InlineData(true, HttpStatusCode.Conflict)]
    [InlineData(false, HttpStatusCode.Created)]
    public async Task C16_EarlyProof_PartialComboBlocks409_UnstartedComboAndExtraAllowed201(bool partialCombo, HttpStatusCode expected)
    {
        using var factory = CareTestSupport.Create(db =>
        {
            FinalCarePostgresTests.Hotel(db);
            db.ComboSet.Add(new Combo { Id = 1, TenCombo = "Combo Spa", IsActive = true });
            db.DichVuSet.Add(new DichVu { Id = 2, TenDichVu = "Cắt tỉa", LoaiDichVu = "SPA", ThoiLuongPhut = 45, IsActive = true });
            db.DichVuTrongDonSet.Add(new DichVuTrongDon
            {
                Id = 110, RequestId = Guid.NewGuid(), ChiTietDonId = 10, ComboId = 1, KhungGioId = 2,
                TenSnapshot = "Combo Spa", ThoiLuongSnapshot = 90, GiaChot = 350000, SizeChot = SizeBand.M,
                TrangThai = OrderServiceState.CHO_THUC_HIEN
            });
            db.ThanhPhanDichVuTrongDonSet.AddRange(
                new ThanhPhanDichVuTrongDon { Id = 1, DichVuTrongDonId = 110, DichVuId = 1, TrangThai = partialCombo ? OrderServiceState.HOAN_TAT : OrderServiceState.CHO_THUC_HIEN },
                new ThanhPhanDichVuTrongDon { Id = 2, DichVuTrongDonId = 110, DichVuId = 2, TrangThai = OrderServiceState.CHO_THUC_HIEN });
            db.DichVuTrongDonSet.Add(new DichVuTrongDon
            {
                Id = 111, RequestId = Guid.NewGuid(), ChiTietDonId = 10, DichVuId = 2, KhungGioId = 2,
                TenSnapshot = "Cắt móng phát sinh", ThoiLuongSnapshot = 15, GiaChot = 50000, SizeChot = SizeBand.M,
                LaPhatSinh = true, TrangThai = OrderServiceState.CHO_THUC_HIEN
            });
            db.SaveChanges();
        });
        using var client = FinalCarePostgresTests.Client(factory, 202);
        var raw = $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":true,"maDichVuDaLam":[100]}""";
        using var form = BuildRawCareLogForm(raw, ValidPngBytes);

        using var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

        response.StatusCode.Should().Be(expected);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        db.DichVuTrongDonSet.Single(x => x.Id == 100).TrangThai
            .Should().Be(expected == HttpStatusCode.Created ? OrderServiceState.HOAN_TAT : OrderServiceState.CHO_THUC_HIEN);
    }

    [Theory]
    [InlineData("no_care_update")]
    [InlineData("no_photo_upload")]
    [InlineData("unassigned")]
    [InlineData("off_shift")]
    [InlineData("admin_override")]
    public async Task C17_C18_EarlyProofAuthorizationGuards_Return403(string scenario)
    {
        using var factory = CareTestSupport.Create(db =>
        {
            FinalCarePostgresTests.Hotel(db);
            if (scenario == "no_care_update")
                db.NhanVienQuyenSet.RemoveRange(db.NhanVienQuyenSet.Where(x => x.NhanVienId == 202 && x.MaQuyen == "CARE_UPDATE"));
            if (scenario == "no_photo_upload")
                db.NhanVienQuyenSet.RemoveRange(db.NhanVienQuyenSet.Where(x => x.NhanVienId == 202 && x.MaQuyen == "PHOTO_UPLOAD"));
            if (scenario == "off_shift")
                db.DangKyCaSet.Single(x => x.NhanVienId == 202).TrangThai = ShiftRegistrationState.REJECTED;
            db.SaveChanges();
        });
        var actorId = scenario switch { "unassigned" => 203, "admin_override" => 200, _ => 202 };
        using var client = FinalCarePostgresTests.Client(factory, actorId);
        var raw = $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":true,"maDichVuDaLam":[100]}""";
        using var form = BuildRawCareLogForm(raw, ValidPngBytes);

        using var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("reassigned")]
    [InlineData("lost_grant")]
    public async Task C19_EarlyProofReplayAfterReassignOrLostGrant_Returns403WithoutDataOrUrl(string reason)
    {
        var storage = new CareTestSupport.Storage();
        using var factory = CareTestSupport.Create(db => FinalCarePostgresTests.Hotel(db), storage);
        using var client = FinalCarePostgresTests.Client(factory, 202);
        var requestId = Guid.NewGuid();
        var raw = $$"""{"requestId":"{{requestId}}","xacNhanHoanTatSom":true,"maDichVuDaLam":[100]}""";

        using (var form1 = BuildRawCareLogForm(raw, ValidPngBytes))
            (await client.PostAsync("/api/internal/booking-pets/10/care-logs", form1)).StatusCode.Should().Be(HttpStatusCode.Created);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            if (reason == "reassigned")
                db.ChiTietDonSet.Single(x => x.Id == 10).NhanVienId = 203;
            else
                db.NhanVienQuyenSet.RemoveRange(db.NhanVienQuyenSet.Where(x => x.NhanVienId == 202 && x.MaQuyen == "CARE_UPDATE"));
            await db.SaveChangesAsync();
        }

        using var form2 = BuildRawCareLogForm(raw, ValidPngBytes);
        using var replay = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form2);
        replay.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var body = await replay.Content.ReadFromJsonAsync<ApiResponse<CareLog>>(JsonOptions);
        body!.Data.Should().BeNull();
        storage.Reads.Should().ContainSingle();
    }

    [Fact]
    public async Task C20_EarlyProofIdempotency_OrderInsensitiveReplay200_PayloadChange409()
    {
        int exceptionId = 0;
        using var factory = CareTestSupport.Create(db =>
        {
            FinalCarePostgresTests.Hotel(db);
            exceptionId = SeedPhotoException(db, 10);
            db.KhungGioDatLichSet.Single(x => x.Id == 2).Ngay = CareTestSupport.Now.Date == new DateTime(2026, 11, 20) ? new DateOnly(2026, 11, 20) : new DateOnly(2026, 11, 20);
            db.SaveChanges();
        });
        using var client = FinalCarePostgresTests.Client(factory, 202);
        var requestId = Guid.NewGuid();

        using (var f1 = BuildRawCareLogForm($$"""{"requestId":"{{requestId}}","xacNhanHoanTatSom":true,"maDichVuDaLam":[101,100]}""", ValidPngBytes))
            (await client.PostAsync("/api/internal/booking-pets/10/care-logs", f1)).StatusCode.Should().Be(HttpStatusCode.Created);

        // Same set in different order -> 200 replay
        using (var f2 = BuildRawCareLogForm($$"""{"requestId":"{{requestId}}","xacNhanHoanTatSom":true,"maDichVuDaLam":[100,101]}""", ValidPngBytes))
            (await client.PostAsync("/api/internal/booking-pets/10/care-logs", f2)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Changed flag -> 409
        using (var f3 = BuildRawCareLogForm($$"""{"requestId":"{{requestId}}","xacNhanHoanTatSom":false,"ghiChu":"Khác"}""", ValidPngBytes))
        {
            var r = await client.PostAsync("/api/internal/booking-pets/10/care-logs", f3);
            r.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await r.Content.ReadFromJsonAsync<ApiResponse<CareLog>>(JsonOptions))!.ErrorCode.Should().Be("IDEMPOTENCY_CONFLICT");
        }

        // Changed maNgoaiLeAnh -> 409
        using (var f4 = BuildRawCareLogForm($$"""{"requestId":"{{requestId}}","xacNhanHoanTatSom":true,"maNgoaiLeAnh":{{exceptionId}},"maDichVuDaLam":[100,101]}"""))
        {
            var r = await client.PostAsync("/api/internal/booking-pets/10/care-logs", f4);
            r.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await r.Content.ReadFromJsonAsync<ApiResponse<CareLog>>(JsonOptions))!.ErrorCode.Should().Be("IDEMPOTENCY_CONFLICT");
        }

        // Changed maDichVuDaLam -> 409
        using (var f5 = BuildRawCareLogForm($$"""{"requestId":"{{requestId}}","xacNhanHoanTatSom":true,"maDichVuDaLam":[100]}""", ValidPngBytes))
        {
            var r = await client.PostAsync("/api/internal/booking-pets/10/care-logs", f5);
            r.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await r.Content.ReadFromJsonAsync<ApiResponse<CareLog>>(JsonOptions))!.ErrorCode.Should().Be("IDEMPOTENCY_CONFLICT");
        }

        // Changed photo bytes -> 409
        var otherPng = ValidPngBytes.Concat(new byte[] { 0x01, 0x02 }).ToArray();
        using (var f6 = BuildRawCareLogForm($$"""{"requestId":"{{requestId}}","xacNhanHoanTatSom":true,"maDichVuDaLam":[100,101]}""", otherPng))
        {
            var r = await client.PostAsync("/api/internal/booking-pets/10/care-logs", f6);
            r.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await r.Content.ReadFromJsonAsync<ApiResponse<CareLog>>(JsonOptions))!.ErrorCode.Should().Be("IDEMPOTENCY_CONFLICT");
        }
    }

    [Fact]
    public async Task C21_NormalCareLogWithFalseFlag_DoesNotCreateEarlyProof()
    {
        using var factory = CareTestSupport.Create(db => FinalCarePostgresTests.Hotel(db));
        using var client = FinalCarePostgresTests.Client(factory, 202);
        var raw = $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":false,"ghiChu":"Log bình thường"}""";
        using var form = BuildRawCareLogForm(raw, ValidPngBytes);

        using var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<CareLog>>(JsonOptions);
        body!.Data!.LoaiNhatKy.Should().Be("CARE_LOG");
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        (await PetSpa.Api.Services.Care.EarlyReadyEvidence.LatestAsync(db, 10, CancellationToken.None)).Should().BeNull();
    }

    [Theory]
    [InlineData("unknown_id", HttpStatusCode.BadRequest)]
    [InlineData("duplicate_id", HttpStatusCode.BadRequest)]
    [InlineData("other_pet_id", HttpStatusCode.BadRequest)]
    [InlineData("missing_when_true", HttpStatusCode.BadRequest)]
    [InlineData("present_when_false", HttpStatusCode.BadRequest)]
    [InlineData("null_flag", HttpStatusCode.BadRequest)]
    [InlineData("null_exception", HttpStatusCode.BadRequest)]
    [InlineData("null_services", HttpStatusCode.BadRequest)]
    [InlineData("already_completed", HttpStatusCode.Conflict)]
    public async Task C37_EarlyProofMaDichVuDaLamValidation_400And409(string scenario, HttpStatusCode expected)
    {
        using var factory = CareTestSupport.Create(db =>
        {
            FinalCarePostgresTests.Hotel(db);
            if (scenario == "other_pet_id")
            {
                db.ChiTietDonSet.Add(new ChiTietDon
                {
                    Id = 11, DonDatLichId = 1, ThuCungId = 1, TenPetSnapshot = "Pet 2",
                    CanNangKhaiBao = 5m, CanNangChot = 5m, SizeThucTe = SizeBand.S, SizeChot = SizeBand.S,
                    NhanVienId = 202, TrangThaiChamSoc = PetCareState.IN_PROGRESS
                });
                db.DichVuTrongDonSet.Add(new DichVuTrongDon
                {
                    Id = 200, RequestId = Guid.NewGuid(), ChiTietDonId = 11, DichVuId = 1, KhungGioId = 1,
                    TenSnapshot = "Tắm pet 2", ThoiLuongSnapshot = 60, GiaChot = 200000, SizeChot = SizeBand.S,
                    TrangThai = OrderServiceState.CHO_THUC_HIEN
                });
            }
            if (scenario == "already_completed")
                db.DichVuTrongDonSet.Single(x => x.Id == 100).TrangThai = OrderServiceState.HOAN_TAT;
            db.SaveChanges();
        });
        using var client = FinalCarePostgresTests.Client(factory, 202);
        var raw = scenario switch
        {
            "unknown_id" => $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":true,"maDichVuDaLam":[9999]}""",
            "duplicate_id" => $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":true,"maDichVuDaLam":[100,100]}""",
            "other_pet_id" => $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":true,"maDichVuDaLam":[200]}""",
            "missing_when_true" => $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":true}""",
            "present_when_false" => $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":false,"ghiChu":"Log","maDichVuDaLam":[100]}""",
            "null_flag" => $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":null,"ghiChu":"Log"}""",
            "null_exception" => $$"""{"requestId":"{{Guid.NewGuid()}}","maNgoaiLeAnh":null,"ghiChu":"Log"}""",
            "null_services" => $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":true,"maDichVuDaLam":null}""",
            "already_completed" => $$"""{"requestId":"{{Guid.NewGuid()}}","xacNhanHoanTatSom":true,"maDichVuDaLam":[100]}""",
            _ => throw new ArgumentOutOfRangeException(nameof(scenario))
        };
        using var form = BuildRawCareLogForm(raw, ValidPngBytes);

        using var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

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

    private static MultipartFormDataContent BuildCareLogForm(
        CareLogCreate payload,
        byte[]? photoBytes = null,
        string fileName = "log.png",
        string contentType = "image/png")
    {
        var form = new MultipartFormDataContent();
        form.Add(new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json"), "payload");

        if (photoBytes is not null)
        {
            var fileContent = new ByteArrayContent(photoBytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            form.Add(fileContent, "anh", fileName);
        }

        return form;
    }

    private static void SeedCareLogScenario(
        PetSpaDbContext db,
        PetCareState petState = PetCareState.IN_PROGRESS,
        bool grantPhotoPermission = true,
        bool assigneeHasApprovedShift = true)
    {
        var today = new DateOnly(2026, 11, 20);
        var now = CareTestSupport.Now;

        var photoPerm = new Quyen { MaQuyen = "PHOTO_UPLOAD", TenQuyen = "PHOTO_UPLOAD" };
        db.QuyenSet.Add(photoPerm);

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
            MaQuyen = "PHOTO_UPLOAD",
            CapBoiId = admin.Id,
            CapAt = now
        });

        if (grantPhotoPermission)
        {
            db.NhanVienQuyenSet.AddRange(
                new NhanVienQuyen
                {
                    NhanVienId = careStaff.Id,
                    MaQuyen = "PHOTO_UPLOAD",
                    CapBoiId = admin.Id,
                    CapAt = now
                },
                new NhanVienQuyen
                {
                    NhanVienId = otherStaff.Id,
                    MaQuyen = "PHOTO_UPLOAD",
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
            TrangThai = BookingState.IN_PROGRESS,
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
            NhanVienId = careStaff.Id,
            TrangThaiChamSoc = petState
        };
        db.ChiTietDonSet.Add(chiTietDon);

        db.DichVuTrongDonSet.Add(new DichVuTrongDon
        {
            Id = 100,
            RequestId = Guid.NewGuid(),
            ChiTietDonId = chiTietDon.Id,
            DichVuId = dichVu.Id,
            KhungGioId = slot.Id,
            TenSnapshot = dichVu.TenDichVu,
            BangGiaSizeSnapshot = "{}",
            ThoiLuongSnapshot = 60,
            TrangThai = OrderServiceState.CHO_THUC_HIEN,
            SizeChot = SizeBand.M,
            GiaChot = 200000m
        });

        db.SaveChanges();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CareLogs_ReplayIsForbiddenAfterReassignAndRedactsPhotoAfterShiftRevocation(bool revokeAssignment)
    {
        var storage = new CareTestSupport.Storage();
        using var factory = CareTestSupport.Create(db => SeedCareLogScenario(db), storage);
        using var client = factory.CreateClient();
        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var request = new CareLogCreate { RequestId = Guid.NewGuid(), GhiChu = "Theo dõi sau khi tắm" };
        using var form = BuildCareLogForm(request, ValidPngBytes);
        using var first = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);
        first.StatusCode.Should().Be(HttpStatusCode.Created);
        var committed = (await first.Content.ReadFromJsonAsync<ApiResponse<CareLog>>())!.Data!;
        committed.AnhUrl.Should().StartWith("https://photo.test/");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        if (revokeAssignment)
            (await db.ChiTietDonSet.SingleAsync()).NhanVienId = null;
        else
            (await db.DangKyCaSet.SingleAsync(shift => shift.NhanVienId == 202)).TrangThai = ShiftRegistrationState.REJECTED;
        await db.SaveChangesAsync();

        using var retryForm = BuildCareLogForm(request, ValidPngBytes);
        using var retry = await client.PostAsync("/api/internal/booking-pets/10/care-logs", retryForm);

        storage.Reads.Should().ContainSingle();
        storage.Uploads.Should().ContainSingle();
        var body = await retry.Content.ReadFromJsonAsync<ApiResponse<CareLog>>();
        if (revokeAssignment)
        {
            // FR-004: losing the assignment blocks the whole snapshot, not only the signed photo.
            retry.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            body!.Data.Should().BeNull();
            return;
        }

        retry.StatusCode.Should().Be(HttpStatusCode.OK);
        var replay = body!.Data!;
        replay.MaNhatKy.Should().Be(committed.MaNhatKy);
        replay.GhiChu.Should().Be(committed.GhiChu);
        replay.AnhUrl.Should().BeNull();
    }

    [Fact]
    public async Task CareLogs_ShiftRevokedDuringUploadRejectsLogAndDeletesOrphan()
    {
        var storage = new CareTestSupport.Storage();
        using var factory = CareTestSupport.Create(db => SeedCareLogScenario(db), storage);
        using var client = factory.CreateClient();
        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        storage.BeforeUpload = async ct =>
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var shift = await db.DangKyCaSet.SingleAsync(shift => shift.NhanVienId == 202, ct);
            shift.TrangThai = ShiftRegistrationState.REJECTED;
            await db.SaveChangesAsync(ct);
        };
        using var form = BuildCareLogForm(new CareLogCreate { RequestId = Guid.NewGuid() }, ValidPngBytes);

        using var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var saved = factory.Services.CreateScope();
        var savedDb = saved.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        (await savedDb.NhatKyChamSocSet.CountAsync()).Should().Be(0);
        (await savedDb.AuditLogSet.CountAsync()).Should().Be(0);
        storage.Deletes.Should().ContainSingle().Which.Should().Be(storage.Uploads.Single());
    }

    [Fact]
    public async Task CareLogs_WithPhotoNoteAndWeight_Returns201_AndDoesNotOverwriteFinalWeight()
    {
        using var factory = CareTestSupport.Create(db => SeedCareLogScenario(db));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CareLogCreate
        {
            RequestId = Guid.NewGuid(),
            GhiChu = "Bé vừa tắm xong, đang sấy khô",
            CanNangTheoDoi = 7.80m
        };
        using var form = BuildCareLogForm(payload, ValidPngBytes, "drying.png");
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<CareLog>>();
        body!.Success.Should().BeTrue();
        body.Data.Should().NotBeNull();
        body.Data!.MaNhatKy.Should().BeGreaterThan(0);
        body.Data.LoaiNhatKy.Should().Be("CARE_LOG");
        body.Data.GhiChu.Should().Be("Bé vừa tắm xong, đang sấy khô");
        body.Data.AnhUrl.Should().StartWith("https://photo.test/");
        body.Data.CanNangTheoDoi.Should().Be(7.80m);
        body.Data.TenTacGia.Should().Be("KTV Spa");

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        var savedLog = await db.NhatKyChamSocSet.FirstOrDefaultAsync(nk => nk.Id == body.Data.MaNhatKy);
        savedLog.Should().NotBeNull();
        savedLog!.NhanVienId.Should().Be(202);
        savedLog.CanNangGhiNhan.Should().Be(7.80m);

        var savedChiTiet = await db.ChiTietDonSet.Include(c => c.ThuCung).FirstAsync(c => c.Id == 10);
        savedChiTiet.CanNangChot.Should().Be(7.50m);
        savedChiTiet.ThuCung.CanNang.Should().Be(7.50m);
    }

    [Fact]
    public async Task CareLogs_NoteOnlyWithoutPhoto_Returns201Created()
    {
        using var factory = CareTestSupport.Create(db => SeedCareLogScenario(db));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CareLogCreate
        {
            RequestId = Guid.NewGuid(),
            GhiChu = "Bé ăn uống bình thường"
        };
        using var form = BuildCareLogForm(payload);
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<CareLog>>();
        body!.Data!.AnhUrl.Should().BeNull();
        body.Data.GhiChu.Should().Be("Bé ăn uống bình thường");
    }

    [Fact]
    public async Task CareLogs_PhotoOnlyWithoutNote_Returns201Created()
    {
        using var factory = CareTestSupport.Create(db => SeedCareLogScenario(db));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CareLogCreate
        {
            RequestId = Guid.NewGuid()
        };
        using var form = BuildCareLogForm(payload, ValidPngBytes);
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<CareLog>>();
        body!.Data!.AnhUrl.Should().StartWith("https://photo.test/");
        body.Data.GhiChu.Should().BeNull();
    }

    [Fact]
    public async Task CareLogs_WithoutNoteAndWithoutPhoto_Returns400ValidationFailed()
    {
        using var factory = CareTestSupport.Create(db => SeedCareLogScenario(db));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CareLogCreate
        {
            RequestId = Guid.NewGuid()
        };
        using var form = BuildCareLogForm(payload);
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<CareLog>>();
        body!.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Theory]
    [InlineData(PetCareState.NOT_ARRIVED)]
    [InlineData(PetCareState.DONE)]
    [InlineData(PetCareState.CANCELLED)]
    public async Task CareLogs_InvalidPetState_Returns409InvalidTransition(PetCareState invalidState)
    {
        using var factory = CareTestSupport.Create(db => SeedCareLogScenario(db, petState: invalidState));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CareLogCreate
        {
            RequestId = Guid.NewGuid(),
            GhiChu = "Cập nhật nhật ký"
        };
        using var form = BuildCareLogForm(payload);
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<CareLog>>();
        body!.ErrorCode.Should().Be("INVALID_TRANSITION");
    }

    [Fact]
    public async Task CareLogs_WrongActorOrWithoutPermission_Returns403Forbidden()
    {
        using var factory1 = CareTestSupport.Create(db => SeedCareLogScenario(db));
        using var client1 = factory1.CreateClient();
        var wrongActorToken = GenerateJwtFor(new NhanVien { Id = 203, TenDangNhap = "care2", VaiTro = Role.STAFF });
        client1.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", wrongActorToken);
        using var form1 = BuildCareLogForm(new CareLogCreate { RequestId = Guid.NewGuid(), GhiChu = "Log" });
        var res1 = await client1.PostAsync("/api/internal/booking-pets/10/care-logs", form1);
        res1.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        using var factory2 = CareTestSupport.Create(db => SeedCareLogScenario(db, grantPhotoPermission: false));
        using var client2 = factory2.CreateClient();
        var staffToken = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffToken);
        using var form2 = BuildCareLogForm(new CareLogCreate { RequestId = Guid.NewGuid(), GhiChu = "Log" });
        var res2 = await client2.PostAsync("/api/internal/booking-pets/10/care-logs", form2);
        res2.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task CareLogs_AdminOverrideActor_Succeeds()
    {
        using var factory = CareTestSupport.Create(db => SeedCareLogScenario(db));
        using var client = factory.CreateClient();

        var adminToken = GenerateJwtFor(new NhanVien { Id = 200, TenDangNhap = "admin", VaiTro = Role.ADMIN });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

        var payload = new CareLogCreate
        {
            RequestId = Guid.NewGuid(),
            GhiChu = "Admin bổ sung ảnh nhật ký"
        };
        using var form = BuildCareLogForm(payload, ValidPngBytes);
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<CareLog>>();
        body!.Data!.TenTacGia.Should().Be("Quản Trị Viên");
    }

    [Fact]
    public async Task CareLogs_DuplicateRequestId_SamePayloadReturns200_DifferentPayloadReturns409()
    {
        using var factory = CareTestSupport.Create(db => SeedCareLogScenario(db));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var payload = new CareLogCreate
        {
            RequestId = Guid.NewGuid(),
            GhiChu = "Đang chải lông"
        };

        using var form1 = BuildCareLogForm(payload, ValidPngBytes);
        var res1 = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form1);
        res1.StatusCode.Should().Be(HttpStatusCode.Created);
        var body1 = await res1.Content.ReadFromJsonAsync<ApiResponse<CareLog>>();

        using var form2 = BuildCareLogForm(payload, ValidPngBytes);
        var res2 = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form2);
        res2.StatusCode.Should().Be(HttpStatusCode.OK);
        var body2 = await res2.Content.ReadFromJsonAsync<ApiResponse<CareLog>>();
        body2!.Data!.MaNhatKy.Should().Be(body1!.Data!.MaNhatKy);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
        (await db.NhatKyChamSocSet.CountAsync(nk => nk.ChiTietDonId == 10)).Should().Be(1);

        payload.GhiChu = "Nội dung khác cùng requestId";
        using var form3 = BuildCareLogForm(payload, ValidPngBytes);
        var res3 = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form3);
        res3.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var body3 = await res3.Content.ReadFromJsonAsync<ApiResponse<CareLog>>();
        body3!.ErrorCode.Should().Be("IDEMPOTENCY_CONFLICT");
    }

    [Fact]
    public async Task CareLogs_MissingJwt_Returns401Unauthorized()
    {
        using var factory = CareTestSupport.Create(db => SeedCareLogScenario(db));
        using var client = factory.CreateClient();

        using var form = BuildCareLogForm(new CareLogCreate { RequestId = Guid.NewGuid(), GhiChu = "Test" });
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CareLogs_PetNotFound_Returns404NotFound()
    {
        using var factory = CareTestSupport.Create(db => SeedCareLogScenario(db));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var form = BuildCareLogForm(new CareLogCreate { RequestId = Guid.NewGuid(), GhiChu = "Test" });
        var response = await client.PostAsync("/api/internal/booking-pets/9999/care-logs", form);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CareLogs_UnsupportedFileSignature_Returns415UnsupportedFile()
    {
        using var factory = CareTestSupport.Create(db => SeedCareLogScenario(db));
        using var client = factory.CreateClient();

        var token = GenerateJwtFor(new NhanVien { Id = 202, TenDangNhap = "care1", VaiTro = Role.STAFF });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var invalidBytes = Encoding.UTF8.GetBytes("not-an-image");
        using var form = BuildCareLogForm(new CareLogCreate { RequestId = Guid.NewGuid() }, invalidBytes, "fake.txt", "text/plain");
        var response = await client.PostAsync("/api/internal/booking-pets/10/care-logs", form);

        response.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<CareLog>>();
        body!.ErrorCode.Should().Be("UNSUPPORTED_FILE");
    }
}
