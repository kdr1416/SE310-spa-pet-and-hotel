using FluentAssertions;
using PetSpa.Api.Services.Reporting;
using Xunit;

namespace PetSpa.Tests.Reporting;

public class ReportPeriodTests
{
    [Fact]
    public void Buckets_ClipWeeksToTheRequestedDates()
    {
        var period = ReportPeriod.Parse("2026-11-18", "2026-11-27", "tuan").Period!;

        period.Buckets().Should().Equal(
            (new DateOnly(2026, 11, 18), new DateOnly(2026, 11, 22)),
            (new DateOnly(2026, 11, 23), new DateOnly(2026, 11, 27)));
    }

    [Fact]
    public void Buckets_UseCalendarMonthsAndHandleLeapDay()
    {
        var period = ReportPeriod.Parse("2024-02-28", "2024-03-03", "thang").Period!;

        period.Buckets().Should().Equal(
            (new DateOnly(2024, 2, 28), new DateOnly(2024, 2, 29)),
            (new DateOnly(2024, 3, 1), new DateOnly(2024, 3, 3)));
    }

    [Theory]
    [InlineData("tuan")]
    [InlineData("thang")]
    public void Parse_Allows366DaysForGroupedReportPeriods(string grouping)
    {
        ReportPeriod.Parse("2024-01-01", "2024-12-31", grouping).Period.Should().NotBeNull();
        ReportPeriod.Parse("2024-01-01", "2025-01-01", grouping).ErrorCode.Should().Be("INVALID_DATE_RANGE");
    }

    [Fact]
    public void Parse_RejectsUnknownGroupingBeforeCheckingRangeLength()
    {
        var parsed = ReportPeriod.Parse("2024-01-01", "2027-01-01", "nam");

        parsed.ErrorCode.Should().Be("VALIDATION_FAILED");
        parsed.Error!.Field.Should().Be("nhom");
    }

    [Fact]
    public void PreviousPeriod_UsesCalendarMonthsOnlyForFullMonthsGroupedByMonth()
    {
        var marchMonth = ReportPeriod.Parse("2026-03-01", "2026-03-31", "thang").Period!;
        marchMonth.PreviousPeriod().Should().Be((new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28)));

        var q1Month = ReportPeriod.Parse("2026-01-01", "2026-03-31", "thang").Period!;
        q1Month.PreviousPeriod().Should().Be((new DateOnly(2025, 10, 1), new DateOnly(2025, 12, 31)));

        var leapMarch = ReportPeriod.Parse("2024-03-01", "2024-03-31", "thang").Period!;
        leapMarch.PreviousPeriod().Should().Be((new DateOnly(2024, 2, 1), new DateOnly(2024, 2, 29)));
    }

    [Theory]
    [InlineData("2026-03-01", "2026-03-31", "ngay", "2026-01-29", "2026-02-28")]
    [InlineData("2026-03-01", "2026-03-31", "tuan", "2026-01-29", "2026-02-28")]
    [InlineData("2026-03-05", "2026-03-31", "thang", "2026-02-06", "2026-03-04")]
    [InlineData("2000-01-01", "2000-01-07", "ngay", "1999-12-25", "1999-12-31")]
    public void PreviousPeriod_UsesSameDayCountInAllOtherCases(
        string from, string to, string grouping, string expectedFrom, string expectedTo)
    {
        var period = ReportPeriod.Parse(from, to, grouping).Period!;
        period.PreviousPeriod().Should().Be((DateOnly.Parse(expectedFrom), DateOnly.Parse(expectedTo)));
    }
}
