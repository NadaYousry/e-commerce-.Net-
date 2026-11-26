namespace ECommerce.Api.Domain;

/// <summary>
/// Role names. Roles live in Identity's AspNetRoles table and are linked to users through
/// AspNetUserRoles (many-to-many); they are never stored as text on the user row.
/// </summary>
public static class AppRoles
{
    /// <summary>Full dashboard access: catalog, orders, revenue and user management.</summary>
    public const string Admin = "Admin";

    /// <summary>Store staff: manages products, categories, product images and order statuses. No users or revenue.</summary>
    public const string Editor = "Editor";

    /// <summary>Storefront shoppers. Only created through public registration.</summary>
    public const string Customer = "Customer";

    /// <summary>For [Authorize(Roles = ...)] on catalog-management endpoints (comma = any of these roles).</summary>
    public const string CatalogManagers = Admin + "," + Editor;

    /// <summary>For [Authorize(Roles = ...)] on order-management endpoints (list, view, change status).</summary>
    public const string OrderManagers = Admin + "," + Editor;

    public static readonly IReadOnlyList<string> All = [Admin, Editor, Customer];

    /// <summary>Back-office roles an admin can create users with or switch staff between.</summary>
    public static readonly IReadOnlyList<string> Staff = [Admin, Editor];

    public static bool IsStaff(string? role) => role is not null && Staff.Contains(role);
}
