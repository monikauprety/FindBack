using System.Security.Cryptography;
using System.Text;
using FindBack.Application.Common;
using FindBack.Domain;
using Microsoft.Extensions.Options;

namespace FindBack.Application.Security;

/// <summary>
/// Keyed hashing (HMAC-SHA256) for values that must be compared but never stored in clear: unique item
/// identifiers, one-time codes and refresh tokens. A per-purpose label separates the hash domains, and the key
/// lives outside the database, so a database leak alone does not allow offline guessing of short values.
/// </summary>
public sealed class SecretHasher
{
    private readonly byte[] _key;

    public SecretHasher(IOptions<SecurityOptions> options)
    {
        var key = options.Value.IdentifierHmacKey;
        if (string.IsNullOrWhiteSpace(key) || key.Length < 32)
            throw new InvalidOperationException("Security:IdentifierHmacKey must be configured with at least 32 characters.");
        _key = Encoding.UTF8.GetBytes(key);
    }

    public string Hash(string purpose, string value)
    {
        var data = Encoding.UTF8.GetBytes(purpose + "\u001f" + value);
        return Convert.ToHexString(HMACSHA256.HashData(_key, data));
    }

    public static bool FixedTimeEquals(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a), Encoding.ASCII.GetBytes(b));
}

/// <summary>Validation, normalisation and protection of optional unique identifiers (serial, IMEI, document number).</summary>
public sealed class IdentifierProtector(SecretHasher hasher)
{
    public sealed record Protected(string Hash, string Hint);

    /// <summary>Uppercase and strip spaces, dashes, dots and slashes so formatting differences do not prevent agreement.</summary>
    public static string Normalize(string raw) =>
        new string(raw.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    /// <summary>Returns an error message or null when the identifier is valid for its type.</summary>
    public static string? Validate(IdentifierType type, string raw)
    {
        var n = Normalize(raw);
        if (n.Length is < 4 or > 64) return "The identifier must contain between 4 and 64 letters or digits.";
        if (type == IdentifierType.Imei)
        {
            if (n.Length != 15 || !n.All(char.IsDigit)) return "An IMEI must contain exactly 15 digits.";
            if (!LuhnValid(n)) return "This IMEI does not pass the check-digit test. Please re-check it.";
        }

        if (n.Distinct().Count() == 1) return "The identifier does not look valid.";
        return null;
    }

    public Protected Protect(IdentifierType type, string raw)
    {
        var n = Normalize(raw);
        // The type is NOT part of the hash: a serial recorded as "Other" by one reporter must still agree.
        var hash = hasher.Hash("item-identifier", n);
        var hint = n.Length <= 4 ? new string('•', n.Length) : new string('•', 4) + n[^3..];
        return new Protected(hash, hint);
    }

    public static bool LuhnValid(string digits)
    {
        var sum = 0;
        var alt = false;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            var d = digits[i] - '0';
            if (alt)
            {
                d *= 2;
                if (d > 9) d -= 9;
            }

            sum += d;
            alt = !alt;
        }

        return sum % 10 == 0;
    }
}
