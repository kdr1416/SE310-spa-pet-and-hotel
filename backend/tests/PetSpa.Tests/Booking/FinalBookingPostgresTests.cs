using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PetSpa.Api.Services.Identity;
using PetSpa.Core.DTOs.Booking;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Care;
using PetSpa.Tests.Foundation;

namespace PetSpa.Tests.Booking;

public sealed class FinalBookingPostgresTests
{
    private const string Bookings = "/api/internal/bookings";
    private static readonly JsonSerializerOptions WithoutNulls = new(JsonSerializerDefaults.Web)
        { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    private static readonly DateOnly Day = new(2035, 1, 1);
    // The seeded booking starts at 08:00 in Vietnam on Day.
    private static readonly DateTimeOffset DayBefore = new(2034, 12, 31, 5, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset DuringMorningShift = new(2035, 1, 1, 1, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task ActiveFee_BlocksPublicAndInternalCancel_UntilTheFeeIsCancelled()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        using var customer = fixture.Host.CreateClient();
        Func<DonDatLich, Task<HttpResponseMessage>>[] cancels =
            [booking => PublicCancelAsync(customer, booking), booking => CancelAsync(admin, booking.Id)];

        foreach (var cancel in cancels)
        {
            var booking = await AddConfirmedAsync(fixture, paidDeposit: true);
            var fee = await ReadAsync(await AddFeeAsync(admin, booking.Id), HttpStatusCode.Created);
            var before = await SnapshotAsync(fixture, booking.Id);

            await AssertConflictAsync(await cancel(booking), "INVALID_TRANSITION");
            Assert.Equal(before, await SnapshotAsync(fixture, booking.Id));
            Assert.DoesNotContain("CANCEL", await PublicActionsAsync(customer, booking));

            await ReadAsync(await admin.PostAsJsonAsync($"/api/internal/fees/{(int)fee["maPhuPhi"]!}/cancel",
                new { requestId = Guid.NewGuid(), lyDo = "Thu nhầm phụ phí" }));
            Assert.Contains("CANCEL", await PublicActionsAsync(customer, booking));
            Assert.Equal("CANCELLED", (string?)(await ReadAsync(await cancel(booking)))["trangThai"]);
            await using var db = fixture.Database.CreateContext();
            Assert.Equal(45_000m, (await db.HoanCocSet.SingleAsync(x => x.TienCoc.DonDatLichId == booking.Id)).SoTien);
        }
    }

    [Fact]
    public async Task PublicCancelAndNewFee_AreSerialized_InBothOrders()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        using var customer = fixture.Host.CreateClient();
        foreach (var cancelFirst in new[] { true, false })
        {
            var booking = await AddConfirmedAsync(fixture, paidDeposit: true);
            var cancel = () => PublicCancelAsync(customer, booking);
            var addFee = () => AddFeeAsync(admin, booking.Id);
            var (winner, loser) = await RaceAsync(fixture, "don_dat_lich", booking.Id,
                cancelFirst ? cancel : addFee, cancelFirst ? addFee : cancel);

            Assert.True(winner.IsSuccessStatusCode, await winner.Content.ReadAsStringAsync());
            await AssertConflictAsync(loser, "INVALID_TRANSITION");
            await using var db = fixture.Database.CreateContext();
            Assert.Equal(cancelFirst ? BookingState.CANCELLED : BookingState.CONFIRMED,
                (await db.DonDatLichSet.SingleAsync(x => x.Id == booking.Id)).TrangThai);
            Assert.Equal(cancelFirst ? 0 : 1, await db.PhuPhiSet.CountAsync(x => x.DonDatLichId == booking.Id));
            Assert.Equal(cancelFirst ? 1 : 0, await db.HoanCocSet.CountAsync(x => x.TienCoc.DonDatLichId == booking.Id));
        }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task CheckinAndCancelOrReschedule_AreSerialized_InBothOrders(bool cancel, bool checkinFirst)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DuringMorningShift);
        await using var host = CareTestSupport.Configure(fixture.Host, clock: new CareTestSupport.Clock(DuringMorningShift));
        using var admin = await fixture.AdminClientAsync();
        using var care = host.CreateClient();
        care.DefaultRequestHeaders.Authorization = admin.DefaultRequestHeaders.Authorization;
        var booking = await AddConfirmedAsync(fixture);
        var (morning, afternoon) = await SlotIdsAsync(fixture);
        var checkin = () => CheckinAsync(fixture, care, booking.ChiTietDonDonDatLichItems.Single().Id);
        var change = () => cancel ? CancelAsync(admin, booking.Id) : RescheduleAsync(admin, booking.Id, afternoon, Day);
        var (winner, loser) = await RaceAsync(fixture, "don_dat_lich", booking.Id,
            checkinFirst ? checkin : change, checkinFirst ? change : checkin);

        Assert.True(winner.IsSuccessStatusCode, await winner.Content.ReadAsStringAsync());
        await using var db = fixture.Database.CreateContext();
        var saved = await db.DonDatLichSet.Include(x => x.ChiTietDonDonDatLichItems).SingleAsync(x => x.Id == booking.Id);
        var seats = await db.KhungGioDatLichSet.ToDictionaryAsync(x => x.Id, x => (x.SlotDaDat, x.PhutDaGiu));
        if (checkinFirst)
        {
            await AssertConflictAsync(loser, "INVALID_TRANSITION");
            Assert.Equal(BookingState.IN_PROGRESS, saved.TrangThai);
            Assert.Equal((1, 60), seats[morning]);
            Assert.Equal((0, 0), seats[afternoon]);
        }
        else if (cancel)
        {
            await AssertConflictAsync(loser, "INVALID_TRANSITION");
            Assert.Equal(BookingState.CANCELLED, saved.TrangThai);
            Assert.Null(saved.ChiTietDonDonDatLichItems.Single().CheckInAt);
            Assert.Equal((0, 0), seats[morning]);
        }
        else
        {
            await AssertConflictAsync(loser, "INVALID_TRANSITION");
            Assert.Null(saved.ChiTietDonDonDatLichItems.Single().CheckInAt);
            Assert.Equal(afternoon, saved.KhungGioId);
            Assert.Equal((0, 0), seats[morning]);
            Assert.Equal((1, 60), seats[afternoon]);
        }
    }

    [Fact]
    public async Task Reschedule_RejectsHotelAndUnmappableSpa_WithoutChangingAnything()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        var (_, afternoon) = await SlotIdsAsync(fixture);
        foreach (var (nights, requested) in new[] { (1, 3), (3, 1), (3, 3) })
        {
            var hotel = await AddConfirmedAsync(fixture, hotel: true, paidDeposit: true, change: booking =>
            {
                booking.KetThucDuKien = booking.BatDauDuKien.AddDays(nights);
                booking.ChiTietDonDonDatLichItems.Single().SoDemChot = nights;
            });
            await AssertRejectedAsync(hotel.Id, Day.AddDays(requested), "INVALID_TRANSITION");
        }

        var twoShifts = await AddConfirmedAsync(fixture, change: booking =>
        {
            var pet = booking.ChiTietDonDonDatLichItems.Single();
            var line = pet.DichVuTrongDonChiTietDonItems.Single();
            pet.DichVuTrongDonChiTietDonItems.Add(new DichVuTrongDon
            {
                RequestId = Guid.NewGuid(), DichVuId = line.DichVuId, KhungGioId = afternoon,
                TenSnapshot = "Buổi chiều", ThoiLuongSnapshot = 30
            });
        });
        await AssertRejectedAsync(twoShifts.Id, Day, "INVALID_TRANSITION");

