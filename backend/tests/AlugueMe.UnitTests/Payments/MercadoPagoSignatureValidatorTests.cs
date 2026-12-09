using System.Security.Cryptography;
using System.Text;
using AlugueMe.Infrastructure.Payments;

namespace AlugueMe.UnitTests.Payments;

public class MercadoPagoSignatureValidatorTests
{
    private const string Secret = "test-webhook-secret";

    private static string Sign(string dataId, string requestId, string ts)
    {
        var manifest = $"id:{dataId.ToLowerInvariant()};request-id:{requestId};ts:{ts};";
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(manifest));
        return $"ts={ts},v1={Convert.ToHexString(hash).ToLowerInvariant()}";
    }

    [Fact]
    public void IsValid_accepts_correct_signature()
    {
        var header = Sign("123456789", "req-abc", "1700000000");

        Assert.True(MercadoPagoSignatureValidator.IsValid(header, "req-abc", "123456789", Secret));
    }

    [Fact]
    public void IsValid_rejects_tampered_data_id()
    {
        var header = Sign("123456789", "req-abc", "1700000000");

        Assert.False(MercadoPagoSignatureValidator.IsValid(header, "req-abc", "999999999", Secret));
    }

    [Fact]
    public void IsValid_rejects_wrong_secret()
    {
        var header = Sign("123456789", "req-abc", "1700000000");

        Assert.False(MercadoPagoSignatureValidator.IsValid(header, "req-abc", "123456789", "other-secret"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ts=1")]
    [InlineData("v1=abc")]
    public void IsValid_rejects_missing_header_parts(string? header)
    {
        Assert.False(MercadoPagoSignatureValidator.IsValid(header, "req-abc", "123456789", Secret));
    }
}
