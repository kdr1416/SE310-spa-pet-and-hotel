using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Booking;
using PetSpa.Api.Services.Identity;
using PetSpa.Api.Services.Notification;
using PetSpa.Api.Services.Storage;
using PetSpa.Core.DTOs.Notification;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Care;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;
using Xunit;

namespace PetSpa.Tests.Booking;

public sealed class BookingManagementEndpointTests
{
    private const string Bookings = "/api/internal/bookings";
    private const string HotelStays = "/api/internal/hotel-stays";
    private const string Tracking = "/api/tracking/lookup";
    private const string Phone = "0901234567";
    private const string TrackingCode = "TRK-1111";
    private static readonly DateTimeOffset Now = new(2035, 1, 1, 1, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task List_DefaultsToPendingAndPaginatesByCreationTimeThenId()
    {
        await using var fixture = await Fixture.CreateAsync();
        var first = await DataAsync(await fixture.Staff.GetAsync($"{Bookings}?kichThuocTrang=2"));
        Assert.Equal(3, (int?)first["tongSo"]);
        Assert.Equal(1, (int?)first["trang"]);
        Assert.Equal(2, (int?)first["kichThuocTrang"]);
        Assert.Equal([2, 1], BookingIds(first));

        var second = await DataAsync(await fixture.Staff.GetAsync($"{Bookings}?kichThuocTrang=2&trang=2"));
        Assert.Equal([4], BookingIds(second));
        var pastLastPage = await DataAsync(await fixture.Staff.GetAsync($"{Bookings}?trang=2147483647"));
        Assert.Empty(BookingIds(pastLastPage));
        var filtered = await DataAsync(await fixture.Staff.GetAsync(
            $"{Bookings}?trangThai=CONFIRMED&tuNgay=2035-01-01&denNgay=2035-01-01"));
        Assert.Equal([3], BookingIds(filtered));
        var otherDay = await DataAsync(await fixture.Staff.GetAsync($"{Bookings}?denNgay=2034-12-31"));
        Assert.Equal([4], BookingIds(otherDay));
    }

    [Theory]
    [InlineData("kichThuocTrang=101", "VALIDATION_FAILED")]
    [InlineData("trang=0", "VALIDATION_FAILED")]
    [InlineData("trangThai=REJECTED", "VALIDATION_FAILED")]
    [InlineData("trangThai=0", "VALIDATION_FAILED")]
    [InlineData("tuNgay=2035-02-01&denNgay=2035-01-01", "INVALID_DATE_RANGE")]
    [InlineData("tuNgay=2035-01-01&denNgay=2035-04-01", "INVALID_DATE_RANGE")]
    public async Task List_RejectsInvalidFilters(string query, string code)
    {
        await using var fixture = await Fixture.CreateAsync();
        await ErrorAsync(await fixture.Staff.GetAsync($"{Bookings}?{query}"), HttpStatusCode.BadRequest, code);
    }

    [Fact]
    public async Task InternalRoutes_RejectMissingAndRevokedApprovalPermissions()
    {
        await using var fixture = await Fixture.CreateAsync();
        await ErrorAsync(await fixture.Public.GetAsync(Bookings), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        await ErrorAsync(await fixture.Unprivileged.GetAsync(Bookings), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ErrorAsync(await fixture.Unprivileged.PostAsJsonAsync($"{Bookings}/1/confirm", Command()),
            HttpStatusCode.Forbidden, "FORBIDDEN");
        await ErrorAsync(await fixture.Unprivileged.PostAsJsonAsync($"{Bookings}/1/cancel", Cancel("STAFF_REJECTED")),
            HttpStatusCode.Forbidden, "FORBIDDEN");
        var command = Command();
        await DataAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/confirm", command));
        await using var db = fixture.Database.CreateContext();
        await db.NhanVienQuyenSet.Where(permission => permission.NhanVienId == 1).ExecuteDeleteAsync();
        await ErrorAsync(await fixture.Staff.GetAsync(Bookings), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ErrorAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/confirm", command),
            HttpStatusCode.Forbidden, "FORBIDDEN");
        await ErrorAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/2/cancel", Cancel("STAFF_REJECTED")),
            HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task Confirm_ReplayReturnsOriginalSnapshotAndDoesNotRepeatMutation()
    {
        await using var fixture = await Fixture.CreateAsync();
        var command = Command();
        var confirmed = await DataAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/confirm", command));
        Assert.Equal("CONFIRMED", (string?)confirmed["trangThai"]);
        await ErrorAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/confirm", Command()),
            HttpStatusCode.Conflict, "INVALID_TRANSITION");
        await ErrorAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/2/confirm", command),
            HttpStatusCode.Conflict, "IDEMPOTENCY_CONFLICT");
        await DataAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/cancel", Cancel("STAFF_CANCELLED")));
        var replay = await DataAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/confirm", command));
        Assert.True(JsonNode.DeepEquals(confirmed, replay));
        await using var db = fixture.Database.CreateContext();
        var booking = await db.DonDatLichSet.SingleAsync(booking => booking.Id == 1);
        Assert.Equal(1, booking.DuyetBoiId);
        Assert.Equal(Now, booking.DuyetAt);
        Assert.Single(await db.AuditLogSet.Where(audit => audit.DoiTuongId == 1 && audit.HanhDong == "BOOKING_CONFIRM")
            .ToListAsync());
        Assert.Equal(0, fixture.Email.ApprovalAttempts);
        Assert.Single(await db.EmailOutboxSet.Where(x => x.DonDatLichId == 1 && x.Loai == "BOOKING_CONFIRMED").ToListAsync());
    }

    [Fact]
    public async Task Confirm_RemainsCommittedWhenApprovalEmailFails()
    {
        await using var fixture = await Fixture.CreateAsync();
        fixture.Email.Fail = true;
        var command = Command();
        var first = await DataAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/confirm", command));
        Assert.Equal("CONFIRMED", (string?)first["trangThai"]);
        Assert.Equal("QUEUED", (string?)first["emailDelivery"]);
        await DataAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/confirm", command));
        Assert.Equal(0, fixture.Email.ApprovalAttempts);
        await using var db = fixture.Database.CreateContext();
        Assert.Single(await db.EmailOutboxSet.Where(x => x.DonDatLichId == 1 && x.Loai == "BOOKING_CONFIRMED").ToListAsync());
    }

    [Fact]
    public async Task Confirm_RequiresARequestedDepositToBeSatisfied()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Database.CreateContext();
        var deposit = new TienCoc
        {
            DonDatLichId = 1, CoSoTinhSnapshot = 100_000m, SoTienYeuCau = 30_000m, TyLe = .30m,
            HetHanAt = Now.AddMinutes(10), TrangThaiYeuCau = DepositRequestState.CHO_THU
        };
        db.Add(deposit);
        await db.SaveChangesAsync();
        await ErrorAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/confirm", Command()),
            HttpStatusCode.Conflict, "INVALID_TRANSITION");
        deposit.TrangThaiYeuCau = DepositRequestState.DA_DAP_UNG;
        await db.SaveChangesAsync();
        await DataAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/confirm", Command()));
    }

    [Fact]
    public async Task Tracking_ShowsOnlyTheMatchedBookingInvoiceAndCurrentPaymentState()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Database.CreateContext();
        var invoice = new HoaDon
        {
            MaHoaDon = "HD-1", DonDatLichId = 1, TaoBoiId = 1, TongTien = 100_000m, ConPhaiTra = 100_000m
        };
        db.AddRange(invoice, new HoaDon
        {
            MaHoaDon = "HD-PRIVATE", DonDatLichId = 3, TaoBoiId = 1, TongTien = 200_000m, ConPhaiTra = 200_000m
        });
        await db.SaveChangesAsync();
        db.Add(new CtHoaDon
        {
            HoaDonId = invoice.Id, LoaiKhoan = "SPA", TenKhoanMuc = "Spa", ChiTietDonId = 1,
            DichVuTrongDonId = await db.DichVuTrongDonSet.Where(service => service.ChiTietDonId == 1)
                .OrderBy(service => service.Id).Select(service => service.Id).FirstAsync(),
            SoLuong = 1, DonGiaSnapshot = 100_000m, ThanhTien = 100_000m, DienGiai = "internal-invoice-note"
        });
        await db.SaveChangesAsync();

