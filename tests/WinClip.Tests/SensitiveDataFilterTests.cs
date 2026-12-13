using WinClip.Core;

namespace WinClip.Tests;

public class SensitiveDataFilterTests
{
    [Theory]
    [InlineData("just some ordinary copied text")]
    [InlineData("https://example.com/some/path?query=1")]
    [InlineData("1234-5678")] // too short to be a card number
    [InlineData("4111 1111 1111 1112")] // card-shaped but fails the Luhn check
    [InlineData("")]
    [InlineData(null)]
    public void OrdinaryText_IsNotFlagged(string? text)
    {
        Assert.False(SensitiveDataFilter.Evaluate(text).IsSensitive);
    }

    [Fact]
    public void PrivateKeyBlock_IsFlagged()
    {
        const string text = """
            -----BEGIN OPENSSH PRIVATE KEY-----
            b3BlbnNzaC1rZXktdjEAAAAA
            -----END OPENSSH PRIVATE KEY-----
            """;

        var result = SensitiveDataFilter.Evaluate(text);

        Assert.True(result.IsSensitive);
        Assert.Contains(SensitiveKind.PrivateKey, result.Kinds);
    }

    [Fact]
    public void AwsAccessKey_IsFlagged()
    {
        var result = SensitiveDataFilter.Evaluate("key AKIAIOSFODNN7EXAMPLE was copied");

        Assert.True(result.IsSensitive);
        Assert.Contains(SensitiveKind.AwsAccessKey, result.Kinds);
    }

    [Theory]
    [InlineData("4111 1111 1111 1111")] // Visa test number, Luhn-valid
    [InlineData("4111111111111111")]
    [InlineData("3782 822463 10005")] // Amex test number, Luhn-valid
    public void LuhnValidCardNumber_IsFlagged(string text)
    {
        var result = SensitiveDataFilter.Evaluate(text);

        Assert.True(result.IsSensitive);
        Assert.Contains(SensitiveKind.CreditCardNumber, result.Kinds);
    }

    [Fact]
    public void UsSocialSecurityNumber_IsFlagged()
    {
        var result = SensitiveDataFilter.Evaluate("078-05-1120");

        Assert.True(result.IsSensitive);
        Assert.Contains(SensitiveKind.UsSocialSecurityNumber, result.Kinds);
    }
}
