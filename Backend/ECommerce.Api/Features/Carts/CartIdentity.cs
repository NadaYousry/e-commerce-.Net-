using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using ECommerce.Api.Common;
using ECommerce.Api.Entities;
using ECommerce.Api.Services;
using Microsoft.Extensions.Options;

namespace ECommerce.Api.Features.Carts;

/// <summary>Whose cart a request is about: a signed-in customer, an anonymous visitor, or nobody yet.</summary>
public readonly record struct CartOwner(Guid? UserId, string? GuestTokenHash)
{
    public static CartOwner ForUser(Guid userId) => new(userId, null);
    public static CartOwner ForGuest(string guestTokenHash) => new(null, guestTokenHash);
    public static CartOwner None => default;
    public bool IsNone => UserId is null && GuestTokenHash is null;
}

public sealed class CartOptions
{
    /// <summary>Guest carts (and their cookie) expire after this many days without a change.</summary>
    public int GuestCartLifetimeDays { get; set; } = 30;
}

/// <summary>
/// The anonymous visitor's cart cookie.
/// - The value is 256 random bits, so it can't be guessed.
/// - HttpOnly: JavaScript can't read it, so an injected script (XSS) can't steal it.
/// - SameSite=Lax: other websites can't make the browser send it with their POST requests (CSRF).
/// - Secure on HTTPS. Only the SHA-256 hash of the value is stored in the database.
/// The token only identifies a cart. It never signs anyone in or gives access to orders.
/// </summary>
public sealed class GuestCartCookie(IOptions<CartOptions> options, TimeProvider timeProvider)
{
    public const string CookieName = "cart_guest";
    private const int TokenBytes = 32;
    private const int TokenLength = 43; // 32 bytes in base64url without padding

    /// <summary>The hash of the visitor's token, or null when there is no (well-formed) cookie.</summary>
    public string? ReadTokenHash(HttpContext context)
    {
        var token = context.Request.Cookies[CookieName];
        return IsWellFormed(token) ? Hash(token!) : null;
    }

    /// <summary>Keeps the existing token (or creates one) and pushes its expiry forward. Returns the token's hash.</summary>
    public string IssueOrRenew(HttpContext context)
    {
        var token = context.Request.Cookies[CookieName];
        if (!IsWellFormed(token))
        {
            token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));
        }

        context.Response.Cookies.Append(CookieName, token!, new CookieOptions
        {
            HttpOnly = true,
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/api",
            IsEssential = true,
            Expires = timeProvider.GetUtcNow().AddDays(options.Value.GuestCartLifetimeDays),
        });

        return Hash(token!);
    }

    /// <summary>Renews the cookie only if the visitor already has one.</summary>
    public string? RenewIfPresent(HttpContext context) =>
        ReadTokenHash(context) is null ? null : IssueOrRenew(context);

    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));

    private static bool IsWellFormed(string? token) =>
        token is { Length: TokenLength } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}

public enum GuestTokenMode
{
    /// <summary>Reading the cart: never sets a cookie.</summary>
    ReadOnly,
    /// <summary>Changing an existing cart: renews the cookie if there is one.</summary>
    RenewIfPresent,
    /// <summary>Adding to the cart: creates the cookie if needed.</summary>
    Create,
}

/// <summary>
/// Decides which cart the current request uses. This is the only place that looks at the cookie and the token,
/// so CartService never deals with HTTP.
/// </summary>
public sealed class CartOwnerResolver(GuestCartCookie guestCartCookie)
{
    public CartOwner Resolve(HttpContext context, GuestTokenMode mode)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated == true)
        {
            // Admins never shop (they're also blocked from checkout), so they have no cart.
            if (!user.IsInRole(AppRoles.Customer))
            {
                throw new ForbiddenException("Only customer accounts have a shopping cart.");
            }

            return CartOwner.ForUser(user.GetUserId());
        }

        // A token was sent but rejected (expired, revoked, deactivated user). Report it instead of quietly
        // showing the guest cart, so the frontend notices and signs the user out.
        if (!string.IsNullOrEmpty(context.Request.Headers.Authorization))
        {
            throw new UnauthenticatedException("Your session has ended. Please sign in again.");
        }

        var hash = mode switch
        {
            GuestTokenMode.Create => guestCartCookie.IssueOrRenew(context),
            GuestTokenMode.RenewIfPresent => guestCartCookie.RenewIfPresent(context),
            _ => guestCartCookie.ReadTokenHash(context),
        };

        return hash is null ? CartOwner.None : CartOwner.ForGuest(hash);
    }
}
