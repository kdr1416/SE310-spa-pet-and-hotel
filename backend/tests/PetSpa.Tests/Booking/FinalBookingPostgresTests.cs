using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Npgsql;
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
        await ReadAsync(await RescheduleAsync(admin, booking.Id, afternoon, Day, requestId));

        await using (var db = fixture.Database.CreateContext())
        {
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

    private static async Task<IEnumerable<string?>> PublicActionsAsync(HttpClient client, DonDatLich booking) =>
        (await ReadAsync(await client.PostAsJsonAsync("/api/tracking/lookup",
            new { soDienThoai = booking.SoDienThoaiSnapshot, trackingCode = booking.TrackingCode })))
        ["hanhDongChoPhep"]!.AsArray().Select(action => (string?)action);

    private static Task<HttpResponseMessage> RescheduleAsync(HttpClient client, int bookingId, int slotId, DateOnly checkout,
        Guid? requestId = null) =>
        client.PostAsJsonAsync($"{Bookings}/{bookingId}/reschedule",
            new { requestId = requestId ?? Guid.NewGuid(), maKhungGio = slotId, ngayTra = checkout, lyDo = "Khách đổi lịch" });

    private static async Task<HttpResponseMessage> CheckinAsync(FoundationFixture fixture, HttpClient client, int petId)
    {
        await using var db = fixture.Database.CreateContext();
        var caregiver = await db.DangKyCaSet.Where(x => x.TrangThai == ShiftRegistrationState.APPROVED)
            .Select(x => x.NhanVienId).FirstAsync();
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(JsonSerializer.Serialize(new
        {
            requestId = Guid.NewGuid(), canNangThucTe = 4m, maNhanVien = caregiver, tinhTrangLong = new[] { "LONG_DAI" },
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
