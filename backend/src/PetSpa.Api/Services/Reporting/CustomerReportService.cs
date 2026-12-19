using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Booking;
using PetSpa.Api.Services.Care;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Reporting;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Reporting;

public sealed class CustomerReportService(PetSpaDbContext db, CareOperation care, TimeProvider clock)
{
    public async Task<CustomerReportResult> GetAsync(int actorId, CustomerReportQuery query, CancellationToken ct)
    {
        try
        {
            if (await care.FindEmployeeWithGrantAsync(actorId, "REPORT_READ", ct) is null)
                return new(403, Message: "Bạn không có quyền xem báo cáo.", ErrorCode: "FORBIDDEN");

            var (period, errorCode, error) = ReportPeriod.Parse(query.TuNgay, query.DenNgay);
            if (period is null)
                return new(400, Message: "Khoảng ngày báo cáo không hợp lệ.", ErrorCode: errorCode, Errors: [error!]);

            var report = await ComputeAsync(period, ct);
            return new(200, report, "Lấy báo cáo khách hàng thành công.");
        }
        catch (Exception ex) when (ex is TimeoutException or NpgsqlException { IsTransient: true })
        {
            return new(503, Message: "Báo cáo tạm thời không khả dụng.", ErrorCode: "TEMPORARY_FAILURE");
        }
    }

    private async Task<CustomersReport> ComputeAsync(ReportPeriod period, CancellationToken ct)
    {
        // Like E70, use a padded UTC range in SQL and apply the exact Vietnamese dates in memory.
        var queryFrom = period.TuNgay.AddDays(-1);
        var queryTo = DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, period.DenNgay.DayNumber + 1));
        var utcFrom = new DateTimeOffset(queryFrom.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var utcTo = new DateTimeOffset(queryTo.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);
        var paid = db.HoaDonSet.AsNoTracking().Where(invoice => invoice.TrangThai == InvoiceState.PAID);
        var paidInWindow = paid.Where(invoice => invoice.PaidAt >= utcFrom && invoice.PaidAt <= utcTo);
        var invoiceRows = await paidInWindow.Select(invoice => new
        {
            PaidAt = invoice.PaidAt!.Value,
            invoice.TongTien,
            invoice.DonDatLich.KhachHangId,
            invoice.DonDatLich.KhachHang.HoTen,
            invoice.DonDatLich.KhachHang.SoDienThoai
        }).ToListAsync(ct);
        var customers = invoiceRows.Where(invoice => IsInPeriod(invoice.PaidAt, period))
            .GroupBy(invoice => invoice.KhachHangId).ToArray();

        // R7.4: RuiRo is an at-call current snapshot, evaluated even when the period has zero invoices.
        var riskSnapshot = await CustomerRiskService.GetRiskSnapshotAsync(db, clock, ct);
        if (customers.Length == 0)
            return new(0, 0, [], [], riskSnapshot);

        var customerIds = customers.Select(group => group.Key).ToArray();
        var periodStart = TimeZoneInfo.ConvertTimeToUtc(
            period.TuNgay.ToDateTime(TimeOnly.MinValue), CareOperation.ClinicTimeZone);
        var startInstant = new DateTimeOffset(periodStart);
        var returning = await paid
            .Where(invoice => invoice.PaidAt < startInstant && customerIds.Contains(invoice.DonDatLich.KhachHangId))
            .Select(invoice => invoice.DonDatLich.KhachHangId).Distinct().CountAsync(ct);

        var topCustomers = customers.Select(group =>
        {
            var customer = group.First();
            return new
            {
                MaKhachHang = group.Key,
                customer.HoTen,
                customer.SoDienThoai,
                SoLuot = group.Count(),
                TongTien = group.Sum(invoice => invoice.TongTien)
            };
        }).OrderByDescending(customer => customer.TongTien)
          .ThenByDescending(customer => customer.SoLuot)
          .ThenBy(customer => customer.MaKhachHang)
          .Take(10)
          .Select(customer => new TopReportCustomer(
              customer.MaKhachHang, DisplayTextSanitizer.MaskEmails(customer.HoTen),
              PhoneMask.Mask(customer.SoDienThoai), customer.SoLuot, customer.TongTien))
          .ToArray();

        var spaLines = await paidInWindow.SelectMany(invoice => invoice.CtHoaDonHoaDonItems)
            .Where(line => line.LoaiKhoan == "SPA" && line.DichVuTrongDon != null &&
                line.DichVuTrongDon.TrangThai != OrderServiceState.HUY &&
                (line.DichVuTrongDon.DichVuId != null || line.DichVuTrongDon.ComboId != null))
            .Select(line => new
            {
                line.Id,
                PaidAt = line.HoaDon.PaidAt!.Value,
                line.ThanhTien,
                ServiceRowId = line.DichVuTrongDonId!.Value,
                line.DichVuTrongDon!.DichVuId,
                line.DichVuTrongDon.ComboId,
                line.DichVuTrongDon.TenSnapshot
            }).ToListAsync(ct);
        var topServices = spaLines.Where(line => IsInPeriod(line.PaidAt, period))
            .GroupBy(line => new { line.DichVuId, line.ComboId })
            .Select(group => new
            {
                Ma = group.Key.ComboId ?? group.Key.DichVuId!.Value,
                Loai = group.Key.ComboId.HasValue ? "COMBO" : "DICH_VU",
                Ten = group.OrderByDescending(line => line.PaidAt).ThenByDescending(line => line.Id).First().TenSnapshot,
                SoLuot = group.Select(line => line.ServiceRowId).Distinct().Count(),
                DoanhThu = group.Sum(line => line.ThanhTien)
            })
            .OrderByDescending(service => service.SoLuot)
            .ThenByDescending(service => service.DoanhThu)
            .ThenBy(service => service.Ten, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("vi-VN"), false))
            .ThenBy(service => service.Loai, StringComparer.Ordinal)
            .ThenBy(service => service.Ma)
            .Take(10)
            .Select(service => new TopReportService(
                service.Ma, service.Loai, DisplayTextSanitizer.MaskEmails(service.Ten), service.SoLuot, service.DoanhThu))
            .ToArray();

        return new(customers.Length - returning, returning, topServices, topCustomers, riskSnapshot);
    }

    private static bool IsInPeriod(DateTimeOffset paidAt, ReportPeriod period)
    {
        var day = CareOperation.HcmDate(paidAt);
        return day >= period.TuNgay && day <= period.DenNgay;
    }
}

public sealed record CustomerReportResult(
    int StatusCode,
    CustomersReport? Data = null,
    string Message = "",
    string? ErrorCode = null,
    List<ApiErrorItem>? Errors = null);
