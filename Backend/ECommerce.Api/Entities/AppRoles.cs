namespace ECommerce.Api.Entities;

/// <summary>
/// Role names. Roles live in Identity's AspNetRoles table and are linked to users through
/// AspNetUserRoles (many-to-many); they are never stored as text on the user row.
/// </summary>
public static class AppRoles
{
    public const string Admin = "Admin";
    public const string Customer = "Customer";

    public static readonly IReadOnlyList<string> All = [Admin, Customer];
}
