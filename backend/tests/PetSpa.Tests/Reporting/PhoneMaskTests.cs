using PetSpa.Api.Services.Reporting;
using Xunit;

namespace PetSpa.Tests.Reporting;

public class PhoneMaskTests
{
    [Theory]
    [InlineData("0901234567", "090****567")]
    [InlineData("+84 (901) 234-567", "090****567")]
    [InlineData("123456789", "123****789")]
    [InlineData("12345", "****")]
    [InlineData("123456", "****")]
    [InlineData("1234567", "****")]
    [InlineData("12345678", "****")]
    [InlineData(null, null)]
    public void MasksNormalizedDigits(string? input, string? expected) =>
        Assert.Equal(expected, PhoneMask.Mask(input));
}
