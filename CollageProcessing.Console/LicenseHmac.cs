using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CollageProcessing.Console;

public enum TypeLicense
{
    None = 0,
    Demo = 1,
    Normal = 2,
    Vip = 3
}

public readonly record struct LicenseInfo(
    DateOnly ExpiresOn,
    TypeLicense Type
);

public static class LicenseHmac
{
    private const string SecretKeyEnvName = "APP_SECRET_KEY";

    private static readonly byte[] SecretKey =
        Encoding.UTF8.GetBytes(Environment.GetEnvironmentVariable(SecretKeyEnvName));

    private const char PayloadSeparator = '|';

    /// <summary>
    /// Генерация лицензионного кода (обычно выполняется на стороне разработчика).
    /// </summary>
    public static string GenerateCode(DateOnly expiresOn, TypeLicense typeLicense)
    {
        if (typeLicense == TypeLicense.None)
            throw new ArgumentException("Тип лицензии None недопустим.", nameof(typeLicense));

        var payload = BuildPayload(expiresOn, typeLicense);

        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var signature = ComputeHmacSha256(payloadBytes);

        return $"{Base64UrlEncode(payloadBytes)}.{Base64UrlEncode(signature)}";
    }

    /// <summary>
    /// Проверка лицензионного кода на стороне клиента.
    /// </summary>
    public static bool TryValidateCode(
        string code,
        out LicenseInfo license)
    {
        license = default;

        if (string.IsNullOrWhiteSpace(code))
            return false;

        var parts = code.Split('.', 2);
        if (parts.Length != 2)
            return false;

        byte[] payloadBytes;
        byte[] signatureBytes;

        try
        {
            payloadBytes = Base64UrlDecode(parts[0]);
            signatureBytes = Base64UrlDecode(parts[1]);
        }
        catch
        {
            // Некорректная Base64Url-строка
            return false;
        }

        var expectedSignature = ComputeHmacSha256(payloadBytes);

        // Сравнение в фиксированное время
        if (!CryptographicOperations.FixedTimeEquals(expectedSignature, signatureBytes))
            return false;

        if (!TryParsePayload(payloadBytes, out license))
            return false;

        // Проверка срока действия (UTC)
        var todayUtc = DateOnly.FromDateTime(DateTime.UtcNow);
        return todayUtc <= license.ExpiresOn;
    }

    // ---------------------- ВНУТРЕННЯЯ ЛОГИКА ----------------------

    private static string BuildPayload(DateOnly expiresOn, TypeLicense typeLicense)
    {
        return string.Join(
            PayloadSeparator,
            expiresOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            typeLicense.ToString()
        );
    }

    private static bool TryParsePayload(
        byte[] payloadBytes,
        out LicenseInfo license)
    {
        license = default;

        var payload = Encoding.UTF8.GetString(payloadBytes);
        var parts = payload.Split(PayloadSeparator, 2);

        if (parts.Length != 2)
            return false;

        if (!DateOnly.TryParseExact(
                parts[0],
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var expiresOn))
            return false;

        if (!Enum.TryParse<TypeLicense>(
                parts[1],
                ignoreCase: true,
                out var typeLicense))
            return false;

        if (typeLicense == TypeLicense.None)
            return false;

        license = new LicenseInfo(expiresOn, typeLicense);
        return true;
    }

    private static byte[] ComputeHmacSha256(byte[] data)
    {
        using var hmac = new HMACSHA256(SecretKey);
        return hmac.ComputeHash(data);
    }

    // Base64Url: безопасно для копирования (без + / и =)
    private static string Base64UrlEncode(byte[] data) =>
        Convert.ToBase64String(data)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static byte[] Base64UrlDecode(string value)
    {
        value = value.Replace('-', '+').Replace('_', '/');

        switch (value.Length % 4)
        {
            case 2: value += "=="; break;
            case 3: value += "="; break;
        }

        return Convert.FromBase64String(value);
    }
}
