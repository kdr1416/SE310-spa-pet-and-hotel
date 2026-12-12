using System.Globalization;
using PetSpa.Core.Common;

namespace PetSpa.Api.Services.Reporting;

public sealed class ReportPeriod
{
    private static readonly DateOnly EarliestFrom = new(2000, 1, 1);
    private const string DateFormat = "yyyy-MM-dd";

    private ReportPeriod(DateOnly from, DateOnly to, string grouping)
    {
        TuNgay = from;
        DenNgay = to;
        Nhom = grouping;
    }

    public DateOnly TuNgay { get; }
    public DateOnly DenNgay { get; }
    public string Nhom { get; }

    public static (ReportPeriod? Period, string? ErrorCode, ApiErrorItem? Error) Parse(
        string? tuNgay, string? denNgay, string? nhom = null)
    {
        if (!DateOnly.TryParseExact(tuNgay, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var from))
            return Invalid("VALIDATION_FAILED", "tuNgay", "Ngày bắt đầu phải có định dạng yyyy-MM-dd.");
        if (!DateOnly.TryParseExact(denNgay, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var to))
            return Invalid("VALIDATION_FAILED", "denNgay", "Ngày kết thúc phải có định dạng yyyy-MM-dd.");

        var grouping = nhom ?? "ngay";
        if (grouping is not ("ngay" or "tuan" or "thang"))
            return Invalid("VALIDATION_FAILED", "nhom", "Nhóm phải là ngay, tuan hoặc thang.");

        if (from < EarliestFrom)
            return Invalid("INVALID_DATE_RANGE", "tuNgay", "Ngày bắt đầu phải từ 2000-01-01.");
        if (from > to)
            return Invalid("INVALID_DATE_RANGE", "denNgay", "Ngày kết thúc không được trước ngày bắt đầu.");

        var maxDays = grouping == "ngay" ? 92 : 366;
        if (to.DayNumber - from.DayNumber + 1 > maxDays)
            return Invalid("INVALID_DATE_RANGE", "denNgay", $"Khoảng ngày không được vượt quá {maxDays} ngày.");

        return (new ReportPeriod(from, to, grouping), null, null);
    }

    public IEnumerable<(DateOnly KyTuNgay, DateOnly KyDenNgay)> Buckets()
    {
        var from = TuNgay;
        while (true)
        {
            var lastDayNumber = Nhom switch
            {
                "tuan" => from.DayNumber + (7 - (int)from.DayOfWeek) % 7,
                "thang" => new DateOnly(from.Year, from.Month, DateTime.DaysInMonth(from.Year, from.Month)).DayNumber,
                _ => from.DayNumber
            };
            var to = DateOnly.FromDayNumber(Math.Min(lastDayNumber, DenNgay.DayNumber));
            yield return (from, to);
            if (to == DenNgay) yield break;
            from = to.AddDays(1);
        }
    }

    private static (ReportPeriod?, string, ApiErrorItem) Invalid(string code, string field, string message) =>
        (null, code, new ApiErrorItem { Field = field, Message = message });
}
