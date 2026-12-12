using PetSpa.Core.DTOs.Care;

namespace PetSpa.Api.Services.Care;

public static class AssignmentScoring
{
    private const int ShiftWorkWeight = 60;
    private const int ActiveWorkWeight = 25;
    private const int RecentWorkWeight = 15;
    private const int ActivePetLimit = 4;
    private const decimal NearCapacity = 0.75m;

    public static (int DiemGoiY, IReadOnlyList<string> LyDo) Score(
        AssignmentWorkload workload, decimal shiftMinutes, int minRecentPets, int maxRecentPets)
    {
        var shiftLoad = shiftMinutes > 0 ? Math.Min(1, workload.PhutTrongCa / shiftMinutes) : 1;
        var activeLoad = Math.Min(1, (decimal)workload.SoPetDangXuLy / ActivePetLimit);
        var recentLoad = maxRecentPets > 0 ? (decimal)workload.SoPet7Ngay / maxRecentPets : 0;
        var score = 100 - ShiftWorkWeight * shiftLoad - ActiveWorkWeight * activeLoad - RecentWorkWeight * recentLoad;

        var reasons = new List<string>
        {
            workload.SoPetTrongCa == 0
                ? "Chưa giữ pet nào trong ca"
                : $"Đang giữ {workload.SoPetTrongCa} pet · còn {workload.PhutTrongCa} phút việc trong ca"
        };
        if (shiftLoad >= NearCapacity)
            reasons.Add("Gần kín ca");
        if (minRecentPets < maxRecentPets)
        {
            if (workload.SoPet7Ngay == minRecentPets)
                reasons.Add("Ít việc nhất 7 ngày qua");
            else if (workload.SoPet7Ngay == maxRecentPets)
                reasons.Add("Nhiều việc nhất 7 ngày qua");
        }

        return (Math.Clamp((int)Math.Round(score, MidpointRounding.AwayFromZero), 0, 100), reasons);
    }
}
