# Admin Users and Dashboard Plan

## Approach
Thin controllers (`AdminUsersController`, `AdminStatsController`) protected by role attributes; all rules in `UserManagementService` and `AdminDashboardService`. Identity's `UserManager` and `RoleManager` do the account writes; read queries go straight through the DbContext as projections. The frontend hides sections a role can't use, but the API is the real gate.

## Backend
| File | Responsibility |
|---|---|
| `Features/Admin/AdminUsersController.cs` | Users list/get/create/update, role, status, invitation resend (spec 013), roles list. `[Authorize(Roles = Admin)]`. |
| `Features/Admin/UserManagementService.cs` | Staff-only roles, self-protection, last-active-admin rule, stamp rotation, one-query user projection. |
| `Features/Admin/AdminDashboard.cs` | `AdminDashboardService` (admin and catalog stats, low stock) and `AdminStatsController`. |
| `Domain/AppRoles.cs` | `Admin`, `Editor`, `Customer`, `CatalogManagers`, `OrderManagers`, `Staff`, `IsStaff()`. |
| `Features/Auth/IdentityErrorMapper.cs` | Identity errors to form fields. |
| `Features/Orders/OrderService.cs` | `ListForAdminAsync(…, limit: 5)` for recent orders. |

## Data Model
- `AspNetUsers.IsActive` (existing users kept active) and `AspNetUsers.CreatedAtUtc`, added by `UserManagement`.
- `AspNetUserRoles` holds exactly one row per user in practice; role changes replace it inside a transaction.
- `AspNetUsers.SecurityStamp` rotated on role and active-flag changes (the email can't be changed after creation).
- Dashboard numbers read `Products`, `Categories`, `ProductImages`, `Orders` (`PaymentStatus`, `OrderStatus`, `Total`) and `AspNetUserRoles`; nothing is stored.

## API Contract
| Method | Endpoint | Access | Purpose |
|---|---|---|---|
| GET | `/api/admin/users?search=&role=` | Admin | List users with roles, status and order counts. |
| GET | `/api/admin/users/{id}` | Admin | One user. |
| POST | `/api/admin/users` | Admin | Create an Admin or Editor (201); queues the invitation. |
| PUT | `/api/admin/users/{id}` | Admin | Update the display name (the email can't be changed). |
| PUT | `/api/admin/users/{id}/role` | Admin | Switch between Admin and Editor. |
| PUT | `/api/admin/users/{id}/status` | Admin | Activate or deactivate. |
| POST | `/api/admin/users/{id}/invitation` | Admin | Resend the invitation (spec 013). |
| GET | `/api/admin/roles` | Admin | Roles with user counts and `isAssignable`. |
| GET | `/api/admin/stats` | Admin | Revenue, orders, customers, catalog counts, low stock, recent orders. |
| GET | `/api/admin/stats/catalog` | Admin, Editor | Catalog health plus order count, orders by status and recent orders; no revenue or customers (spec 014). |

## Frontend
- `components/AdminLayout.jsx`:
  - Sidebar sections, each with its allowed roles: Users is Admin-only; Orders is open to all staff (spec 014).
  - Wraps each page in `RequireStaff` with that section's roles.
- `pages/AdminOverviewPage.jsx`:
  - `Overview` (admin): calls `GET /api/admin/stats`, showing stat tiles, orders-by-status bars, the low-stock card and recent orders.
  - `EditorOverview`: calls `GET /api/admin/stats/catalog`, showing the Orders tile, recent orders, orders by status, the catalog checklist and low stock. The order cards (`OrdersTile`, `RecentOrdersCard`, `OrdersByStatusCard`) are shared with the admin overview.
  - Low-stock badges are red at 0 and amber otherwise.
- `pages/AdminUsersPage.jsx`:
  - Debounced search and a role filter (`GET /api/admin/users`, `GET /api/admin/roles`).
  - Actions: edit the display name (`PUT`, sends only `displayName`; the email field is shown disabled), change role, resend invitation, activate/deactivate.
- `pages/AdminUserFormPage.jsx`: create staff (`POST /api/admin/users`), offering only roles with `isAssignable`.
- `roles.js`: `STAFF_ROLES`, `ROLE_ACCESS` and `ROLE_HINTS` texts.

## Background Work
None. Invitation emails go through the outbox worker (spec 013 and spec 012).

## Risks and Trade-offs
- The low-stock level (3) is a constant in `AdminDashboard.cs`, repeated in frontend files; the product details page uses 5.
- Dashboard numbers are not live; the page shows new values only when it is loaded again.
- Revenue is summed in memory; fine for this store's size, not for millions of orders.
- No audit trail of who changed a role or deactivated an account.
