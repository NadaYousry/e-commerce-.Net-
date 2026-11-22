using System.Text;

namespace ECommerce.Api.Features.Auth;

/// <summary>
/// The "JwtSettings" section. The signing key is a secret: it is NOT in appsettings.json. Development has one in
/// appsettings.Development.json; anywhere else set it with user-secrets or the JwtSettings__Key environment variable.
/// </summary>
public sealed class JwtSettings
{
    /// <summary>HMAC-SHA256 needs a key of at least 256 bits (32 bytes).</summary>
    public const int MinimumKeyBytes = 32;

    public string Key { get; set; } = "";
    public string Issuer { get; set; } = "ECommerce.Api";
    public string Audience { get; set; } = "ECommerce.Api.Users";
    public int ExpiryHours { get; set; } = 1;

    /// <summary>
    /// The key as bytes. Fails loudly instead of quietly padding a short or missing key, which would make tokens
    /// easy to forge. Called at startup, so a misconfigured server refuses to start rather than run insecurely.
    /// </summary>
    public byte[] GetSigningKey()
    {
        var bytes = Encoding.UTF8.GetBytes(Key ?? string.Empty);
        if (bytes.Length < MinimumKeyBytes)
        {
            throw new InvalidOperationException(
                $"JwtSettings:Key must be at least {MinimumKeyBytes} bytes. Set it with 'dotnet user-secrets set \"JwtSettings:Key\" \"<random value>\"' " +
                "or the JwtSettings__Key environment variable.");
        }

        return bytes;
    }
}
