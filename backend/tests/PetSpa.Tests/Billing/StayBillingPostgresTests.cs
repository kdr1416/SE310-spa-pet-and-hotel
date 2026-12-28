using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PetSpa.Api.Services.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Care;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Billing;

// Hotel bookings made through the API, then billed. PostgreSQL matters: only it enforces the invoice line checks.
public sealed class StayBillingPostgresTests
{
    private static readonly JsonSerializerOptions WithoutNulls = new(JsonSerializerDefaults.Web)
        { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    private static readonly DateOnly Day = new(2035, 1, 1);
    private static readonly DateTimeOffset DayBefore = new(2034, 12, 31, 5, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset DuringMorningShift = new(2035, 1, 1, 1, 30, 0, TimeSpan.Zero);
    private const string Surcharge = "Phụ thu ca trả";
    private const string PrivateCare = "Chăm sóc riêng";
    private const string Room = "Lưu trú Phòng Tiêu Chuẩn";

    [Fact]
    public async Task Invoice_MatchesTheSpecPrices_ForV1ToV4()
    {
        await using var stay = await StayBilling.CreateAsync(days: 8);
        (string Case, int Nights, int ReturnShift, int[] BathDays, bool Care, decimal Total, decimal Deposit, Line[] Hotel)[] cases =
        [
            ("V1", 7, 0, [0, 3, 6], true, 2_550_000m, 765_000m, [new(Room, 7, 250_000m), new(PrivateCare, 7, 50_000m)]),
            ("V2", 0, 0, [], false, 125_000m, 37_500m, [new(Room, 1, 125_000m)]),
            ("V3", 0, 1, [], true, 175_000m, 52_500m, [new(Room, 1, 125_000m), new(PrivateCare, 1, 50_000m)]),
            ("V4", 2, 1, [], false, 625_000m, 187_500m, [new(Room, 2, 250_000m), new(Surcharge, 1, 125_000m)])
        ];
        foreach (var x in cases)
        {
            var id = await stay.BookAsync(x.Nights, x.ReturnShift, stay.Pet("Milo", x.Care, x.BathDays));
            await stay.FinishCareAsync(id);

            var invoice = await stay.InvoiceAsync(id);

            Assert.Equal((x.Case, x.Total, x.Deposit, x.Total - x.Deposit),
                (x.Case, (decimal)invoice["tongTien"]!, (decimal)invoice["cocKhauTru"]!, (decimal)invoice["conPhaiTra"]!));
            Assert.Equal(x.Hotel, HotelLines(invoice, "Milo"));
            Assert.Equal(x.BathDays.Length, Lines(invoice).Count(line => (string?)line["loaiKhoan"] == "SPA"));
            await stay.AssertLinesAddUpAsync(id, invoice);
        }
    }

    [Fact]
    public async Task Invoice_PricesEachHotelPet_InTheSameBooking()
    {
        await using var stay = await StayBilling.CreateAsync(days: 3);
        var id = await stay.BookAsync(nights: 2, returnShift: 1, stay.Pet("Milo", care: true), stay.Pet("Luna", care: false));
        await stay.FinishCareAsync(id);

        var invoice = await stay.InvoiceAsync(id);

        Assert.Equal((1_350_000m, 405_000m), ((decimal)invoice["tongTien"]!, (decimal)invoice["cocKhauTru"]!));
        Assert.Equal([new(Room, 2, 250_000m), new(Surcharge, 1, 125_000m), new(PrivateCare, 2, 50_000m)], HotelLines(invoice, "Milo"));
        Assert.Equal([new Line(Room, 2, 250_000m), new(Surcharge, 1, 125_000m)], HotelLines(invoice, "Luna"));
        await stay.AssertLinesAddUpAsync(id, invoice);
    }

    [Theory]
    [InlineData(1, "08:00", "11:30", 625_000)] // Booked for the afternoon, the shift then becomes a morning one.
    [InlineData(0, "12:30", "17:00", 500_000)] // The other way round.
    public async Task Invoice_KeepsTheQuotedPrice_WhenTheReturnShiftMovesAcrossNoon(int returnShift, string from, string to, int total)
    {
        await using var stay = await StayBilling.CreateAsync(days: 3);
        var id = await stay.BookAsync(nights: 2, returnShift, stay.Pet("Milo", care: false));
        await stay.FinishCareAsync(id);
        await using (var db = stay.Database())
        {
            var shift = await db.DonDatLichSet.Where(x => x.Id == id).Select(x => x.CaTra!.CaLamViec).SingleAsync();
            (shift.GioBatDau, shift.GioKetThuc) = (TimeOnly.Parse(from), TimeOnly.Parse(to));
            (await db.LoaiPhongSet.SingleAsync(x => x.TenPhong == "Phòng Tiêu Chuẩn")).GiaMoiDem = 999_000m;
            await db.SaveChangesAsync();
        }

        var invoice = await stay.InvoiceAsync(id);

        Assert.Equal(total, (decimal)invoice["tongTien"]!);
        await stay.AssertLinesAddUpAsync(id, invoice);
    }

    [Theory]
    [InlineData(2, 600_000, 292_500)] // V7
    [InlineData(3, 900_000, 592_500)] // Stopped after every booked night: still no return-shift surcharge.
    public async Task E47_ChargesTheNightsStayed_WithoutTheReturnShiftSurcharge(int stayed, int total, int due)
    {
        await using var stay = await StayBilling.CreateAsync(days: 4);
        var id = await stay.BookAsync(nights: 3, returnShift: 1, stay.Pet("Milo", care: true));
        Assert.Equal((1_025_000m, BookingState.IN_PROGRESS), await stay.BookingAsync(id));

        await stay.CancelPetAsync(id, "Milo", stayed);

        Assert.Equal((total, BookingState.IN_PROGRESS), await stay.BookingAsync(id));
        var invoice = await stay.InvoiceAsync(id);
        Assert.Equal((total, 307_500m, due),
            ((decimal)invoice["tongTien"]!, (decimal)invoice["cocKhauTru"]!, (decimal)invoice["conPhaiTra"]!));
        Assert.Equal([new(Room, stayed, 250_000m), new(PrivateCare, stayed, 50_000m)], HotelLines(invoice, "Milo"));
        await stay.AssertLinesAddUpAsync(id, invoice);
    }

    [Fact]
    public async Task E47_OnOnePet_KeepsTheOtherPetsSurchargeAndPrivateCare()
    {
        await using var stay = await StayBilling.CreateAsync(days: 3);
        var id = await stay.BookAsync(nights: 2, returnShift: 1, stay.Pet("Milo", care: true), stay.Pet("Luna", care: false));

        await stay.CancelPetAsync(id, "Luna", stayed: 1);

        Assert.Equal((975_000m, BookingState.IN_PROGRESS), await stay.BookingAsync(id));
        await stay.FinishCareAsync(id);
        var invoice = await stay.InvoiceAsync(id);
        Assert.Equal([new(Room, 2, 250_000m), new(Surcharge, 1, 125_000m), new(PrivateCare, 2, 50_000m)], HotelLines(invoice, "Milo"));
        Assert.Equal([new Line(Room, 1, 250_000m)], HotelLines(invoice, "Luna"));
        await stay.AssertLinesAddUpAsync(id, invoice);
    }

    [Fact]
    public async Task E47_OnASameDayStay_StillChargesTheStay_AndClosesOnlyAfterPayment()
    {
        await using var stay = await StayBilling.CreateAsync(days: 1);
        var id = await stay.BookAsync(nights: 0, returnShift: 1, stay.Pet("Milo", care: true));

        await stay.CancelPetAsync(id, "Milo", stayed: 0);
        await stay.ReturnCancelledPetBeforePaymentAsync(id);

        Assert.Equal((175_000m, BookingState.IN_PROGRESS), await stay.BookingAsync(id));
        var invoice = await stay.InvoiceAsync(id);
        Assert.Equal((175_000m, 52_500m, 122_500m),
            ((decimal)invoice["tongTien"]!, (decimal)invoice["cocKhauTru"]!, (decimal)invoice["conPhaiTra"]!));
        Assert.Equal([new(Room, 1, 125_000m), new(PrivateCare, 1, 50_000m)], HotelLines(invoice, "Milo"));
        await stay.AssertLinesAddUpAsync(id, invoice);
        await stay.CheckoutAsync(invoice);
        Assert.Equal((175_000m, BookingState.CANCELLED), await stay.BookingAsync(id));
    }

    [Fact]
    public async Task SameDayStay_GoesFromCheckinToHandover()
    {
        await using var stay = await StayBilling.CreateAsync(days: 1);
        var id = await stay.BookAsync(nights: 0, returnShift: 1, stay.Pet("Milo", care: true, 0));

        await stay.CareAsync(id, "START");
        await stay.CareAsync(id, "READY");
        var invoice = await stay.InvoiceAsync(id);
        Assert.Equal((325_000m, 97_500m, 227_500m),
            ((decimal)invoice["tongTien"]!, (decimal)invoice["cocKhauTru"]!, (decimal)invoice["conPhaiTra"]!));
        await stay.CheckoutAsync(invoice);
        Assert.Equal((325_000m, BookingState.IN_PROGRESS), await stay.BookingAsync(id));
        await stay.HandoverAsync(id);

        Assert.Equal((325_000m, BookingState.COMPLETED), await stay.BookingAsync(id));
    }

    // Two bookings share one Spa shift, so the booking row lock does not serialize their cancellations.
    [Fact]
    public async Task E47_OnTwoBookingsAtOnce_ReleasesTheSharedSpaShiftTwice()
    {
        await using var stay = await StayBilling.CreateAsync(days: 2);
        var first = await stay.BookAsync(nights: 1, returnShift: 0, stay.Pet("Milo", care: false, 0));
        var second = await stay.BookAsync(nights: 1, returnShift: 0, stay.Pet("Luna", care: false, 0));
        var booked = await stay.SpaShiftAsync();
        Assert.Equal(2, booked.Seats);
        Assert.True(booked.Minutes > 0);

        await using (var blocker = new NpgsqlConnection(stay.ConnectionString))
        {
            await blocker.OpenAsync();
            await using var transaction = await blocker.BeginTransactionAsync();
            await using var hold = new NpgsqlCommand("SELECT id FROM khung_gio_dat_lich FOR UPDATE", blocker, transaction);
            await hold.ExecuteNonQueryAsync();
            var cancellations = Task.WhenAll(stay.CancelPetAsync(first, "Milo", stayed: 0), stay.CancelPetAsync(second, "Luna", stayed: 0));
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            try
            {
                await CareTestSupport.WaitForLockWaitersAsync(stay.ConnectionString, "%khung_gio_dat_lich%FOR UPDATE%", 2, deadline.Token);
            }
            finally
            {
                await transaction.CommitAsync();
            }
            await cancellations;
        }

        Assert.Equal((0, 0), await stay.SpaShiftAsync());
    }

    [Fact]
    public async Task E47_WithoutTheFrozenSurchargeRate_Returns409_AndChangesNothing()
    {
        await using var stay = await StayBilling.CreateAsync(days: 1);
        var id = await stay.BookAsync(nights: 0, returnShift: 1, stay.Pet("Milo", care: false, 0));
        await using (var db = stay.Database())
        {
            var booking = await db.DonDatLichSet.SingleAsync(x => x.Id == id);
            var policy = JsonNode.Parse(booking.ChinhSachSnapshot!)!.AsObject();
            Assert.True(policy.Remove("tyLePhuThuCaTra"));
            booking.ChinhSachSnapshot = policy.ToJsonString();
            await db.SaveChangesAsync();
        }
        var booked = await stay.SpaShiftAsync();

        var error = await stay.CancelPetAsync(id, "Milo", stayed: 0, HttpStatusCode.Conflict);

        Assert.Equal("INVALID_TRANSITION", (string?)error["errorCode"]);
        Assert.Equal((275_000m, BookingState.IN_PROGRESS), await stay.BookingAsync(id));
        Assert.Equal(booked, await stay.SpaShiftAsync());
    }

    [Theory]
    [InlineData(0, 125_000)]
    [InlineData(2, 625_000)]
    public async Task E20_AcceptsShiftsUpToTheReturnShift_AndRejectsTheNextDay(int nights, int stayTotal)
    {
        await using var stay = await StayBilling.CreateAsync(days: nights + 2);
        var id = await stay.BookAsync(nights, returnShift: 1, stay.Pet("Milo", care: false));

        await stay.AddBathAsync(id, nights + 1, shift: 0, HttpStatusCode.Conflict);
        Assert.Equal((stayTotal, BookingState.IN_PROGRESS), await stay.BookingAsync(id));
        await stay.AddBathAsync(id, nights, shift: 1, HttpStatusCode.Created);

        await stay.FinishCareAsync(id);
        var invoice = await stay.InvoiceAsync(id);
        Assert.Equal(stayTotal + 150_000m, (decimal)invoice["tongTien"]!);
        await stay.AssertLinesAddUpAsync(id, invoice);
    }

    [Fact]
    public async Task V5_EarlyPickup_DropsTheBathsNotDone_AndKeepsTheWholeStay()
    {
        await using var stay = await StayBilling.CreateAsync(days: 8);
        var id = await stay.BookAsync(nights: 7, returnShift: 0, stay.Pet("Milo", care: true, 0, 3, 6));
        Assert.Equal((2_550_000m, BookingState.IN_PROGRESS), await stay.BookingAsync(id));
        await stay.CareAsync(id, "START");

        await stay.PickUpEarlyAsync(id, day: 2, linesDone: 1);

        Assert.Equal((2_250_000m, BookingState.IN_PROGRESS), await stay.BookingAsync(id));
        Assert.Equal((1, 0, 0), ((await stay.SpaShiftAsync(0)).Seats, (await stay.SpaShiftAsync(3)).Seats, (await stay.SpaShiftAsync(6)).Seats));
        var invoice = await stay.InvoiceAsync(id);
        Assert.Equal((2_250_000m, 765_000m, 1_485_000m),
            ((decimal)invoice["tongTien"]!, (decimal)invoice["cocKhauTru"]!, (decimal)invoice["conPhaiTra"]!));
        Assert.Equal([new(Room, 7, 250_000m), new(PrivateCare, 7, 50_000m)], HotelLines(invoice, "Milo"));
        Assert.Single(Lines(invoice), line => (string?)line["loaiKhoan"] == "SPA");
        await stay.AssertLinesAddUpAsync(id, invoice);
        await stay.CheckoutAsync(invoice);
        await stay.HandoverAsync(id);
        Assert.Equal((2_250_000m, BookingState.COMPLETED), await stay.BookingAsync(id));
    }

    [Fact]
    public async Task V6_EarlyPickupBeforeTheCombo_LeavesTheSurplusDepositForAManualRefund()
    {
        await using var stay = await StayBilling.CreateAsync(days: 1);
        var id = await stay.BookAsync(nights: 0, returnShift: 0, stay.PetWithCombo("Milo"));
        Assert.Equal((745_000m, BookingState.IN_PROGRESS), await stay.BookingAsync(id));
        await stay.CareAsync(id, "START");

        await stay.PickUpEarlyAsync(id, day: 0, linesDone: 0);

        Assert.Equal((125_000m, BookingState.IN_PROGRESS), await stay.BookingAsync(id));
        Assert.Equal((0, 0), await stay.SpaShiftAsync());
        var invoice = await stay.InvoiceAsync(id);
        Assert.Equal((125_000m, 125_000m, 0m, "PAID"), ((decimal)invoice["tongTien"]!, (decimal)invoice["cocKhauTru"]!,
            (decimal)invoice["conPhaiTra"]!, (string)invoice["trangThai"]!));
        Assert.Equal([new Line(Room, 1, 125_000m)], HotelLines(invoice, "Milo"));
        await stay.AssertLinesAddUpAsync(id, invoice);
        await using (var db = stay.Database())
        {
            Assert.Equal(223_500m, await db.GiaoDichThuSet.SumAsync(x => x.SoTien));
            Assert.Empty(await db.HoanCocSet.ToListAsync());
        }

        // Exactly 98,500 is refundable, and it then waits for someone to pay it back.
        await stay.RefundAsync(id, 98_501m, HttpStatusCode.Conflict);
        var refund = await stay.RefundAsync(id, 98_500m, HttpStatusCode.Created);
        Assert.Equal("CHO_HOAN", (string?)refund["trangThai"]);
    }

    // N14: a booking made before the return shift, private care and frozen surcharge existed.
    [Fact]
    public async Task BookingFromBeforeTheChange_IsCheckedInBilledAndReturned_ForTheSameMoney()
    {
        await using var stay = await StayBilling.CreateAsync(days: 3);
        var id = await stay.ReserveAsync(nights: 2, returnShift: null, stay.Pet("Milo", care: false, 0));
        await using (var db = stay.Database())
        {
            var booking = await db.DonDatLichSet.Include(x => x.ChiTietDonDonDatLichItems).SingleAsync(x => x.Id == id);
            var policy = JsonNode.Parse(booking.ChinhSachSnapshot!)!.AsObject();
            Assert.True(policy.Remove("tyLePhuThuCaTra"));
            Assert.True(policy.Remove("coPhuThuCaTra"));
            booking.ChinhSachSnapshot = policy.ToJsonString();
            await db.SaveChangesAsync();
            var pet = booking.ChiTietDonDonDatLichItems.Single();
            Assert.Equal((null, null, null), (booking.CaTraId, pet.PhiChamSocMoiDem, pet.ViecChamSoc));
        }

        await stay.CheckinAllAsync(id);
        Assert.Equal((650_000m, BookingState.IN_PROGRESS), await stay.BookingAsync(id));
        await stay.FinishCareAsync(id);
        var invoice = await stay.InvoiceAsync(id);
        Assert.Equal((650_000m, 195_000m, 455_000m),
            ((decimal)invoice["tongTien"]!, (decimal)invoice["cocKhauTru"]!, (decimal)invoice["conPhaiTra"]!));
        Assert.Equal([new Line(Room, 2, 250_000m)], HotelLines(invoice, "Milo"));
        await stay.AssertLinesAddUpAsync(id, invoice);
        await stay.CheckoutAsync(invoice);
        await stay.HandoverAsync(id);

        Assert.Equal((650_000m, BookingState.COMPLETED), await stay.BookingAsync(id));
    }

    private sealed record Line(string Name, int Quantity, decimal UnitPrice);

    private static IEnumerable<JsonNode> Lines(JsonNode invoice) => invoice["dongTien"]!.AsArray().Select(line => line!);

    private static Line[] HotelLines(JsonNode invoice, string pet) => Lines(invoice)
        .Where(line => (string?)line["loaiKhoan"] == "HOTEL" && (string?)line["tenPet"] == pet)
        .Select(line => new Line((string)line["tenKhoan"]!, (int)line["soLuong"]!, (decimal)line["donGia"]!)).ToArray();

    private sealed class StayBilling(FoundationFixture fixture, WebApplicationFactory<Program> host, HttpClient admin, HttpClient counter,
        CareTestSupport.Clock clock, int[,] slots, int roomId, int bathId, int comboId) : IAsyncDisposable
    {
        // Opens both shifts, each with one caregiver, on every day from Day.
        public static async Task<StayBilling> CreateAsync(int days)
        {
            var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
            var clock = new CareTestSupport.Clock(DuringMorningShift);
            var host = CareTestSupport.Configure(fixture.Host, clock: clock);
            var admin = await fixture.AdminClientAsync();
            var counter = host.CreateClient();
            counter.DefaultRequestHeaders.Authorization = admin.DefaultRequestHeaders.Authorization;

            await using var db = fixture.Database.CreateContext();
            (await db.CauHinhHeThongSet.SingleAsync(x => x.Khoa == "EXTENSION_SETTINGS")).GiaTri =
                """{"otpEmail":false,"cocHotel":true,"giuCho":true}""";
            var room = await db.LoaiPhongSet.SingleAsync(x => x.TenPhong == "Phòng Tiêu Chuẩn");
            room.SoLuongPhong = 10;
            var staffing = await db.DangKyCaSet.AsNoTracking().ToListAsync();
            var firstDay = await db.KhungGioDatLichSet.AsNoTracking().ToListAsync();
            for (var day = 1; day < days; day++)
            {
                db.KhungGioDatLichSet.AddRange(firstDay.Select(x => new KhungGioDatLich { Ngay = Day.AddDays(day), CaLamViecId = x.CaLamViecId,
                    MoNhanKhach = true, TongSlot = x.TongSlot, TranPhut = x.TranPhut }));
                db.DangKyCaSet.AddRange(staffing.Select(x => new DangKyCa { Ngay = Day.AddDays(day), CaLamViecId = x.CaLamViecId, DotId = x.DotId,
                    NhanVienId = x.NhanVienId, TrangThai = x.TrangThai, DuyetBoiId = x.DuyetBoiId, DuyetAt = x.DuyetAt }));
            }
            await db.SaveChangesAsync();
            var saved = await db.KhungGioDatLichSet.AsNoTracking().OrderBy(x => x.Ngay).ThenBy(x => x.CaLamViec.GioBatDau).Select(x => x.Id).ToListAsync();
            var slots = new int[days, 2];
            for (var i = 0; i < saved.Count; i++) slots[i / 2, i % 2] = saved[i];
            return new StayBilling(fixture, host, admin, counter, clock, slots, room.Id,
                await db.DichVuSet.Where(x => x.TenDichVu == "Tắm sấy vệ sinh").Select(x => x.Id).SingleAsync(),
                await db.ComboSet.Where(x => x.TenCombo == "Combo Tắm Cắt Toàn Diện").Select(x => x.Id).SingleAsync());
        }

        public string ConnectionString => fixture.Database.ConnectionString;

        public PetSpa.Api.Data.PetSpaDbContext Database() => fixture.Database.CreateContext();

        public object Pet(string name, bool care, params int[] bathDays) => new
        {
            canNangKhaiBao = 4m, tenThuCung = name, loaiPet = "CHO", maLoaiPhong = roomId,
            dichVu = bathDays.Select(day => new { maDichVu = bathId, maKhungGio = slots[day, 0] }).ToArray(),
            chamSocRieng = care ? new { viec = new[] { "DAO_CHOI" } } : null
        };

        // 20 kg: the 620,000 combo price is for the 15-25 kg band.
        public object PetWithCombo(string name) => new
        {
            canNangKhaiBao = 20m, tenThuCung = name, loaiPet = "CHO", maLoaiPhong = roomId,
            dichVu = new[] { new { maCombo = comboId, maKhungGio = slots[0, 0] } }
        };

        public async Task<int> BookAsync(int nights, int returnShift, params object[] pets)
        {
            var id = await ReserveAsync(nights, returnShift, pets);
            await CheckinAllAsync(id);
            return id;
        }

        // Books the first morning, pays the deposit in full and confirms. No return shift: what an old client sends.
        public async Task<int> ReserveAsync(int nights, int? returnShift, params object[] pets)
        {
            var id = (int)(await ReadAsync(await admin.PostAsJsonAsync("/api/internal/bookings", new
            {
                requestId = Guid.NewGuid(), lienHe = new { hoTen = "Khách Hotel", soDienThoai = "0901234567", email = "hotel@example.test" },
                maKhungGio = slots[0, 0], ngayTra = Day.AddDays(nights), maKhungGioTra = returnShift is { } shift ? slots[nights, shift] : (int?)null, thuCung = pets
            }, WithoutNulls), HttpStatusCode.Created))["maDon"]!;
            await using var db = Database();
            var deposit = await db.TienCocSet.AsNoTracking().SingleAsync(x => x.DonDatLichId == id);
            await ReadAsync(await admin.PostAsJsonAsync($"/api/internal/deposits/{deposit.Id}/receipts",
                new { requestId = Guid.NewGuid(), soTien = deposit.SoTienYeuCau, phuongThuc = "CASH", giaoDichAt = DayBefore }), HttpStatusCode.Created);
            await ReadAsync(await admin.PostAsJsonAsync($"/api/internal/bookings/{id}/confirm", new { requestId = Guid.NewGuid() }));
            return id;
        }

        public async Task CheckinAllAsync(int bookingId)
        {
            await using var db = Database();
            foreach (var pet in await db.ChiTietDonSet.AsNoTracking().Where(x => x.DonDatLichId == bookingId).OrderBy(x => x.Id).ToListAsync())
                await CheckinAsync(pet.Id, pet.CanNangKhaiBao);
        }

        // The assigned caregiver proves which sessions were done, then the counter drops the others (E18, early-ready).
        public async Task PickUpEarlyAsync(int bookingId, int day, int linesDone)
        {
            clock.UtcNow = DuringMorningShift.AddDays(day);
            await using var db = Database();
            var pet = await db.ChiTietDonSet.AsNoTracking().Include(x => x.NhanVien).Include(x => x.DichVuTrongDonChiTietDonItems)
                .SingleAsync(x => x.DonDatLichId == bookingId);
            var lines = pet.DichVuTrongDonChiTietDonItems.Select(x => x.Id).Order().ToArray();
            using var caregiver = host.CreateClient();
            using (var scope = host.Services.CreateScope())
                caregiver.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                    scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(pet.NhanVien!).Token);
            var proof = await PostFormAsync($"/api/internal/booking-pets/{pet.Id}/care-logs",
                new { requestId = Guid.NewGuid(), xacNhanHoanTatSom = true, maDichVuDaLam = lines[..linesDone] }, "anh",
                caregiver, HttpStatusCode.Created);
            await ReadAsync(await counter.PostAsJsonAsync($"/api/internal/booking-pets/{pet.Id}/early-ready",
                new { requestId = Guid.NewGuid(), lyDo = "Khách đón sớm", maNhatKy = (int)proof["maNhatKy"]!, maDichVuBo = lines[linesDone..] }));
        }

        public async Task<JsonNode> RefundAsync(int bookingId, decimal amount, HttpStatusCode expected)
        {
            await using var db = Database();
            var depositId = await db.TienCocSet.Where(x => x.DonDatLichId == bookingId).Select(x => x.Id).SingleAsync();
            return await ReadAsync(await counter.PostAsJsonAsync($"/api/admin/deposits/{depositId}/refunds",
                new { requestId = Guid.NewGuid(), soTien = amount, lyDo = "Hoàn cọc dư sau đón sớm" }), expected);
        }

        // Shortcut to READY: these tests are about the money, not the care flow.
        public async Task FinishCareAsync(int bookingId)
        {
            await using var db = Database();
            foreach (var pet in await db.ChiTietDonSet.Include(x => x.DichVuTrongDonChiTietDonItems)
                .Where(x => x.DonDatLichId == bookingId && x.TrangThaiChamSoc != PetCareState.CANCELLED).ToListAsync())
            {
                pet.TrangThaiChamSoc = PetCareState.READY;
                pet.ReadyAt = DuringMorningShift;
                foreach (var line in pet.DichVuTrongDonChiTietDonItems) (line.TrangThai, line.HoanTatAt) = (OrderServiceState.HOAN_TAT, DuringMorningShift);
            }
            await db.SaveChangesAsync();
        }

        public async Task<JsonNode> InvoiceAsync(int bookingId) => await ReadAsync(await counter.PostAsJsonAsync(
            $"/api/internal/bookings/{bookingId}/invoices", new { requestId = Guid.NewGuid() }), HttpStatusCode.Created);

        // Moves the clock to the morning after the given number of nights, then stops the stay (E47).
        public async Task<JsonNode> CancelPetAsync(int bookingId, string pet, int stayed, HttpStatusCode expected = HttpStatusCode.OK)
        {
            clock.UtcNow = DuringMorningShift.AddDays(stayed);
            await using var db = Database();
            var petId = await db.ChiTietDonSet.Where(x => x.DonDatLichId == bookingId && x.TenPetSnapshot == pet).Select(x => x.Id).SingleAsync();
            return await ReadAsync(await counter.PostAsJsonAsync($"/api/admin/booking-pets/{petId}/cancel",
                new { requestId = Guid.NewGuid(), lyDo = "Tiệm dừng lưu trú", soDemDaO = stayed, maThanhPhanDaLam = Array.Empty<int>() }), expected);
        }

        public async Task CareAsync(int bookingId, string action) => await PostFormAsync(
            $"/api/internal/booking-pets/{await OnlyPetAsync(bookingId)}/care-actions",
            new { requestId = Guid.NewGuid(), hanhDong = action }, "anhThanhPham");

        public async Task HandoverAsync(int bookingId) => await ReadAsync(await counter.PostAsJsonAsync(
            $"/api/internal/booking-pets/{await OnlyPetAsync(bookingId)}/handover", new { requestId = Guid.NewGuid(), xacNhanDaNhan = true }));

        public async Task AddBathAsync(int bookingId, int day, int shift, HttpStatusCode expected) => await ReadAsync(await counter.PostAsJsonAsync(
            $"/api/internal/booking-pets/{await OnlyPetAsync(bookingId)}/extra-services",
            new { requestId = Guid.NewGuid(), maDichVu = bathId, maKhungGio = slots[day, shift], lyDo = "Khách yêu cầu thêm" }), expected);

        public async Task<(int Seats, int Minutes)> SpaShiftAsync(int day = 0)
        {
            await using var db = Database();
            var id = slots[day, 0];
            var slot = await db.KhungGioDatLichSet.AsNoTracking().SingleAsync(x => x.Id == id);
            return (slot.SlotDaDat, slot.PhutDaGiu);
        }

        private async Task<int> OnlyPetAsync(int bookingId)
        {
            await using var db = Database();
            return await db.ChiTietDonSet.Where(x => x.DonDatLichId == bookingId).Select(x => x.Id).SingleAsync();
        }

        public async Task ReturnCancelledPetBeforePaymentAsync(int bookingId)
        {
            var petId = await OnlyPetAsync(bookingId);
            await ReadAsync(await counter.PostAsJsonAsync($"/api/internal/booking-pets/{petId}/return-cancelled",
                new { requestId = Guid.NewGuid(), traTruocQuyetToan = true, lyDo = "Khách đón bé trước" }));
        }

        public async Task CheckoutAsync(JsonNode invoice) => await ReadAsync(await counter.PostAsJsonAsync(
            $"/api/internal/invoices/{(int)invoice["maHoaDon"]!}/checkout",
            new { requestId = Guid.NewGuid(), soTienThucNhan = (decimal)invoice["conPhaiTra"]!, soTienDaTraLai = 0m, phuongThuc = "CASH" }));

        public async Task<(decimal Total, BookingState State)> BookingAsync(int bookingId)
        {
            await using var db = Database();
            var booking = await db.DonDatLichSet.AsNoTracking().SingleAsync(x => x.Id == bookingId);
            return (booking.TongTamTinh, booking.TrangThai);
        }

        public async Task AssertLinesAddUpAsync(int bookingId, JsonNode invoice)
        {
            await using var db = Database();
            var quoted = await db.DonDatLichSet.Where(x => x.Id == bookingId).Select(x => x.TongTamTinh).SingleAsync();
            Assert.Equal((quoted, quoted), ((decimal)invoice["tongTien"]!, Lines(invoice).Sum(line => (decimal)line["thanhTien"]!)));
        }

        private async Task CheckinAsync(int petId, decimal weight)
        {
            await using var db = Database();
            var caregiver = await db.DangKyCaSet.Where(x => x.TrangThai == ShiftRegistrationState.APPROVED).Select(x => x.NhanVienId).FirstAsync();
            await PostFormAsync($"/api/internal/booking-pets/{petId}/check-in", new
            {
                requestId = Guid.NewGuid(), canNangThucTe = weight, maNhanVien = caregiver, tinhTrangLong = new[] { "LONG_DAI" },
                ghiChuSucKhoe = "Bé khỏe mạnh", quyetDinhGia = "SIZE_THUC_TE", xacNhanKhach = true
            }, "anhTiepNhan");
        }

        private async Task<JsonNode> PostFormAsync(string url, object payload, string photoField,
            HttpClient? sender = null, HttpStatusCode expected = HttpStatusCode.OK)
        {
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"), "payload");
            var photo = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
            photo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(photo, photoField, "pet.png");
            return await ReadAsync(await (sender ?? counter).PostAsync(url, form), expected);
        }

        public async ValueTask DisposeAsync()
        {
            admin.Dispose();
            counter.Dispose();
            await host.DisposeAsync();
            await fixture.DisposeAsync();
        }
    }

    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, body);
        var json = JsonNode.Parse(body)!;
        return response.IsSuccessStatusCode ? json["data"]! : json;
    }
}
