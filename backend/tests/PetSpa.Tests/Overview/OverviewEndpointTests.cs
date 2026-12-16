using System.Linq.Expressions;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Identity;
using PetSpa.Api.Services.Overview;
using PetSpa.Core.Entities.Billing;
using PetSpa.Core.Entities.Booking;
using PetSpa.Core.Entities.Identity;
using PetSpa.Core.Entities.Scheduling;
using PetSpa.Core.Enums;
using PetSpa.Tests.Infrastructure;
using Xunit;
using Xunit.Abstractions;

namespace PetSpa.Tests.Overview;

public class OverviewEndpointTests(ITestOutputHelper output)
{
    private const string OverviewUrl = "/api/internal/overview";
    private static readonly DateTimeOffset DefaultClock = new(2026, 12, 16, 3, 0, 0, TimeSpan.Zero); // 10:00 VN 2026-12-16
    private static readonly string[] ExpectedDataKeys =
        ["doanhThu", "ngay", "soDonCho", "soPetSanSang", "soPetTrongTiem"];

    // Covers A01, A02, A03, A04, A07, A10, A11, E04
    [Fact]
    public async Task E37_Access_PrecedesValidation()
    {
        using var host = CreateHost(DefaultClock, SeedActors);

        // A01: Missing JWT -> 401 UNAUTHENTICATED
        using var anonymous = host.CreateClient();
        using var a01 = await anonymous.GetAsync(OverviewUrl);
        a01.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await AssertErrorEnvelopeAsync(a01, "UNAUTHENTICATED");

        // A02: Invalid JWT -> 401 UNAUTHENTICATED
        using var invalidJwt = host.CreateClient();
        invalidJwt.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-valid-jwt");
        using var a02 = await invalidJwt.GetAsync(OverviewUrl);
        a02.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await AssertErrorEnvelopeAsync(a02, "UNAUTHENTICATED");

        // A03: Active Staff without BOOKING_APPROVE -> 403 FORBIDDEN
        using var staffNoGrant = host.AuthorizedClient(4);
        using var a03Staff = await staffNoGrant.GetAsync(OverviewUrl);
        a03Staff.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AssertErrorEnvelopeAsync(a03Staff, "FORBIDDEN");

        // A11: Active Admin without BOOKING_APPROVE from the start -> 403 FORBIDDEN
        using var adminNoGrant = host.AuthorizedClient(5);
        using var a11Admin = await adminNoGrant.GetAsync(OverviewUrl);
        a11Admin.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AssertErrorEnvelopeAsync(a11Admin, "FORBIDDEN");

        // A07: Missing grant + invalid date query -> 403 FORBIDDEN (authz precedes validation)
        using var a07 = await staffNoGrant.GetAsync(OverviewUrl + "?tuNgay=not-a-date");
        a07.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AssertErrorEnvelopeAsync(a07, "FORBIDDEN");

        // A04: Valid JWT issued while active, then employee deactivated -> 403 FORBIDDEN
        using var deactivatedClient = host.AuthorizedClient(6);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var emp = db.NhanVienSet.Find(6)!;
            emp.IsActive = false;
            db.SaveChanges();
        }
        using var a04 = await deactivatedClient.GetAsync(OverviewUrl);
        a04.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AssertErrorEnvelopeAsync(a04, "FORBIDDEN");

