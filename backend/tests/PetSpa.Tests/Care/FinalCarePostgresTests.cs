using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PetSpa.Api.Services.Identity;
using PetSpa.Api.Services.Storage;
using PetSpa.Core.Common;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Care;
using PetSpa.Core.DTOs.Care;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Care;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;

namespace PetSpa.Tests.Care;

public class FinalCarePostgresTests
{
    internal const string PetUrl = "/api/internal/booking-pets/10/";

    internal static HttpClient Client(WebApplicationFactory<Program> host, int actorId = 202)
    {
        using var scope = host.Services.CreateScope();
        var actor = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>().NhanVienSet.Single(x => x.Id == actorId);
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(actor).Token);
        return client;
    }

    internal static void Hotel(PetSpaDbContext db, int days = 2, bool multiple = true)
    {
        CareActionsEndpointTests.SeedCareScenario(db, PetCareState.IN_PROGRESS);
        var pet = db.ChiTietDonSet.Single();
        pet.LoaiPhong = new LoaiPhong { Id = 5, TenPhong = "Hotel", GiaMoiDem = 300000, SoLuongPhong = 3, IsActive = true };
        db.LoaiPhongSet.Add(pet.LoaiPhong);
        pet.GiaPhongChot = 300000;
        pet.SoDemChot = 2;
        var booking = db.DonDatLichSet.Single();
        booking.KetThucDuKien = CareTestSupport.Now.AddDays(days).AddHours(2);
        booking.TongTamTinh = multiple ? 1200000 : 800000;
        var first = db.KhungGioDatLichSet.Single();
        first.SlotDaDat = 1;
        first.PhutDaGiu = 60;
        if (multiple)
        {
            for (var i = 1; i <= 2; i++)
            {
                db.KhungGioDatLichSet.Add(new KhungGioDatLich
                {
                    Id = i + 1, Ngay = first.Ngay.AddDays(i), CaLamViecId = first.CaLamViecId,
                    MoNhanKhach = true, TongSlot = 10, TranPhut = 240, SlotDaDat = 1, PhutDaGiu = 60
                });
                db.DichVuTrongDonSet.Add(new DichVuTrongDon
                {
                    Id = 100 + i, RequestId = Guid.NewGuid(), ChiTietDonId = pet.Id, DichVuId = 1,
                    KhungGioId = i + 1, TenSnapshot = $"Tắm buổi {i + 1}", ThoiLuongSnapshot = 60,
                    GiaChot = 200000, SizeChot = SizeBand.M, TrangThai = OrderServiceState.CHO_THUC_HIEN
                });
            }
        }
        foreach (var permission in new[] { "PHOTO_UPLOAD", "PHOTO_EXCEPTION_APPROVE", "CHECKIN_PERFORM", "BOOKING_APPROVE", "PET_CANCEL_LINE" })
        {
            db.QuyenSet.Add(new Quyen { MaQuyen = permission, TenQuyen = permission });
            foreach (var id in permission == "PHOTO_UPLOAD" ? new[] { 202, 203, 200 } : new[] { 200 })
                db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = id, MaQuyen = permission, CapBoiId = 200, CapAt = CareTestSupport.Now });
        }
        db.SaveChanges();
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static async Task<int?> LatestAsync(PostgresTestDatabase database)
    {
        await using var read = database.CreateContext();
        return (await EarlyReadyEvidence.LatestAsync(read, 10, CancellationToken.None))?.MaNhatKy;
    }

    [Fact]
    public async Task C02_SameTimestampUsesAuditOrderWithinBooking()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        await SeedAsync(database);
        await using var db = database.CreateContext();
        db.AuditLogSet.Add(Audit("CARE_REASSIGN"));
        await db.SaveChangesAsync();
        var id = await RecordAsync(db);
        (await LatestAsync(database)).Should().Be(id);
        db.AuditLogSet.Add(Audit("EXTRA_SERVICE_ACTION"));
        await db.SaveChangesAsync();
        (await db.AuditLogSet.Select(x => x.CreatedAt).Distinct().CountAsync()).Should().Be(1);
        (await LatestAsync(database)).Should().BeNull();
    }

    [Fact]
    public async Task C03_AssigningBackDoesNotRestoreProof()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        await SeedAsync(database);
        await using var db = database.CreateContext();
        await RecordAsync(db);
        var pet = await db.ChiTietDonSet.SingleAsync();
        foreach (var employee in new[] { 203, 202 })
        {
            pet.NhanVienId = employee;
            db.AuditLogSet.Add(Audit("CARE_REASSIGN"));
            await db.SaveChangesAsync();
            (await LatestAsync(database)).Should().BeNull();
        }
    }

    [Theory]
    [InlineData("EXTRA_SERVICE_CREATE", 100)]
    [InlineData("EXTRA_SERVICE_ACTION", 10)]
    [InlineData("COMBO_COMPONENT_COMPLETE", 10)]
    public async Task C04_ServiceMutationInvalidatesBothProofs(string operation, int target)
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        await SeedAsync(database);
        await using var db = database.CreateContext();
        await RecordAsync(db);
        var latest = await RecordAsync(db);
        db.AuditLogSet.Add(Audit(operation, 999));
        await db.SaveChangesAsync();
        (await LatestAsync(database)).Should().Be(latest);
        db.AuditLogSet.Add(Audit(operation, target));
        await db.SaveChangesAsync();
        (await LatestAsync(database)).Should().BeNull();
    }

    [Fact]
    public async Task C05_OnlyLatestProofCanBeUsedEvenWhenItsLinkIsLost()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        await SeedAsync(database);
        await using var db = database.CreateContext();
        await RecordAsync(db);
        var latest = await RecordAsync(db);
        (await LatestAsync(database)).Should().Be(latest);
        var audit = await db.AuditLogSet.OrderByDescending(x => x.Id).FirstAsync();
        audit.Sau = null;
        await db.SaveChangesAsync();
        (await LatestAsync(database)).Should().BeNull();
    }


    private static async Task SeedAsync(PostgresTestDatabase database)
    {
        await using var db = database.CreateContext();
        CareActionsEndpointTests.SeedCareScenario(db, PetCareState.IN_PROGRESS);
        // The shared fixture inserts an explicit ID for its check-in log.
        await db.Database.ExecuteSqlRawAsync("SELECT setval(pg_get_serial_sequence('nhat_ky_cham_soc','id'), 1)");
    }

    private static AuditLog Audit(string action, int target = 10) => new()
    {
        ActorId = 202, ActorLoai = "STAFF", HanhDong = action,
        LoaiDoiTuong = action == "EXTRA_SERVICE_CREATE" ? "DichVuTrongDon" : "ChiTietDon",
        DoiTuongId = target, RequestId = Guid.NewGuid(), TraceId = "care-proof", CreatedAt = CareTestSupport.Now
    };

    private static async Task<int> RecordAsync(PetSpaDbContext db, int? exceptionId = null)
    {
        var log = new NhatKyChamSoc
        {
            ChiTietDonId = 10, NhanVienId = 202, LoaiNhatKy = "CARE_EARLY_PROOF",
            GhiNhanAt = CareTestSupport.Now, GhiChu = "Xác nhận", ObjectPath = exceptionId is null ? "photo.png" : null
        };
        db.NhatKyChamSocSet.Add(log);
        await db.SaveChangesAsync();
        var audit = Audit("CARE_LOG_CREATE");
        audit.Sau = JsonSerializer.Serialize(new { maNhatKy = log.Id, maNhanVienPhuTrach = 202,
            maNgoaiLeAnh = exceptionId, maDichVuConCho = new[] { 100 } }, Json);
        audit.KetQua = JsonSerializer.Serialize(new CareLog { MaNhatKy = log.Id, LoaiNhatKy = log.LoaiNhatKy }, Json);
        db.AuditLogSet.Add(audit);
        await db.SaveChangesAsync();
        return log.Id;
    }

    [Fact]
    public async Task C01_ProofAndExceptionRoundTripInFreshContext()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        await SeedAsync(database);
        await using var db = database.CreateContext();
        var exception = Audit("PHOTO_EXCEPTION_APPROVE");
        exception.ActorId = 200;
        exception.ActorLoai = "ADMIN";
        db.AuditLogSet.Add(exception);
        await db.SaveChangesAsync();
        var id = await RecordAsync(db, exception.Id);

        await using var read = database.CreateContext();
        var log = await read.NhatKyChamSocSet.SingleAsync(x => x.Id == id);
        log.LoaiNhatKy.Should().Be("CARE_EARLY_PROOF");
        log.NhanVienId.Should().Be(202);
        log.ChiTietDonId.Should().Be(10);
        var audit = await read.AuditLogSet.SingleAsync(x => x.HanhDong == "CARE_LOG_CREATE");
        audit.ActorId.Should().Be(log.NhanVienId);
        audit.DoiTuongId.Should().Be(log.ChiTietDonId);
        JsonSerializer.Deserialize<CareLog>(audit.KetQua!, Json)!.MaNhatKy.Should().Be(id);
        using var data = JsonDocument.Parse(audit.Sau!);
        data.RootElement.GetProperty("maNhatKy").GetInt32().Should().Be(id);
        data.RootElement.GetProperty("maNgoaiLeAnh").GetInt32().Should().Be(exception.Id);
        var approval = await read.AuditLogSet.SingleAsync(x => x.Id == exception.Id);
        approval.DoiTuongId.Should().Be(10);
        approval.ActorLoai.Should().Be("ADMIN");
    }

    private static readonly byte[] ValidPngBytes =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52
    ];

    private static async Task<(PostgresTestDatabase Database, WebApplicationFactory<Program> Host, CareTestSupport.Storage Storage)> CreatePgHostAsync(
        Action<PetSpaDbContext>? configure = null, CareTestSupport.Storage? storage = null)
    {
        var database = await PostgresTestDatabase.CreateAsync();
        await using (var db = database.CreateContext())
        {
            Hotel(db);
            // Give staff 203 an approved shift on today so E16 reassign works
            var today = new DateOnly(2026, 11, 20);
            db.DangKyCaSet.Add(new DangKyCa
            {
                Id = 2, Ngay = today, CaLamViecId = 1, DotId = 1, NhanVienId = 203,
                TrangThai = ShiftRegistrationState.APPROVED, DuyetBoiId = 200, DuyetAt = CareTestSupport.Now
            });
            configure?.Invoke(db);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("SELECT setval(pg_get_serial_sequence('nhat_ky_cham_soc','id'), COALESCE((SELECT MAX(id) FROM nhat_ky_cham_soc), 1))");
            await db.Database.ExecuteSqlRawAsync("SELECT setval(pg_get_serial_sequence('audit_log','id'), COALESCE((SELECT MAX(id) FROM audit_log), 1))");
            await db.Database.ExecuteSqlRawAsync("SELECT setval(pg_get_serial_sequence('dich_vu_trong_don','id'), COALESCE((SELECT MAX(id) FROM dich_vu_trong_don), 1))");
            await db.Database.ExecuteSqlRawAsync("SELECT setval(pg_get_serial_sequence('khung_gio_dat_lich','id'), COALESCE((SELECT MAX(id) FROM khung_gio_dat_lich), 1))");
        }

        storage ??= new CareTestSupport.Storage();
        var clock = new CareTestSupport.Clock(CareTestSupport.Now);
        var host = new PostgresWebApplicationFactory(database.ConnectionString)
            .WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<IFileStorageService>(storage));
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
            }));
        return (database, host, storage);
    }

    private static MultipartFormDataContent BuildEarlyProofForm(Guid requestId, int[] doneIds)
    {
        var form = new MultipartFormDataContent();
        var raw = $$"""{"requestId":"{{requestId}}","xacNhanHoanTatSom":true,"maDichVuDaLam":{{JsonSerializer.Serialize(doneIds)}}}""";
        form.Add(new StringContent(raw, Encoding.UTF8, "application/json"), "payload");
        var file = new ByteArrayContent(ValidPngBytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "anh", "proof.png");
        return form;
    }

    private static async Task<int> PostEarlyProofAsync(HttpClient ktvClient, int[] doneIds)
    {
        using var form = BuildEarlyProofForm(Guid.NewGuid(), doneIds);
        using var res = await ktvClient.PostAsync(PetUrl + "care-logs", form);
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await res.Content.ReadFromJsonAsync<ApiResponse<CareLog>>())!.Data!.MaNhatKy;
    }

    [Fact]
    public async Task C06_ReassignAndEarlyProofBothOrders_BlocksOldKtvAndInvalidatesOldProof()
    {
        // Order 1: E16 reassign 202 -> 203 first, then old KTV 202 calls E18 -> 403
        {
            var (database, host, _) = await CreatePgHostAsync();
            await using var _db = database;
            await using var _h = host;
            using var admin = Client(host, 200);
            using var oldKtv = Client(host, 202);

            (await admin.PutAsJsonAsync(PetUrl + "assignment",
                new { requestId = Guid.NewGuid(), maNhanVien = 203, lyDo = "Đổi KTV" }))
                .StatusCode.Should().Be(HttpStatusCode.OK);

            using var form = BuildEarlyProofForm(Guid.NewGuid(), [100]);
            (await oldKtv.PostAsync(PetUrl + "care-logs", form)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        }

        // Order 2: E18 proof by 202 first, then E16 reassign 202 -> 203 -> proof invalidated
        {
            var (database, host, _) = await CreatePgHostAsync();
            await using var _db = database;
            await using var _h = host;
            using var admin = Client(host, 200);
            using var ktv = Client(host, 202);

            var logId = await PostEarlyProofAsync(ktv, [100]);
            (await admin.PutAsJsonAsync(PetUrl + "assignment",
                new { requestId = Guid.NewGuid(), maNhanVien = 203, lyDo = "Đổi KTV" }))
                .StatusCode.Should().Be(HttpStatusCode.OK);

            await using var read = database.CreateContext();
            (await EarlyReadyEvidence.LatestAsync(read, 10, CancellationToken.None)).Should().BeNull();
            (await admin.PostAsJsonAsync(PetUrl + "early-ready",
                new { requestId = Guid.NewGuid(), lyDo = "Đón sớm", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } }))
                .StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
    }

    [Fact]
    public async Task C07_ReassignAndEarlyReadyBothOrders_ReassignFirst409_EarlyReadyFirstKeepsReady()
    {
        // Order 1: E16 reassign first -> early-ready returns 409
        {
            var (database, host, _) = await CreatePgHostAsync();
            await using var _db = database;
            await using var _h = host;
            using var admin = Client(host, 200);
            using var ktv = Client(host, 202);

            var logId = await PostEarlyProofAsync(ktv, [100]);
            (await admin.PutAsJsonAsync(PetUrl + "assignment",
                new { requestId = Guid.NewGuid(), maNhanVien = 203, lyDo = "Đổi KTV" }))
                .StatusCode.Should().Be(HttpStatusCode.OK);

            (await admin.PostAsJsonAsync(PetUrl + "early-ready",
                new { requestId = Guid.NewGuid(), lyDo = "Đón sớm", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } }))
                .StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        // Order 2: early-ready first -> pet stays READY, E16 follows READY guard without reverting READY
        {
            var (database, host, _) = await CreatePgHostAsync();
            await using var _db = database;
            await using var _h = host;
            using var admin = Client(host, 200);
            using var ktv = Client(host, 202);

            var logId = await PostEarlyProofAsync(ktv, [100]);
            (await admin.PostAsJsonAsync(PetUrl + "early-ready",
                new { requestId = Guid.NewGuid(), lyDo = "Đón sớm", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } }))
                .StatusCode.Should().Be(HttpStatusCode.OK);

            var reassignRes = await admin.PutAsJsonAsync(PetUrl + "assignment",
                new { requestId = Guid.NewGuid(), maNhanVien = 203, lyDo = "Đổi KTV sau READY" });
            reassignRes.StatusCode.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Conflict);

            await using var read = database.CreateContext();
            read.ChiTietDonSet.Single(x => x.Id == 10).TrangThaiChamSoc.Should().Be(PetCareState.READY);
        }
    }

    [Fact]
    public async Task C08_ConcurrentEarlyReadyDifferentRequestIds_One200One409SingleAudit()
    {
        var (database, host, _) = await CreatePgHostAsync();
        await using var _db = database;
        await using var _h = host;
        using var ktv = Client(host, 202);
        using var desk1 = Client(host, 200);
        using var desk2 = Client(host, 200);

        var logId = await PostEarlyProofAsync(ktv, [100]);

        var t1 = desk1.PostAsJsonAsync(PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Đón sớm 1", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } });
        var t2 = desk2.PostAsJsonAsync(PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Đón sớm 2", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } });
        var responses = await Task.WhenAll(t1, t2);

        responses.Select(r => r.StatusCode).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.Conflict]);

        await using var read = database.CreateContext();
        read.ChiTietDonSet.Single(x => x.Id == 10).TrangThaiChamSoc.Should().Be(PetCareState.READY);
        read.AuditLogSet.Count(x => x.HanhDong == "CARE_EARLY_READY").Should().Be(1);
        read.KhungGioDatLichSet.Single(x => x.Id == 2).SlotDaDat.Should().Be(0);
        read.KhungGioDatLichSet.Single(x => x.Id == 3).SlotDaDat.Should().Be(0);
    }

    [Fact]
    public async Task C09_UploadSucceedsThenDbFails_CleansUpOrphanPhotoAndRetryDoesNotDuplicate()
    {
        var (database, host, storage) = await CreatePgHostAsync();
        await using var _db = database;
        await using var _h = host;
        using var ktv = Client(host, 202);

        // Inject DB failure on audit_log insert so transaction rolls back after upload
        await using (var setup = database.CreateContext())
        {
            await setup.Database.ExecuteSqlRawAsync("""
                CREATE OR REPLACE FUNCTION fail_early_proof_once() RETURNS trigger AS $$
                BEGIN
                    IF NEW.hanh_dong = 'CARE_LOG_CREATE' THEN
                        RAISE EXCEPTION 'injected_db_failure';
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;
                CREATE TRIGGER trg_fail_early_proof BEFORE INSERT ON audit_log
                FOR EACH ROW EXECUTE FUNCTION fail_early_proof_once();
                """);
        }

        var requestId = Guid.NewGuid();
        using (var form1 = BuildEarlyProofForm(requestId, [100]))
        {
            using var res1 = await ktv.PostAsync(PetUrl + "care-logs", form1);
            res1.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        }

        storage.Uploads.Should().ContainSingle();
        storage.Deletes.Should().ContainSingle().Which.Should().Be(storage.Uploads.Single());

        await using (var verify = database.CreateContext())
        {
            verify.NhatKyChamSocSet.Count(x => x.LoaiNhatKy == EarlyReadyEvidence.LogType).Should().Be(0);
            verify.AuditLogSet.Count(x => x.HanhDong == "CARE_LOG_CREATE").Should().Be(0);
            verify.DichVuTrongDonSet.Single(x => x.Id == 100).TrangThai.Should().Be(OrderServiceState.CHO_THUC_HIEN);

            // Drop trigger so retry succeeds
            await verify.Database.ExecuteSqlRawAsync("DROP TRIGGER trg_fail_early_proof ON audit_log; DROP FUNCTION fail_early_proof_once();");
        }

        using (var form2 = BuildEarlyProofForm(requestId, [100]))
        {
            using var res2 = await ktv.PostAsync(PetUrl + "care-logs", form2);
            res2.StatusCode.Should().Be(HttpStatusCode.Created);
        }

        await using (var after = database.CreateContext())
        {
            after.NhatKyChamSocSet.Count(x => x.LoaiNhatKy == EarlyReadyEvidence.LogType).Should().Be(1);
            after.AuditLogSet.Count(x => x.HanhDong == "CARE_LOG_CREATE").Should().Be(1);
            after.DichVuTrongDonSet.Single(x => x.Id == 100).TrangThai.Should().Be(OrderServiceState.HOAN_TAT);
        }
    }

    [Fact]
    public async Task C39_DropTwoLinesInSameSlot_ReleasesOneSlotAndBothMinutes_AndKeepsSlotWhenAnotherActiveLineRemains()
    {
        var (database, host, _) = await CreatePgHostAsync(db =>
        {
            // Slot 1 has 100 (completed in E18) + 103 (pending extra in Slot 1 -> slot 1 must NOT decrement SlotDaDat!)
            // Slot 2 has 101 (60m) + 104 (30m) both pending -> dropping both must decrement SlotDaDat by 1 and PhutDaGiu by 90!
            var slot1 = db.KhungGioDatLichSet.Single(x => x.Id == 1);
            slot1.PhutDaGiu = 90;
            var slot2 = db.KhungGioDatLichSet.Single(x => x.Id == 2);
            slot2.PhutDaGiu = 90;

            db.DichVuTrongDonSet.AddRange(
                new DichVuTrongDon
                {
                    Id = 103, RequestId = Guid.NewGuid(), ChiTietDonId = 10, DichVuId = 1, KhungGioId = 1,
                    TenSnapshot = "Vệ sinh tai", ThoiLuongSnapshot = 30, GiaChot = 50000, SizeChot = SizeBand.M,
                    LaPhatSinh = true, TrangThai = OrderServiceState.CHO_THUC_HIEN
                },
                new DichVuTrongDon
                {
                    Id = 104, RequestId = Guid.NewGuid(), ChiTietDonId = 10, DichVuId = 1, KhungGioId = 2,
                    TenSnapshot = "Cắt móng", ThoiLuongSnapshot = 30, GiaChot = 50000, SizeChot = SizeBand.M,
                    LaPhatSinh = true, TrangThai = OrderServiceState.CHO_THUC_HIEN
                });
            db.DonDatLichSet.Single().TongTamTinh = 1300000m;
        });
        await using var _db = database;
        await using var _h = host;
        using var ktv = Client(host, 202);
        using var desk = Client(host, 200);

        var logId = await PostEarlyProofAsync(ktv, [100]);
        using var response = await desk.PostAsJsonAsync(PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Đón sớm", maNhatKy = logId, maDichVuBo = new[] { 101, 102, 103, 104 } });
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        await using var read = database.CreateContext();
        // Slot 1 still has line 100 (HOAN_TAT, active) -> SlotDaDat stays 1, PhutDaGiu drops 90 -> 60
        var s1 = read.KhungGioDatLichSet.Single(x => x.Id == 1);
        s1.SlotDaDat.Should().Be(1);
        s1.PhutDaGiu.Should().Be(60);

        // Slot 2 had lines 101 (60m) and 104 (30m), both dropped -> SlotDaDat drops 1 -> 0 (not -1!), PhutDaGiu drops 90 -> 0
        var s2 = read.KhungGioDatLichSet.Single(x => x.Id == 2);
        s2.SlotDaDat.Should().Be(0);
        s2.PhutDaGiu.Should().Be(0);

        // Slot 3 had line 102 (60m) -> SlotDaDat 0, PhutDaGiu 0
        var s3 = read.KhungGioDatLichSet.Single(x => x.Id == 3);
        s3.SlotDaDat.Should().Be(0);
        s3.PhutDaGiu.Should().Be(0);
    }

    [Fact]
    public async Task C41_ConcurrentE21CompleteAndEarlyReady_LoserGets409AndNoLineBothDoneAndCancelled()
    {
        var (database, host, _) = await CreatePgHostAsync(db =>
        {
            // Make line 101's shift already started (yesterday, unique date) so E21 COMPLETE is eligible
            db.KhungGioDatLichSet.Single(x => x.Id == 2).Ngay = new DateOnly(2026, 11, 19);
        });
        await using var _db = database;
        await using var _h = host;
        using var ktv = Client(host, 202);
        using var desk = Client(host, 200);

        var logId = await PostEarlyProofAsync(ktv, [100]);

        var e21Task = ktv.PostAsJsonAsync("/api/internal/extra-services/101/actions",
            new { requestId = Guid.NewGuid(), hanhDong = "COMPLETE" });
        var earlyReadyTask = desk.PostAsJsonAsync(PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Đón sớm", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } });
        var results = await Task.WhenAll(e21Task, earlyReadyTask);

        results.Select(r => r.StatusCode).Should().BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.Conflict]);

        await using var read = database.CreateContext();
        var line101 = read.DichVuTrongDonSet.Single(x => x.Id == 101);
        var pet = read.ChiTietDonSet.Single(x => x.Id == 10);
        if (pet.TrangThaiChamSoc == PetCareState.READY)
        {
            line101.TrangThai.Should().Be(OrderServiceState.HUY);
            line101.HoanTatAt.Should().BeNull();
        }
        else
        {
            line101.TrangThai.Should().Be(OrderServiceState.HOAN_TAT);
            line101.HuyAt.Should().BeNull();
        }
    }

    [Fact]
    public async Task C42_ConcurrentE18AndEarlyReady_NeverReadyWithStaleProof()
    {
        var (database, host, _) = await CreatePgHostAsync(db =>
        {
            db.KhungGioDatLichSet.Single(x => x.Id == 2).Ngay = new DateOnly(2026, 11, 19);
        });
        await using var _db = database;
        await using var _h = host;
        using var ktv = Client(host, 202);
        using var desk = Client(host, 200);

        var firstLogId = await PostEarlyProofAsync(ktv, [100]);

        using var form = BuildEarlyProofForm(Guid.NewGuid(), [101]);
        var e18Task = ktv.PostAsync(PetUrl + "care-logs", form);
        var earlyReadyTask = desk.PostAsJsonAsync(PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Đón sớm", maNhatKy = firstLogId, maDichVuBo = new[] { 101, 102 } });
        var results = await Task.WhenAll(e18Task, earlyReadyTask);

        // One wins, the other gets 409 (either E18 wins -> earlyReady gets 409 stale, or earlyReady wins -> E18 gets 409 pet READY)
        var e18Status = results[0].StatusCode;
        var readyStatus = results[1].StatusCode;
        ((e18Status == HttpStatusCode.Created && readyStatus == HttpStatusCode.Conflict) ||
         (e18Status == HttpStatusCode.Conflict && readyStatus == HttpStatusCode.OK)).Should().BeTrue();

        await using var read = database.CreateContext();
        if (readyStatus == HttpStatusCode.OK)
        {
            read.ChiTietDonSet.Single(x => x.Id == 10).TrangThaiChamSoc.Should().Be(PetCareState.READY);
            read.DichVuTrongDonSet.Single(x => x.Id == 101).TrangThai.Should().Be(OrderServiceState.HUY);
        }
        else
        {
            read.ChiTietDonSet.Single(x => x.Id == 10).TrangThaiChamSoc.Should().Be(PetCareState.IN_PROGRESS);
            read.DichVuTrongDonSet.Single(x => x.Id == 101).TrangThai.Should().Be(OrderServiceState.HOAN_TAT);
        }
    }

    [Fact]
    public async Task C43_FailureAfterSlotRelease_RollsBackSlotsMinutesStateTotalAndAudit()
    {
        var (database, host, _) = await CreatePgHostAsync();
        await using var _db = database;
        await using var _h = host;
        using var ktv = Client(host, 202);
        using var desk = Client(host, 200);

        var logId = await PostEarlyProofAsync(ktv, [100]);

        await using (var setup = database.CreateContext())
        {
            await setup.Database.ExecuteSqlRawAsync("""
                CREATE OR REPLACE FUNCTION fail_early_ready_audit() RETURNS trigger AS $$
                BEGIN
                    IF NEW.hanh_dong = 'CARE_EARLY_READY' THEN
                        RAISE EXCEPTION 'injected_early_ready_failure';
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;
                CREATE TRIGGER trg_fail_early_ready BEFORE INSERT ON audit_log
                FOR EACH ROW EXECUTE FUNCTION fail_early_ready_audit();
                """);
        }

        using var response = await desk.PostAsJsonAsync(PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Đón sớm", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } });
        response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);

        await using var read = database.CreateContext();
        read.ChiTietDonSet.Single(x => x.Id == 10).TrangThaiChamSoc.Should().Be(PetCareState.IN_PROGRESS);
        read.DonDatLichSet.Single().TongTamTinh.Should().Be(1200000m);
        read.DichVuTrongDonSet.Single(x => x.Id == 101).TrangThai.Should().Be(OrderServiceState.CHO_THUC_HIEN);
        read.DichVuTrongDonSet.Single(x => x.Id == 102).TrangThai.Should().Be(OrderServiceState.CHO_THUC_HIEN);
        read.KhungGioDatLichSet.Single(x => x.Id == 2).SlotDaDat.Should().Be(1);
        read.KhungGioDatLichSet.Single(x => x.Id == 2).PhutDaGiu.Should().Be(60);
        read.KhungGioDatLichSet.Single(x => x.Id == 3).SlotDaDat.Should().Be(1);
        read.KhungGioDatLichSet.Single(x => x.Id == 3).PhutDaGiu.Should().Be(60);
        read.AuditLogSet.Count(x => x.HanhDong == "CARE_EARLY_READY").Should().Be(0);
        read.EmailOutboxSet.Count(x => x.Loai == "SERVICES_CHANGED").Should().Be(0);
    }

    // Another booking takes a seat in the slot while the request waits for the slot lock.
    private static async Task<HttpResponseMessage> SendWhileSeatIsTakenAsync(
        PostgresTestDatabase database, int slotId, Func<Task<HttpResponseMessage>> send)
    {
        await using var other = database.CreateContext();
        await using var transaction = await other.Database.BeginTransactionAsync();
        await other.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE khung_gio_dat_lich SET slot_da_dat = slot_da_dat + 1, phut_da_giu = phut_da_giu + 60 WHERE id = {slotId}");
        var pending = send();

        await using var watch = database.CreateContext();
        var blocked = false;
        for (var i = 0; i < 100 && !blocked; i++)
        {
            await Task.Delay(100);
            blocked = await watch.Database.SqlQueryRaw<bool>(
                "SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE datname = current_database() AND wait_event_type = 'Lock') AS \"Value\"")
                .SingleAsync();
        }
        blocked.Should().BeTrue("the request must be waiting for the slot lock");
        await transaction.CommitAsync();
        return await pending;
    }

    [Fact]
    public async Task EarlyReady_KeepsSeatBookedWhileWaitingForSlotLock()
    {
        var (database, host, _) = await CreatePgHostAsync();
        await using var _db = database;
        await using var _h = host;
        using var ktv = Client(host, 202);
        using var desk = Client(host, 200);
        var logId = await PostEarlyProofAsync(ktv, [100]);

        using var response = await SendWhileSeatIsTakenAsync(database, 2, () => desk.PostAsJsonAsync(PetUrl + "early-ready",
            new { requestId = Guid.NewGuid(), lyDo = "Đón sớm", maNhatKy = logId, maDichVuBo = new[] { 101, 102 } }));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await using var read = database.CreateContext();
        var slot = read.KhungGioDatLichSet.Single(x => x.Id == 2);
        (slot.SlotDaDat, slot.PhutDaGiu).Should().Be((1, 60));
    }

    [Fact]
    public async Task E21Cancel_KeepsSeatBookedWhileWaitingForSlotLock()
    {
        var (database, host, _) = await CreatePgHostAsync(db =>
        {
            db.DichVuTrongDonSet.Add(new DichVuTrongDon
            {
                Id = 150, RequestId = Guid.NewGuid(), ChiTietDonId = 10, DichVuId = 1, KhungGioId = 2,
                TenSnapshot = "Phát sinh", ThoiLuongSnapshot = 60, GiaChot = 50000, SizeChot = SizeBand.M,
                LaPhatSinh = true, TrangThai = OrderServiceState.CHO_THUC_HIEN
            });
            db.KhungGioDatLichSet.Single(x => x.Id == 2).PhutDaGiu = 120;
        });
        await using var _db = database;
        await using var _h = host;
        using var desk = Client(host, 200);

        using var response = await SendWhileSeatIsTakenAsync(database, 2, () => desk.PostAsJsonAsync(
            "/api/internal/extra-services/150/actions", new { requestId = Guid.NewGuid(), hanhDong = "CANCEL", lyDo = "Khách đổi ý" }));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        await using var read = database.CreateContext();
        var slot = read.KhungGioDatLichSet.Single(x => x.Id == 2);
        (slot.SlotDaDat, slot.PhutDaGiu).Should().Be((2, 120));
    }

    [Fact]
    public async Task CareReplay_AfterReassign_IsForbiddenForFormerKtv()
    {
        var (database, host, _) = await CreatePgHostAsync(db =>
            db.KhungGioDatLichSet.Single(x => x.Id == 2).Ngay = new DateOnly(2026, 11, 19));
        await using var _db = database;
        await using var _h = host;
        using var ktv = Client(host, 202);
        using var admin = Client(host, 200);

        async Task<HttpStatusCode> PostPayloadAsync(string path, string payload)
        {
            using var form = new MultipartFormDataContent { { new StringContent(payload, Encoding.UTF8, "application/json"), "payload" } };
            using var response = await ktv.PostAsync(PetUrl + path, form);
            return response.StatusCode;
        }

        var actionKey = Guid.NewGuid();
        var logKey = Guid.NewGuid();
        var completeKey = Guid.NewGuid();
        async Task<HttpStatusCode[]> SendAllAsync()
        {
            using var complete = await ktv.PostAsJsonAsync("/api/internal/extra-services/101/actions",
                new { requestId = completeKey, hanhDong = "COMPLETE" });
            return
            [
                complete.StatusCode,
                await PostPayloadAsync("care-logs", $$"""{"requestId":"{{logKey}}","ghiChu":"Theo dõi"}"""),
                await PostPayloadAsync("care-actions", $$"""{"requestId":"{{actionKey}}","hanhDong":"PAUSE","ghiChu":"Nghỉ"}""")
            ];
        }

        (await SendAllAsync()).Should().Equal(HttpStatusCode.OK, HttpStatusCode.Created, HttpStatusCode.OK);
        (await SendAllAsync()).Should().OnlyContain(status => status == HttpStatusCode.OK, "the assigned KTV may replay");
        (await admin.PutAsJsonAsync(PetUrl + "assignment",
            new { requestId = Guid.NewGuid(), maNhanVien = 203, lyDo = "Đổi KTV" })).StatusCode.Should().Be(HttpStatusCode.OK);

        (await SendAllAsync()).Should().OnlyContain(status => status == HttpStatusCode.Forbidden);
    }
}
