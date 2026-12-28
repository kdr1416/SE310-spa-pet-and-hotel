using PetSpa.Api.Services.Notification;

namespace PetSpa.Tests.Notification;

public sealed class EmailAddressMaskerTests
{
    [Theory]
    [InlineData("nguyen@gmail.com", "n***@g***.com")]
    [InlineData("a@b.co", "a***@b***.co")]
    [InlineData("x@mail.example.com", "x***@m***.example.com")]
    [InlineData("  khach@gmail.com  ", "k***@g***.com")]
    public void Mask_ValidAddress_KeepsOnlyFirstCharacters(string input, string expected) =>
        Assert.Equal(expected, EmailAddressMasker.Mask(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no-at")]
    [InlineData("a@@b.com")]
    [InlineData("@gmail.com")]
    [InlineData("a@")]
    [InlineData("a@nodot")]
    [InlineData("a@.com")]
    [InlineData("a@gmail.")]
    public void Mask_InvalidAddress_ReturnsStarsWithoutLeakingInput(string? input)
    {
        var masked = EmailAddressMasker.Mask(input);
        Assert.Equal("***", masked);
    }
}
