# Admin Users and Dashboard Specification

> **Status:** Implemented — as-built spec written 2026-11-26 from the current code. **Migrations:** `UserManagement` (`AspNetUsers.IsActive`, `AspNetUsers.CreatedAtUtc`, roles back-filled). **Revised 2026-11-26 by spec 014:** editors also manage orders and see order numbers on their overview. **Revised 2026-11-26:** a user's email can no longer be edited; only the display name can.

## Goal
Give admins one place to manage staff accounts and see how the store is doing, and give editors an overview of the catalog and of the orders they handle (spec 014). Every rule that protects access (staff-only roles, no self-demotion, at least one active admin) is enforced on the server, and every change that affects access signs the affected user out at once.

## User Stories
1. As an admin, I can list all users, search by name or email and filter by role, and see each user's role, status, join date and order count.
2. As an admin, I can create a staff account (Admin or Editor); the new person receives an invitation (spec 013).
3. As an admin, I can edit a user's display name. The email is shown but can't be changed: it is fixed when the account is created (it is also the sign-in name).
4. As an admin, I can switch a staff member between Admin and Editor, and the change applies on their next request.
5. As an admin, I can deactivate and reactivate accounts; a deactivated user is signed out everywhere at once.
6. As an admin, I see revenue, orders by status, low stock, out-of-stock count, customers and the five most recent orders.
7. As an editor, I see catalog health (active, hidden and out-of-stock products, empty categories, products without images, low stock) and the orders: order count, orders by status and the five most recent orders. I never see revenue or customer counts.

## Acceptance Criteria
- `/api/admin/users…`, `/api/admin/roles` and `/api/admin/stats` require **Admin**. `/api/admin/stats/catalog` and the order endpoints (`/api/admin/orders…`, spec 014) allow **Admin and Editor**. Everyone else gets 403 (401 when signed out).
- User list:
  - `search` matches display name or email (case-insensitive, `%` and `_` literal); `role` filters by role name.
  - Sorted by display name, then email.
  - Each row has id, display name, email, main role, all roles, `IsActive`, `CreatedAtUtc`, order count and `InvitationPending`.
  - Users, role names and order counts come from one SQL query.
- Creating a user:
  - Only accepts **Admin** or **Editor**: an unknown role or `Customer` returns 400 on `Role`, and a duplicate email returns 400 on `Email`.
  - Display name 2–60, email pattern, password 8–100 with the Identity rules.
  - The user (with `MustChangePassword = true`), the role link and the invitation email are saved in one transaction. Returns 201.
- Updating details: `PUT /api/admin/users/{id}` accepts only `displayName` (2–60). The request has no email field; an `email` sent by an older client is ignored, so the email, user name and security stamp never change here. In the edit dialog the email field is disabled with the hint "The email can’t be changed."
- Changing a role:
  - The target must be a staff role.
  - An admin can't change their own role (409). Customer accounts can't be turned into staff (409).
  - Choosing the current role changes nothing.
  - Demoting an active admin requires another active admin (409 "This is the last active admin…").
  - The old role links are replaced in one transaction and the security stamp is rotated.
- Activating or deactivating:
  - Not allowed on yourself (409); setting the current state changes nothing.
  - Deactivating an admin requires another active admin.
  - Saving rotates the security stamp, so the user's tokens fail on the next request (spec 004).
- Roles list: every role with its user count; `IsAssignable` is true only for Admin and Editor.
- Admin stats:
  - Products total and active, active products with 0 stock, categories, customers (users linked to Customer), orders total and by status.
  - **Revenue** = sum of `Orders.Total` where `PaymentStatus = Succeeded`; refunds and unpaid orders are excluded.
  - Low stock and the 5 most recent orders.
- **Low stock** = active products with `StockQuantity <= 3`, lowest stock first, then name, at most **6**. It is calculated on every request.
- Catalog stats (editor): products, active, hidden, out of stock, categories, empty categories, products without images, low stock, orders total, orders by status and the 5 most recent orders. Never revenue or the customer count.
- Frontend:
  - Sidebar: Overview, Products, Categories and Orders for all staff; Users for admins only.
  - `RequireStaff` sends editors from admin-only sections (Users) back to `/admin`.
  - The overview shows the admin or the editor version based on the user's role.

## Decisions
- **Staff and customers are separate kinds of account** — a shopper's account, cart and orders never become a back-office login, and customers can only be created by public registration.
- **One role per user in the UI** — role changes replace the user's role links instead of adding to them.
- **Rotate the security stamp on role and status changes** — JWTs can't be recalled, so the stamp check (spec 004) is how a change takes effect immediately.
- **Email is fixed after creation** — it is also the Identity user name and the address invitations and order emails go to, so changing it silently would move the account. Admins edit only the display name.
- **Keep at least one active admin; no self-demotion or self-deactivation** — the store can never lock itself out of its dashboard.
- **Deactivate instead of delete** — users with orders must remain (`Users → Orders` is `Restrict`), and an account can be restored.
- **Revenue summed in memory** — SQLite can't `SUM` decimals stored as TEXT; the list of paid totals is small.
- **Numbers calculated on request, no stored counters** — always current, nothing to keep in sync.
- **Migration `UserManagement` hand-edited** — existing users stay active, `CreatedAtUtc` is back-filled from the first order or the migration time, Admin and Customer roles are created if missing, and users without a role become Customers.

## Out of Scope
- The invitation email, set-password link, resend and forced password change (spec 013).
- Deleting users, multiple roles per user in the UI, audit log of admin actions, live-updating dashboard, charts over time.