        // A10: Valid JWT issued with BOOKING_APPROVE, then grant revoked in DB -> 403 FORBIDDEN with old token
        using var revokedGrantClient = host.AuthorizedClient(7);
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var grant = db.NhanVienQuyenSet.Single(g => g.NhanVienId == 7 && g.MaQuyen == "BOOKING_APPROVE");
            db.NhanVienQuyenSet.Remove(grant);
            db.SaveChanges();
        }
        using var a10 = await revokedGrantClient.GetAsync(OverviewUrl);
        a10.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        await AssertErrorEnvelopeAsync(a10, "FORBIDDEN");
    }

    // Covers A05, A06, A08, C01, D01, D02, E01, E02, E03, E06
    [Fact]
    public async Task E37_Empty_ReturnsContract()
    {
        using var host = CreateHost(DefaultClock, SeedActors);

        // A06, C01, D01, E01, E02: Admin with BOOKING_APPROVE on empty DB
        using var admin = host.AuthorizedClient(1);
        using var adminResp = await admin.GetAsync(OverviewUrl);
        adminResp.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var doc = await ParseJsonAsync(adminResp))
        {
            var root = doc.RootElement;
            root.GetProperty("success").GetBoolean().Should().BeTrue();
            root.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
            var data = root.GetProperty("data");
            data.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal)
                .Should().Equal(ExpectedDataKeys);
            data.GetProperty("ngay").GetString().Should().Be("2026-12-16");
            data.GetProperty("soDonCho").GetInt32().Should().Be(0);
            data.GetProperty("soPetTrongTiem").GetInt32().Should().Be(0);
            data.GetProperty("soPetSanSang").GetInt32().Should().Be(0);
            data.GetProperty("doanhThu").ValueKind.Should().Be(JsonValueKind.Number);
            data.GetProperty("doanhThu").GetDecimal().Should().Be(0m);
        }

        // A05, D02, E02, E03, E06: Staff with BOOKING_APPROVE and WITHOUT REPORT_READ
        using var staff = host.AuthorizedClient(2);
        using var staffResp = await staff.GetAsync(OverviewUrl);
        staffResp.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var doc = await ParseJsonAsync(staffResp))
        {
            var data = doc.RootElement.GetProperty("data");
            data.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal)
                .Should().Equal(ExpectedDataKeys);
            data.GetProperty("ngay").GetString().Should().Be("2026-12-16");
            data.GetProperty("soDonCho").GetInt32().Should().Be(0);
            data.GetProperty("soPetTrongTiem").GetInt32().Should().Be(0);
            data.GetProperty("soPetSanSang").GetInt32().Should().Be(0);
            data.TryGetProperty("doanhThu", out var revenue).Should().BeTrue();
            revenue.ValueKind.Should().Be(JsonValueKind.Null);
        }

        // A08, D02, E03, E06: Staff with BOOKING_APPROVE AND REPORT_READ still receives explicit null
        using var staffWithReportRead = host.AuthorizedClient(3);
        using var staffReportResp = await staffWithReportRead.GetAsync(OverviewUrl);
        staffReportResp.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var doc = await ParseJsonAsync(staffReportResp))
        {
            var data = doc.RootElement.GetProperty("data");
            data.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal)
                .Should().Equal(ExpectedDataKeys);
            data.TryGetProperty("doanhThu", out var revenue).Should().BeTrue();
            revenue.ValueKind.Should().Be(JsonValueKind.Null);
        }
    }

    // Covers B01-B12, A07 (with invalid range), E04, E05
    [Theory]
    [InlineData("B01", "", HttpStatusCode.OK, null, null)]
    [InlineData("B02", "?tuNgay=2026-12-16", HttpStatusCode.BadRequest, "VALIDATION_FAILED", "denNgay")]
    [InlineData("B03", "?denNgay=2026-12-16", HttpStatusCode.BadRequest, "VALIDATION_FAILED", "tuNgay")]
    [InlineData("B04", "?tuNgay=&denNgay=", HttpStatusCode.BadRequest, "VALIDATION_FAILED", "tuNgay")]
    [InlineData("B05", "?tuNgay=2026-1-1&denNgay=2026-12-16", HttpStatusCode.BadRequest, "VALIDATION_FAILED", "tuNgay")]
    [InlineData("B06", "?tuNgay=2026-02-30&denNgay=2026-03-01", HttpStatusCode.BadRequest, "VALIDATION_FAILED", "tuNgay")]
    [InlineData("B07", "?tuNgay=2026-12-17&denNgay=2026-12-16", HttpStatusCode.BadRequest, "INVALID_DATE_RANGE", "denNgay")]
    [InlineData("B08", "?tuNgay=2026-01-01&denNgay=2026-03-31", HttpStatusCode.OK, null, null)]
    [InlineData("B09", "?tuNgay=2026-01-01&denNgay=2026-04-01", HttpStatusCode.BadRequest, "INVALID_DATE_RANGE", "denNgay")]
    [InlineData("B10", "?tuNgay=2026-12-16&denNgay=2026-12-16", HttpStatusCode.OK, null, null)]
    [InlineData("B11", "?tuNgay=2027-01-01&denNgay=2027-01-10", HttpStatusCode.OK, null, null)]
    [InlineData("B12-min", "?tuNgay=0001-01-01&denNgay=0001-01-01", HttpStatusCode.BadRequest, "INVALID_DATE_RANGE", "tuNgay")]
    [InlineData("B12-max", "?tuNgay=9999-12-31&denNgay=9999-12-31", HttpStatusCode.BadRequest, "INVALID_DATE_RANGE", "denNgay")]
    [InlineData("B12-max-end", "?tuNgay=9999-12-30&denNgay=9999-12-31", HttpStatusCode.BadRequest, "INVALID_DATE_RANGE", "denNgay")]
    public async Task E37_DateQuery_ValidatesInclusiveRange(
        string caseId, string query, HttpStatusCode expectedStatus, string? expectedErrorCode, string? expectedField)
    {
        _ = caseId;
        var justAfterVietnamMidnight = new DateTimeOffset(2026, 12, 15, 17, 30, 0, TimeSpan.Zero); // 00:30 VN 2026-12-16
        using var host = CreateHost(justAfterVietnamMidnight, SeedActors);

        using var admin = host.AuthorizedClient(1);
        using var response = await admin.GetAsync(OverviewUrl + query);
        response.StatusCode.Should().Be(expectedStatus);

        if (expectedStatus == HttpStatusCode.OK)
        {
            using var doc = await ParseJsonAsync(response);
            var data = doc.RootElement.GetProperty("data");
            data.GetProperty("ngay").GetString().Should().Be("2026-12-16");
            data.GetProperty("doanhThu").GetDecimal().Should().Be(0m);
        }
        else
        {
            await AssertErrorEnvelopeAsync(response, expectedErrorCode!, expectedField);

            // Missing grant + invalid date query still returns 403 FORBIDDEN before validation
            using var staffNoGrant = host.AuthorizedClient(4);
            using var forbidden = await staffNoGrant.GetAsync(OverviewUrl + query);
            forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            await AssertErrorEnvelopeAsync(forbidden, "FORBIDDEN");
        }
    }

    // Covers C02, C03, C04, C12
    [Fact]
    public async Task E37_CountsPendingBookingsOnce()
    {
        using var host = CreateHost(DefaultClock, db =>
        {
            SeedActors(db);
            SeedBaseEntities(db);

            // C02: 1 PENDING booking with 3 distinct pets -> counts once
            db.DonDatLichSet.Add(Booking(1, BookingState.PENDING, 1, DefaultClock));
            db.ChiTietDonSet.AddRange(
                Pet(1, 1, 1, PetCareState.NOT_ARRIVED, null, null, null),
                Pet(2, 1, 2, PetCareState.NOT_ARRIVED, null, null, null),
                Pet(3, 1, 3, PetCareState.NOT_ARRIVED, null, null, null));

            // C03: 1 future PENDING booking -> counts once
            db.DonDatLichSet.Add(Booking(2, BookingState.PENDING, 2, DefaultClock.AddDays(30)));
            db.ChiTietDonSet.Add(Pet(4, 2, 1, PetCareState.NOT_ARRIVED, null, null, null));

            // C04: All other valid BookingState values (CONFIRMED, IN_PROGRESS, COMPLETED, CANCELLED) -> 0
            db.DonDatLichSet.AddRange(
                Booking(3, BookingState.CONFIRMED, 1, DefaultClock),
                Booking(4, BookingState.IN_PROGRESS, 1, DefaultClock),
                Booking(5, BookingState.COMPLETED, 1, DefaultClock),
                Booking(6, BookingState.CANCELLED, 1, DefaultClock));

            db.SaveChanges();
        });

        using var admin = host.AuthorizedClient(1);
        using var resp = await admin.GetAsync(OverviewUrl);
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var doc = await ParseJsonAsync(resp))
        {
            var data = doc.RootElement.GetProperty("data");
            data.GetProperty("soDonCho").GetInt32().Should().Be(2);
            data.GetProperty("soPetTrongTiem").GetInt32().Should().Be(0);
            data.GetProperty("soPetSanSang").GetInt32().Should().Be(0);
        }

        // C03 & C12: Past period still counts future PENDING bookings
        using var pastResp = await admin.GetAsync(OverviewUrl + "?tuNgay=2026-11-01&denNgay=2026-11-10");
        pastResp.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var doc = await ParseJsonAsync(pastResp))
        {
            doc.RootElement.GetProperty("data").GetProperty("soDonCho").GetInt32().Should().Be(2);
        }
    }

    // Covers C05, C06, C07, C08, C09, C10, C11, C12, C13, E05 (P01..P11 table)
    [Fact]
    public async Task E37_CountsPresentAndReadyPets()
    {
        var t = DefaultClock;

        using var host = CreateHost(t, db =>
        {
            SeedActors(db);
            SeedBaseEntities(db);

            // C3-CR03: Seed valid LoaiPhong (Id = 1) referenced by Hotel pet P09 (fk_chi_tiet_don_loai_phong_id)
            db.LoaiPhongSet.Add(new LoaiPhong
            {
                Id = 1,
                TenPhong = "Phòng VIP",
                GiaMoiDem = 200_000m,
                SoLuongPhong = 5,
                IsActive = true,
                CreatedAt = t.AddDays(-10),
                UpdatedAt = t.AddDays(-10)
            });

            db.DonDatLichSet.AddRange(
                Booking(10, BookingState.IN_PROGRESS, 1, t.AddHours(-3)),
                Booking(11, BookingState.IN_PROGRESS, 1, t.AddHours(-30)),
                Booking(12, BookingState.COMPLETED, 1, t.AddHours(-4)),
                Booking(13, BookingState.CANCELLED, 1, t.AddHours(-3)));

            // Unpaid invoice on booking 10 to verify P05 READY is independent of payment (C07)
            db.HoaDonSet.Add(new HoaDon
            {
                Id = 100, MaHoaDon = "HD-UNPAID-10", DonDatLichId = 10, TaoBoiId = 1,
                TrangThai = InvoiceState.UNPAID, TongTien = 300_000m, CocKhauTru = 0m, ConPhaiTra = 300_000m,
                CreatedAt = t.AddHours(-3), UpdatedAt = t.AddHours(-3)
            });

            // Each row has a distinct (DonDatLichId, ThuCungId) pair; P05 shares IN_PROGRESS booking 10 with P03.
            db.ChiTietDonSet.AddRange(
                // P01 (C05): NOT_ARRIVED without CheckInAt -> 0 / 0
                Pet(101, 10, 1, PetCareState.NOT_ARRIVED, null, null, null),
                // P02 (C06): WAITING, T-1h -> 1 / 0
                Pet(102, 10, 2, PetCareState.WAITING, t.AddHours(-1), null, null),
                // P03 (C06): IN_PROGRESS, T-2h -> 1 / 0
                Pet(103, 10, 3, PetCareState.IN_PROGRESS, t.AddHours(-2), null, null),
                // P04 (C06): PAUSED, T-2h -> 1 / 0
                Pet(104, 10, 4, PetCareState.PAUSED, t.AddHours(-2), null, null),
                // P05 (C07): READY on IN_PROGRESS unpaid booking 10, T-3h -> 1 / 1
                Pet(105, 10, 5, PetCareState.READY, t.AddHours(-3), null, null, readyAt: t.AddHours(-1)),
                // P06 (C08): DONE with BanGiaoAt, T-4h..T-1h -> 0 / 0
                Pet(106, 12, 6, PetCareState.DONE, t.AddHours(-4), t.AddHours(-1), null, readyAt: t.AddHours(-2)),
                // P07 (C09): CANCELLED after check-in, waiting for return (TraLaiAt null) -> 1 / 0
                Pet(107, 13, 7, PetCareState.CANCELLED, t.AddHours(-2), null, null, huyAt: t.AddHours(-1)),
                // P08 (C10): CANCELLED after check-in and returned (TraLaiAt T-1h) -> 0 / 0
                Pet(108, 13, 8, PetCareState.CANCELLED, t.AddHours(-3), null, t.AddHours(-1), huyAt: t.AddHours(-2)),
                // P09 (C11): IN_PROGRESS Hotel overnight pet, T-26h -> 1 / 0
                Pet(109, 11, 9, PetCareState.IN_PROGRESS, t.AddHours(-26), null, null, loaiPhongId: 1, soDemChot: 3),
                // P10 (C07): READY from yesterday, T-30h -> 1 / 1
                Pet(110, 11, 10, PetCareState.READY, t.AddHours(-30), null, null, readyAt: t.AddHours(-24)),
                // P11 (C13): CANCELLED before check-in (CheckInAt null, TraLaiAt T-1h) -> 0 / 0
                Pet(111, 13, 11, PetCareState.CANCELLED, null, null, t.AddHours(-1), huyAt: t.AddHours(-2)));

            db.SaveChanges();
        });

        using var staff = host.AuthorizedClient(2);
        using (var resp = await staff.GetAsync(OverviewUrl))
        {
            resp.StatusCode.Should().Be(HttpStatusCode.OK);
            using var doc = await ParseJsonAsync(resp);
            var data = doc.RootElement.GetProperty("data");
            var present = data.GetProperty("soPetTrongTiem").GetInt32();
            var ready = data.GetProperty("soPetSanSang").GetInt32();
            present.Should().Be(7);
            ready.Should().Be(2);
            ready.Should().BeInRange(0, present);
        }

        // C08: Partial handover of P05 -> DONE + BanGiaoAt -> present=6, ready=1
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var pet = db.ChiTietDonSet.Find(105)!;
            pet.TrangThaiChamSoc = PetCareState.DONE;
            pet.BanGiaoAt = t;
            db.SaveChanges();
        }

        // C12 & E05: Two different date periods produce identical current counts and today's VN date
        foreach (var query in new[] { "?tuNgay=2026-11-01&denNgay=2026-11-10", "?tuNgay=2027-01-01&denNgay=2027-01-10" })
        {
            using var resp = await staff.GetAsync(OverviewUrl + query);
            resp.StatusCode.Should().Be(HttpStatusCode.OK);
            using var doc = await ParseJsonAsync(resp);
            var data = doc.RootElement.GetProperty("data");
            data.GetProperty("ngay").GetString().Should().Be("2026-12-16");
            var present = data.GetProperty("soPetTrongTiem").GetInt32();
            var ready = data.GetProperty("soPetSanSang").GetInt32();
            present.Should().Be(6);
            ready.Should().Be(1);
            ready.Should().BeInRange(0, present);
        }
    }

    // Covers D03, D04, D05, D06, D07, D08, D09, E05
    [Fact]
    public async Task E37_Revenue_UsesPaidAtAndGrossTotal()
    {
        var afterPeriodClock = new DateTimeOffset(2026, 12, 18, 3, 0, 0, TimeSpan.Zero); // 10:00 VN 2026-12-18
        using var host = CreateHost(afterPeriodClock, SeedRevenueFixture);

        using var admin = host.AuthorizedClient(1);
        using var resp = await admin.GetAsync(OverviewUrl + "?tuNgay=2026-12-16&denNgay=2026-12-16");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        using var doc = await ParseJsonAsync(resp);
        var data = doc.RootElement.GetProperty("data");
        data.GetProperty("ngay").GetString().Should().Be("2026-12-18"); // E05: today VN even for past range
        data.GetProperty("doanhThu").GetDecimal().Should().Be(1_050_000m); // I01(500k) + I02(300k) + I07(250k)
        data.GetProperty("soDonCho").GetInt32().Should().Be(0);
        data.GetProperty("soPetTrongTiem").GetInt32().Should().Be(0);
        data.GetProperty("soPetSanSang").GetInt32().Should().Be(0);
    }

    // Covers A08, D02, E03, E06
    [Fact]
    public async Task E37_Revenue_StaffAlwaysGetsExplicitNull()
    {
        var afterPeriodClock = new DateTimeOffset(2026, 12, 18, 3, 0, 0, TimeSpan.Zero);
        using var host = CreateHost(afterPeriodClock, SeedRevenueFixture);

        // Staff with both BOOKING_APPROVE and REPORT_READ
        using var staffWithReportRead = host.AuthorizedClient(3);
        using var resp = await staffWithReportRead.GetAsync(OverviewUrl + "?tuNgay=2026-12-16&denNgay=2026-12-16");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        using var doc = await ParseJsonAsync(resp);
        var data = doc.RootElement.GetProperty("data");
        data.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal)
            .Should().Equal(ExpectedDataKeys);
        data.TryGetProperty("doanhThu", out var revenue).Should().BeTrue();
        revenue.ValueKind.Should().Be(JsonValueKind.Null);
    }

    // Covers C3-CR01: Staff with BOOKING_APPROVE + REPORT_READ succeeds with null doanhThu and NEVER queries HoaDon
    [Fact]
    public async Task E37_Staff_DoesNotQueryInvoices()
    {
        var afterPeriodClock = new DateTimeOffset(2026, 12, 18, 3, 0, 0, TimeSpan.Zero);
        var observer = new HoaDonQueryObservingInterceptor();
        using var host = CreateInterceptedHost(afterPeriodClock, SeedRevenueFixture, observer);

        using var staffWithReportRead = host.AuthorizedClient(3);
        observer.Armed = true;

        using var resp = await staffWithReportRead.GetAsync(OverviewUrl + "?tuNgay=2026-12-16&denNgay=2026-12-16");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        using var doc = await ParseJsonAsync(resp);
        var data = doc.RootElement.GetProperty("data");
        data.TryGetProperty("doanhThu", out var revenue).Should().BeTrue();
        revenue.ValueKind.Should().Be(JsonValueKind.Null);

        observer.TotalQueriesObserved.Should().BeGreaterThanOrEqualTo(3,
            "grant, pending booking, and pet presence queries must be observed so cache bypass cannot hide queries");
        observer.HoaDonQueriesObserved.Should().Be(0,
            "Staff requests must not compile or execute any HoaDon query");
    }

    // Covers C3-CR01 (positive control): Admin on an isolated host actually queries HoaDon and returns 1,050,000
    [Fact]
    public async Task E37_Admin_QueriesInvoices()
    {
        var afterPeriodClock = new DateTimeOffset(2026, 12, 18, 3, 0, 0, TimeSpan.Zero);
        var observer = new HoaDonQueryObservingInterceptor();
        using var host = CreateInterceptedHost(afterPeriodClock, SeedRevenueFixture, observer);

        using var admin = host.AuthorizedClient(1);
        observer.Armed = true;

        using var resp = await admin.GetAsync(OverviewUrl + "?tuNgay=2026-12-16&denNgay=2026-12-16");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        using var doc = await ParseJsonAsync(resp);
        doc.RootElement.GetProperty("data").GetProperty("doanhThu").GetDecimal().Should().Be(1_050_000m);

        observer.HoaDonQueriesObserved.Should().Be(1,
            "positive control must prove the interceptor detects HoaDon queries when Admin requests revenue");
    }

    // Covers C3-CR02: Entirely future period (tuNgay > today VN) returns 0 for Admin even with defensive future PAID invoice
    [Fact]
    public async Task E37_Revenue_EntirelyFuturePeriodReturnsZeroEvenWithFuturePaidInvoice()
    {
        using var host = CreateHost(DefaultClock, SeedFuturePaidInvoiceFixture);

        using var admin = host.AuthorizedClient(1);
        using var resp = await admin.GetAsync(OverviewUrl + "?tuNgay=2026-12-20&denNgay=2026-12-20");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        using var doc = await ParseJsonAsync(resp);
        var data = doc.RootElement.GetProperty("data");
        data.GetProperty("ngay").GetString().Should().Be("2026-12-16");
        data.GetProperty("doanhThu").GetDecimal().Should().Be(0m);
        data.GetProperty("soDonCho").GetInt32().Should().Be(1);
        data.GetProperty("soPetTrongTiem").GetInt32().Should().Be(1);
        data.GetProperty("soPetSanSang").GetInt32().Should().Be(1);
    }

    // Covers C3-CR02: Future period still returns explicit null for Staff and preserves operational counts
    [Fact]
    public async Task E37_Revenue_FuturePeriodStillReturnsNullForStaff()
    {
        using var host = CreateHost(DefaultClock, SeedFuturePaidInvoiceFixture);

        using var staff = host.AuthorizedClient(2);
        using var resp = await staff.GetAsync(OverviewUrl + "?tuNgay=2026-12-20&denNgay=2026-12-20");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);

        using var doc = await ParseJsonAsync(resp);
        var data = doc.RootElement.GetProperty("data");
        data.GetProperty("ngay").GetString().Should().Be("2026-12-16");
        data.TryGetProperty("doanhThu", out var revenue).Should().BeTrue();
        revenue.ValueKind.Should().Be(JsonValueKind.Null);
        data.GetProperty("soDonCho").GetInt32().Should().Be(1);
        data.GetProperty("soPetTrongTiem").GetInt32().Should().Be(1);
        data.GetProperty("soPetSanSang").GetInt32().Should().Be(1);
    }

    // Covers C3-CR02: Future range exceeding 90 days still fails validation with 400 INVALID_DATE_RANGE
    [Fact]
    public async Task E37_Revenue_FutureRangeStillValidatesMaximumDays()
    {
        using var host = CreateHost(DefaultClock, SeedFuturePaidInvoiceFixture);

        using var admin = host.AuthorizedClient(1);
        using var resp = await admin.GetAsync(OverviewUrl + "?tuNgay=2027-01-01&denNgay=2027-04-02");
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await AssertErrorEnvelopeAsync(resp, "INVALID_DATE_RANGE", "denNgay");
    }

    // Covers C3-CR02: Entirely future period skips HoaDon query for Admin, while period overlapping today still queries HoaDon
    [Fact]
    public async Task E37_Revenue_EntirelyFuturePeriodSkipsInvoiceQuery()
    {
        var futureObserver = new HoaDonQueryObservingInterceptor();
        using (var futureHost = CreateInterceptedHost(DefaultClock, SeedFuturePaidInvoiceFixture, futureObserver))
        {
            using var admin = futureHost.AuthorizedClient(1);
            futureObserver.Armed = true;

            using var resp = await admin.GetAsync(OverviewUrl + "?tuNgay=2026-12-20&denNgay=2026-12-20");
            resp.StatusCode.Should().Be(HttpStatusCode.OK);
            using var doc = await ParseJsonAsync(resp);
            doc.RootElement.GetProperty("data").GetProperty("doanhThu").GetDecimal().Should().Be(0m);

            futureObserver.TotalQueriesObserved.Should().BeGreaterThanOrEqualTo(3);
            futureObserver.HoaDonQueriesObserved.Should().Be(0,
                "entirely future period (tuNgay > today) must skip HoaDon query even for Admin");
        }

        // Non-future overlapping period (tuNgay == today, denNgay > today) must NOT take the fast path
        var overlapObserver = new HoaDonQueryObservingInterceptor();
        using (var overlapHost = CreateInterceptedHost(DefaultClock, SeedFuturePaidInvoiceFixture, overlapObserver))
        {
            using var admin = overlapHost.AuthorizedClient(1);
            overlapObserver.Armed = true;

            using var resp = await admin.GetAsync(OverviewUrl + "?tuNgay=2026-12-16&denNgay=2026-12-20");
            resp.StatusCode.Should().Be(HttpStatusCode.OK);
            overlapObserver.HoaDonQueriesObserved.Should().Be(1);
        }
    }

    // Covers A09: Admin demoted to Staff in DB, keeping BOOKING_APPROVE and reusing old Admin JWT -> 200 with null doanhThu
    [Fact]
    public async Task E37_Revenue_DemotedAdminWithOldJwtGetsNull()
    {
        var afterPeriodClock = new DateTimeOffset(2026, 12, 18, 3, 0, 0, TimeSpan.Zero);
        using var host = CreateHost(afterPeriodClock, SeedRevenueFixture);

        using var client = host.AuthorizedClient(1);
        const string url = OverviewUrl + "?tuNgay=2026-12-16&denNgay=2026-12-16";

        using (var beforeResp = await client.GetAsync(url))
        {
            beforeResp.StatusCode.Should().Be(HttpStatusCode.OK);
            using var doc = await ParseJsonAsync(beforeResp);
            doc.RootElement.GetProperty("data").GetProperty("doanhThu").GetDecimal().Should().Be(1_050_000m);
        }

        // Demote role to STAFF in a separate DB scope while keeping BOOKING_APPROVE grant; do NOT reissue JWT
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
            var admin = db.NhanVienSet.Find(1)!;
            admin.VaiTro = Role.STAFF;
            db.SaveChanges();
        }

        using (var afterResp = await client.GetAsync(url))
        {
            afterResp.StatusCode.Should().Be(HttpStatusCode.OK);
            using var doc = await ParseJsonAsync(afterResp);
            var data = doc.RootElement.GetProperty("data");
            data.TryGetProperty("doanhThu", out var revenue).Should().BeTrue();
            revenue.ValueKind.Should().Be(JsonValueKind.Null);
        }
    }

    // Covers D11, D12: Separate inconsistent-row fixture proves PAID predicate and PaidAt != null predicate
    [Fact]
    public async Task E37_Revenue_ExcludesRevokedWithPaidAtAndPaidWithoutPaidAt()
    {
        var afterPeriodClock = new DateTimeOffset(2026, 12, 18, 3, 0, 0, TimeSpan.Zero);
        using var host = CreateHost(afterPeriodClock, db =>
        {
            SeedActors(db);
            SeedBaseEntities(db);
            db.DonDatLichSet.AddRange(
                Booking(301, BookingState.COMPLETED, 1, DefaultClock),
                Booking(302, BookingState.COMPLETED, 1, DefaultClock),
                Booking(303, BookingState.COMPLETED, 1, DefaultClock));

            db.HoaDonSet.AddRange(
                // D11: REVOKED but PaidAt is inside period -> must be excluded
                new HoaDon
                {
                    Id = 301, MaHoaDon = "HD-D11-REVOKED", DonDatLichId = 301, TaoBoiId = 1,
                    TrangThai = InvoiceState.REVOKED, TongTien = 400_000m, CocKhauTru = 0m, ConPhaiTra = 400_000m,
                    PaidAt = new DateTimeOffset(2026, 12, 16, 3, 0, 0, TimeSpan.Zero),
                    ThuHoiAt = new DateTimeOffset(2026, 12, 16, 4, 0, 0, TimeSpan.Zero),
                    CreatedAt = DefaultClock, UpdatedAt = DefaultClock
                },
                // D12: PAID but PaidAt is null -> must be excluded
                new HoaDon
                {
                    Id = 302, MaHoaDon = "HD-D12-NULLPAID", DonDatLichId = 302, TaoBoiId = 1,
                    TrangThai = InvoiceState.PAID, TongTien = 500_000m, CocKhauTru = 0m, ConPhaiTra = 500_000m,
                    PaidAt = null,
                    CreatedAt = DefaultClock, UpdatedAt = DefaultClock
                },
                // Valid PAID inside period -> +100,000
                new HoaDon
                {
                    Id = 303, MaHoaDon = "HD-D12-VALID", DonDatLichId = 303, TaoBoiId = 1,
                    TrangThai = InvoiceState.PAID, TongTien = 100_000m, CocKhauTru = 0m, ConPhaiTra = 100_000m,
                    PaidAt = new DateTimeOffset(2026, 12, 16, 3, 0, 0, TimeSpan.Zero),
                    CreatedAt = DefaultClock, UpdatedAt = DefaultClock
                });
            db.SaveChanges();
        });

        using var admin = host.AuthorizedClient(1);
        using var resp = await admin.GetAsync(OverviewUrl + "?tuNgay=2026-12-16&denNgay=2026-12-16");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        using var doc = await ParseJsonAsync(resp);
        doc.RootElement.GetProperty("data").GetProperty("doanhThu").GetDecimal().Should().Be(100_000m);
    }

    // Covers D13: Multi-day inclusive period (2026-12-14..2026-12-16) sums start + middle + end = 900,000
    [Fact]
    public async Task E37_Revenue_SumsMultiDayInclusivePeriod()
    {
        var clock = new DateTimeOffset(2026, 12, 18, 3, 0, 0, TimeSpan.Zero); // 10:00 VN 2026-12-18
        // C3-CR04: Each booking is created before its corresponding invoice (Booking.CreatedAt <= Invoice.CreatedAt <= PaidAt)
        var t401 = new DateTimeOffset(2026, 12, 13, 16, 59, 0, TimeSpan.Zero); // 13/12 23:59 VN -> excluded
        var t402 = new DateTimeOffset(2026, 12, 13, 17, 0, 0, TimeSpan.Zero);  // 14/12 00:00 VN -> included
        var t403 = new DateTimeOffset(2026, 12, 15, 5, 0, 0, TimeSpan.Zero);   // 15/12 12:00 VN -> included
        var t404 = new DateTimeOffset(2026, 12, 16, 16, 59, 0, TimeSpan.Zero); // 16/12 23:59 VN -> included
        var t405 = new DateTimeOffset(2026, 12, 16, 17, 0, 0, TimeSpan.Zero);  // 17/12 00:00 VN -> excluded

        using var host = CreateHost(clock, db =>
        {
            SeedActors(db);
            SeedBaseEntities(db);
            db.DonDatLichSet.AddRange(
                Booking(401, BookingState.COMPLETED, 1, t401.AddHours(-2)),
                Booking(402, BookingState.COMPLETED, 1, t402.AddHours(-2)),
                Booking(403, BookingState.COMPLETED, 1, t403.AddHours(-2)),
                Booking(404, BookingState.COMPLETED, 1, t404.AddHours(-2)),
                Booking(405, BookingState.COMPLETED, 1, t405.AddHours(-2)));

            db.HoaDonSet.AddRange(
                PaidInvoice(401, 401, 100_000m, t401),
                PaidInvoice(402, 402, 200_000m, t402),
                PaidInvoice(403, 403, 300_000m, t403),
                PaidInvoice(404, 404, 400_000m, t404),
                PaidInvoice(405, 405, 500_000m, t405));
            db.SaveChanges();
        });

        using var admin = host.AuthorizedClient(1);
        using var resp = await admin.GetAsync(OverviewUrl + "?tuNgay=2026-12-14&denNgay=2026-12-16");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        using var doc = await ParseJsonAsync(resp);
        var data = doc.RootElement.GetProperty("data");
        data.GetProperty("ngay").GetString().Should().Be("2026-12-18");
        data.GetProperty("doanhThu").GetDecimal().Should().Be(900_000m);
    }

    // Covers B01, B11, D01, D10, E05
    [Fact]
    public async Task E37_DefaultDay_UsesVietnamMidnight()
    {
        // 2026-12-15 17:30 UTC == 2026-12-16 00:30 Asia/Ho_Chi_Minh (UTC date != VN date)
        var halfHourAfterVnMidnight = new DateTimeOffset(2026, 12, 15, 17, 30, 0, TimeSpan.Zero);
        // C3-CR04: Bookings created before their invoices' PaidAt
        var beforeMidnight = new DateTimeOffset(2026, 12, 15, 16, 59, 59, TimeSpan.Zero); // 2026-12-15 23:59:59 VN
        var atMidnight = new DateTimeOffset(2026, 12, 15, 17, 0, 0, TimeSpan.Zero);       // 2026-12-16 00:00:00 VN
        using var host = CreateHost(halfHourAfterVnMidnight, db =>
        {
            SeedActors(db);
            SeedBaseEntities(db);
            db.DonDatLichSet.AddRange(
                Booking(201, BookingState.COMPLETED, 1, beforeMidnight.AddHours(-2)),
                Booking(202, BookingState.COMPLETED, 1, atMidnight.AddHours(-1)));
            db.HoaDonSet.AddRange(
                PaidInvoice(201, 201, 200_000m, beforeMidnight),
                PaidInvoice(202, 202, 350_000m, atMidnight));
            db.SaveChanges();
        });

        using var admin = host.AuthorizedClient(1);

        // B01 + D10: Absent query defaults to VN today (2026-12-16)
        using (var defaultResp = await admin.GetAsync(OverviewUrl))
        {
            defaultResp.StatusCode.Should().Be(HttpStatusCode.OK);
            using var doc = await ParseJsonAsync(defaultResp);
            var data = doc.RootElement.GetProperty("data");
            data.GetProperty("ngay").GetString().Should().Be("2026-12-16");
            data.GetProperty("doanhThu").GetDecimal().Should().Be(350_000m);
        }

        // Explicit today matches absent default
        using (var explicitResp = await admin.GetAsync(OverviewUrl + "?tuNgay=2026-12-16&denNgay=2026-12-16"))
        {
            explicitResp.StatusCode.Should().Be(HttpStatusCode.OK);
            using var doc = await ParseJsonAsync(explicitResp);
            var data = doc.RootElement.GetProperty("data");
            data.GetProperty("ngay").GetString().Should().Be("2026-12-16");
            data.GetProperty("doanhThu").GetDecimal().Should().Be(350_000m);
        }

        // Historical day (2026-12-15) gets the 23:59:59 VN invoice; ngay stays 2026-12-16 (E05)
        using (var histResp = await admin.GetAsync(OverviewUrl + "?tuNgay=2026-12-15&denNgay=2026-12-15"))
        {
            histResp.StatusCode.Should().Be(HttpStatusCode.OK);
            using var doc = await ParseJsonAsync(histResp);
            var data = doc.RootElement.GetProperty("data");
            data.GetProperty("ngay").GetString().Should().Be("2026-12-16");
            data.GetProperty("doanhThu").GetDecimal().Should().Be(200_000m);
        }

        // B11 + D01: Future period returns 0 for Admin
        using (var futureResp = await admin.GetAsync(OverviewUrl + "?tuNgay=2027-01-01&denNgay=2027-01-10"))
        {
            futureResp.StatusCode.Should().Be(HttpStatusCode.OK);
            using var doc = await ParseJsonAsync(futureResp);
            var data = doc.RootElement.GetProperty("data");
            data.GetProperty("ngay").GetString().Should().Be("2026-12-16");
            data.GetProperty("doanhThu").GetDecimal().Should().Be(0m);
        }
    }

    // Covers F01, F02: TimeoutException and transient NpgsqlException return 503 TEMPORARY_FAILURE with safe envelope
    [Theory]
    [InlineData("timeout")]
    [InlineData("npgsql_transient")]
    public async Task E37_TransientFault_Returns503WithoutLeakingDetails(string faultKind)
    {
        var interceptor = new FaultInjectingQueryInterceptor(() => faultKind switch
        {
            "timeout" => new TimeoutException("Simulated DB timeout: SELECT tong_tien FROM hoa_don"),
            "npgsql_transient" => new NpgsqlException("Simulated transient Npgsql failure", new TimeoutException("inner timeout")),
            _ => throw new ArgumentOutOfRangeException(nameof(faultKind))
        });

        using (var faultHost = CreateInterceptedHost(DefaultClock, SeedRevenueFixture, interceptor))
        {
            using var admin = faultHost.AuthorizedClient(1);

            // Enable fault only AFTER seeding and JWT generation
            interceptor.Armed = true;

            using var resp = await admin.GetAsync(OverviewUrl + "?tuNgay=2026-12-16&denNgay=2026-12-16");
            interceptor.Triggered.Should().BeTrue("the query interceptor must have actually thrown the simulated fault");

            resp.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
            var body = await resp.Content.ReadAsStringAsync();
            body.Should().NotContain("TimeoutException");
            body.Should().NotContain("NpgsqlException");
            body.Should().NotContain("SELECT");
            body.Should().NotContain("1050000");
            // C3-CR05: Verify outer and inner simulated exception messages are never leaked
            body.Should().NotContain("Simulated DB timeout");
            body.Should().NotContain("Simulated transient Npgsql failure");
            body.Should().NotContain("inner timeout");

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            root.GetProperty("success").GetBoolean().Should().BeFalse();
            root.GetProperty("data").ValueKind.Should().Be(JsonValueKind.Null);
            root.GetProperty("errorCode").GetString().Should().Be("TEMPORARY_FAILURE");
            root.GetProperty("traceId").GetString().Should().NotBeNullOrEmpty();
        }

        // Verify normal endpoint works cleanly after fault host is disposed
        using var healthyHost = CreateHost(DefaultClock, SeedRevenueFixture);
        using var healthyAdmin = healthyHost.AuthorizedClient(1);
        using var okResp = await healthyAdmin.GetAsync(OverviewUrl + "?tuNgay=2026-12-16&denNgay=2026-12-16");
        okResp.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // Covers F03: Pre-canceled CancellationToken propagates OperationCanceledException (not 503)
    [Fact]
    public async Task E37_CanceledToken_PropagatesOperationCanceledException()
    {
        using var host = CreateHost(DefaultClock, SeedActors);
        using var scope = host.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<OverviewService>();

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = () => service.GetAsync(1, null, null, cts.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    // Verifies Npgsql SQL translation of BOTH production queries without connection string, EnsureCreated, or Migrate
    [Fact]
    public void E37_ProductionQueries_TranslateToNpgsqlSql()
    {
        var options = new DbContextOptionsBuilder<PetSpaDbContext>()
            .UseNpgsql()
            .Options;
        using var db = new PetSpaDbContext(options);

        var petMethod = typeof(OverviewService).GetMethod(
            "BuildPetCountsQuery", BindingFlags.Static | BindingFlags.NonPublic)!;
        var petSql = ((IQueryable)petMethod.Invoke(null, [db])!).ToQueryString();
        output.WriteLine("=== PET COUNTS SQL ===");
        output.WriteLine(petSql);

        petSql.Should().Contain("count(*)::int");
        petSql.Should().Contain("FILTER (WHERE");
        petSql.Should().Contain("check_in_at IS NOT NULL");
        petSql.Should().Contain("ban_giao_at IS NULL");
        petSql.Should().Contain("tra_lai_at IS NULL");
        petSql.Should().Contain("trang_thai_cham_soc = 'READY'");
        petSql.Should().NotContain("ten_pet_snapshot");

        var invoiceMethod = typeof(OverviewService).GetMethod(
            "BuildPaidInvoicesQuery", BindingFlags.Static | BindingFlags.NonPublic)!;
        var utcFrom = new DateTimeOffset(2026, 12, 13, 17, 0, 0, TimeSpan.Zero);
        var utcToExclusive = new DateTimeOffset(2026, 12, 16, 17, 0, 0, TimeSpan.Zero);
        var invoiceSql = ((IQueryable)invoiceMethod.Invoke(null, [db, utcFrom, utcToExclusive])!).ToQueryString();
        output.WriteLine("=== PAID INVOICES FILTER SQL ===");
        output.WriteLine(invoiceSql);

        invoiceSql.Should().Contain("trang_thai = 'PAID'");
        invoiceSql.Should().Contain("paid_at IS NOT NULL");
        invoiceSql.Should().Contain("paid_at >=");
        invoiceSql.Should().Contain("paid_at <");
    }

    private static void SeedActors(PetSpaDbContext db)
    {
        db.NhanVienSet.AddRange(
            new NhanVien { Id = 1, IsActive = true, VaiTro = Role.ADMIN, TenNhanVien = "Quản trị", TenDangNhap = "admin" },
            new NhanVien { Id = 2, IsActive = true, VaiTro = Role.STAFF, TenNhanVien = "Lễ tân", TenDangNhap = "staff_approve" },
            new NhanVien { Id = 3, IsActive = true, VaiTro = Role.STAFF, TenNhanVien = "Lễ tân báo cáo", TenDangNhap = "staff_report" },
            new NhanVien { Id = 4, IsActive = true, VaiTro = Role.STAFF, TenNhanVien = "Kỹ thuật viên", TenDangNhap = "staff_nogrant" },
            new NhanVien { Id = 5, IsActive = true, VaiTro = Role.ADMIN, TenNhanVien = "Admin không quyền", TenDangNhap = "admin_nogrant" },
            new NhanVien { Id = 6, IsActive = true, VaiTro = Role.STAFF, TenNhanVien = "Sắp khóa", TenDangNhap = "staff_deactivating" },
            new NhanVien { Id = 7, IsActive = true, VaiTro = Role.STAFF, TenNhanVien = "Sắp thu hồi quyền", TenDangNhap = "staff_revoking" });

        db.QuyenSet.AddRange(
            new Quyen { MaQuyen = "BOOKING_APPROVE", TenQuyen = "BOOKING_APPROVE" },
            new Quyen { MaQuyen = "REPORT_READ", TenQuyen = "REPORT_READ" });

        db.NhanVienQuyenSet.AddRange(
            new NhanVienQuyen { NhanVienId = 1, MaQuyen = "BOOKING_APPROVE", CapBoiId = 1 },
            new NhanVienQuyen { NhanVienId = 2, MaQuyen = "BOOKING_APPROVE", CapBoiId = 1 },
            new NhanVienQuyen { NhanVienId = 3, MaQuyen = "BOOKING_APPROVE", CapBoiId = 1 },
            new NhanVienQuyen { NhanVienId = 3, MaQuyen = "REPORT_READ", CapBoiId = 1 },
            new NhanVienQuyen { NhanVienId = 6, MaQuyen = "BOOKING_APPROVE", CapBoiId = 1 },
            new NhanVienQuyen { NhanVienId = 7, MaQuyen = "BOOKING_APPROVE", CapBoiId = 1 });

        db.SaveChanges();
    }

    private static void SeedRevenueFixture(PetSpaDbContext db)
    {
        SeedActors(db);
        SeedBaseEntities(db);

        // C3-CR04: Consistent business timeline (Booking.CreatedAt <= Invoice.CreatedAt <= PaidAt / ThuHoiAt)
        db.DonDatLichSet.AddRange(
            Booking(1, BookingState.COMPLETED, 1, new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero)),
            Booking(2, BookingState.COMPLETED, 1, new DateTimeOffset(2026, 12, 10, 1, 0, 0, TimeSpan.Zero)),
            Booking(3, BookingState.COMPLETED, 1, new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero)),
            Booking(4, BookingState.COMPLETED, 1, new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero)),
            Booking(5, BookingState.COMPLETED, 1, new DateTimeOffset(2026, 12, 16, 1, 0, 0, TimeSpan.Zero)),
            Booking(6, BookingState.COMPLETED, 1, new DateTimeOffset(2026, 12, 16, 1, 0, 0, TimeSpan.Zero)));

        // I01..I07 per Task 4 table (Vietnam UTC+7 converted to UTC), 0 <= CocKhauTru <= TongTien, ConPhaiTra = TongTien - CocKhauTru
        db.HoaDonSet.AddRange(
            // I01: PAID 16/12 00:00 VN (15/12 17:00:00Z), partial deposit 100k -> +500,000 (D04, D07)
            new HoaDon
            {
                Id = 1, MaHoaDon = "HD-I01", DonDatLichId = 1, TaoBoiId = 1,
                TrangThai = InvoiceState.PAID, TongTien = 500_000m, CocKhauTru = 100_000m, ConPhaiTra = 400_000m,
                PaidAt = new DateTimeOffset(2026, 12, 15, 17, 0, 0, TimeSpan.Zero),
                CreatedAt = new DateTimeOffset(2026, 12, 15, 17, 0, 0, TimeSpan.Zero),
                UpdatedAt = new DateTimeOffset(2026, 12, 15, 17, 0, 0, TimeSpan.Zero)
            },
            // I06: REVOKED, PaidAt null, Booking 2, revoked on Dec 11 before I02 created on Dec 12 -> 0 (D03, D06)
            new HoaDon
            {
                Id = 6, MaHoaDon = "HD-I06", DonDatLichId = 2, TaoBoiId = 1,
                TrangThai = InvoiceState.REVOKED, TongTien = 600_000m, CocKhauTru = 0m, ConPhaiTra = 600_000m,
                PaidAt = null, ThuHoiAt = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero),
                CreatedAt = new DateTimeOffset(2026, 12, 10, 3, 0, 0, TimeSpan.Zero),
                UpdatedAt = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero)
            },
            // I02: PAID 16/12 23:59:59 VN (16/12 16:59:59Z), replaces I06, created Dec 12 (after I06 revoked, before period) -> +300,000 (D06, D09)
            new HoaDon
            {
                Id = 2, MaHoaDon = "HD-I02", DonDatLichId = 2, ThayTheHoaDonId = 6, TaoBoiId = 1,
                TrangThai = InvoiceState.PAID, TongTien = 300_000m, CocKhauTru = 0m, ConPhaiTra = 300_000m,
                PaidAt = new DateTimeOffset(2026, 12, 16, 16, 59, 59, TimeSpan.Zero),
                CreatedAt = new DateTimeOffset(2026, 12, 12, 3, 0, 0, TimeSpan.Zero),
                UpdatedAt = new DateTimeOffset(2026, 12, 16, 16, 59, 59, TimeSpan.Zero)
            },
            // I03: PAID 15/12 23:59:59 VN (15/12 16:59:59Z) -> 0
            new HoaDon
            {
                Id = 3, MaHoaDon = "HD-I03", DonDatLichId = 3, TaoBoiId = 1,
                TrangThai = InvoiceState.PAID, TongTien = 200_000m, CocKhauTru = 0m, ConPhaiTra = 200_000m,
                PaidAt = new DateTimeOffset(2026, 12, 15, 16, 59, 59, TimeSpan.Zero),
                CreatedAt = new DateTimeOffset(2026, 12, 15, 16, 59, 59, TimeSpan.Zero),
                UpdatedAt = new DateTimeOffset(2026, 12, 15, 16, 59, 59, TimeSpan.Zero)
            },
            // I04: PAID 17/12 00:00:00 VN (16/12 17:00:00Z) -> 0 (D08 exclusive upper bound)
            new HoaDon
            {
                Id = 4, MaHoaDon = "HD-I04", DonDatLichId = 4, TaoBoiId = 1,
                TrangThai = InvoiceState.PAID, TongTien = 400_000m, CocKhauTru = 0m, ConPhaiTra = 400_000m,
                PaidAt = new DateTimeOffset(2026, 12, 16, 17, 0, 0, TimeSpan.Zero),
                CreatedAt = new DateTimeOffset(2026, 12, 16, 17, 0, 0, TimeSpan.Zero),
                UpdatedAt = new DateTimeOffset(2026, 12, 16, 17, 0, 0, TimeSpan.Zero)
            },
            // I05: UNPAID, PaidAt null -> 0 (D03)
            new HoaDon
            {
                Id = 5, MaHoaDon = "HD-I05", DonDatLichId = 5, TaoBoiId = 1,
                TrangThai = InvoiceState.UNPAID, TongTien = 100_000m, CocKhauTru = 0m, ConPhaiTra = 100_000m, PaidAt = null,
                CreatedAt = new DateTimeOffset(2026, 12, 16, 2, 0, 0, TimeSpan.Zero),
                UpdatedAt = new DateTimeOffset(2026, 12, 16, 2, 0, 0, TimeSpan.Zero)
            },
            // I07: PAID 16/12 09:00 VN (16/12 02:00:00Z), paid in full by deposit 250k -> +250,000 (D05)
            new HoaDon
            {
                Id = 7, MaHoaDon = "HD-I07", DonDatLichId = 6, TaoBoiId = 1,
                TrangThai = InvoiceState.PAID, TongTien = 250_000m, CocKhauTru = 250_000m, ConPhaiTra = 0m,
                PaidAt = new DateTimeOffset(2026, 12, 16, 2, 0, 0, TimeSpan.Zero),
                CreatedAt = new DateTimeOffset(2026, 12, 16, 2, 0, 0, TimeSpan.Zero),
                UpdatedAt = new DateTimeOffset(2026, 12, 16, 2, 0, 0, TimeSpan.Zero)
            });

        db.SaveChanges();
    }

    // Defensive fixture for C3-CR02: intentionally seeds a PAID invoice with PaidAt in the future (2026-12-20 10:00 VN)
    // alongside normal operational counts (1 PENDING booking, 1 checked-in READY pet).
    private static void SeedFuturePaidInvoiceFixture(PetSpaDbContext db)
    {
        SeedActors(db);
        SeedBaseEntities(db);

        db.DonDatLichSet.AddRange(
            Booking(501, BookingState.PENDING, 1, DefaultClock.AddDays(1)),
            Booking(502, BookingState.IN_PROGRESS, 1, DefaultClock.AddHours(-2)),
            Booking(503, BookingState.COMPLETED, 1, DefaultClock.AddHours(-1)));

        db.ChiTietDonSet.Add(
            Pet(501, 502, 1, PetCareState.READY, DefaultClock.AddHours(-2), null, null, readyAt: DefaultClock.AddHours(-1)));

        // Defensive future PAID invoice: 2026-12-20 10:00 VN = 2026-12-20T03:00:00Z
        var futurePaidAt = new DateTimeOffset(2026, 12, 20, 3, 0, 0, TimeSpan.Zero);
        db.HoaDonSet.Add(new HoaDon
        {
            Id = 501, MaHoaDon = "HD-FUTURE-501", DonDatLichId = 503, TaoBoiId = 1,
            TrangThai = InvoiceState.PAID, TongTien = 500_000m, CocKhauTru = 0m, ConPhaiTra = 500_000m,
            PaidAt = futurePaidAt, CreatedAt = DefaultClock, UpdatedAt = futurePaidAt
        });

        db.SaveChanges();
    }

    private static void SeedBaseEntities(PetSpaDbContext db)
    {
        db.KhachHangSet.Add(new KhachHang { Id = 1, HoTen = "Khách test" });
        for (var petId = 1; petId <= 12; petId++)
            db.ThuCungSet.Add(new ThuCung { Id = petId, KhachHangId = 1, TenThuCung = $"Mochi-{petId}" });
        db.CaLamViecSet.Add(new CaLamViec { Id = 1, TenCa = "Ca sáng", GioBatDau = new(8, 0), GioKetThuc = new(12, 0) });
        db.KhungGioDatLichSet.AddRange(
            new KhungGioDatLich { Id = 1, Ngay = new(2026, 12, 16), CaLamViecId = 1 },
            new KhungGioDatLich { Id = 2, Ngay = new(2027, 1, 15), CaLamViecId = 1 });
    }

    private static DonDatLich Booking(int id, BookingState state, int slotId, DateTimeOffset start) =>
        new()
        {
            Id = id,
            KhachHangId = 1,
            KhungGioId = slotId,
            TrangThai = state,
            BatDauDuKien = start,
            KetThucDuKien = start.AddHours(2),
            MocCuoiCa = start.AddHours(4),
            RequestId = Guid.NewGuid(),
            TrackingCode = $"TRK-{id}",
            CreatedAt = start,
            UpdatedAt = start
        };

    private static ChiTietDon Pet(
        int id, int bookingId, int petId, PetCareState state,
        DateTimeOffset? checkInAt, DateTimeOffset? banGiaoAt, DateTimeOffset? traLaiAt,
        DateTimeOffset? readyAt = null, DateTimeOffset? huyAt = null,
        int? loaiPhongId = null, int? soDemChot = null) =>
        new()
        {
            Id = id,
            DonDatLichId = bookingId,
            ThuCungId = petId,
            TenPetSnapshot = $"Pet-{id}",
            TrangThaiChamSoc = state,
            CheckInAt = checkInAt,
            ReadyAt = readyAt,
            BanGiaoAt = banGiaoAt,
            TraLaiAt = traLaiAt,
            HuyAt = huyAt,
            LoaiPhongId = loaiPhongId,
            SoDemChot = soDemChot,
            CreatedAt = DefaultClock,
            UpdatedAt = DefaultClock
        };

    private static HoaDon PaidInvoice(int id, int bookingId, decimal tongTien, DateTimeOffset paidAt) =>
        new()
        {
            Id = id,
            MaHoaDon = $"HD-{id}",
            DonDatLichId = bookingId,
            TaoBoiId = 1,
            TrangThai = InvoiceState.PAID,
            TongTien = tongTien,
            CocKhauTru = 0m,
            ConPhaiTra = tongTien,
            PaidAt = paidAt,
            CreatedAt = paidAt,
            UpdatedAt = paidAt
        };

    private static async Task<JsonDocument> ParseJsonAsync(HttpResponseMessage response) =>
        await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());

    private static async Task AssertErrorEnvelopeAsync(
        HttpResponseMessage response, string expectedErrorCode, string? expectedField = null)
    {
        using var doc = await ParseJsonAsync(response);
        var root = doc.RootElement;
        root.GetProperty("success").GetBoolean().Should().BeFalse();
        root.GetProperty("data").ValueKind.Should().Be(JsonValueKind.Null);
        root.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
        root.GetProperty("errorCode").GetString().Should().Be(expectedErrorCode);
        root.GetProperty("traceId").GetString().Should().NotBeNullOrEmpty();
        var errors = root.GetProperty("errors");
        errors.ValueKind.Should().Be(JsonValueKind.Array);
        if (expectedField is not null)
        {
            errors.EnumerateArray().Should().Contain(e =>
                e.GetProperty("field").GetString() == expectedField &&
                !string.IsNullOrWhiteSpace(e.GetProperty("message").GetString()));
        }
    }

    private static OverviewTestHost CreateHost(DateTimeOffset utcNow, Action<PetSpaDbContext>? seed = null) =>
        new(utcNow, seed);

    private static OverviewTestHost CreateInterceptedHost(
        DateTimeOffset utcNow, Action<PetSpaDbContext> seed, IInterceptor interceptor) =>
        new(utcNow, seed, interceptor);

    private sealed class OverviewTestHost : IDisposable
    {
        private readonly WebApplicationFactory<Program> _baseFactory;
        private readonly WebApplicationFactory<Program> _factory;

        public OverviewTestHost(
            DateTimeOffset utcNow,
            Action<PetSpaDbContext>? seed,
            IInterceptor? interceptor = null)
        {
            if (interceptor is null)
            {
                _baseFactory = AuthApplicationFactory.Create(seed);
                _factory = _baseFactory.WithWebHostBuilder(builder =>
                {
                    builder.ConfigureServices(services =>
                    {
                        ReplaceTimeProvider(services, utcNow);
                    });
                });
            }
            else
            {
                var dbName = "PetSpa_OverviewFault_" + Guid.NewGuid().ToString("N");
                _baseFactory = AuthApplicationFactory.Create();
                _factory = _baseFactory.WithWebHostBuilder(builder =>
                {
                    builder.ConfigureTestServices(services =>
                    {
                        ReplaceTimeProvider(services, utcNow);

                        var descriptors = services.Where(d =>
                            d.ServiceType.Namespace?.StartsWith("Microsoft.EntityFrameworkCore") == true ||
                            d.ServiceType == typeof(DbContextOptions<PetSpaDbContext>) ||
                            d.ServiceType == typeof(DbContextOptions) ||
                            d.ServiceType == typeof(PetSpaDbContext)).ToList();
                        foreach (var descriptor in descriptors)
                            services.Remove(descriptor);

                        services.AddDbContext<PetSpaDbContext>(options =>
                            options.UseInMemoryDatabase(dbName).AddInterceptors(interceptor));

                        using var sp = services.BuildServiceProvider();
                        using var scope = sp.CreateScope();
                        var db = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>();
                        db.Database.EnsureCreated();
                        seed?.Invoke(db);
                    });
                });
            }
        }

        private static void ReplaceTimeProvider(IServiceCollection services, DateTimeOffset utcNow)
        {
            var existing = services.Where(d => d.ServiceType == typeof(TimeProvider)).ToList();
            foreach (var d in existing)
                services.Remove(d);
            services.AddSingleton<TimeProvider>(new FixedTimeProvider(utcNow));
        }

        public IServiceProvider Services => _factory.Services;

        public HttpClient CreateClient() => _factory.CreateClient();

        public HttpClient AuthorizedClient(int employeeId)
        {
            var client = _factory.CreateClient();
            using var scope = _factory.Services.CreateScope();
            var employee = scope.ServiceProvider.GetRequiredService<PetSpaDbContext>().NhanVienSet.Find(employeeId)!;
            var token = scope.ServiceProvider.GetRequiredService<ITokenService>().GenerateToken(employee).Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        public void Dispose()
        {
            _factory.Dispose();
            _baseFactory.Dispose();
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class FaultInjectingQueryInterceptor(Func<Exception> faultFactory) : IQueryExpressionInterceptor
    {
        public bool Armed { get; set; }
        public bool Triggered { get; private set; }

        public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData)
        {
            if (Armed)
            {
                Triggered = true;
                throw faultFactory();
            }

            return queryExpression;
        }
    }

    private sealed class HoaDonQueryObservingInterceptor : IQueryExpressionInterceptor
    {
        public bool Armed { get; set; }
        public int TotalQueriesObserved { get; private set; }
        public int HoaDonQueriesObserved { get; private set; }

        public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData)
        {
            if (Armed)
            {
                TotalQueriesObserved++;
                var finder = new EntityRootFinder(typeof(HoaDon));
                finder.Visit(queryExpression);
                if (finder.Found)
                    HoaDonQueriesObserved++;
            }

            return queryExpression;
        }

        private sealed class EntityRootFinder(Type targetClrType) : ExpressionVisitor
        {
            public bool Found { get; private set; }

            protected override Expression VisitExtension(Expression node)
            {
                if (node is EntityQueryRootExpression root && root.EntityType.ClrType == targetClrType)
                    Found = true;
                return base.VisitExtension(node);
            }
        }
    }
}
