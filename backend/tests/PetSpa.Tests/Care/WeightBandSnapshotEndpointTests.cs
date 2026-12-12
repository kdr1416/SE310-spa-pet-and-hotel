using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using PetSpa.Core.DTOs.Billing;
using PetSpa.Core.DTOs.Care;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Billing;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Care;

public sealed class WeightBandSnapshotEndpointTests
{
    private static readonly DateTimeOffset Now = new(2035, 1, 1, 1, 30, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions CheckinJson = new(JsonSerializerDefaults.Web)
    { Converters = { new JsonStringEnumConverter() } };

    [Fact]
    public async Task E32_DoesNotRewriteBookedSnapshotsOrInvoices()
    {
        await using var scenario = await Scenario.CreateAsync(invoiced: true);
        var before = await scenario.StateAsync();
        using var client = await CatalogPostgresSupport.ClientAsync(scenario.Fixture, scenario.Host);
        await ChangeBandsAsync(client);
        Assert.Equal(before, await scenario.StateAsync());
        Assert.Empty(scenario.Storage.Uploads);
    }

    [Fact]
    public async Task Checkin_AfterE32UsesCurrentBandsAndBookedPriceTable()
    {
        await CheckinAsync(PriceDecision.SIZE_THUC_TE, SizeBand.L, 300000m);
    }

    [Fact]
    public async Task Checkin_ThuGonAfterE32KeepsCommittedPrice()
    {
        await CheckinAsync(PriceDecision.THU_GON, SizeBand.M, 200000m);
    }

    [Fact]
    public async Task Checkin_MissingPriceDecisionDoesNotApplyIncrease()
    {
        await using var scenario = await Scenario.CreateAsync();
        using var client = await CatalogPostgresSupport.ClientAsync(scenario.Fixture, scenario.Host);
        await ChangeBandsAsync(client);
        var before = await scenario.StateAsync();
        using var form = Form(scenario.Assignee, null);
        using var response = await client.PostAsync($"/api/internal/booking-pets/{scenario.Pet}/check-in", form);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("VALIDATION_FAILED", json.RootElement.GetProperty("errorCode").GetString());
        Assert.Equal(before, await scenario.StateAsync());
        Assert.Empty(scenario.Storage.Uploads);
    }

    private static async Task CheckinAsync(PriceDecision decision, SizeBand finalSize, decimal finalPrice)
    {
        await using var scenario = await Scenario.CreateAsync();
        using var client = await CatalogPostgresSupport.ClientAsync(scenario.Fixture, scenario.Host);
        var before = await scenario.StateAsync();
        await ChangeBandsAsync(client);
        Assert.Equal(before, await scenario.StateAsync());
        using var form = Form(scenario.Assignee, decision);
        using var response = await client.PostAsync($"/api/internal/booking-pets/{scenario.Pet}/check-in", form);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        await using var db = scenario.Fixture.Database.CreateContext();
        var pet = await db.ChiTietDonSet.SingleAsync(x => x.Id == scenario.Pet);
        var line = await db.DichVuTrongDonSet.SingleAsync(x => x.Id == scenario.Line);
        Assert.Equal(SizeBand.L, pet.SizeThucTe);
        Assert.Equal(finalSize, pet.SizeChot);
        Assert.Equal(finalSize, line.SizeChot);
        Assert.Equal(finalPrice, line.GiaChot);
        Assert.Equal(finalPrice, await db.DonDatLichSet.Where(x => x.Id == scenario.Booking).Select(x => x.TongTamTinh).SingleAsync());
        using var prices = JsonDocument.Parse(line.BangGiaSizeSnapshot);
        Assert.Equal(300000m, prices.RootElement.GetProperty("L").GetDecimal());
        Assert.Single(scenario.Storage.Uploads);
        Assert.NotEmpty(scenario.Storage.Reads);
    }

    private static MultipartFormDataContent Form(int assignee, PriceDecision? decision)
    {
        var payload = new Checkin
        {
            RequestId = Guid.NewGuid(), CanNangThucTe = 8m, MaNhanVien = assignee,
            TinhTrangLong = ["BINH_THUONG"], GhiChuSucKhoe = "Khỏe mạnh", QuyetDinhGia = decision,
            XacNhanKhach = true, XacNhanGiayHopLe = true,
            NoiDungThuGon = decision == PriceDecision.THU_GON ? "Khách xác nhận giữ gói cam kết" : null
        };
        var form = new MultipartFormDataContent();
        form.Add(new StringContent(JsonSerializer.Serialize(payload, CheckinJson), Encoding.UTF8, "application/json"), "payload");
        var image = new ByteArrayContent([0x89,0x50,0x4e,0x47,0x0d,0x0a,0x1a,0x0a,0,0,0,0x0d,0x49,0x48,0x44,0x52]);
        image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(image, "anhTiepNhan", "checkin.png");
        return form;
    }

    private static async Task ChangeBandsAsync(HttpClient client)
    {
        using var response = await client.PutAsJsonAsync("/api/admin/weight-coefficients", new SizeWriteRequest
        {
            RequestId = Guid.NewGuid(), KhoangSize =
            [
                new() { MaSize = "S", TuKg = 0, DenKg = 5 },
                new() { MaSize = "M", TuKg = 5, DenKg = 7 },
                new() { MaSize = "L", TuKg = 7, DenKg = 25 },
                new() { MaSize = "XL", TuKg = 25, DenKg = null }
            ]
        });
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    private sealed class Scenario(FoundationFixture fixture, WebApplicationFactory<Program> host, CareTestSupport.Storage storage,
        int booking, int pet, int line, int assignee) : IAsyncDisposable
    {
        public FoundationFixture Fixture { get; } = fixture;
        public WebApplicationFactory<Program> Host { get; } = host;
        public CareTestSupport.Storage Storage { get; } = storage;
        public int Booking { get; } = booking;
        public int Pet { get; } = pet;
        public int Line { get; } = line;
        public int Assignee { get; } = assignee;

        public static async Task<Scenario> CreateAsync(bool invoiced = false)
        {
            var fixture = await FoundationTestSupport.CreateAsync(Now);
            try
            {
                await using var db = fixture.Database.CreateContext();
                var admin = await db.NhanVienSet.SingleAsync(x => x.TenDangNhap == "admin");
                var worker = new NhanVien { TenDangNhap = "weight_worker", TenNhanVien = "Weight worker", VaiTro = Role.STAFF, IsActive = true };
                db.NhanVienSet.Add(worker);
                await db.SaveChangesAsync();
                db.NhanVienQuyenSet.Add(new NhanVienQuyen { NhanVienId = worker.Id, MaQuyen = "CARE_UPDATE", CapBoiId = admin.Id });
                var booking = await fixture.AddBookingAsync(db);
                booking.TrangThai = BookingState.CONFIRMED;
                booking.TongTamTinh = 200000m;
                var pet = booking.ChiTietDonDonDatLichItems.Single();
                pet.CanNangKhaiBao = 8m;
                pet.TrangThaiChamSoc = PetCareState.NOT_ARRIVED;
                var line = pet.DichVuTrongDonChiTietDonItems.Single();
                line.BangGiaSizeSnapshot = "{\"S\":150000,\"M\":200000,\"L\":300000,\"XL\":400000}";
                line.SizeChot = SizeBand.M;
                line.GiaChot = 200000m;
                booking.ChinhSachSnapshot = JsonSerializer.Serialize(new { thuCung = new[] { new { maChiTietDon = pet.Id, sizeCamKet = "M", yeuCauTiemChung = false } } });
                var sizeM = await db.HeSoCanNangSet.SingleAsync(x => x.MaSize == SizeBand.M);
                var sizeL = await db.HeSoCanNangSet.SingleAsync(x => x.MaSize == SizeBand.L);
                sizeM.CanNangTu = 5; sizeM.CanNangDen = 15; sizeL.CanNangTu = 15; sizeL.CanNangDen = 25;
                (await db.BangGiaSizeSet.SingleAsync(x => x.DichVuId == line.DichVuId && x.SizeId == sizeL.Id)).DonGia = 450000m;
                var slot = await db.KhungGioDatLichSet.Include(x => x.CaLamViec).SingleAsync(x => x.Id == booking.KhungGioId);
                Assert.Equal(new TimeOnly(8, 0), slot.CaLamViec.GioBatDau);
                Assert.Equal(new TimeOnly(12, 0), slot.CaLamViec.GioKetThuc);
                db.DangKyCaSet.Add(new DangKyCa
                {
                    NhanVienId = worker.Id, Ngay = new(2035, 1, 1), CaLamViecId = slot.CaLamViecId,
                    TrangThai = ShiftRegistrationState.APPROVED,
                    Dot = new DotDangKyCa { TuNgay = new(2035,1,1), DenNgay = new(2035,1,1), MoAt = Now.AddDays(-3), DongAt = Now.AddDays(-1), TaoBoiId = admin.Id }
                });
                if (invoiced)
                {
                    pet.CheckInAt = Now.AddMinutes(-10); pet.CheckInBoiId = admin.Id;
                    pet.SizeThucTe = SizeBand.M; pet.SizeChot = SizeBand.M; pet.CanNangChot = 8;
                    pet.TrangThaiChamSoc = PetCareState.DONE;
                    booking.HoaDonDonDatLichItems.Add(new HoaDon
                    {
                        MaHoaDon = "WEIGHT-PAID", TrangThai = InvoiceState.PAID, TongTien = 200000m,
                        ConPhaiTra = 200000m, TaoBoiId = admin.Id, ThuBoiId = admin.Id, PaidAt = Now
                    });
                }
                await db.SaveChangesAsync();
                var storage = new CareTestSupport.Storage();
                var host = CareTestSupport.Configure(fixture.Host, storage, new CareTestSupport.Clock(Now));
                return new Scenario(fixture, host, storage, booking.Id, pet.Id, line.Id, worker.Id);
            }
            catch { await fixture.DisposeAsync(); throw; }
        }

        public async Task<string> StateAsync()
        {
            await using var db = Fixture.Database.CreateContext();
            return JsonSerializer.Serialize(new
            {
                Booking = await db.DonDatLichSet.Where(x => x.Id == Booking).Select(x => new { x.TongTamTinh, x.ChinhSachSnapshot, x.TrangThai }).SingleAsync(),
                Pet = await db.ChiTietDonSet.Where(x => x.Id == Pet).Select(x => new { x.SizeChot, x.SizeThucTe, x.CanNangKhaiBao, x.CanNangChot, x.CheckInAt, x.TrangThaiChamSoc }).SingleAsync(),
                Line = await db.DichVuTrongDonSet.Where(x => x.Id == Line).Select(x => new { x.SizeChot, x.GiaChot, x.BangGiaSizeSnapshot }).SingleAsync(),
                Invoices = await db.HoaDonSet.Where(x => x.DonDatLichId == Booking).Select(x => new { x.Id, x.TrangThai, x.TongTien, x.CocKhauTru, x.ConPhaiTra, x.KhachSnapshot, x.PaidAt }).ToListAsync()
            });
        }
        public async ValueTask DisposeAsync() { await Host.DisposeAsync(); await Fixture.DisposeAsync(); }
    }
}
