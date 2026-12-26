namespace PetSpa.Core.Services;

public sealed record StayPriceBreakdown(
    decimal RoomAmount,
    decimal ReturnShiftSurcharge,
    decimal PrivateCareAmount);

public static class StayPricing
{
    public static StayPriceBreakdown Calculate(
        decimal nightlyRate,
        int nights,
        bool hasReturnShiftSurcharge,
        decimal? privateCareFeePerNight,
        decimal sameDayAndLateReturnRate)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(nightlyRate);
        ArgumentOutOfRangeException.ThrowIfNegative(nights);
        if (privateCareFeePerNight.HasValue)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(privateCareFeePerNight.Value);
        }
        ArgumentOutOfRangeException.ThrowIfNegative(sameDayAndLateReturnRate);

        decimal roomAmount;
        decimal returnShiftSurcharge;
        if (nights == 0)
        {
            // Nhánh 0 đêm chỉ dành cho đơn gửi trong ngày. Đơn nhiều đêm bị E47 dừng trước nửa đêm đầu là 0 đ, caller không gọi nhánh này.
            roomAmount = RoundVnd(nightlyRate * sameDayAndLateReturnRate);
            returnShiftSurcharge = 0m;
        }
        else
        {
            roomAmount = RoundVnd(nightlyRate * nights);
            returnShiftSurcharge = hasReturnShiftSurcharge
                ? RoundVnd(nightlyRate * sameDayAndLateReturnRate)
                : 0m;
        }

        var privateCareAmount = privateCareFeePerNight.HasValue
            ? RoundVnd(privateCareFeePerNight.Value * Math.Max(1, nights))
            : 0m;

        return new StayPriceBreakdown(roomAmount, returnShiftSurcharge, privateCareAmount);
    }

    private static decimal RoundVnd(decimal amount) =>
        Math.Round(amount, 0, MidpointRounding.AwayFromZero);
}
