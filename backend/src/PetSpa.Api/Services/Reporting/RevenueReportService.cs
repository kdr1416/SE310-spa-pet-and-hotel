using Microsoft.EntityFrameworkCore;
using Npgsql;
using PetSpa.Api.Data;
using PetSpa.Api.Services.Care;
using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Reporting;
using PetSpa.Core.Enums;

namespace PetSpa.Api.Services.Reporting;

public sealed class RevenueReportService(PetSpaDbContext db, CareOperation care, TimeProvider clock)
{
    public async Task<RevenueReportResult> GetAsync(int actorId, ReportPeriodQuery query, CancellationToken ct)
    {
        try
        {
            if (await care.FindEmployeeWithGrantAsync(actorId, "REPORT_READ", ct) is null)
                return new(403, Message: "Bạn không có quyền xem báo cáo.", ErrorCode: "FORBIDDEN");

            var (period, errorCode, error) = ReportPeriod.Parse(query.TuNgay, query.DenNgay, query.Nhom);
            if (period is null)
                return new(400, Message: "Khoảng ngày báo cáo không hợp lệ.", ErrorCode: errorCode, Errors: [error!]);

            var report = await ComputeAsync(period, ct);
            return new(200, report, "Lấy báo cáo doanh thu thành công.");
        }
        catch (Exception ex) when (ex is TimeoutException or NpgsqlException { IsTransient: true })
        {
            return new(503, Message: "Báo cáo tạm thời không khả dụng.", ErrorCode: "TEMPORARY_FAILURE");
        }
    }