        var unpaid = await DataAsync(await LookupAsync(fixture.Public, Phone, TrackingCode));
        Assert.Equal("HD-1", (string?)unpaid["hoaDon"]!["soHoaDon"]);
        Assert.Equal("UNPAID", (string?)unpaid["hoaDon"]!["trangThai"]);
        Assert.StartsWith("https://payments.example/", (string?)unpaid["hoaDon"]!["qr"]!["imageUrl"]);
        Assert.Null(unpaid["hoaDon"]!["dongTien"]![0]!["dienGiai"]);
        Assert.DoesNotContain("HD-PRIVATE", unpaid.ToJsonString(), StringComparison.Ordinal);
        invoice.TrangThai = InvoiceState.PAID;
        invoice.PaidAt = Now;
        invoice.ThuBoiId = 1;
        await db.SaveChangesAsync();
        var paid = await DataAsync(await LookupAsync(fixture.Public, Phone, TrackingCode));
        Assert.Equal("PAID", (string?)paid["hoaDon"]!["trangThai"]);
        Assert.Null(paid["hoaDon"]!["qr"]);
    }

    [Fact]
    public async Task Tracking_FinalHandoverDuringLookup_ReturnsOneBookingSnapshot()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var db = fixture.Database.CreateContext())
        {
            var booking = await db.DonDatLichSet.SingleAsync(booking => booking.Id == 1);
            booking.TrangThai = BookingState.IN_PROGRESS;
            var pets = await db.ChiTietDonSet.Where(pet => pet.DonDatLichId == booking.Id)
                .OrderBy(pet => pet.Id).ToArrayAsync();
            pets[0].TrangThaiChamSoc = PetCareState.DONE;
            pets[0].BanGiaoAt = Now;
            pets[1].TrangThaiChamSoc = PetCareState.READY;
            db.Add(new Quyen { MaQuyen = "PET_HANDOVER", TenQuyen = "Bàn giao" });
            db.Add(new NhanVienQuyen { NhanVienId = 1, MaQuyen = "PET_HANDOVER", CapBoiId = 2 });
            db.Add(new HoaDon
            {
                MaHoaDon = "HD-BAN-GIAO", DonDatLichId = booking.Id, TaoBoiId = 1, ThuBoiId = 1,
                TongTien = 100_000m, ConPhaiTra = 100_000m, TrangThai = InvoiceState.PAID, PaidAt = Now
            });
            await db.SaveChangesAsync();
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        fixture.TrackingRead.Arm();
        var lookup = fixture.Public.PostAsJsonAsync(Tracking,
            new { soDienThoai = Phone, trackingCode = TrackingCode }, timeout.Token);
        try
        {
            await fixture.TrackingRead.BeforePets.Task.WaitAsync(timeout.Token);
            using var handover = await fixture.Staff.PostAsJsonAsync("/api/internal/booking-pets/2/handover",
                new { requestId = Guid.NewGuid(), xacNhanDaNhan = true }, timeout.Token);
            Assert.Equal("DONE", (string?)(await DataAsync(handover))["trangThai"]);
        }
        finally
        {
            fixture.TrackingRead.Resume.TrySetResult();
        }

        using var inFlightLookup = await lookup;
        var duringHandover = await DataAsync(inFlightLookup);
        Assert.Equal("IN_PROGRESS", (string?)duringHandover["trangThai"]);
        Assert.Equal("READY", (string?)duringHandover["thuCung"]![1]!["trangThai"]);

        using var freshLookup = await LookupAsync(fixture.Public, Phone, TrackingCode);
        var afterHandover = await DataAsync(freshLookup);
        Assert.Equal("COMPLETED", (string?)afterHandover["trangThai"]);
        Assert.All(afterHandover["thuCung"]!.AsArray(), pet => Assert.Equal("DONE", (string?)pet!["trangThai"]));
    }

    // N10: private care is part of the stay price, not a surcharge, so it must not block the customer's own cancellation.
    private static async Task AssertTrackingBlockedAsync(HttpClient client, string expected)
    {
        var view = await DataAsync(await LookupAsync(client, Phone, TrackingCode));
        Assert.Empty(view["hanhDongChoPhep"]!.AsArray());
        var error = await ErrorAsync(await client.PostAsJsonAsync("/api/tracking/cancel",
            new { requestId = Guid.NewGuid(), soDienThoai = Phone, trackingCode = TrackingCode, lyDo = "Khách bận" }),
            HttpStatusCode.Conflict, "INVALID_TRANSITION");
        Assert.Equal(expected, (string?)error["message"]);
        Assert.Equal(expected, (string?)view["lyDoKhongTheHuy"]);
    }

    [Fact]
    public async Task Tracking_ExplainsCheckIn_WhenOneOfTwoPetsWasReceived()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Database.CreateContext();
        var booking = await db.DonDatLichSet.Include(b => b.ChiTietDonDonDatLichItems).SingleAsync(b => b.Id == 1);
        booking.TrangThai = BookingState.CONFIRMED;
        booking.ChiTietDonDonDatLichItems.Single(p => p.Id == 1).CheckInAt = Now;
        await db.SaveChangesAsync();
        await AssertTrackingBlockedAsync(fixture.Public, "Chỉ có thể hủy lịch hẹn trước khi tiếp nhận thú cưng.");

        booking.TrangThai = BookingState.IN_PROGRESS;
        await db.SaveChangesAsync();
        await AssertTrackingBlockedAsync(fixture.Public, "Chỉ có thể hủy lịch hẹn đang chờ duyệt hoặc đã xác nhận.");
    }

    [Fact]
    public async Task TrackingCancel_AllowsAStayWithPrivateCare_AndStillBlocksASurcharge()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Database.CreateContext();
        await SeedPetOneStayAsync(db, "[\"DAO_CHOI\"]");
        db.Add(new TienCoc
        {
            DonDatLichId = 1, CoSoTinhSnapshot = 625_000m, SoTienYeuCau = 187_500m, TyLe = .30m, HetHanAt = Now.AddMinutes(10),
            TrangThaiYeuCau = DepositRequestState.DA_DAP_UNG, GiaoDichThuTienCocItems =
            [
                new GiaoDichThu { RequestId = Guid.NewGuid(), SoTien = 187_500m, PhuongThuc = PaymentMethod.CASH,
                    GiaoDichAt = Now, XacNhanAt = Now, XacNhanBoiId = 1 }
            ]
        });
        var fee = new PhuPhi { DonDatLichId = 1, TenPhuPhi = "Gỡ rối", SoTien = 50_000m, LyDo = "Lông rối", TaoBoiId = 1 };
        db.Add(fee);
        await db.SaveChangesAsync();
        Task<HttpResponseMessage> CancelAsync() => fixture.Public.PostAsJsonAsync("/api/tracking/cancel",
            new { requestId = Guid.NewGuid(), soDienThoai = Phone, trackingCode = TrackingCode, lyDo = "Khách bận" });

        await AssertTrackingBlockedAsync(fixture.Public, "Lịch hẹn còn phụ phí hiệu lực. Vui lòng liên hệ PetSpa để được hỗ trợ.");
        fee.HuyAt = Now;
        await db.SaveChangesAsync();
        fixture.Clock.Now = Now.AddHours(1).AddMinutes(1);
        await AssertTrackingBlockedAsync(fixture.Public, "Khách hàng chỉ có thể tự hủy lịch hẹn trước giờ hẹn ít nhất 2 giờ.");
        fixture.Clock.Now = Now.AddHours(1);
        var view = await DataAsync(await LookupAsync(fixture.Public, Phone, TrackingCode));
        Assert.True(view.AsObject().ContainsKey("lyDoKhongTheHuy"));
        Assert.Null(view["lyDoKhongTheHuy"]);
        Assert.Equal(50_000m, (decimal?)view["thuCung"]![0]!["chamSocRieng"]!["phiMoiDem"]);
        Assert.Equal(["CANCEL"], view["hanhDongChoPhep"]!.AsArray().Select(action => (string?)action));

        var cancelled = await DataAsync(await CancelAsync());

        Assert.Equal("CANCELLED", (string?)cancelled["trangThai"]);
        var refund = Assert.Single(await db.HoanCocSet.AsNoTracking().ToListAsync());
        Assert.Equal((187_500m, RefundState.CHO_HOAN), (refund.SoTien, refund.TrangThai));
        var slots = await db.KhungGioDatLichSet.AsNoTracking().OrderBy(slot => slot.Id).ToListAsync();
        Assert.Equal([(1, 15), (2, 50), (1, 30)], slots.Select(slot => (slot.SlotDaDat, slot.PhutDaGiu)));
    }

    // N14: a stay booked before return shifts and private care existed has null in all three new columns.
    [Fact]
    public async Task Views_ShowAStayFromBeforeTheChange_WithItsOldPriceAndNoNewFields()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var db = fixture.Database.CreateContext())
            await SeedPetOneStayAsync(db, privateCare: null);

        var detail = await DataAsync(await fixture.Staff.GetAsync($"{Bookings}/1"));
        var tracking = await DataAsync(await LookupAsync(fixture.Public, Phone, TrackingCode));

        Assert.Equal(2, (int?)detail["thuCung"]![0]!["soDemChot"]);
        foreach (var view in new[] { detail, tracking })
        {
            Assert.Equal(625_000m, (decimal?)view["tongTamTinh"]);
            Assert.Equal(1, (int?)view["thuCung"]![0]!["maLoaiPhong"]);
            Assert.Null(view["maKhungGioTra"]);
            Assert.Null(view["tenCaTra"]);
            Assert.Null(view["thuCung"]![0]!["chamSocRieng"]);
        }
    }

    [Fact]
    public async Task Cancel_ConcurrentReplayReleasesOriginalSeatAndMinutesOncePerSlot()
    {
        await using var fixture = await Fixture.CreateAsync();
        var requestId = Guid.NewGuid();
        var request = new { requestId, loaiHuy = "STAFF_REJECTED", lyDo = "Không đáp ứng điều kiện" };
        var results = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => fixture.Staff.PostAsJsonAsync($"{Bookings}/1/cancel", request)));
        foreach (var result in results)
            Assert.Equal("CANCELLED", (string?)(await DataAsync(result))["trangThai"]);
        await ErrorAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/cancel",
            new { requestId, loaiHuy = "STAFF_REJECTED", lyDo = "Khác" }), HttpStatusCode.Conflict, "IDEMPOTENCY_CONFLICT");
        await ErrorAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/cancel", Cancel("STAFF_REJECTED")),
            HttpStatusCode.Conflict, "INVALID_TRANSITION");

        await using var db = fixture.Database.CreateContext();
        var booking = await db.DonDatLichSet.SingleAsync(booking => booking.Id == 1);
        Assert.Equal(CancellationType.STAFF_REJECTED, booking.LoaiHuy);
        Assert.Equal(request.lyDo, booking.LyDoHuy);
        Assert.Equal(1, booking.HuyBoiId);
        var slots = await db.KhungGioDatLichSet.OrderBy(slot => slot.Id).ToListAsync();
        Assert.Equal([(1, 15), (2, 50), (1, 30)], slots.Select(slot => (slot.SlotDaDat, slot.PhutDaGiu)));
        Assert.Single(await db.AuditLogSet.Where(audit => audit.DoiTuongId == 1).ToListAsync());
    }

    [Fact]
    public async Task Cancel_ConcurrentBookingsReleaseBothReservationsFromTheirSharedIntakeSlot()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var db = fixture.Database.CreateContext())
        {
            await db.DonDatLichSet.Where(booking => booking.Id == 1 || booking.Id == 2)
                .ExecuteUpdateAsync(bookings => bookings.SetProperty(booking => booking.KhungGioId, 2));
            db.Add(new ChiTietDon
            {
                Id = 4, DonDatLichId = 2, ThuCungId = 1, TenPetSnapshot = "Pet 4", CanNangKhaiBao = 5
            });
            db.Add(new DichVuTrongDon
            {
                ChiTietDonId = 4, KhungGioId = 2, ThoiLuongSnapshot = 25, RequestId = Guid.NewGuid(),
                TenSnapshot = "Spa", DichVuId = 1
            });
            await db.SaveChangesAsync();
        }

        fixture.SlotLock.Arm();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var first = fixture.Staff.PostAsJsonAsync($"{Bookings}/1/cancel", Cancel("STAFF_REJECTED"), timeout.Token);
        try
        {
            await fixture.SlotLock.BeforeLock.Task.WaitAsync(timeout.Token);
            await DataAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/2/cancel", Cancel("STAFF_REJECTED"), timeout.Token));
        }
        finally
        {
            fixture.SlotLock.Resume.TrySetResult();
        }
        await DataAsync(await first);

        await using var verification = fixture.Database.CreateContext();
        var sharedSlot = await verification.KhungGioDatLichSet.SingleAsync(slot => slot.Id == 2);
        Assert.Equal(1, sharedSlot.SlotDaDat);
        Assert.Equal(25, sharedSlot.PhutDaGiu);
    }

    [Theory]
    [InlineData("STAFF_CANCELLED", 119, false, false, HttpStatusCode.Forbidden, "FORBIDDEN")]
    [InlineData("STAFF_CANCELLED", 120, false, false, HttpStatusCode.OK, null)]
    [InlineData("STAFF_CANCELLED", 119, true, false, HttpStatusCode.OK, null)]
    [InlineData("CUSTOMER_CANCELLED", 119, false, false, HttpStatusCode.Forbidden, "FORBIDDEN")]
    [InlineData("CUSTOMER_CANCELLED", 120, false, false, HttpStatusCode.OK, null)]
    [InlineData("NO_SHOW", -29, false, false, HttpStatusCode.Conflict, "INVALID_TRANSITION")]
    [InlineData("NO_SHOW", -30, false, false, HttpStatusCode.OK, null)]
    [InlineData("NO_SHOW", -31, true, true, HttpStatusCode.Conflict, "INVALID_TRANSITION")]
    [InlineData("STAFF_CANCELLED", 120, true, true, HttpStatusCode.Conflict, "INVALID_TRANSITION")]
    [InlineData("STAFF_REJECTED", 180, false, false, HttpStatusCode.Conflict, "INVALID_TRANSITION")]
    public async Task Cancel_AppliesTypeTimeRoleAndCheckInGuards(
        string type, int minutes, bool admin, bool checkedIn, HttpStatusCode status, string? code)
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var db = fixture.Database.CreateContext())
        {
            var booking = await db.DonDatLichSet.Include(booking => booking.ChiTietDonDonDatLichItems)
                .SingleAsync(booking => booking.Id == 3);
            booking.BatDauDuKien = type == "NO_SHOW" ? Now.AddHours(-4) : Now.AddMinutes(minutes);
            booking.MocCuoiCa = type == "NO_SHOW" ? Now.AddMinutes(minutes) : Now.AddHours(4);
            booking.KetThucDuKien = Now.AddHours(7);
            if (checkedIn)
                booking.ChiTietDonDonDatLichItems.Single().CheckInAt = Now.AddHours(-1);
            await db.SaveChangesAsync();
        }
        var response = await (admin ? fixture.Admin : fixture.Staff)
            .PostAsJsonAsync($"{Bookings}/3/cancel", Cancel(type));
        if (code is null)
            Assert.Equal("CANCELLED", (string?)(await DataAsync(response))["trangThai"]);
        else
            await ErrorAsync(response, status, code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(200_000)]
    [InlineData(300_000)]
    public async Task Cancel_StaffRejectedJustBeforeStart_RefundsEverythingReceivedExactlyOnce(int received)
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var seed = fixture.Database.CreateContext())
        {
            await seed.DonDatLichSet.Where(booking => booking.Id == 1).ExecuteUpdateAsync(bookings =>
                bookings.SetProperty(booking => booking.BatDauDuKien, Now.AddMinutes(15)));
            var deposit = new TienCoc
            {
                DonDatLichId = 1, CoSoTinhSnapshot = 1_000_000m, TyLe = .30m, SoTienYeuCau = 300_000m,
                HetHanAt = Now.AddMinutes(10),
                TrangThaiYeuCau = received == 300_000 ? DepositRequestState.DA_DAP_UNG : DepositRequestState.CHO_THU
            };
            if (received > 0)
                deposit.GiaoDichThuTienCocItems.Add(new GiaoDichThu
                {
                    RequestId = Guid.NewGuid(), SoTien = received, PhuongThuc = PaymentMethod.CASH,
                    GiaoDichAt = Now, XacNhanAt = Now, XacNhanBoiId = 1
                });
            seed.Add(deposit);
            await seed.SaveChangesAsync();
        }

        var request = Cancel("STAFF_REJECTED");
        foreach (var _ in Enumerable.Range(0, 2))
            Assert.Equal("CANCELLED", (string?)(await DataAsync(
                await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/cancel", request)))["trangThai"]);

        await using var db = fixture.Database.CreateContext();
        var refunds = await db.HoanCocSet.ToListAsync();
        Assert.Equal(received == 0 ? [] : [(decimal)received], refunds.Select(refund => refund.SoTien));
        Assert.All(refunds, refund => Assert.Equal(RefundState.CHO_HOAN, refund.TrangThai));
        Assert.Equal(received == 300_000 ? DepositRequestState.DA_DAP_UNG : DepositRequestState.HUY,
            (await db.TienCocSet.SingleAsync()).TrangThaiYeuCau);
        Assert.Single(await db.EmailOutboxSet.ToListAsync());
    }

    [Fact]
    public async Task Cancel_RejectsMissingReasonAndUnknownType()
    {
        await using var fixture = await Fixture.CreateAsync();
        foreach (var request in new[]
                 {
                     new { requestId = Guid.NewGuid(), loaiHuy = "STAFF_REJECTED", lyDo = " " },
                     new { requestId = Guid.NewGuid(), loaiHuy = "0", lyDo = "Có lý do" }
                 })
            await ErrorAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/cancel", request),
                HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    [Theory]
    [InlineData("Khách đã gọi điện cho quầy", false)]
    [InlineData("Khách không liên hệ được", false)]
    [InlineData("Khách không liên hệ:", false)]
    [InlineData("Khách không liên hệ", true)]
    [InlineData("KHÁCH KHÔNG LIÊN HỆ: Quầy đã kiểm tra nhật ký cuộc gọi", true)]
    public async Task Cancel_NoShowRequiresExplicitNonContactAttestation(string reason, bool accepted)
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Database.CreateContext();
        await db.DonDatLichSet.Where(booking => booking.Id == 1).ExecuteUpdateAsync(bookings => bookings
            .SetProperty(booking => booking.BatDauDuKien, Now.AddHours(-4))
            .SetProperty(booking => booking.MocCuoiCa, Now.AddMinutes(-30)));
        var requestId = Guid.NewGuid();
        var response = await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/cancel",
            new { requestId, loaiHuy = "NO_SHOW", lyDo = reason });

        if (accepted)
        {
            Assert.Equal("CANCELLED", (string?)(await DataAsync(response))["trangThai"]);
            Assert.Equal(reason, (await db.AuditLogSet.SingleAsync(audit => audit.RequestId == requestId)).LyDo);
        }
        else
        {
            await ErrorAsync(response, HttpStatusCode.Conflict, "INVALID_TRANSITION");
            Assert.Equal(BookingState.PENDING, (await db.DonDatLichSet.SingleAsync(booking => booking.Id == 1)).TrangThai);
            Assert.False(await db.AuditLogSet.AnyAsync(audit => audit.RequestId == requestId));
        }

        var slots = await db.KhungGioDatLichSet.OrderBy(slot => slot.Id).ToListAsync();
        var expected = accepted ? new[] { (1, 15), (2, 50), (1, 30) } : [(1, 15), (4, 140), (2, 50)];
        Assert.Equal(expected, slots.Select(slot => (slot.SlotDaDat, slot.PhutDaGiu)));
    }

    [Fact]
    public async Task Tracking_RequiresExactPairBeforeSigningOnlyItsOwnCarePhotos()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var db = fixture.Database.CreateContext())
        {
            db.NhatKyChamSocSet.AddRange(
                Log(1, "CARE_LOG", "care/own.jpg", "Ảnh đang chăm sóc"),
                Log(1, "CARE_EARLY_PROOF", "care/private-proof.jpg", "internal-proof"),
                Log(1, "care_early_proof", "care/private-proof-lower.jpg", "internal-proof-lower"),
                Log(1, "CHECK_IN", "care/arrival.jpg", "internal-health-note"),
                Log(3, "CARE_LOG", "care/other-booking.jpg", "other-booking-note"));
            await db.ChiTietDonSet.Where(pet => pet.Id == 1).ExecuteUpdateAsync(pets => pets
                .SetProperty(pet => pet.TinhTrangLong, "[\"ROI_NHE\"]"));
            await db.SaveChangesAsync();
        }

        var mismatched = await ErrorAsync(await LookupAsync(fixture.Public, "0902222222", TrackingCode),
            HttpStatusCode.NotFound, "TRACKING_NOT_FOUND");
        var unknown = await ErrorAsync(await LookupAsync(fixture.Public, Phone, "UNKNOWN1"),
            HttpStatusCode.NotFound, "TRACKING_NOT_FOUND");
        Assert.Equal((string?)unknown["message"], (string?)mismatched["message"]);
        Assert.Empty(fixture.Storage.Requests);

        var data = await DataAsync(await LookupAsync(fixture.Public, Phone, TrackingCode));
        Assert.Equal(1, (int?)data["maDon"]);
        Assert.Equal("PENDING", (string?)data["trangThai"]);
        Assert.Equal(new[] { "CANCEL" }, data["hanhDongChoPhep"]!.AsArray().Select(x => (string?)x));
        var json = data.ToJsonString();
        foreach (var secret in new[] { "objectPath", "internal-health-note", "other-booking-note", "other-booking.jpg",
                     "CARE_EARLY_PROOF", "care_early_proof", "private-proof", "internal-proof", "maBangChungSanSang",
                     "laPhatSinh", "choPhepGhiNhanTienMuon", "soDemChot", "checkInAt", "ghiChuDiUng", "ghiChuSucKhoe",
                     "ngayTraHotel", "canhBao", "lienHe", "emailDelivery", "staff-login", "noi-bo-ghi-chu", "care/own.jpg" })
            Assert.DoesNotContain(secret, json, StringComparison.Ordinal);
        var pet = data["thuCung"]![0]!;
        Assert.Equal("ROI_NHE", (string?)pet["tinhTrangLong"]![0]);
        var logs = pet["nhatKy"]!.AsArray();
        Assert.Equal(2, logs.Count);
        Assert.All(logs, log => Assert.StartsWith("https://photos.example/", (string?)log!["anhUrl"]));
        Assert.Contains(logs, log => (string?)log!["ghiChu"] == "Ảnh đang chăm sóc");
        Assert.Equal(["care/arrival.jpg", "care/own.jpg"], fixture.Storage.Requests.Order());
        await ErrorAsync(await LookupAsync(fixture.Public, Phone, TrackingCode.ToLowerInvariant()),
            HttpStatusCode.NotFound, "TRACKING_NOT_FOUND");
    }

    [Fact]
    public async Task Tracking_KeepsLegacyPhotoLogsWithoutCallingThePrivateSignerForThem()
    {
        await using var fixture = await Fixture.CreateAsync();
        const string privatePath = "8c0472c3473c420b92208d9692644e8a.jpg";
        await using (var db = fixture.Database.CreateContext())
        {
            db.AddRange(Log(1, "CHECK_IN", "check-in/legacy.jpg", "Ghi chú nội bộ"),
                Log(1, "CARE_LOG", "care-logs/legacy.jpg", "Đã chăm sóc"),
                Log(1, "CARE_READY", privatePath, "Hoàn thành"));
            await db.SaveChangesAsync();
        }

        var data = await DataAsync(await LookupAsync(fixture.Public, Phone, TrackingCode));
        var logs = data["thuCung"]![0]!["nhatKy"]!.AsArray();
        Assert.Equal(3, logs.Count);
        foreach (var type in new[] { "CHECK_IN", "CARE_LOG" })
        {
            var legacyLog = Assert.IsType<JsonObject>(logs.Single(log => (string?)log!["loaiNhatKy"] == type));
            Assert.True(legacyLog.ContainsKey("anhUrl"));
            Assert.Null(legacyLog["anhUrl"]);
        }
        var privateLog = logs.Single(log => (string?)log!["loaiNhatKy"] == "CARE_READY");
        Assert.StartsWith("https://photos.example/", (string?)privateLog!["anhUrl"]);
        Assert.Equal(privatePath, Assert.Single(fixture.Storage.Requests));
    }

    [Fact]
    public async Task Tracking_ReturnsStorageUnavailableWhenAPrivatePhotoCannotBeSigned()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var db = fixture.Database.CreateContext())
        {
            db.Add(Log(1, "CARE_LOG", "8c0472c3473c420b92208d9692644e8a.jpg", "Đã chăm sóc"));
            await db.SaveChangesAsync();
        }
        fixture.Storage.Fail = true;

        await ErrorAsync(await LookupAsync(fixture.Public, Phone, TrackingCode),
            HttpStatusCode.ServiceUnavailable, "STORAGE_UNAVAILABLE");
    }

    [Fact]
    public async Task Tracking_ConcurrentFailuresLockPairAtFifthAttemptAndResetAtExpiry()
    {
        await using var fixture = await Fixture.CreateAsync();
        var wrong = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => LookupAsync(fixture.Public, Phone, "WRONG123")));
        Assert.Equal(4, wrong.Count(response => response.StatusCode == HttpStatusCode.NotFound));
        var fifth = Assert.Single(wrong, response => response.StatusCode == HttpStatusCode.TooManyRequests);
        Assert.Equal("900", fifth.Headers.GetValues("Retry-After").Single());
        await ErrorAsync(fifth, HttpStatusCode.TooManyRequests, "RATE_LIMITED");
        await ErrorAsync(await LookupAsync(fixture.Public, Phone, TrackingCode),
            HttpStatusCode.TooManyRequests, "RATE_LIMITED");
        await DataAsync(await LookupAsync(fixture.Public, "0902222222", "TRK-3333"));

        await using var db = fixture.Database.CreateContext();
        var counter = await db.BaoVeTrackingSet.AsNoTracking().SingleAsync();
        Assert.Matches("^[0-9A-F]{64}$", counter.KhoaIpHash);
        Assert.Matches("^[0-9A-F]{64}$", counter.KhoaSdtHash);
        Assert.Equal(Now.AddMinutes(15), counter.KhoaDen);
        Assert.Equal(5, counter.SoLanSai);
        Assert.Empty(await db.AuditLogSet.ToListAsync());
        fixture.Clock.Now = Now.AddMinutes(15);
        await DataAsync(await LookupAsync(fixture.Public, Phone, TrackingCode));
        await ErrorAsync(await LookupAsync(fixture.Public, Phone, "WRONG123"), HttpStatusCode.NotFound, "TRACKING_NOT_FOUND");
        var reset = await db.BaoVeTrackingSet.AsNoTracking().SingleAsync();
        Assert.Equal(1, reset.SoLanSai);
        Assert.Null(reset.KhoaDen);
    }

    [Fact]
    public async Task HotelStays_RequireExplicitApprovalGrantEvenForAdmin()
    {
        await using var fixture = await Fixture.CreateAsync();
        const string route = $"{HotelStays}?nhom=DANG_O";
        await ErrorAsync(await fixture.Public.GetAsync(route), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        await DataAsync(await fixture.Staff.GetAsync(route));
        await DataAsync(await fixture.Admin.GetAsync(route));

        await using (var db = fixture.Database.CreateContext())
        {
            db.Add(new Quyen { MaQuyen = "BOOKING_READ", TenQuyen = "Xem đơn" });
            db.AddRange(new NhanVienQuyen { NhanVienId = 3, MaQuyen = "BOOKING_READ", CapBoiId = 2 },
                new NhanVienQuyen { NhanVienId = 2, MaQuyen = "BOOKING_READ", CapBoiId = 2 });
            await db.SaveChangesAsync();
            await db.NhanVienQuyenSet.Where(grant => grant.NhanVienId == 2 && grant.MaQuyen == "BOOKING_APPROVE")
                .ExecuteDeleteAsync();
        }
        await ErrorAsync(await fixture.Unprivileged.GetAsync(route), HttpStatusCode.Forbidden, "FORBIDDEN");
        await ErrorAsync(await fixture.Admin.GetAsync(route), HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Fact]
    public async Task RoomCalendar_NeedsTheApprovalPermission_AndAtMostNinetyDays()
    {
        await using var fixture = await Fixture.CreateAsync();
        const string route = "/api/internal/room-calendar";
        const string ninetyDays = $"{route}?tuNgay=2034-12-01&denNgay=2035-02-28";
        await ErrorAsync(await fixture.Public.GetAsync(ninetyDays), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        await ErrorAsync(await fixture.Unprivileged.GetAsync(ninetyDays), HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.IsType<JsonArray>(await DataAsync(await fixture.Staff.GetAsync(ninetyDays)));

        await ErrorAsync(await fixture.Staff.GetAsync(route), HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        foreach (var range in new[] { "tuNgay=2034-12-01&denNgay=2035-03-01", "tuNgay=2035-01-02&denNgay=2035-01-01",
                     "tuNgay=9999-12-31&denNgay=9999-12-31", "tuNgay=0001-01-01&denNgay=0001-01-01" })
            await ErrorAsync(await fixture.Staff.GetAsync($"{route}?{range}"), HttpStatusCode.BadRequest, "INVALID_DATE_RANGE");
    }

    [Theory]
    [InlineData("")]
    [InlineData("nhom=")]
    [InlineData("nhom=dang_o")]
    [InlineData("nhom=TAT_CA")]
    [InlineData("nhom=DANG_O&trang=0")]
    [InlineData("nhom=DANG_O&kichThuocTrang=0")]
    [InlineData("nhom=DANG_O&kichThuocTrang=101")]
    public async Task HotelStays_RejectInvalidGroupOrPage(string query)
    {
        await using var fixture = await Fixture.CreateAsync();
        await ErrorAsync(await fixture.Staff.GetAsync($"{HotelStays}?{query}"), HttpStatusCode.BadRequest, "VALIDATION_FAILED");
    }

    [Fact]
    public async Task HotelStays_GroupPetsByPhysicalPresenceAndClinicDate()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedHotelStaysAsync(fixture.Database);

        // Same return date sorts by ID, not by the return instant (13 leaves later in the day than 14).
        var staying = await StaysAsync(fixture.Staff, "DANG_O");
        Assert.Equal([12, 13, 14, 26, 10, 11, 22], StayIds(staying));
        // 23 arrives today but leaves on 05/01, after 25 (02/01).
        await AssertStaysAsync(fixture.Staff, "NHAN_HOM_NAY", [18, 25, 23]);
        await AssertStaysAsync(fixture.Staff, "TRA_HOM_NAY", [13, 14, 26]);
        await AssertStaysAsync(fixture.Staff, "QUA_HAN", [12]);

        var items = staying["items"]!.AsArray().ToDictionary(item => (int)item!["maChiTietDon"]!, item => item!);
        var receivedYesterday = items[10];
        Assert.Equal(10, (int?)receivedYesterday["maDon"]);
        Assert.Equal("Bé 10", (string?)receivedYesterday["tenThuCung"]);
        Assert.Equal("Phòng A", (string?)receivedYesterday["tenLoaiPhong"]);
        Assert.Equal("2034-12-31", (string?)receivedYesterday["ngayNhan"]);
        Assert.Equal("2035-01-02", (string?)receivedYesterday["ngayTra"]);
        Assert.Equal(Now.AddHours(-15), (DateTimeOffset?)receivedYesterday["checkInAt"]);
        Assert.Equal("WAITING", (string?)receivedYesterday["trangThai"]);
        Assert.Equal("Nhân viên 1", (string?)receivedYesterday["tenNhanVienPhuTrach"]);
        Assert.False((bool?)receivedYesterday["choTraLai"]);
        Assert.False((bool?)receivedYesterday["quaHan"]);
        Assert.Equal("CANCELLED", (string?)items[11]["trangThai"]);
        Assert.Null(items[11]["tenNhanVienPhuTrach"]);
        Assert.Equal([11], items.Where(item => (bool)item.Value["choTraLai"]!).Select(item => item.Key));
        Assert.Equal([12], items.Where(item => (bool)item.Value["quaHan"]!).Select(item => item.Key));
        // 17:30 UTC on 31/12 is already 01/01 at the clinic.
        Assert.Equal("2035-01-01", (string?)items[26]["ngayTra"]);

        fixture.Clock.Now = new DateTimeOffset(2035, 1, 1, 16, 59, 59, TimeSpan.Zero);
        await AssertStaysAsync(fixture.Staff, "QUA_HAN", [12]);
        fixture.Clock.Now = new DateTimeOffset(2035, 1, 1, 17, 0, 0, TimeSpan.Zero);
        await AssertStaysAsync(fixture.Staff, "QUA_HAN", [12, 13, 14, 26]);
        await AssertStaysAsync(fixture.Staff, "TRA_HOM_NAY", [10]);
        await AssertStaysAsync(fixture.Staff, "NHAN_HOM_NAY", [20]);
    }

    [Fact]
    public async Task HotelStays_PageInDatabaseWithoutQueriesPerPet()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedHotelStaysAsync(fixture.Database);

        var defaults = await StaysAsync(fixture.Staff, "DANG_O");
        Assert.Equal((1, 20, 7), ((int)defaults["trang"]!, (int)defaults["kichThuocTrang"]!, (int)defaults["tongSo"]!));
        var second = await StaysAsync(fixture.Staff, "DANG_O&trang=2&kichThuocTrang=3");
        Assert.Equal([26, 10, 11], StayIds(second));
        Assert.Equal((2, 3, 7), ((int)second["trang"]!, (int)second["kichThuocTrang"]!, (int)second["tongSo"]!));
        var pastEnd = await StaysAsync(fixture.Staff, "DANG_O&trang=2147483647&kichThuocTrang=100");
        Assert.Empty(StayIds(pastEnd));
        Assert.Equal(7, (int?)pastEnd["tongSo"]);

        fixture.Commands.Texts.Clear();
        await StaysAsync(fixture.Staff, "DANG_O&kichThuocTrang=1");
        var single = fixture.Commands.Texts.Count;
        Assert.Contains(fixture.Commands.Texts, sql => sql.Contains("LIMIT", StringComparison.Ordinal)
            && sql.Contains("loai_phong", StringComparison.Ordinal));
        fixture.Commands.Texts.Clear();
        await StaysAsync(fixture.Staff, "DANG_O");
        Assert.Equal(single, fixture.Commands.Texts.Count);
    }

    [Fact]
    public async Task HotelStays_ReturnContactFromTheBooking()
    {
        await using var fixture = await Fixture.CreateAsync();
        await SeedHotelStaysAsync(fixture.Database);

        var staying = await StaysAsync(fixture.Staff, "DANG_O");
        using var document = System.Text.Json.JsonDocument.Parse(staying.ToJsonString());
        var stay = document.RootElement.GetProperty("items")[0];
        Assert.Equal("Khách", stay.GetProperty("tenKhachHang").GetString());
        Assert.Equal("0901234567", stay.GetProperty("soDienThoai").GetString());
    }

    [Fact]
    public async Task Detail_AddsInternalStayFieldsWithoutLeakingThemToSharedResponses()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var db = fixture.Database.CreateContext())
        {
            await db.ChiTietDonSet.Where(pet => pet.Id == 1).ExecuteUpdateAsync(pets => pets
                .SetProperty(pet => pet.SoDemChot, 2).SetProperty(pet => pet.CheckInAt, Now));
            await db.DichVuTrongDonSet.Where(line => line.ChiTietDonId == 1 && line.KhungGioId == 3)
                .ExecuteUpdateAsync(lines => lines.SetProperty(line => line.LaPhatSinh, true));
            // A bare proof log has no matching audit, so it must never be offered as usable.
            db.Add(Log(1, "CARE_EARLY_PROOF", "care/unaudited.jpg", "proof"));
            await db.SaveChangesAsync();
        }

        var detail = await DataAsync(await fixture.Staff.GetAsync($"{Bookings}/1"));
        Assert.False((bool?)detail["choPhepGhiNhanTienMuon"]);
        Assert.Equal(Now.AddHours(4), (DateTimeOffset?)detail["mocCuoiCa"]);
        var stayed = detail["thuCung"]![0]!;
        Assert.Equal(2, (int?)stayed["soDemChot"]);
        Assert.Equal(Now, (DateTimeOffset?)stayed["checkInAt"]);
        Assert.Null(stayed["maBangChungSanSang"]);
        var lines = stayed["dichVu"]!.AsArray();
        Assert.Equal([false, false, true], lines.Select(line => (bool)line!["laPhatSinh"]!));
        Assert.Equal(["2035-01-01", "2035-01-01", "2034-12-31"], lines.Select(line => (string?)line!["ngay"]));
        Assert.Equal(["Ca 2", "Ca 2", "Ca 3"], lines.Select(line => (string?)line!["tenCa"]));
        var notArrived = detail["thuCung"]![1]!;
        Assert.Null(notArrived["soDemChot"]);
        Assert.Null(notArrived["checkInAt"]);

        var list = await DataAsync(await fixture.Staff.GetAsync(Bookings));
        var confirmed = await DataAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/confirm", Command()));
        foreach (var field in new[] { "choPhepGhiNhanTienMuon", "maBangChungSanSang", "laPhatSinh", "soDemChot", "checkInAt" })
        {
            Assert.DoesNotContain(field, list.ToJsonString(), StringComparison.Ordinal);
            Assert.DoesNotContain(field, confirmed.ToJsonString(), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    public async Task Detail_ReportsWhetherALateDepositReceiptCanBeRecorded(bool hasDeposit, bool received, bool expected)
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var db = fixture.Database.CreateContext())
        {
            await db.DonDatLichSet.Where(booking => booking.Id == 1).ExecuteUpdateAsync(bookings => bookings
                .SetProperty(booking => booking.TrangThai, BookingState.CANCELLED)
                .SetProperty(booking => booking.LoaiHuy, CancellationType.CUSTOMER_CANCELLED));
            if (hasDeposit)
                db.Add(new TienCoc { DonDatLichId = 1, CoSoTinhSnapshot = 100_000m, TyLe = 0.30m, SoTienYeuCau = 30_000m,
                    HetHanAt = Now, TrangThaiYeuCau = DepositRequestState.HUY, KetThucAt = Now });
            if (received)
                await db.ChiTietDonSet.Where(pet => pet.Id == 1).ExecuteUpdateAsync(pets => pets
                    .SetProperty(pet => pet.CheckInAt, Now));
            await db.SaveChangesAsync();
        }
        var detail = await DataAsync(await fixture.Staff.GetAsync($"{Bookings}/1"));
        Assert.Equal(expected, (bool?)detail["choPhepGhiNhanTienMuon"]);
    }

    [Fact]
    public async Task List_AddsSpeciesAndExpectedSizeWithoutAllergy()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var db = fixture.Database.CreateContext())
        {
            SeedSizeBands(db);
            await db.ThuCungSet.Where(pet => pet.Id == 1)
                .ExecuteUpdateAsync(pets => pets.SetProperty(pet => pet.GhiChuDiUng, "sữa"));
            await db.DonDatLichSet.Where(booking => booking.Id == 1)
                .ExecuteUpdateAsync(bookings => bookings.SetProperty(
                    booking => booking.ChinhSachSnapshot,
                    """{"thuCung":[{"maChiTietDon":1,"ghiChuDiUng":"thịt gà"}]}"""));
            await db.SaveChangesAsync();
        }

        var list = await DataAsync(await fixture.Staff.GetAsync(Bookings));
        var booking1 = Assert.Single(list["items"]!.AsArray(), item => (int?)item!["maDon"] == 1)!;
        var pet1 = Assert.Single(booking1["thuCung"]!.AsArray(), pet => (int?)pet!["maChiTietDon"] == 1)!;
        Assert.Equal("CHO", (string?)pet1["loaiPet"]);
        Assert.Equal("M", (string?)pet1["sizeDuKien"]);
        Assert.DoesNotContain("ghiChuDiUng", list.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Detail_AddsSpeciesSizeAndBothAllergyNotes()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var db = fixture.Database.CreateContext())
        {
            SeedSizeBands(db);
            await db.ThuCungSet.Where(pet => pet.Id == 1)
                .ExecuteUpdateAsync(pets => pets.SetProperty(pet => pet.GhiChuDiUng, "sữa"));
            await db.ChiTietDonSet.Where(pet => pet.Id == 1)
                .ExecuteUpdateAsync(pets => pets.SetProperty(pet => pet.GhiChuSucKhoe, "da hơi khô"));
            await db.DonDatLichSet.Where(booking => booking.Id == 1)
                .ExecuteUpdateAsync(bookings => bookings.SetProperty(
                    booking => booking.ChinhSachSnapshot,
                    """{"thuCung":[{"maChiTietDon":1,"ghiChuDiUng":"thịt gà"}]}"""));
            await db.SaveChangesAsync();
        }

        var detail = await DataAsync(await fixture.Staff.GetAsync($"{Bookings}/1"));
        var pet1 = Assert.Single(detail["thuCung"]!.AsArray(), pet => (int?)pet!["maChiTietDon"] == 1)!;
        Assert.Equal("CHO", (string?)pet1["loaiPet"]);
        Assert.Equal("M", (string?)pet1["sizeDuKien"]);
        Assert.Equal("sữa", (string?)pet1["ghiChuDiUng"]);
        Assert.Equal("thịt gà", (string?)pet1["ghiChuDiUngTheoDon"]);
        Assert.DoesNotContain("ghiChuSucKhoe", detail.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_ReadsSizeTableOncePerPage()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var db = fixture.Database.CreateContext())
        {
            SeedSizeBands(db);
            await db.SaveChangesAsync();
        }

        fixture.Commands.Texts.Clear();
        var list = await DataAsync(await fixture.Staff.GetAsync(Bookings));
        Assert.True(list["items"]!.AsArray().Count >= 2);
        Assert.Single(fixture.Commands.Texts, sql => sql.Contains("he_so_can_nang", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PublicAndCommandResponses_NeverContainInternalPetFields()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using (var db = fixture.Database.CreateContext())
        {
            SeedSizeBands(db);
            await db.ThuCungSet.Where(pet => pet.Id == 1)
                .ExecuteUpdateAsync(pets => pets.SetProperty(pet => pet.GhiChuDiUng, "sữa"));
            await db.DonDatLichSet.Where(booking => booking.Id == 1)
                .ExecuteUpdateAsync(bookings => bookings.SetProperty(
                    booking => booking.ChinhSachSnapshot,
                    """{"thuCung":[{"maChiTietDon":1,"sizeCamKet":"L","ghiChuDiUng":"thịt gà"}]}"""));
            await db.SaveChangesAsync();
        }

        var tracking = await DataAsync(await LookupAsync(fixture.Public, Phone, TrackingCode));
        var confirmed = await DataAsync(await fixture.Staff.PostAsJsonAsync($"{Bookings}/1/confirm", Command()));
        foreach (var field in new[] { "loaiPet", "sizeDuKien", "ghiChuDiUng", "ghiChuDiUngTheoDon" })
        {
            Assert.DoesNotContain(field, tracking.ToJsonString(), StringComparison.Ordinal);
            Assert.DoesNotContain(field, confirmed.ToJsonString(), StringComparison.Ordinal);
        }
    }

    private static void SeedSizeBands(PetSpaDbContext db) => db.HeSoCanNangSet.AddRange(
        new HeSoCanNang { Id = 1, MaSize = SizeBand.S, CanNangTu = 0m, CanNangDen = 5m },
        new HeSoCanNang { Id = 2, MaSize = SizeBand.M, CanNangTu = 5m, CanNangDen = 15m },
        new HeSoCanNang { Id = 3, MaSize = SizeBand.L, CanNangTu = 15m, CanNangDen = 25m },
        new HeSoCanNang { Id = 4, MaSize = SizeBand.XL, CanNangTu = 25m, CanNangDen = null });

    private static object Command() => new { requestId = Guid.NewGuid() };
    private static object Cancel(string type) => new
    {
        requestId = Guid.NewGuid(), loaiHuy = type, lyDo = type == "NO_SHOW" ? "Khách không liên hệ" : "Có lý do"
    };
    private static Task<HttpResponseMessage> LookupAsync(HttpClient client, string phone, string code) =>
        client.PostAsJsonAsync(Tracking, new { soDienThoai = phone, trackingCode = code });
    private static int[] BookingIds(JsonNode data) => data["items"]!.AsArray().Select(row => (int)row!["maDon"]!).ToArray();

    private static async Task<JsonNode> StaysAsync(HttpClient client, string group) =>
        await DataAsync(await client.GetAsync($"{HotelStays}?nhom={group}"));
    private static async Task AssertStaysAsync(HttpClient client, string group, int[] expected) =>
        Assert.Equal(expected, StayIds(await StaysAsync(client, group)));
    private static int[] StayIds(JsonNode data) =>
        data["items"]!.AsArray().Select(row => (int)row!["maChiTietDon"]!).ToArray();

    private static async Task SeedPetOneStayAsync(PetSpaDbContext db, string? privateCare)
    {
        db.Add(new LoaiPhong { Id = 1, TenPhong = "Phòng A", GiaMoiDem = 250_000m, SoLuongPhong = 5, IsActive = true });
        var pet = await db.ChiTietDonSet.Include(row => row.DonDatLich).SingleAsync(row => row.Id == 1);
        (pet.LoaiPhongId, pet.GiaPhongCamKet, pet.SoDemChot) = (1, 250_000m, 2);
        pet.DonDatLich.TongTamTinh = 625_000m;
        if (privateCare is not null)
            (pet.PhiChamSocMoiDem, pet.ViecChamSoc) = (50_000m, $$"""{"viec":{{privateCare}}}""");
        await db.SaveChangesAsync();
    }

    // Today is 2035-01-01 at the clinic. Each pet ID matches its booking ID, except 23, which shares booking 22.
    private static async Task SeedHotelStaysAsync(PostgresTestDatabase database)
    {
        await using var db = database.CreateContext();
        db.Add(new LoaiPhong { Id = 1, TenPhong = "Phòng A", GiaMoiDem = 200_000m, SoLuongPhong = 50, IsActive = true });
        db.Add(new KhungGioDatLich { Id = 4, Ngay = new DateOnly(2035, 1, 2), CaLamViecId = 1, MoNhanKhach = true,
            TongSlot = 10, TranPhut = 180 });
        const int today = 1, yesterday = 3, tomorrow = 4;
        var arrived = Now.AddHours(-15);

        Stay(10, yesterday, 2, BookingState.IN_PROGRESS, PetCareState.WAITING, arrived);
        Stay(11, yesterday, 3, BookingState.IN_PROGRESS, PetCareState.CANCELLED, arrived).NhanVienId = null;
        Stay(12, yesterday, 0, BookingState.IN_PROGRESS, PetCareState.READY, arrived, endHour: 20);
        Stay(13, yesterday, 1, BookingState.IN_PROGRESS, PetCareState.IN_PROGRESS, arrived, endHour: 19);
        Stay(14, yesterday, 1, BookingState.IN_PROGRESS, PetCareState.PAUSED, arrived);
        Stay(15, yesterday, 1, BookingState.COMPLETED, PetCareState.DONE, arrived).BanGiaoAt = Now;
        Stay(16, yesterday, 1, BookingState.CANCELLED, PetCareState.CANCELLED, arrived).TraLaiAt = Now;
        Stay(17, yesterday, 1, BookingState.IN_PROGRESS, PetCareState.WAITING, arrived).LoaiPhongId = null;
        Stay(18, today, 2, BookingState.CONFIRMED, PetCareState.NOT_ARRIVED);
        Stay(19, today, 2, BookingState.PENDING, PetCareState.NOT_ARRIVED);
        Stay(20, tomorrow, 3, BookingState.CONFIRMED, PetCareState.NOT_ARRIVED);
        Stay(21, today, 2, BookingState.IN_PROGRESS, PetCareState.NOT_ARRIVED);
        var shared = Stay(22, today, 5, BookingState.IN_PROGRESS, PetCareState.WAITING, Now).DonDatLich;
        shared.ChiTietDonDonDatLichItems.Add(Pet(23, PetCareState.NOT_ARRIVED, null));
        Invoice(Stay(24, today, 2, BookingState.CONFIRMED, PetCareState.NOT_ARRIVED), InvoiceState.UNPAID);
        Invoice(Stay(25, today, 2, BookingState.CONFIRMED, PetCareState.NOT_ARRIVED), InvoiceState.REVOKED);
        Stay(26, yesterday, 1, BookingState.IN_PROGRESS, PetCareState.WAITING, arrived)
            .DonDatLich.KetThucDuKien = new DateTimeOffset(2034, 12, 31, 17, 30, 0, TimeSpan.Zero);
        Stay(27, today, 2, BookingState.CONFIRMED, PetCareState.CANCELLED);
        await db.SaveChangesAsync();

        ChiTietDon Stay(int id, int slot, int returnDay, BookingState state, PetCareState care,
            DateTimeOffset? checkIn = null, int endHour = 11)
        {
            var end = new DateTimeOffset(2034, 12, 31, endHour - 7, 0, 0, TimeSpan.Zero).AddDays(returnDay);
            var pet = Pet(id, care, checkIn);
            pet.DonDatLich = new DonDatLich
            {
                Id = id, RequestId = Guid.NewGuid(), TrackingCode = $"STAY-{id}", KhachHangId = 1, TenNguoiDat = "Khách",
                EmailSnapshot = "stay@example.com", SoDienThoaiSnapshot = Phone, KhungGioId = slot, TrangThai = state,
                BatDauDuKien = arrived.AddHours(-12), KetThucDuKien = end, CreatedAt = Now
            };
            db.Add(pet);
            return pet;
        }

        static ChiTietDon Pet(int id, PetCareState care, DateTimeOffset? checkIn) => new()
        {
            Id = id, TenPetSnapshot = $"Bé {id}", CanNangKhaiBao = 5, NhanVienId = 1, LoaiPhongId = 1,
            TrangThaiChamSoc = care, CheckInAt = checkIn,
            ThuCung = new ThuCung { Id = id, KhachHangId = 1, LoaiPet = PetType.CHO, TenThuCung = $"Bé {id}", CanNang = 5 }
        };

        static void Invoice(ChiTietDon pet, InvoiceState state) => pet.DonDatLich.HoaDonDonDatLichItems.Add(
            new HoaDon { MaHoaDon = $"HD-{pet.Id}", TrangThai = state, TaoBoiId = 1 });
    }

    private static async Task<JsonNode> DataAsync(HttpResponseMessage response)
    {
        var content = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"Expected 200, got {response.StatusCode}. {content}");
        var body = JsonNode.Parse(content);
        Assert.True((bool?)body!["success"]);
        return Assert.IsAssignableFrom<JsonNode>(body["data"]);
    }

    private static async Task<JsonNode> ErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var body = Assert.IsAssignableFrom<JsonNode>(await response.Content.ReadFromJsonAsync<JsonNode>());
        Assert.Equal(code, (string?)body["errorCode"]);
        Assert.Null(body["data"]);
        Assert.False((bool?)body["success"]);
        Assert.False(string.IsNullOrWhiteSpace((string?)body["traceId"]));
        return body;
    }

    private static NhatKyChamSoc Log(int pet, string type, string path, string note) => new()
    {
        ChiTietDonId = pet, NhanVienId = 1, LoaiNhatKy = type, ObjectPath = path, GhiChu = note, GhiNhanAt = Now
    };

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly PostgresWebApplicationFactory _baseFactory;
        private readonly WebApplicationFactory<Program> _factory;
        public PostgresTestDatabase Database { get; }
        public TestClock Clock { get; } = new();
        public TestStorage Storage { get; } = new();
        public TestEmail Email { get; }
        public SlotLockGate SlotLock { get; } = new();
        public TrackingReadGate TrackingRead { get; } = new();
        public CommandLog Commands { get; } = new();
        public HttpClient Staff { get; }
        public HttpClient Admin { get; }
        public HttpClient Unprivileged { get; }
        public HttpClient Public { get; }

        private Fixture(PostgresTestDatabase database)
        {
            Database = database;
            Email = new TestEmail(database);
            _baseFactory = new PostgresWebApplicationFactory(database.ConnectionString);
            _factory = _baseFactory.WithWebHostBuilder(builder =>
            {
                builder.UseSetting("Billing:VietQrImageUrl", "https://payments.example/qr");
                builder.ConfigureTestServices(services =>
                {
                    services.AddSingleton<TimeProvider>(Clock);
                    services.AddSingleton<IFileStorageService>(Storage);
                    services.AddSingleton<IEmailSender>(Email);
                    services.AddSingleton<IOutboxEmailSender>(Email);
                    services.AddDbContext<PetSpaDbContext>((_, options) => options.AddInterceptors(SlotLock, TrackingRead, Commands));
                });
            });
            Staff = CreateClient(Employee(1));
            Admin = CreateClient(Employee(2));
            Unprivileged = CreateClient(Employee(3));
            Public = _factory.CreateClient();
        }

        private HttpClient CreateClient(NhanVien actor)
        {
            var client = _factory.CreateClient();
            using var scope = _factory.Services.CreateScope();
            var token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(actor).Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        public static async Task<Fixture> CreateAsync()
        {
            var database = await PostgresTestDatabase.CreateAsync();
            try
            {
                await using var db = database.CreateContext();
                await SeedAsync(db);
                return new Fixture(database);
            }
            catch
            {
                await database.DisposeAsync();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            Public.Dispose();
            Staff.Dispose();
            Admin.Dispose();
            Unprivileged.Dispose();
            await _factory.DisposeAsync();
            await _baseFactory.DisposeAsync();
            await Database.DisposeAsync();
        }

        private static NhanVien Employee(int id) => new()
        {
            Id = id, TenDangNhap = $"staff-login-{id}", TenNhanVien = $"Nhân viên {id}",
            VaiTro = id == 2 ? Role.ADMIN : Role.STAFF, IsActive = true
        };

        private static async Task SeedAsync(PetSpaDbContext db)
        {
            db.AddRange(Employee(1), Employee(2), Employee(3), new Quyen { MaQuyen = "BOOKING_APPROVE", TenQuyen = "Duyệt đơn" });
            db.AddRange(new NhanVienQuyen { NhanVienId = 1, MaQuyen = "BOOKING_APPROVE", CapBoiId = 2 },
                new NhanVienQuyen { NhanVienId = 2, MaQuyen = "BOOKING_APPROVE", CapBoiId = 2 });
            var (today, yesterday) = (new DateOnly(2035, 1, 1), new DateOnly(2034, 12, 31));
            db.AddRange(Shift(1, 8), Shift(2, 12), Shift(3, 16));
            db.AddRange(Slot(1, today, 1, 1, 15), Slot(2, today, 2, 4, 140), Slot(3, yesterday, 3, 2, 50));
            db.Add(new DichVu { Id = 1, TenDichVu = "Spa", LoaiDichVu = "SPA", ThoiLuongPhut = 60, IsActive = true });
            db.Add(new KhachHang { Id = 1, HoTen = "Khách", SoDienThoai = "0909999999", Email = "master@example.com" });
            db.AddRange(Booking(1, TrackingCode, Phone, 1, BookingState.PENDING, Now),
                Booking(2, "TRK-2222", Phone, 1, BookingState.PENDING, Now),
                Booking(3, "TRK-3333", "0902222222", 1, BookingState.CONFIRMED, Now),
                Booking(4, "TRK-4444", Phone, 3, BookingState.PENDING, Now.AddHours(-1)));
            for (var id = 1; id <= 3; id++)
            {
                db.Add(new ThuCung { Id = id, KhachHangId = 1, LoaiPet = PetType.CHO, TenThuCung = $"Pet {id}", CanNang = 5 });
                db.Add(new ChiTietDon { Id = id, ThuCungId = id, DonDatLichId = id == 3 ? 3 : 1,
                    TenPetSnapshot = $"Pet {id}", CanNangKhaiBao = 5, NhanVienId = 1 });
            }
            db.AddRange(Service(1, 2, 40), Service(1, 2, 30), Service(1, 3, 20), Service(2, 2, 20));
            await db.SaveChangesAsync();
        }

        private static DonDatLich Booking(int id, string code, string phone, int slot, BookingState state, DateTimeOffset created) => new()
        {
            Id = id, RequestId = Guid.NewGuid(), TrackingCode = code, KhachHangId = 1, TenNguoiDat = "Khách",
            EmailSnapshot = "booking@example.com", SoDienThoaiSnapshot = phone, KhungGioId = slot, TrangThai = state,
            BatDauDuKien = Now.AddHours(3), KetThucDuKien = Now.AddHours(6), MocCuoiCa = Now.AddHours(4), CreatedAt = created,
            ChinhSachSnapshot = """{"ghiChu":"noi-bo-ghi-chu"}""", TongTamTinh = 100_000m
        };

        private static CaLamViec Shift(int id, int start) => new()
        {
            Id = id, TenCa = $"Ca {id}", GioBatDau = new TimeOnly(start, 0), GioKetThuc = new TimeOnly(start + 3, 0),
            SucChuaPet = 10, TranPhut = 180, IsActive = true
        };

        private static KhungGioDatLich Slot(int id, DateOnly day, int shift, int seats, int minutes) => new()
        {
            Id = id, Ngay = day, CaLamViecId = shift, MoNhanKhach = true, TongSlot = 10, TranPhut = 180,
            SlotDaDat = seats, PhutDaGiu = minutes
        };

        private static DichVuTrongDon Service(int pet, int slot, int minutes) => new()
        {
            ChiTietDonId = pet, KhungGioId = slot, ThoiLuongSnapshot = minutes, RequestId = Guid.NewGuid(),
            TenSnapshot = "Spa", DichVuId = 1
        };
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = BookingManagementEndpointTests.Now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class TestStorage : IFileStorageService
    {
        public ConcurrentQueue<string> Requests { get; } = new();
        public bool Fail { get; set; }
        public Task<Uri> CreateReadUrlAsync(string objectPath, CancellationToken cancellationToken = default)
        {
            Requests.Enqueue(objectPath);
            if (Fail)
                throw new FileStorageException("Không thể truy cập kho lưu trữ ảnh.", "STORAGE_UNAVAILABLE");
            return Task.FromResult(new Uri($"https://photos.example/{Guid.NewGuid():N}"));
        }
        public Task<string> UploadPhotoAsync(byte[] content, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public Task DeleteAsync(string objectPath, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    // Pause one request after its graph read, then let an independent booking release the shared slot.
    private sealed class SlotLockGate : DbCommandInterceptor
    {
        private int _armed;
        public TaskCompletionSource BeforeLock { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Arm() => Interlocked.Exchange(ref _armed, 1);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM khung_gio_dat_lich", StringComparison.Ordinal) &&
                command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal) &&
                Interlocked.Exchange(ref _armed, 0) == 1)
            {
                BeforeLock.TrySetResult();
                await Resume.Task.WaitAsync(cancellationToken);
            }
            return result;
        }
    }

    private sealed class TrackingReadGate : DbCommandInterceptor
    {
        private int _armed;
        public TaskCompletionSource BeforePets { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Arm() => Interlocked.Exchange(ref _armed, 1);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            // A split SELECT for the pets runs after the parent booking row has already been read.
            if (command.CommandText.Contains("FROM don_dat_lich AS", StringComparison.Ordinal) &&
                command.CommandText.Contains("chi_tiet_don AS", StringComparison.Ordinal) &&
                Interlocked.Exchange(ref _armed, 0) == 1)
            {
                BeforePets.TrySetResult();
                await Resume.Task.WaitAsync(cancellationToken);
            }
            return result;
        }
    }

    private sealed class CommandLog : DbCommandInterceptor
    {
        public ConcurrentQueue<string> Texts { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Texts.Enqueue(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }

    private sealed class TestEmail(PostgresTestDatabase database) : IEmailSender, IOutboxEmailSender
    {
        public Task SendTrackingResendAsync(string recipient, string trackingCode, CancellationToken ct) =>
            throw new InvalidOperationException("Sprint 1 does not send tracking resend emails.");
        public Task SendRefundConfirmedAsync(string recipient, string trackingCode, int refundId, decimal amount,
            DateTimeOffset refundedAt, CancellationToken ct) =>
            throw new InvalidOperationException("Sprint 1 does not send refund emails.");

        public int ApprovalAttempts { get; private set; }
        public bool ConfirmedBeforeAttempt { get; private set; }
        public bool Fail { get; set; }

        public Task SendAsync(string recipient, RenderedEmail email, CancellationToken cancellationToken = default)
        {
            ApprovalAttempts++;
            if (Fail)
                throw new InvalidOperationException("Simulated SMTP failure.");
            return Task.CompletedTask;
        }

        public Task SendTrackingCodeAsync(string recipient, string trackingCode, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public async Task SendBookingConfirmedAsync(string recipient, string trackingCode, CancellationToken cancellationToken)
        {
            ApprovalAttempts++;
            await using var db = database.CreateContext();
            ConfirmedBeforeAttempt = await db.DonDatLichSet.AnyAsync(booking =>
                booking.TrackingCode == trackingCode && booking.EmailSnapshot == recipient
                && booking.TrangThai == BookingState.CONFIRMED, cancellationToken);
            if (Fail)
                throw new InvalidOperationException("Simulated SMTP failure.");
        }
    }
}
