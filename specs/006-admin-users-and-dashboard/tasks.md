# Admin Users and Dashboard Tasks

- [x] Add `IsActive` and `CreatedAtUtc` to users, keeping existing users active and giving role-less users the Customer role (`UserManagement` migration).
- [x] List and search users with roles, status and order counts in one query.
- [x] Create staff accounts (Admin or Editor only) in one transaction with the role link and the invitation.
- [x] Update a user's display name. The email is read-only after creation (edit dialog field disabled; the API has no email field).
- [x] Change roles between Admin and Editor with the rules: no self-change, customers stay customers, at least one active admin remains.
- [x] Activate and deactivate accounts, never yourself, never the last active admin.
- [x] Rotate the security stamp on role and status changes so old tokens are rejected.
- [x] Return roles with user counts and mark only staff roles as assignable.
- [x] Admin stats: revenue from succeeded payments, orders by status, customers, catalog counts, low stock (≤ 3, top 6), five recent orders.
- [x] Editor catalog stats: hidden products, out of stock, empty categories, products without images, low stock; order count, orders by status and recent orders (spec 014).
- [x] Protect users, roles and admin stats with Admin; catalog stats with Admin or Editor.
- [x] Frontend: role-aware sidebar and guards, admin and editor overviews, users list with actions, create-staff form.
- [ ] Make the low-stock level configurable and use it in the API and every frontend screen (3 in `AdminDashboard.cs`, `AdminProductsPage`, `ProductCard`; 5 in `ProductDetailsPage`).
- [ ] Record who changed a role or deactivated an account (audit trail); nothing is logged today.

## Validation
- `UserManagementServiceTests` — create with trimming and role link, unknown role and duplicate email, Editor accepted, Customer rejected, assignable roles, list filters, role change invalidating tokens, customers and staff kept apart, no self role change, last-active-admin rule, deactivation rotating the stamp, details update (name trimmed, email unchanged), 404 for missing users.
- `AuthorizationTests` — editors limited to the catalog, orders and catalog stats (no revenue, customers or users), admins creating staff but not customers, no self role change over HTTP, unknown role validation, customers blocked from admin APIs.
