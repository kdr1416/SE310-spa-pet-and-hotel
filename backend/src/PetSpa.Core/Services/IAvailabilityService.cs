using PetSpa.Core.Common;
using PetSpa.Core.DTOs.Availability;
using PetSpa.Core.DTOs.Booking;

namespace PetSpa.Core.Services;

public interface IAvailabilityService
{
    Task<AvailabilityCheck> CheckAvailabilityAsync(AvailabilityQuery query, CancellationToken cancellationToken = default);

    Task<ApiResponse<IReadOnlyList<StayDay>>> GetStayAsync(DateOnly tuNgay, DateOnly denNgay, CancellationToken cancellationToken);
}

public sealed record AvailabilityCheck(AvailabilityResponse? Data, string? ErrorCode = null, string? Message = null);
