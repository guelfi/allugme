using System.Security.Cryptography;
using System.Text;

namespace AlugueMe.Infrastructure.Payments;

/// <summary>
/// Valida o header x-signature do webhook do Mercado Pago:
/// manifest = "id:{data.id};request-id:{x-request-id};ts:{ts};" assinado com HMAC-SHA256.
/// </summary>
public static class MercadoPagoSignatureValidator
{
    public static bool IsValid(string? signatureHeader, string? requestId, string? dataId, string secret)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader) || string.IsNullOrWhiteSpace(requestId)
            || string.IsNullOrWhiteSpace(dataId) || string.IsNullOrEmpty(secret))
            return false;

        string? ts = null;
        string? v1 = null;
        foreach (var part in signatureHeader.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2) continue;
            if (kv[0] == "ts") ts = kv[1];
            else if (kv[0] == "v1") v1 = kv[1];
        }

        if (ts is null || v1 is null)
            return false;

        var idPart = dataId.All(char.IsLetterOrDigit) ? dataId.ToLowerInvariant() : dataId;
        var manifest = $"id:{idPart};request-id:{requestId};ts:{ts};";

        var expected = Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(manifest))).ToLowerInvariant();

        var expectedBytes = Encoding.ASCII.GetBytes(expected);
        var actualBytes = Encoding.ASCII.GetBytes(v1);
        return expectedBytes.Length == actualBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }
}