    public async Task<RevenueReport> ComputeAsync(ReportPeriod period, CancellationToken ct = default)
    {
        var (prevFrom, prevTo) = period.PreviousPeriod();

        // Filter a padded UTC range in SQL covering [prevFrom, DenNgay], then bucket by Vietnamese date in memory.
        var queryFrom = DateOnly.FromDayNumber(Math.Max(0, prevFrom.DayNumber - 1));
        var queryTo = DateOnly.FromDayNumber(Math.Min(DateOnly.MaxValue.DayNumber, period.DenNgay.DayNumber + 1));
        var utcFrom = new DateTimeOffset(queryFrom.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var utcTo = new DateTimeOffset(queryTo.ToDateTime(TimeOnly.MaxValue), TimeSpan.Zero);

        var paidInvoiceRaw = await db.HoaDonSet.AsNoTracking()
            .Where(invoice => invoice.TrangThai == InvoiceState.PAID &&
                invoice.PaidAt >= utcFrom && invoice.PaidAt <= utcTo)
            .Select(invoice => new
            {
                PaidAt = invoice.PaidAt!.Value,
                invoice.TongTien,
                Spa = invoice.CtHoaDonHoaDonItems.Where(line => line.LoaiKhoan == "SPA").Sum(line => line.ThanhTien),
                Hotel = invoice.CtHoaDonHoaDonItems.Where(line => line.LoaiKhoan == "HOTEL").Sum(line => line.ThanhTien),
                PhuPhi = invoice.CtHoaDonHoaDonItems.Where(line => line.LoaiKhoan == "PHU_PHI").Sum(line => line.ThanhTien)
            })
            .ToListAsync(ct);

        var paidInvoices = paidInvoiceRaw
            .Select(invoice => new PaidInvoiceRow(
                CareOperation.HcmDate(invoice.PaidAt),
                invoice.TongTien,
                invoice.Spa,
                invoice.Hotel,
                invoice.PhuPhi))
            .ToList();

        var paymentRaw = await db.GiaoDichThuSet.AsNoTracking()
            .Where(payment => payment.XacNhanAt >= utcFrom && payment.XacNhanAt <= utcTo)
            .Select(payment => new
            {
                payment.XacNhanAt,
                payment.SoTien,
                IsDeposit = payment.TienCocId != null,
                IsInvoice = payment.HoaDonId != null
            })
            .ToListAsync(ct);

        var payments = paymentRaw
            .Select(payment => new PaymentRow(
                CareOperation.HcmDate(payment.XacNhanAt),
                payment.SoTien,
                payment.IsDeposit,
                payment.IsInvoice))
            .ToList();

        var refundRaw = await db.HoanCocSet.AsNoTracking()
            .Where(refund => refund.TrangThai == RefundState.DA_HOAN &&
                refund.HoanAt >= utcFrom && refund.HoanAt <= utcTo)
            .Select(refund => new
            {
                HoanAt = refund.HoanAt!.Value,
                refund.SoTien
            })
            .ToListAsync(ct);

        var refunds = refundRaw
            .Select(refund => new RefundRow(
                CareOperation.HcmDate(refund.HoanAt),
                refund.SoTien))
            .ToList();

        var debt = await db.HoaDonSet.AsNoTracking()
            .Where(invoice => invoice.TrangThai == InvoiceState.UNPAID)
            .GroupBy(_ => 1)
            .Select(group => new
            {
                Tong = group.Sum(invoice => invoice.ConPhaiTra),
                SoHoaDon = group.Count()
            })
            .FirstOrDefaultAsync(ct);

        var debtSnapshot = new RevenueDebtSnapshot(debt?.Tong ?? 0m, debt?.SoHoaDon ?? 0);

        var currentSummary = Aggregate(period.TuNgay, period.DenNgay, paidInvoices, payments, refunds);
        var prevSummary = Aggregate(prevFrom, prevTo, paidInvoices, payments, refunds);
        var unfinished = period.IsUnfinished(CareOperation.HcmDate(clock.GetUtcNow()));

        var comparisons = new RevenueComparisonSet(
            Compare(currentSummary.DoanhThu, prevSummary.DoanhThu, prevFrom, prevTo, unfinished),
            Compare(currentSummary.ThucThu, prevSummary.ThucThu, prevFrom, prevTo, unfinished),
            Compare(currentSummary.ThuCoc, prevSummary.ThuCoc, prevFrom, prevTo, unfinished),
            Compare(currentSummary.ThuHoaDon, prevSummary.ThuHoaDon, prevFrom, prevTo, unfinished),
            Compare(currentSummary.HoanCoc, prevSummary.HoanCoc, prevFrom, prevTo, unfinished),
            Compare(currentSummary.SoHoaDon, prevSummary.SoHoaDon, prevFrom, prevTo, unfinished),
            Compare(currentSummary.GiaTriTrungBinh, prevSummary.GiaTriTrungBinh, prevFrom, prevTo, unfinished));

        var overview = new RevenueOverview(
            currentSummary.DoanhThu,
            currentSummary.DoanhThuTheoLoai,
            currentSummary.ThucThu,
            currentSummary.ThuCoc,
            currentSummary.ThuHoaDon,
            currentSummary.HoanCoc,
            debtSnapshot,
            currentSummary.SoHoaDon,
            currentSummary.GiaTriTrungBinh,
            comparisons);

        var buckets = period.Buckets()
            .Select(bucket =>
            {
                var summary = Aggregate(bucket.KyTuNgay, bucket.KyDenNgay, paidInvoices, payments, refunds);
                return new RevenueBucket(
                    bucket.KyTuNgay,
                    bucket.KyDenNgay,
                    summary.DoanhThu,
                    summary.DoanhThuTheoLoai,
                    summary.ThucThu,
                    summary.ThuCoc,
                    summary.ThuHoaDon,
                    summary.HoanCoc,
                    summary.SoHoaDon,
                    summary.GiaTriTrungBinh);
            })
            .ToArray();

        return new RevenueReport(overview, buckets);
    }

    private static PeriodAggregate Aggregate(
        DateOnly from,
        DateOnly to,
        IReadOnlyList<PaidInvoiceRow> paidInvoices,
        IReadOnlyList<PaymentRow> payments,
        IReadOnlyList<RefundRow> refunds)
    {
        var doanhThu = 0m;
        var spa = 0m;
        var hotel = 0m;
        var phuPhi = 0m;
        var soHoaDon = 0;

        foreach (var invoice in paidInvoices)
        {
            if (invoice.Date < from || invoice.Date > to) continue;
            doanhThu += invoice.TongTien;
            spa += invoice.Spa;
            hotel += invoice.Hotel;
            phuPhi += invoice.PhuPhi;
            soHoaDon++;
        }

        var thuCoc = 0m;
        var thuHoaDon = 0m;
        foreach (var payment in payments)
        {
            if (payment.Date < from || payment.Date > to) continue;
            if (payment.IsDeposit) thuCoc += payment.SoTien;
            if (payment.IsInvoice) thuHoaDon += payment.SoTien;
        }

        var hoanCoc = 0m;
        foreach (var refund in refunds)
        {
            if (refund.Date < from || refund.Date > to) continue;
            hoanCoc += refund.SoTien;
        }

        decimal? avg = soHoaDon > 0
            ? Math.Round(doanhThu / soHoaDon, 0, MidpointRounding.AwayFromZero)
            : null;

        return new PeriodAggregate(
            doanhThu,
            new RevenueByType(spa, hotel, phuPhi),
            thuCoc + thuHoaDon,
            thuCoc,
            thuHoaDon,
            hoanCoc,
            soHoaDon,
            avg);
    }

    private static PeriodComparison Compare(
        decimal? current,
        decimal? previous,
        DateOnly prevFrom,
        DateOnly prevTo,
        bool unfinished)
    {
        decimal? change = current is null || previous is null || previous == 0m
            ? null
            : Math.Round((current.Value - previous.Value) / previous.Value, 4, MidpointRounding.AwayFromZero);

        return new PeriodComparison(previous, change, prevFrom, prevTo, unfinished);
    }

    private sealed record PaidInvoiceRow(DateOnly Date, decimal TongTien, decimal Spa, decimal Hotel, decimal PhuPhi);
    private sealed record PaymentRow(DateOnly Date, decimal SoTien, bool IsDeposit, bool IsInvoice);
    private sealed record RefundRow(DateOnly Date, decimal SoTien);

    private sealed record PeriodAggregate(
        decimal DoanhThu,
        RevenueByType DoanhThuTheoLoai,
        decimal ThucThu,
        decimal ThuCoc,
        decimal ThuHoaDon,
        decimal HoanCoc,
        int SoHoaDon,
        decimal? GiaTriTrungBinh);
}

public sealed record RevenueReportResult(
    int StatusCode,
    RevenueReport? Data = null,
    string Message = "",
    string? ErrorCode = null,
    List<ApiErrorItem>? Errors = null);
