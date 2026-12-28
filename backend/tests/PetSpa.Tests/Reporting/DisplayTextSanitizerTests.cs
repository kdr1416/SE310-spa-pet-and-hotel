using FluentAssertions;
using PetSpa.Api.Services.Reporting;
using Xunit;

namespace PetSpa.Tests.Reporting;

public class DisplayTextSanitizerTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("Nguyễn Thị Lan – Tắm thú cưng", "Nguyễn Thị Lan – Tắm thú cưng")]
    [InlineData("Liên hệ (o'connor@example.com).", "Liên hệ ([đã ẩn]).")]
    [InlineData("Gửi lan@example.com.", "Gửi [đã ẩn].")]
    [InlineData("'lan.nguyen+spa_2@example.com', hoặc thu@b.vn!", "'[đã ẩn]', hoặc [đã ẩn]!")]
    [InlineData("Mèo (a@@b), @ và user@", "Mèo ([đã ẩn]), [đã ẩn] và [đã ẩn]")]
    public void MaskEmails_RedactsAddressesAndFallbackTokens(string? value, string expected)
    {
        DisplayTextSanitizer.MaskEmails(value).Should().Be(expected).And.NotContain("@");
    }
}
