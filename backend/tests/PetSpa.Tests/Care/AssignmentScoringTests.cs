using FluentAssertions;
using PetSpa.Api.Services.Care;
using PetSpa.Core.DTOs.Care;
using Xunit;

namespace PetSpa.Tests.Care;

public class AssignmentScoringTests
{
    [Theory]
    [InlineData(0, 0, 0, 0, 240, 100)]
    [InlineData(240, 4, 8, 8, 240, 0)]
    [InlineData(120, 2, 8, 8, 240, 43)]
    [InlineData(300, 9, 8, 8, 240, 0)]
    [InlineData(0, 0, 0, 0, 0, 40)]
    [InlineData(0, 0, 0, 0, -10, 40)]
    public void Score_UsesWeightsAndHandlesEmptyHistoryOrInvalidShift(
        int minutes, int activePets, int recentPets, int maxRecentPets, int shiftMinutes, int expectedScore)
    {
        var result = AssignmentScoring.Score(new AssignmentWorkload(activePets, minutes, activePets, recentPets),
            shiftMinutes, 0, maxRecentPets);

        result.DiemGoiY.Should().Be(expectedScore);
    }

    [Fact]
    public void Score_UsesOrderedReasonsAndIncludesCapacityThreshold()
    {
        var high = AssignmentScoring.Score(new AssignmentWorkload(2, 180, 2, 3), 240, 0, 3);
        var low = AssignmentScoring.Score(new AssignmentWorkload(0, 0, 0, 0), 240, 0, 3);
        var tied = AssignmentScoring.Score(new AssignmentWorkload(0, 0, 0, 2), 240, 2, 2);

        high.LyDo.Should().Equal("Đang giữ 2 pet · còn 180 phút việc trong ca", "Gần kín ca", "Nhiều việc nhất 7 ngày qua");
        low.LyDo.Should().Equal("Chưa giữ pet nào trong ca", "Ít việc nhất 7 ngày qua");
        tied.LyDo.Should().Equal("Chưa giữ pet nào trong ca");
    }
}
