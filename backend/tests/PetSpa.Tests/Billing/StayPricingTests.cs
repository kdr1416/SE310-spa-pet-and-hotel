using PetSpa.Api.Services.Booking;
using PetSpa.Core.Services;

namespace PetSpa.Tests.Billing;

public sealed class StayPricingTests
{
    private const decimal NightlyRate = 250_000m;
    private const decimal LateOrSameDayRate = 0.5m;
    private const decimal PrivateCareFeePerNight = 50_000m;

    private static decimal Deposit(decimal total) =>
        Math.Round(total * HotelDepositSetting.Rate, 0, MidpointRounding.AwayFromZero);

    [Fact]
    public void V1_SevenNightsMorningReturnWithPrivateCareAndSpa_MatchesExpectedAmounts()
    {
        var result = StayPricing.Calculate(NightlyRate, 7, false, PrivateCareFeePerNight, LateOrSameDayRate);
        const decimal spaAmount = 450_000m;
        var total = result.RoomAmount + result.ReturnShiftSurcharge + result.PrivateCareAmount + spaAmount;

        Assert.Equal(1_750_000m, result.RoomAmount);
        Assert.Equal(0m, result.ReturnShiftSurcharge);
        Assert.Equal(350_000m, result.PrivateCareAmount);
        Assert.Equal(2_550_000m, total);
        Assert.Equal(765_000m, Deposit(total));
    }

    [Fact]
    public void V2_SameDayWithoutPrivateCare_ChargesHalfNightlyRateOnce()
    {
        var result = StayPricing.Calculate(NightlyRate, 0, false, null, LateOrSameDayRate);
        var total = result.RoomAmount + result.ReturnShiftSurcharge + result.PrivateCareAmount;

        Assert.Equal(125_000m, result.RoomAmount);
        Assert.Equal(0m, result.ReturnShiftSurcharge);
        Assert.Equal(0m, result.PrivateCareAmount);
        Assert.Equal(125_000m, total);
        Assert.Equal(37_500m, Deposit(total));
    }

    [Fact]
    public void V3_SameDayWithPrivateCare_ChargesPrivateCareOnce()
    {
        var result = StayPricing.Calculate(NightlyRate, 0, false, PrivateCareFeePerNight, LateOrSameDayRate);
        var total = result.RoomAmount + result.ReturnShiftSurcharge + result.PrivateCareAmount;

        Assert.Equal(125_000m, result.RoomAmount);
        Assert.Equal(0m, result.ReturnShiftSurcharge);
        Assert.Equal(50_000m, result.PrivateCareAmount);
        Assert.Equal(175_000m, total);
        Assert.Equal(52_500m, Deposit(total));
    }

    [Fact]
    public void V4_TwoNightsAfternoonReturn_AddsReturnShiftSurcharge()
    {
        var result = StayPricing.Calculate(NightlyRate, 2, true, null, LateOrSameDayRate);
        var total = result.RoomAmount + result.ReturnShiftSurcharge + result.PrivateCareAmount;

        Assert.Equal(500_000m, result.RoomAmount);
        Assert.Equal(125_000m, result.ReturnShiftSurcharge);
        Assert.Equal(0m, result.PrivateCareAmount);
        Assert.Equal(625_000m, total);
        Assert.Equal(187_500m, Deposit(total));
    }

    [Fact]
    public void LegacyBooking_TwoNightsNoSurchargeNoPrivateCare_PreservesPreviousTotal()
    {
        var result = StayPricing.Calculate(NightlyRate, 2, false, null, LateOrSameDayRate);
        var total = result.RoomAmount + result.ReturnShiftSurcharge + result.PrivateCareAmount;

        Assert.Equal(500_000m, result.RoomAmount);
        Assert.Equal(0m, result.ReturnShiftSurcharge);
        Assert.Equal(0m, result.PrivateCareAmount);
        Assert.Equal(500_000m, total);
    }

    [Fact]
    public void SameDayWithReturnShiftFlagTrue_IgnoresReturnShiftSurcharge()
    {
        var result = StayPricing.Calculate(NightlyRate, 0, true, null, LateOrSameDayRate);

        Assert.Equal(125_000m, result.RoomAmount);
        Assert.Equal(0m, result.ReturnShiftSurcharge);
        Assert.Equal(0m, result.PrivateCareAmount);
    }

    [Fact]
    public void OddNightlyRateSameDay_RoundsAwayFromZeroToNearestDong()
    {
        var result = StayPricing.Calculate(125_001m, 0, false, null, LateOrSameDayRate);

        Assert.Equal(62_501m, result.RoomAmount);
        Assert.Equal(0m, result.ReturnShiftSurcharge);
        Assert.Equal(0m, result.PrivateCareAmount);
    }

    [Fact]
    public void ThreeNightsWithSurchargeAndPrivateCare_UsesGivenRate()
    {
        var result = StayPricing.Calculate(NightlyRate, 3, true, PrivateCareFeePerNight, 0.4m);

        Assert.Equal(750_000m, result.RoomAmount);
        Assert.Equal(100_000m, result.ReturnShiftSurcharge);
        Assert.Equal(150_000m, result.PrivateCareAmount);
    }

    public static TheoryData<decimal, int, decimal?, decimal> NegativeInputs => new()
    {
        { -1m, 1, null, 0.5m },
        { 250_000m, -1, null, 0.5m },
        { 250_000m, 1, -1m, 0.5m },
        { 250_000m, 1, null, -0.01m }
    };

    [Theory]
    [MemberData(nameof(NegativeInputs))]
    public void NegativeInputs_ThrowArgumentOutOfRangeException(
        decimal nightlyRate,
        int nights,
        decimal? privateCareFeePerNight,
        decimal sameDayAndLateReturnRate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            StayPricing.Calculate(nightlyRate, nights, false, privateCareFeePerNight, sameDayAndLateReturnRate));
    }
}