        // One caregiver covers 240 minutes, even when the slot ceiling is higher.
        await using (var db = fixture.Database.CreateContext())
            await db.KhungGioDatLichSet.Where(x => x.Id == afternoon).ExecuteUpdateAsync(slots =>
                slots.SetProperty(x => x.TranPhut, 480).SetProperty(x => x.PhutDaGiu, 240));
        var spa = await AddConfirmedAsync(fixture);
        await AssertRejectedAsync(spa.Id, Day, "CAPACITY_EXCEEDED");

        async Task AssertRejectedAsync(int bookingId, DateOnly checkout, string code)
        {
            var before = await SnapshotAsync(fixture, bookingId);
            await AssertConflictAsync(await RescheduleAsync(admin, bookingId, afternoon, checkout), code);
            Assert.Equal(before, await SnapshotAsync(fixture, bookingId));
        }
    }

    [Fact]
    public async Task Reschedule_SingleShiftSpa_MovesOnce_AndReplayWinsOverTheHotelGuard()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        var (morning, afternoon) = await SlotIdsAsync(fixture);
        var booking = await AddConfirmedAsync(fixture);
        var requestId = Guid.NewGuid();
        var moved = await ReadAsync(await RescheduleAsync(admin, booking.Id, afternoon, Day, requestId));

        await using (var db = fixture.Database.CreateContext())
        {
            Assert.Equal(await db.KhungGioDatLichSet.Where(x => x.Id == afternoon).Select(x => x.CaLamViec.TenCa).SingleAsync(),
                (string?)moved["thuCung"]![0]!["dichVu"]![0]!["tenCa"]);
            var roomId = await db.LoaiPhongSet.Select(x => x.Id).FirstAsync();
            await db.ChiTietDonSet.Where(x => x.DonDatLichId == booking.Id)
                .ExecuteUpdateAsync(pets => pets.SetProperty(x => x.LoaiPhongId, roomId));
        }
        await ReadAsync(await RescheduleAsync(admin, booking.Id, afternoon, Day, requestId));
        await AssertConflictAsync(await RescheduleAsync(admin, booking.Id, morning, Day), "INVALID_TRANSITION");

        await using var verify = fixture.Database.CreateContext();
        var slots = await verify.KhungGioDatLichSet.ToDictionaryAsync(x => x.Id, x => (x.SlotDaDat, x.PhutDaGiu));
        Assert.Equal((0, 0), slots[morning]);
        Assert.Equal((1, 60), slots[afternoon]);
        Assert.Equal(afternoon, (await verify.DichVuTrongDonSet.SingleAsync()).KhungGioId);
        Assert.Single(await verify.EmailOutboxSet.ToListAsync());
    }

    [Theory]
    [InlineData(9, 0)]   // Last seat, enough minutes.
    [InlineData(3, 180)] // Last minutes, enough seats.
    public async Task Reschedule_TwoBookingsForTheLastSpaCapacity_OnlyOneCommits(int seats, int minutes)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        var (morning, afternoon) = await SlotIdsAsync(fixture);
        var first = await AddConfirmedAsync(fixture);
        var second = await AddConfirmedAsync(fixture);
        await using (var db = fixture.Database.CreateContext())
            await db.KhungGioDatLichSet.Where(x => x.Id == afternoon).ExecuteUpdateAsync(slots =>
                slots.SetProperty(x => x.SlotDaDat, seats).SetProperty(x => x.PhutDaGiu, minutes));

        var (winner, loser) = await RaceAsync(fixture, "khung_gio_dat_lich", afternoon,
            () => RescheduleAsync(admin, first.Id, afternoon, Day),
            () => RescheduleAsync(admin, second.Id, afternoon, Day));

        await ReadAsync(winner);
        await AssertConflictAsync(loser, "CAPACITY_EXCEEDED");
        await using var verify = fixture.Database.CreateContext();
        var saved = await verify.KhungGioDatLichSet.ToDictionaryAsync(x => x.Id, x => (x.SlotDaDat, x.PhutDaGiu));
        Assert.Equal((1, 60), saved[morning]);
        Assert.Equal((seats + 1, minutes + 60), saved[afternoon]);
        Assert.Equal(first.Id, (await verify.EmailOutboxSet.SingleAsync()).DonDatLichId);
    }

    [Fact]
    public async Task HotelCreate_RejectsTheWholeStayWhenOneNightIsFull_AndNeverUsesSpaCapacity()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        using var customer = fixture.Host.CreateClient();
        var (morning, _) = await SlotIdsAsync(fixture);
        int roomId;
        await using (var db = fixture.Database.CreateContext())
        {
            var settings = await db.CauHinhHeThongSet.SingleAsync(x => x.Khoa == "EXTENSION_SETTINGS");
            settings.GiaTri = """{"otpEmail":false,"cocHotel":false,"giuCho":false}""";
            var room = await db.LoaiPhongSet.SingleAsync(x => x.TenPhong == "Phòng Tiêu Chuẩn");
            roomId = room.Id;
            for (var i = 0; i < room.SoLuongPhong; i++)
            {
                var middle = await fixture.AddBookingAsync(db, spa: false, roomId: roomId, deposit: false);
                middle.BatDauDuKien = middle.BatDauDuKien.AddDays(1);
                middle.KetThucDuKien = middle.BatDauDuKien.AddDays(1);
            }
            db.NgayNghiSet.Add(new NgayNghi { Ngay = Day.AddDays(1), LyDo = "Nghỉ lễ giữa kỳ",
                TaoBoiId = await db.NhanVienSet.Where(x => x.TenDangNhap == "admin").Select(x => x.Id).SingleAsync() });
            await db.SaveChangesAsync();
        }

        (HttpClient Client, string Route)[] entries = [(customer, "/api/bookings"), (admin, Bookings)];
        foreach (var (client, route) in entries)
            await AssertConflictAsync(await client.PostAsJsonAsync(route, Stay(), WithoutNulls), "CAPACITY_EXCEEDED");
        await using (var db = fixture.Database.CreateContext())
        {
            Assert.Equal(5, await db.DonDatLichSet.CountAsync());
            await db.DonDatLichSet.ExecuteUpdateAsync(x => x.SetProperty(b => b.TrangThai, BookingState.CANCELLED));
        }

        foreach (var (client, route) in entries)
            await ReadAsync(await client.PostAsJsonAsync(route, Stay(), WithoutNulls), HttpStatusCode.Created);
        await using var verify = fixture.Database.CreateContext();
        var slot = await verify.KhungGioDatLichSet.SingleAsync(x => x.Id == morning);
        Assert.Equal((0, 0), (slot.SlotDaDat, slot.PhutDaGiu));

        BookingCreate Stay() => new(Guid.NewGuid(), new Contact("Khách Hotel", "0901234567", "hotel@example.test"),
            morning, Day.AddDays(3), [new PetSelection(4m, [], TenThuCung: "Milo", LoaiPet: "CHO", MaLoaiPhong: roomId)]);
    }

    [Fact]
    public async Task HotelCreate_TwoSameDayStaysForTheLastRoom_OnlyOneIsCreated()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var customer = fixture.Host.CreateClient();
        var (morning, afternoon) = await SlotIdsAsync(fixture);
        int roomId;
        await using (var db = fixture.Database.CreateContext())
        {
            var settings = await db.CauHinhHeThongSet.SingleAsync(x => x.Khoa == "EXTENSION_SETTINGS");
            settings.GiaTri = """{"otpEmail":false,"cocHotel":false,"giuCho":false}""";
            var room = await db.LoaiPhongSet.SingleAsync(x => x.TenPhong == "Phòng Tiêu Chuẩn");
            room.SoLuongPhong = 1;
            roomId = room.Id;
            await db.SaveChangesAsync();
        }

        foreach (var (intake, checkout) in new (int, int?)[] { (morning, null), (afternoon, morning) })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await CheckAsync(intake, checkout)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await CreateAsync("0901234567", intake, checkout)).StatusCode);
        }
        var night = Assert.Single((await ReadAsync(await CheckAsync(morning, afternoon)))["phong"]!.AsArray());
        Assert.Equal(("2035-01-01", 1), ((string?)night!["ngay"], (int)night["suatConLai"]!));

        // Different intake shifts, so only the room type lock can put the two requests in order.
        var (winner, loser) = await RaceAsync(fixture, "loai_phong", roomId,
            () => CreateAsync("0901234567", morning, morning),
            () => CreateAsync("0907654321", afternoon, afternoon));

        await ReadAsync(winner, HttpStatusCode.Created);
        await AssertConflictAsync(loser, "CAPACITY_EXCEEDED");
        var full = await ReadAsync(await CheckAsync(afternoon, afternoon));
        Assert.Equal((false, "Phòng Tiêu Chuẩn ngày 01/01/2035 không đủ chỗ."), ((bool)full["coTheDat"]!, (string?)full["lyDo"]));
        await using var verify = fixture.Database.CreateContext();
        Assert.Equal(0, (await verify.ChiTietDonSet.SingleAsync()).SoDemChot);

        Task<HttpResponseMessage> CheckAsync(int intake, int? checkout) => customer.PostAsJsonAsync("/api/availability",
            new { maKhungGio = intake, ngayTra = Day, maKhungGioTra = checkout, thuCung = new[] { new { maLoaiPhong = roomId } } });
        Task<HttpResponseMessage> CreateAsync(string phone, int intake, int? checkout) => customer.PostAsJsonAsync("/api/bookings",
            new BookingCreate(Guid.NewGuid(), new Contact("Khách Hotel", phone, "hotel@example.test"), intake, Day,
                [new PetSelection(4m, [], TenThuCung: "Milo", LoaiPet: "CHO", MaLoaiPhong: roomId)], MaKhungGioTra: checkout), WithoutNulls);
    }

    [Fact]
    public async Task HotelCreate_WithoutSpaAtIntake_NeedsOpenShifts_ButNoCaregiver()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        var stay = await StayAsync(fixture, admin, days: 2);
        await using var db = fixture.Database.CreateContext();
        await db.DangKyCaSet.ExecuteDeleteAsync();
        int intake = stay.Slots[0, 0], checkout = stay.Slots[1, 1];

        var available = await ReadAsync(await stay.CheckAsync(intake, 1, checkout, []));
        Assert.Equal((true, 10, 0), ((bool)available["coTheDat"]!, (int)available["slotConLai"]!, (int)available["phutConLai"]!));
        await ReadAsync(await stay.CreateAsync(intake, 1, checkout, []), HttpStatusCode.Created);

        foreach (var (closed, field) in new[] { (intake, "maKhungGio"), (checkout, "maKhungGioTra") })
        {
            await db.KhungGioDatLichSet.ExecuteUpdateAsync(slots => slots.SetProperty(x => x.MoNhanKhach, x => x.Id != closed));
            await AssertConflictAsync(await stay.CheckAsync(intake, 1, checkout, []), "CAPACITY_EXCEEDED");
            var rejected = await stay.CreateAsync(intake, 1, checkout, []);
            await AssertConflictAsync(rejected, "CAPACITY_EXCEEDED");
            Assert.Equal(field, Assert.Single(await ErrorsAsync(rejected)).Field);
        }
        Assert.Equal(1, await db.DonDatLichSet.CountAsync());
    }

    [Theory]
    [InlineData(Bookings, false, false, "CONFIRMED")]
    [InlineData(Bookings, true, false, "CONFIRMED")]
    [InlineData(Bookings, true, true, "PENDING")]      // The deposit still has to be collected first.
    [InlineData("/api/bookings", false, false, "PENDING")]
    public async Task CounterCreate_IsConfirmedByItsCreator_UnlessADepositIsDue(string route, bool hotel, bool deposit, string state)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        var stay = await StayAsync(fixture, admin, days: 2);
        await using var db = fixture.Database.CreateContext();
        if (deposit)
            await db.CauHinhHeThongSet.Where(x => x.Khoa == "EXTENSION_SETTINGS").ExecuteUpdateAsync(x =>
                x.SetProperty(row => row.GiaTri, """{"otpEmail":false,"cocHotel":true,"giuCho":true}"""));
        var requestId = Guid.NewGuid();
        Task<HttpResponseMessage> CreateAsync() => hotel
            ? stay.CreateAsync(stay.Slots[0, 0], 1, stay.Slots[1, 1], [], route: route, requestId: requestId)
            : stay.CreateAsync(stay.Slots[0, 0], 0, null, [stay.Bath(0, 0)], hotel: false, route: route, requestId: requestId);

        Assert.Equal(state, (string?)(await ReadAsync(await CreateAsync(), HttpStatusCode.Created))["trangThai"]);
        var replay = await CreateAsync();
        Assert.True(replay.IsSuccessStatusCode, await replay.Content.ReadAsStringAsync());
        Assert.Equal(state, (string?)JsonNode.Parse(await replay.Content.ReadAsStringAsync())!["data"]!["trangThai"]);

        var saved = await db.DonDatLichSet.AsNoTracking().SingleAsync();
        Assert.Equal(state, saved.TrangThai.ToString());
        Assert.Equal(route == Bookings, saved.TaoBoiId is not null);
        Assert.Equal(state == "CONFIRMED" ? saved.TaoBoiId : null, saved.DuyetBoiId);
        Assert.Equal(state == "CONFIRMED", saved.DuyetAt is not null);
        Assert.Equal(["BOOKING_CREATED"], await db.EmailOutboxSet.Select(x => x.Loai).ToListAsync());
    }

    [Fact]
    public async Task HotelStay_RejectsBadlyPlacedSpaSessions_AtCheckAndCreate()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        var stay = await StayAsync(fixture, admin, days: 10);
        int intake = stay.Slots[0, 0], checkout = stay.Slots[9, 0];
        object[][] invalid =
        [
            [stay.Bath(9, 1)],                       // After the return shift on the return day.
            [stay.Bath(1, 0), stay.Bath(1, 1)],      // Same package twice in one day.
            [stay.Bath(0, 0), stay.Bath(8, 0)],      // Eight days apart.
            [stay.Combo(0, 0), stay.Combo(8, 0)],
            [stay.Combo(1, 0), stay.Bath(1, 1)]      // Combo and a single service on one day.
        ];
        foreach (var sessions in invalid)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await stay.CheckAsync(intake, 9, checkout, sessions)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await stay.CreateAsync(intake, 9, checkout, sessions)).StatusCode);
        }
        await using var db = fixture.Database.CreateContext();
        Assert.False(await db.DonDatLichSet.AnyAsync());
        Assert.False(await db.KhungGioDatLichSet.AnyAsync(x => x.SlotDaDat != 0 || x.PhutDaGiu != 0));

        object[] valid = [stay.Bath(8, 0), stay.Bath(0, 0), stay.Bath(1, 1), stay.Combo(2, 0), stay.Combo(9, 0)];
        Assert.True((bool)(await ReadAsync(await stay.CheckAsync(intake, 9, checkout, valid)))["coTheDat"]!);
        await ReadAsync(await stay.CreateAsync(intake, 9, checkout, valid), HttpStatusCode.Created);
        Assert.Equal(5, await db.DichVuTrongDonSet.CountAsync());
    }

    [Fact]
    public async Task HotelStay_NamesEveryFullSessionAndNight_AndSavesNothing()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        var stay = await StayAsync(fixture, admin, days: 4);
        int intake = stay.Slots[0, 0], fullSlot = stay.Slots[1, 0];
        await using var db = fixture.Database.CreateContext();
        await db.LoaiPhongSet.Where(x => x.Id == stay.RoomId).ExecuteUpdateAsync(x => x.SetProperty(r => r.SoLuongPhong, 1));
        await db.KhungGioDatLichSet.Where(x => x.Id == fullSlot).ExecuteUpdateAsync(x => x.SetProperty(s => s.SlotDaDat, 10));
        var other = await fixture.AddBookingAsync(db, spa: false, roomId: stay.RoomId, deposit: false);
        other.BatDauDuKien = other.BatDauDuKien.AddDays(2);
        other.KetThucDuKien = other.BatDauDuKien.AddDays(1);
        other.ChiTietDonDonDatLichItems.Single().SoDemChot = 1;
        await db.SaveChangesAsync();
        object[] sessions = [stay.Bath(0, 0), stay.Bath(1, 0)];

        var check = await ReadAsync(await stay.CheckAsync(intake, 3, null, sessions));
        Assert.False((bool)check["coTheDat"]!);
        Assert.Equal((10, 240), ((int)check["slotConLai"]!, (int)check["phutConLai"]!));
        Assert.Equal([1, 1, 0], check["phong"]!.AsArray().Select(night => (int)night!["suatConLai"]!));
        Assert.Contains("Ca Sáng ngày 02/01/2035", (string?)check["lyDo"]);
        Assert.Contains("Phòng Tiêu Chuẩn đêm 03/01/2035", (string?)check["lyDo"]);

        foreach (var route in new[] { Bookings, "/api/bookings" })
        {
            var rejected = await stay.CreateAsync(intake, 3, null, sessions, route: route);
            await AssertConflictAsync(rejected, "CAPACITY_EXCEEDED");
            Assert.Equal([("thuCung[0].dichVu[1].maKhungGio", "Ca Sáng ngày 02/01/2035"), ("thuCung[0].maLoaiPhong", "Phòng Tiêu Chuẩn đêm 03/01/2035")],
                (await ErrorsAsync(rejected)).Select(error => (error.Field, error.Message[..error.Message.IndexOfAny([':', 'k'])].Trim())));
        }
        Assert.Equal(1, await db.DonDatLichSet.CountAsync());
        Assert.Equal(new { SlotDaDat = 0, PhutDaGiu = 0 }, await db.KhungGioDatLichSet.Where(x => x.Id == intake).Select(x => new { x.SlotDaDat, x.PhutDaGiu }).SingleAsync());

        // A holiday inside the stay only blocks the Spa session of that day.
        await db.KhungGioDatLichSet.Where(x => x.Id == fullSlot).ExecuteUpdateAsync(x => x.SetProperty(s => s.SlotDaDat, 0));
        await db.ChiTietDonSet.ExecuteUpdateAsync(x => x.SetProperty(p => p.LoaiPhongId, (int?)null));
        db.NgayNghiSet.Add(new NgayNghi { Ngay = Day.AddDays(1), LyDo = "Nghỉ lễ",
            TaoBoiId = await db.NhanVienSet.Where(x => x.TenDangNhap == "admin").Select(x => x.Id).SingleAsync() });
        await db.SaveChangesAsync();
        await AssertConflictAsync(await stay.CheckAsync(intake, 3, null, sessions), "CAPACITY_EXCEEDED");
        await AssertConflictAsync(await stay.CreateAsync(intake, 3, null, sessions), "CAPACITY_EXCEEDED");
        await ReadAsync(await stay.CreateAsync(intake, 3, null, [stay.Bath(0, 0)]), HttpStatusCode.Created);
    }

    [Fact]
    public async Task HotelCreate_ValidatesPrivateCare()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        var stay = await StayAsync(fixture, admin, days: 2);
        var intake = stay.Slots[0, 0];
        object[] invalid =
        [
            new { viec = Array.Empty<string>() },
            new { ghiChuThuoc = "Thuốc A, 1 viên" },
            new { viec = new[] { "TAM_NANG" } },
            new { viec = new[] { "AN_RIENG", "AN_RIENG" } },
            new { viec = new[] { "UONG_THUOC" } },
            new { viec = new[] { "UONG_THUOC" }, ghiChuThuoc = "   " },
            new { viec = new[] { "UONG_THUOC" }, ghiChuThuoc = new string('a', 501) },
            new { viec = new[] { "AN_RIENG" }, phiMoiDem = 1 }
        ];
        foreach (var care in invalid)
            Assert.Equal(HttpStatusCode.BadRequest, (await stay.CreateAsync(intake, 1, null, [], care)).StatusCode);
        var allowed = new { viec = new[] { "UONG_THUOC", "AN_RIENG", "DAO_CHOI", "THEO_DOI_SAT" }, ghiChuThuoc = "Thuốc A, 1 viên mỗi tối" };
        Assert.Equal(HttpStatusCode.BadRequest,
            (await stay.CreateAsync(intake, 0, null, [stay.Bath(0, 0)], allowed, hotel: false)).StatusCode);
        await using var db = fixture.Database.CreateContext();
        Assert.False(await db.DonDatLichSet.AnyAsync());

        await ReadAsync(await stay.CreateAsync(intake, 1, null, [], allowed), HttpStatusCode.Created);
        await ReadAsync(await stay.CreateAsync(intake, 1, null, [], new { viec = new[] { "DAO_CHOI" } }), HttpStatusCode.Created);
    }

    [Fact]
    public async Task HotelCreate_FreezesTheSpecPrices_AndCheckinKeepsTheTotal()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        await using var host = CareTestSupport.Configure(fixture.Host, clock: new CareTestSupport.Clock(DuringMorningShift));
        using var admin = await fixture.AdminClientAsync();
        using var care = host.CreateClient();
        care.DefaultRequestHeaders.Authorization = admin.DefaultRequestHeaders.Authorization;
        using var visitor = host.CreateClient();
        var stay = await StayAsync(fixture, admin, days: 8);
        await using (var db = fixture.Database.CreateContext())
        {
            (await db.CauHinhHeThongSet.SingleAsync(x => x.Khoa == "EXTENSION_SETTINGS")).GiaTri =
                """{"otpEmail":false,"cocHotel":true,"giuCho":true}""";
            (await db.LoaiPhongSet.SingleAsync(x => x.Id == stay.RoomId)).SoLuongPhong = 10;
            await db.SaveChangesAsync();
        }
        var privateCare = new { viec = new[] { "UONG_THUOC", "DAO_CHOI" }, ghiChuThuoc = "Thuoc A 1 vien" };
        object[] none = [];
        // Return shift 0 ends at 12:00 and shift 1 at 17:30; null keeps the intake shift's end. Amounts come from spec 24/12, section 3.3.
        (string Case, int Nights, int? ReturnShift, object[] Sessions, object? Care, decimal Total, decimal Deposit)[] cases =
        [
            ("V1", 7, 0, [stay.Bath(0, 0), stay.Bath(3, 0), stay.Bath(6, 0)], privateCare, 2_550_000m, 765_000m),
            ("V2", 0, 0, none, null, 125_000m, 37_500m),
            ("V3", 0, 1, none, privateCare, 175_000m, 52_500m),
            ("V4", 2, 1, none, null, 625_000m, 187_500m),
            ("V6", 0, 0, [stay.Combo(0, 0)], null, 745_000m, 223_500m),
            ("V7", 3, 1, none, privateCare, 1_025_000m, 307_500m),
            ("old client", 2, null, none, null, 500_000m, 150_000m)
        ];
        foreach (var x in cases)
        {
            var requestId = Guid.NewGuid();
            var weight = x.Case == "V6" ? 20m : 4m; // The 620,000 combo price is for the 15-25 kg band.
            int? returnSlot = x.ReturnShift is { } shift ? stay.Slots[x.Nights, shift] : null;
            var create = () => stay.CreateAsync(stay.Slots[0, 0], x.Nights, returnSlot, x.Sessions, x.Care, requestId: requestId, weight: weight);
            var created = await create();
            var replay = await create();
            var id = (int)(await ReadAsync(created, HttpStatusCode.Created))["maDon"]!;
            Assert.Equal(id, (int)(await ReadAsync(replay))["maDon"]!);

            await using var db = fixture.Database.CreateContext();
            var booking = await db.DonDatLichSet.Include(b => b.ChiTietDonDonDatLichItems).Include(b => b.TienCocDonDatLich).SingleAsync(b => b.Id == id);
            var pet = booking.ChiTietDonDonDatLichItems.Single();
            Assert.Equal((x.Case, x.Total, x.Deposit), (x.Case, booking.TongTamTinh, booking.TienCocDonDatLich!.SoTienYeuCau));
            Assert.Equal((x.Case, returnSlot, x.Nights, 250_000m), (x.Case, booking.CaTraId, pet.SoDemChot, pet.GiaPhongCamKet));
            Assert.Equal(new DateTimeOffset(Day.AddDays(x.Nights), x.ReturnShift == 1 ? new TimeOnly(17, 30) : new TimeOnly(12, 0), TimeSpan.FromHours(7)), booking.KetThucDuKien);
            Assert.Equal(x.Care is null ? null : 50_000m, pet.PhiChamSocMoiDem);
            Assert.True(JsonNode.DeepEquals(JsonSerializer.SerializeToNode(x.Care), pet.ViecChamSoc is null ? null : JsonNode.Parse(pet.ViecChamSoc)), pet.ViecChamSoc);
            Assert.Equal(0.5m, (decimal?)JsonNode.Parse(booking.ChinhSachSnapshot)!["tyLePhuThuCaTra"]);
            // Frozen at booking: an admin moving the shift across 12:00 later must not change the invoice.
            Assert.Equal((x.Case, x.Case is "V4" or "V7"), (x.Case, (bool?)JsonNode.Parse(booking.ChinhSachSnapshot)!["coPhuThuCaTra"]));
            // The medicine note is internal: not in the create response, its replay, or the stored creationResponse.
            foreach (var json in new[] { await created.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync(), booking.ChinhSachSnapshot })
            {
                Assert.DoesNotContain("ghiChuThuoc", json, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("Thuoc A", json);
            }
            var estimate = await EstimateAsync(visitor, booking);
            Assert.Equal((x.Case, x.Total), (x.Case, estimate!.Sum(line => line.Amount)));
            if (x.Case == "V7")
                Assert.Equal([("Tiền phòng", 3, 250_000m, 750_000m), ("Phụ thu ca trả", 1, 125_000m, 125_000m), ("Chăm sóc riêng", 3, 50_000m, 150_000m)], estimate!);
            if (x.Case == "V3")
                Assert.Equal([("Tiền phòng (gửi trong ngày)", 1, 125_000m, 125_000m), ("Chăm sóc riêng", 1, 50_000m, 50_000m)], estimate!);

            booking.TrangThai = BookingState.CONFIRMED;
            booking.TienCocDonDatLich.TrangThaiYeuCau = DepositRequestState.DA_DAP_UNG;
            await db.SaveChangesAsync();
            await ReadAsync(await CheckinAsync(fixture, care, pet.Id, weight));
            db.ChangeTracker.Clear();
            var after = await db.ChiTietDonSet.Include(p => p.DonDatLich).SingleAsync(p => p.Id == pet.Id);
            Assert.Equal((x.Case, x.Total, x.Nights, 250_000m), (x.Case, after.DonDatLich.TongTamTinh, after.SoDemChot, after.GiaPhongChot));
            Assert.Equal(estimate, await EstimateAsync(visitor, booking));
        }

        var spa = (int)(await ReadAsync(await stay.CreateAsync(stay.Slots[0, 1], 0, null, [stay.Bath(0, 1)], hotel: false), HttpStatusCode.Created))["maDon"]!;
        await using var verify = fixture.Database.CreateContext();
        var spaOnly = await verify.DonDatLichSet.SingleAsync(b => b.Id == spa);
        Assert.Equal((150_000m, (int?)null), (spaOnly.TongTamTinh, spaOnly.CaTraId));
        Assert.False(JsonNode.Parse(spaOnly.ChinhSachSnapshot)!.AsObject().ContainsKey("tyLePhuThuCaTra"));
        Assert.False(JsonNode.Parse(spaOnly.ChinhSachSnapshot)!.AsObject().ContainsKey("coPhuThuCaTra"));
    }

    [Fact]
    public async Task TrackingEstimate_FollowsFees_HidesTheirReason_AndIsNullWhenItCannotMatchTheTotal()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        using var visitor = fixture.Host.CreateClient();
        var stay = await StayAsync(fixture, admin, days: 3);
        var created = await ReadAsync(await stay.CreateAsync(stay.Slots[0, 0], 2, null, [stay.Bath(1, 0)]), HttpStatusCode.Created);
        var id = (int)created["maDon"]!;
        await using var db = fixture.Database.CreateContext();
        var booking = await db.DonDatLichSet.Include(b => b.ChiTietDonDonDatLichItems).SingleAsync(b => b.Id == id);
        booking.TrangThai = BookingState.CONFIRMED;
        var creator = await db.NhanVienSet.Where(x => x.TenDangNhap == "admin").Select(x => x.Id).SingleAsync();
        booking.PhuPhiDonDatLichItems.Add(new PhuPhi { TenPhuPhi = "Phí đã hủy", SoTien = 70_000m,
            LyDo = "Nhập nhầm", TaoBoiId = creator, HuyAt = DayBefore });
        await db.SaveChangesAsync();
        await ReadAsync(await AddFeeAsync(admin, id), HttpStatusCode.Created);

        var lookup = await LookupAsync(visitor, booking);
        var lines = lookup["chiTietTamTinh"]!.AsArray();
        var petId = booking.ChiTietDonDonDatLichItems.Single().Id;
        var bathId = (int)created["thuCung"]![0]!["dichVu"]![0]!["maDichVuTrongDon"]!;
        Assert.Equal([(petId, bathId, 150_000m), (petId, null, 500_000m), (null, null, 20_000m)],
            lines.Select(x => ((int?)x!["maChiTietDon"], (int?)x["maDichVuTrongDon"], (decimal)x["thanhTien"]!)));
        Assert.Equal((decimal)lookup["tongTamTinh"]!, lines.Sum(x => (decimal)x!["thanhTien"]!));
        Assert.DoesNotContain("lyDo", lines.ToJsonString());

        // Neither a drifted total nor a booking without its frozen room price may break the lookup or show a wrong breakdown.
        await db.DonDatLichSet.Where(b => b.Id == id).ExecuteUpdateAsync(x => x.SetProperty(b => b.TongTamTinh, b => b.TongTamTinh + 1_000m));
        Assert.Null(await EstimateAsync(visitor, booking));
        await db.ChiTietDonSet.Where(p => p.Id == petId).ExecuteUpdateAsync(x => x.SetProperty(p => p.GiaPhongCamKet, (decimal?)null));
        Assert.Null(await EstimateAsync(visitor, booking));
    }

    [Fact]
    public async Task StayAvailability_CountsLikeBookingCreate_AndNamesNobody()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        using var visitor = fixture.Host.CreateClient();
        var stay = await StayAsync(fixture, admin, days: 3);
        await ReadAsync(await stay.CreateAsync(stay.Slots[0, 0], 0, stay.Slots[0, 1], [stay.Bath(0, 0)],
            new { viec = new[] { "UONG_THUOC" }, ghiChuThuoc = "Thuoc A 1 vien" }), HttpStatusCode.Created);
        int seats, minutes, rooms;
        await using (var db = fixture.Database.CreateContext())
        {
            var intakeId = stay.Slots[0, 0];
            var closedId = stay.Slots[2, 1];
            var intake = await db.KhungGioDatLichSet.SingleAsync(x => x.Id == intakeId);
            seats = intake.TongSlot - 1;
            rooms = (await db.LoaiPhongSet.SingleAsync(x => x.Id == stay.RoomId)).SoLuongPhong;
            (await db.KhungGioDatLichSet.SingleAsync(x => x.Id == closedId)).MoNhanKhach = false;
            db.NgayNghiSet.Add(new NgayNghi { Ngay = Day.AddDays(1), LyDo = "Nghỉ test",
                TaoBoiId = await db.NhanVienSet.Where(x => x.TenDangNhap == "admin").Select(x => x.Id).SingleAsync() });
            await db.SaveChangesAsync();
        }
        minutes = (int)(await ReadAsync(await stay.CheckAsync(stay.Slots[0, 0], 0, stay.Slots[0, 1], [])))["phutConLai"]!;

        var response = await visitor.GetAsync($"/api/stay-availability?tuNgay={Day:yyyy-MM-dd}&denNgay={Day.AddDays(3):yyyy-MM-dd}");
        var days = (await ReadAsync(response)).AsArray();

        Assert.Equal(Enumerable.Range(0, 4).Select(day => Day.AddDays(day).ToString("yyyy-MM-dd")), days.Select(day => (string?)day!["ngay"]));
        Assert.Equal([false, true, false, false], days.Select(day => (bool)day!["ngayNghi"]!));
        Assert.All(days, day => Assert.Equal(2, day!["ca"]!.AsArray().Count));
        Assert.Equal((stay.Slots[0, 0], true, seats, minutes), Shift(days[0]!["ca"]![0]!));
        Assert.Equal((stay.Slots[1, 0], false, 0, 0), Shift(days[1]!["ca"]![0]!));
        Assert.Equal((stay.Slots[2, 1], false, 0, 0), Shift(days[2]!["ca"]![1]!));
        Assert.Equal((null, false, 0, 0), Shift(days[3]!["ca"]![0]!));
        Assert.Equal([rooms - 1, rooms, rooms, rooms], days.Select(day =>
            (int)day!["phong"]!.AsArray().Single(room => (int)room!["maLoaiPhong"]! == stay.RoomId)!["suatConLai"]!));
        var raw = await response.Content.ReadAsStringAsync();
        foreach (var secret in new[] { "Milo", "Khách Hotel", "maDon", "maChiTietDon", "tenThuCung", "ghiChu", "Thuoc A", "dangGiu" })
            Assert.DoesNotContain(secret, raw, StringComparison.OrdinalIgnoreCase);

        static (int?, bool, int, int) Shift(JsonNode shift) => ((int?)shift["maKhungGio"], (bool)shift["moNhanKhach"]!,
            (int)shift["slotConLai"]!, (int)shift["phutConLai"]!);
    }

    [Theory]
    [InlineData("")]
    [InlineData("tuNgay=2035-01-01")]
    [InlineData("tuNgay=2035-01-02&denNgay=2035-01-01")]
    [InlineData("tuNgay=2034-12-30&denNgay=2035-01-01")]
    [InlineData("tuNgay=2035-01-01&denNgay=2035-04-01")]
    [InlineData("tuNgay=2035-01-01&denNgay=9999-12-31")]
    public async Task StayAvailability_RejectsDaysOutsideTheNextNinety(string query)
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var visitor = fixture.Host.CreateClient();
        var response = await visitor.GetAsync($"/api/stay-availability?{query}");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(HttpStatusCode.BadRequest == response.StatusCode, body);
        Assert.Equal("VALIDATION_FAILED", (string?)JsonNode.Parse(body)!["errorCode"]);
        // 31/03/2035 is exactly 90 days after today, 31/12/2034.
        await ReadAsync(await visitor.GetAsync("/api/stay-availability?tuNgay=2034-12-31&denNgay=2035-03-31"));
    }

    [Fact]
    public async Task RoomCalendar_ListsWhoHoldsEachRoomNight()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        var stay = await StayAsync(fixture, admin, days: 3);
        var sameDay = await ReadAsync(await stay.CreateAsync(stay.Slots[0, 0], 0, stay.Slots[0, 1], []), HttpStatusCode.Created);
        var twoNights = await ReadAsync(await stay.CreateAsync(stay.Slots[0, 0], 2, stay.Slots[2, 0], []), HttpStatusCode.Created);
        await using var db = fixture.Database.CreateContext();
        var room = await db.LoaiPhongSet.AsNoTracking().SingleAsync(x => x.Id == stay.RoomId);

        var cells = (await ReadAsync(await admin.GetAsync(
            $"/api/internal/room-calendar?tuNgay={Day.AddDays(-1):yyyy-MM-dd}&denNgay={Day.AddDays(2):yyyy-MM-dd}"))).AsArray();

        Assert.Equal(await db.LoaiPhongSet.CountAsync(x => x.IsActive) * 4, cells.Count);
        var mine = cells.Where(cell => (int)cell!["maLoaiPhong"]! == stay.RoomId).ToArray();
        Assert.All(mine, cell => Assert.Equal((room.TenPhong, room.SoLuongPhong), ((string?)cell!["tenPhong"], (int)cell["tongSuat"]!)));
        Assert.Equal(Enumerable.Range(-1, 4).Select(day => Day.AddDays(day).ToString("yyyy-MM-dd")), mine.Select(cell => (string?)cell!["ngay"]));
        int[] both = [(int)sameDay["maDon"]!, (int)twoNights["maDon"]!];
        int[][] expected = [[], both, [both[1]], []];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], mine[i]!["dangGiu"]!.AsArray().Select(hold => (int)hold!["maDon"]!));
            Assert.Equal(room.SoLuongPhong - expected[i].Length, (int)mine[i]!["suatConLai"]!);
        }
        var held = mine[2]!["dangGiu"]![0]!;
        Assert.Equal(((int)twoNights["thuCung"]![0]!["maChiTietDon"]!, "Milo"), ((int)held["maChiTietDon"]!, (string?)held["tenThuCung"]));
    }

    [Fact]
    public async Task ReturnShiftAndPrivateCare_AreReturned_ButTheMedicineNoteStaysInternal()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        await using var host = CareTestSupport.Configure(fixture.Host, clock: new CareTestSupport.Clock(DuringMorningShift));
        using var admin = await fixture.AdminClientAsync();
        using var visitor = fixture.Host.CreateClient();
        using var care = host.CreateClient();
        care.DefaultRequestHeaders.Authorization = admin.DefaultRequestHeaders.Authorization;
        var stay = await StayAsync(fixture, admin, days: 3);
        var created = await ReadAsync(await stay.CreateAsync(stay.Slots[0, 0], 2, stay.Slots[2, 1], [stay.Bath(1, 0)],
            new { viec = new[] { "UONG_THUOC", "DAO_CHOI" }, ghiChuThuoc = "Thuoc A 1 vien" }), HttpStatusCode.Created);
        var id = (int)created["maDon"]!;
        await using var db = fixture.Database.CreateContext();
        var shifts = await db.CaLamViecSet.OrderBy(x => x.GioBatDau).Select(x => x.TenCa).ToListAsync();

        var lookup = await ReadAsync(await visitor.PostAsJsonAsync("/api/tracking/lookup",
            new { soDienThoai = "0901234567", trackingCode = (string?)created["trackingCode"] }));
        var list = (await ReadAsync(await admin.GetAsync($"{Bookings}?trangThai=CONFIRMED")))["items"]!.AsArray().Single(x => (int)x!["maDon"]! == id)!;
        var detail = await ReadAsync(await admin.GetAsync($"{Bookings}/{id}"));
        foreach (var booking in new[] { created, lookup, list, detail })
        {
            Assert.Equal((stay.Slots[2, 1], shifts[1]), ((int)booking["maKhungGioTra"]!, (string?)booking["tenCaTra"]));
            AssertCare(booking["thuCung"]![0]!);
            var session = booking["thuCung"]![0]!["dichVu"]![0]!;
            Assert.Equal((Day.AddDays(1).ToString("yyyy-MM-dd"), shifts[0]), ((string?)session["ngay"], (string?)session["tenCa"]));
        }
        Assert.Equal("Thuoc A 1 vien", (string?)detail["thuCung"]![0]!["chamSocRieng"]!["ghiChuThuoc"]);
        foreach (var json in new[] { created.ToJsonString(), lookup.ToJsonString() })
        {
            Assert.DoesNotContain("ghiChuThuoc", json, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Thuoc A", json);
        }

        (await db.DonDatLichSet.SingleAsync(b => b.Id == id)).TrangThai = BookingState.CONFIRMED;
        await db.SaveChangesAsync();
        var petId = (int)created["thuCung"]![0]!["maChiTietDon"]!;
        await ReadAsync(await CheckinAsync(fixture, care, petId));
        var caregiver = await db.ChiTietDonSet.Where(x => x.Id == petId).Select(x => x.NhanVien!).SingleAsync();
        using var assignee = host.CreateClient();
        using (var scope = host.Services.CreateScope())
            assignee.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(caregiver).Token);
        foreach (var (client, note) in new[] { (assignee, "Thuoc A 1 vien"), (care, null) })
        {
            var task = (await ReadAsync(await client.GetAsync("/api/internal/care-tasks")))["items"]!.AsArray().Single(x => (int)x!["maChiTietDon"]! == petId)!;
            Assert.Equal((stay.Slots[2, 1], shifts[1]), ((int)task["maKhungGioTra"]!, (string?)task["tenCaTra"]));
            AssertCare(task);
            Assert.Equal(note, (string?)task["chamSocRieng"]!["ghiChuThuoc"]);
        }

        static void AssertCare(JsonNode pet)
        {
            Assert.Equal(["UONG_THUOC", "DAO_CHOI"], pet["chamSocRieng"]!["viec"]!.AsArray().Select(x => (string?)x));
            Assert.Equal(50_000m, (decimal)pet["chamSocRieng"]!["phiMoiDem"]!);
        }
    }

    [Fact]
    public async Task PublicCancel_KeepsTheMedicineNoteOut_AndReleasesEverySlot()
    {
        await using var fixture = await FoundationTestSupport.CreateAsync(DayBefore);
        using var admin = await fixture.AdminClientAsync();
        var stay = await StayAsync(fixture, admin, days: 2);
        var id = (int)(await ReadAsync(await stay.CreateAsync(stay.Slots[0, 0], 1, stay.Slots[1, 1], [stay.Bath(1, 0)],
            new { viec = new[] { "UONG_THUOC" }, ghiChuThuoc = "Thuoc A 1 vien" }), HttpStatusCode.Created))["maDon"]!;
        await using var db = fixture.Database.CreateContext();
        var response = await PublicCancelAsync(admin, await db.DonDatLichSet.AsNoTracking().SingleAsync(b => b.Id == id));

        var booking = await ReadAsync(response);
        Assert.Equal(["UONG_THUOC"], booking["thuCung"]![0]!["chamSocRieng"]!["viec"]!.AsArray().Select(x => (string?)x));
        Assert.DoesNotContain("ghiChuThuoc", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        Assert.All(await db.KhungGioDatLichSet.AsNoTracking().ToListAsync(), slot => Assert.Equal((0, 0), (slot.SlotDaDat, slot.PhutDaGiu)));
    }

    [Fact]
    public void BookingCreate_WithoutTheNewFields_SerializesAsBefore_SoOldFingerprintsStillMatch()
    {
        var request = new BookingCreate(Guid.NewGuid(), new Contact("Khách", "0901234567", "a@example.test"), 1, Day, [new PetSelection(4m, [])]);
        var json = JsonSerializer.SerializeToNode(request, JsonSerializerOptions.Web)!.AsObject();
        Assert.Equal(["requestId", "lienHe", "maKhungGio", "ngayTra", "thuCung", "ghiChu", "bookingProof", "petProof", "maKhachHang"],
            json.Select(property => property.Key));
        Assert.Equal(["canNangKhaiBao", "dichVu", "maThuCung", "tenThuCung", "loaiPet", "giong", "loaiLong", "ghiChuDiUng", "maLoaiPhong",
            "vaccinationFileKey", "maHoSoTiemChung"], json["thuCung"]![0]!.AsObject().Select(property => property.Key));
    }

    private sealed record Stay(HttpClient Client, int[,] Slots, int RoomId, int BathId, int ComboId)
    {
        public object Bath(int day, int shift) => new { maDichVu = BathId, maKhungGio = Slots[day, shift] };
        public object Combo(int day, int shift) => new { maCombo = ComboId, maKhungGio = Slots[day, shift] };

        public Task<HttpResponseMessage> CheckAsync(int intake, int checkoutDay, int? checkout, object[] sessions) =>
            Client.PostAsJsonAsync("/api/availability", new
            {
                maKhungGio = intake, ngayTra = Day.AddDays(checkoutDay), maKhungGioTra = checkout,
                thuCung = new[] { new { maLoaiPhong = RoomId, dichVu = sessions } }
            });

        // Raw JSON, so a test can also send fields the DTO does not have.
        public Task<HttpResponseMessage> CreateAsync(int intake, int checkoutDay, int? checkout, object[] sessions,
            object? care = null, bool hotel = true, string route = Bookings, Guid? requestId = null,
            decimal weight = 4m) => Client.PostAsJsonAsync(route, new
            {
                requestId = requestId ?? Guid.NewGuid(), lienHe = new { hoTen = "Khách Hotel", soDienThoai = "0901234567", email = "hotel@example.test" },
                maKhungGio = intake, ngayTra = Day.AddDays(checkoutDay), maKhungGioTra = checkout,
                thuCung = new[] { new { canNangKhaiBao = weight, tenThuCung = "Milo", loaiPet = "CHO",
                    maLoaiPhong = hotel ? RoomId : (int?)null, dichVu = sessions, chamSocRieng = care } }
            }, WithoutNulls);
    }

    // Opens both shifts, each with one caregiver, on every day from Day.
    private static async Task<Stay> StayAsync(FoundationFixture fixture, HttpClient client, int days)
    {
        await using var db = fixture.Database.CreateContext();
        (await db.CauHinhHeThongSet.SingleAsync(x => x.Khoa == "EXTENSION_SETTINGS")).GiaTri =
            """{"otpEmail":false,"cocHotel":false,"giuCho":false}""";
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
        return new Stay(client, slots,
            await db.LoaiPhongSet.Where(x => x.TenPhong == "Phòng Tiêu Chuẩn").Select(x => x.Id).SingleAsync(),
            await db.DichVuSet.Where(x => x.TenDichVu == "Tắm sấy vệ sinh").Select(x => x.Id).SingleAsync(),
            await db.ComboSet.Where(x => x.TenCombo == "Combo Tắm Cắt Toàn Diện").Select(x => x.Id).SingleAsync());
    }

    private static async Task<List<(string Field, string Message)>> ErrorsAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync())!["errors"]!.AsArray()
            .Select(error => ((string)error!["field"]!, (string)error["message"]!)).ToList();

    private static async Task<DonDatLich> AddConfirmedAsync(FoundationFixture fixture, bool hotel = false,
        bool paidDeposit = false, Action<DonDatLich>? change = null)
    {
        await using var db = fixture.Database.CreateContext();
        int? roomId = hotel ? await db.LoaiPhongSet.Select(x => x.Id).FirstAsync() : null;
        var booking = await fixture.AddBookingAsync(db, spa: !hotel, roomId, paidDeposit);
        booking.TrangThai = BookingState.CONFIRMED;
        if (booking.TienCocDonDatLich is { } deposit)
        {
            deposit.TrangThaiYeuCau = DepositRequestState.DA_DAP_UNG;
            deposit.GiaoDichThuTienCocItems.Add(new GiaoDichThu
            {
                RequestId = Guid.NewGuid(), SoTien = 45_000m, PhuongThuc = PaymentMethod.CASH,
                GiaoDichAt = DayBefore, XacNhanAt = DayBefore,
                XacNhanBoiId = await db.NhanVienSet.Where(x => x.TenDangNhap == "admin").Select(x => x.Id).SingleAsync()
            });
        }
        change?.Invoke(booking);
        await db.SaveChangesAsync();
        return booking;
    }

    private static async Task<(int Morning, int Afternoon)> SlotIdsAsync(FoundationFixture fixture)
    {
        await using var db = fixture.Database.CreateContext();
        var ids = await db.KhungGioDatLichSet.OrderBy(x => x.Id).Select(x => x.Id).ToArrayAsync();
        return (ids[0], ids[1]);
    }

    // Queues both requests behind a row lock so the first one to wait is the first one to commit.
    private static async Task<(HttpResponseMessage Winner, HttpResponseMessage Loser)> RaceAsync(FoundationFixture fixture,
        string table, int id, Func<Task<HttpResponseMessage>> first, Func<Task<HttpResponseMessage>> second)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var holder = new NpgsqlConnection(fixture.Database.ConnectionString);
        await holder.OpenAsync(timeout.Token);
        await using var transaction = await holder.BeginTransactionAsync(timeout.Token);
        await using (var command = new NpgsqlCommand($"SELECT id FROM {table} WHERE id = {id} FOR UPDATE", holder, transaction))
            await command.ExecuteScalarAsync(timeout.Token);
        var winner = first();
        await CareTestSupport.WaitForLockWaitersAsync(fixture.Database.ConnectionString, "%FOR UPDATE%", 1, timeout.Token);
        var loser = second();
        await CareTestSupport.WaitForLockWaitersAsync(fixture.Database.ConnectionString, "%FOR UPDATE%", 2, timeout.Token);
        await transaction.CommitAsync(timeout.Token);
        return (await winner, await loser);
    }

    private static async Task<string> SnapshotAsync(FoundationFixture fixture, int bookingId)
    {
        await using var db = fixture.Database.CreateContext();
        return JsonSerializer.Serialize(new
        {
            Booking = await db.DonDatLichSet.Where(x => x.Id == bookingId).Select(x => new
                { x.TrangThai, x.KhungGioId, x.BatDauDuKien, x.KetThucDuKien, x.MocCuoiCa, x.TongTamTinh, x.LoaiHuy, x.EmailDelivery, x.UpdatedAt }).SingleAsync(),
            Services = await db.DichVuTrongDonSet.Where(x => x.ChiTietDon.DonDatLichId == bookingId).OrderBy(x => x.Id)
                .Select(x => new { x.Id, x.KhungGioId, x.TrangThai }).ToListAsync(),
            Deposit = await db.TienCocSet.Where(x => x.DonDatLichId == bookingId)
                .Select(x => new { x.TrangThaiYeuCau, x.KetThucAt, x.UpdatedAt }).ToListAsync(),
            Refunds = await db.HoanCocSet.CountAsync(x => x.TienCoc.DonDatLichId == bookingId),
            Fees = await db.PhuPhiSet.Where(x => x.DonDatLichId == bookingId).Select(x => new { x.Id, x.SoTien, x.HuyAt }).ToListAsync(),
            Outbox = await db.EmailOutboxSet.CountAsync(),
            Slots = await db.KhungGioDatLichSet.OrderBy(x => x.Id).Select(x => new { x.Id, x.SlotDaDat, x.PhutDaGiu }).ToListAsync()
        });
    }

    private static Task<HttpResponseMessage> AddFeeAsync(HttpClient client, int bookingId) =>
        client.PostAsJsonAsync($"{Bookings}/{bookingId}/fees",
            new { requestId = Guid.NewGuid(), tenPhuPhi = "Phụ phí phát sinh", soTien = 20_000m, lyDo = "Khách yêu cầu thêm" });

    private static Task<HttpResponseMessage> CancelAsync(HttpClient client, int bookingId) =>
        client.PostAsJsonAsync($"{Bookings}/{bookingId}/cancel",
            new { requestId = Guid.NewGuid(), loaiHuy = "STAFF_CANCELLED", lyDo = "Khách báo hủy tại quầy" });

    private static Task<HttpResponseMessage> PublicCancelAsync(HttpClient client, DonDatLich booking) =>
        client.PostAsJsonAsync("/api/tracking/cancel", new
        {
            soDienThoai = booking.SoDienThoaiSnapshot, trackingCode = booking.TrackingCode,
            requestId = Guid.NewGuid(), lyDo = "Khách bận"
        });

    private static async Task<JsonNode> LookupAsync(HttpClient client, DonDatLich booking) =>
        await ReadAsync(await client.PostAsJsonAsync("/api/tracking/lookup",
            new { soDienThoai = booking.SoDienThoaiSnapshot, trackingCode = booking.TrackingCode }));

    private static async Task<(string Name, int Quantity, decimal Price, decimal Amount)[]?> EstimateAsync(HttpClient client, DonDatLich booking) =>
        (await LookupAsync(client, booking))["chiTietTamTinh"]?.AsArray()
            .Select(x => ((string)x!["tenKhoan"]!, (int)x["soLuong"]!, (decimal)x["donGia"]!, (decimal)x["thanhTien"]!)).ToArray();

    private static async Task<IEnumerable<string?>> PublicActionsAsync(HttpClient client, DonDatLich booking) =>
        (await LookupAsync(client, booking))
        ["hanhDongChoPhep"]!.AsArray().Select(action => (string?)action);

    private static Task<HttpResponseMessage> RescheduleAsync(HttpClient client, int bookingId, int slotId, DateOnly checkout,
        Guid? requestId = null) =>
        client.PostAsJsonAsync($"{Bookings}/{bookingId}/reschedule",
            new { requestId = requestId ?? Guid.NewGuid(), maKhungGio = slotId, ngayTra = checkout, lyDo = "Khách đổi lịch" });

    private static async Task<HttpResponseMessage> CheckinAsync(FoundationFixture fixture, HttpClient client, int petId, decimal weight = 4m)
    {
        await using var db = fixture.Database.CreateContext();
        var caregiver = await db.DangKyCaSet.Where(x => x.TrangThai == ShiftRegistrationState.APPROVED)
            .Select(x => x.NhanVienId).FirstAsync();
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(JsonSerializer.Serialize(new
        {
            requestId = Guid.NewGuid(), canNangThucTe = weight, maNhanVien = caregiver, tinhTrangLong = new[] { "LONG_DAI" },
            ghiChuSucKhoe = "Bé khỏe mạnh", quyetDinhGia = "SIZE_THUC_TE", xacNhanKhach = true
        }), Encoding.UTF8, "application/json"), "payload");
        var photo = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        photo.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(photo, "anhTiepNhan", "pet.png");
        return await client.PostAsync($"/api/internal/booking-pets/{petId}/check-in", form);
    }

    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, body);
        return JsonNode.Parse(body)!["data"]!;
    }

    private static async Task AssertConflictAsync(HttpResponseMessage response, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(HttpStatusCode.Conflict == response.StatusCode, body);
        Assert.Equal(code, (string?)JsonNode.Parse(body)!["errorCode"]);
    }
}
