using PetSpa.Core.DTOs.Identity;

namespace PetSpa.Core.DTOs.Care;

public sealed class AssignmentCandidate : Employee
{
    public AssignmentWorkload TaiViec { get; set; } = new(0, 0, 0, 0);
    public int DiemGoiY { get; set; }
    public IReadOnlyList<string> LyDo { get; set; } = [];
    public bool LaGoiY { get; set; }
}

public sealed record AssignmentWorkload(int SoPetTrongCa, int PhutTrongCa, int SoPetDangXuLy, int SoPet7Ngay);
