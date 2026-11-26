# Authentication and Roles Specification

> **Status:** Implemented — as-built spec written 2026-11-26 from the current code. **Migrations:** `InitialCreate` (ASP.NET Core Identity tables). `IsActive` and `CreatedAtUtc` come from `UserManagement` (spec 006); `MustChangePassword` comes from `StaffInvitations` (spec 013).

## Goal
Let customers register and sign in, let staff sign in to the dashboard, and protect every API endpoint by role. The API issues signed JWTs; ASP.NET Core Identity stores users, hashes passwords, counts failed attempts and keeps a security stamp so a token can be revoked before it expires.

## User Stories
1. As a visitor, I can register with a display name, email and password, and I am signed in as a Customer straight away.
2. As a customer or staff member, I can sign in with my email and password and land on the store (customers) or the dashboard (admins and editors).
3. As a visitor who filled a cart before signing in, I keep that cart: it is merged into my account cart when I sign in or register.
4. As a signed-in user, I can sign out; my cart stays visible in this browser.
5. As a user whose token has expired, I am signed out automatically and sent to the sign-in page, which brings me back to the page I was on.
6. As an admin, I know that when I change someone's role or deactivate them, their current token stops working on their next request.
7. As a developer, I get an admin account and the three roles created automatically in Development.

## Acceptance Criteria
- `POST /api/auth/register` always creates a **Customer**; the request has no role field. Display name is 2–60 characters, email matches `ValidationRules.EmailPattern` (max 256), password is 8–100 characters with an uppercase letter, a lowercase letter, a digit and a symbol. A duplicate email returns 400 on `Email`. Success returns **201** with an `AuthResponse`.
- Registration saves the user, the Customer role link and the welcome email (spec 012) in one transaction. The guest cart is merged after the commit; if the merge fails, sign-up still succeeds and the failure is logged.
- `POST /api/auth/login` returns the same **401** "Invalid email or password." for an unknown email and a wrong password.
- After **5** wrong passwords in a row the account is locked for **5 minutes** (403), even if the next password is right. A correct password resets the failure count.
- A deactivated account gets **403** only after the correct password, so the response doesn't reveal which emails exist.
- Only Customers have their guest cart merged at sign-in; staff sign-ins leave the guest cart with the browser.
- Tokens are signed with **HMAC-SHA256** using `JwtSettings:Key`. A key shorter than **32 bytes** makes the API throw at start-up instead of running.
- Issuer, audience, signature and lifetime are validated, with a clock skew of **1 minute**. Lifetime is `JwtSettings:ExpiryHours` (**8** in `appsettings.json`).
- Token claims: `sub`, `email`, name identifier, name (display name), `security_stamp` and one role claim per role.
- On every authenticated request `OnTokenValidated` loads the user. The request is rejected with **401** if the user no longer exists, is inactive, or the token's `security_stamp` differs from the stored one.
- `POST /api/auth/logout` requires a token, moves the customer's cart to the browser's guest cookie (creating or renewing the cookie) and returns **204**. The token itself is not revoked.
- Roles are `Admin`, `Editor` and `Customer` (`AppRoles`). `AppRoles.CatalogManagers` and `AppRoles.OrderManagers` are both `"Admin,Editor"` (`OrderManagers` added by spec 014). `RoleSeeder` creates any missing role at every start-up.
- In Development, `DevelopmentAdminSeeder` creates the `SeedAdmin` account from configuration (`admin@ecommerce.local`) if it doesn't exist and links it to Admin.
- Every protected endpoint declares its roles with `[Authorize(Roles = ...)]`. The acting user's id is read from the validated token (`ClaimsPrincipal.GetUserId()`), never from the request body.
- Frontend: the token and user are kept in `localStorage`. On start-up a stored token whose `exp` has passed is discarded. A timer signs the user out at `exp` and opens `/login?expired=1&redirect=<current page>`.
- Frontend: any 401 on a request that sent a token ends the session the same way.
- Frontend: `RequireStaff` keeps customers and guests out of `/admin`, and staff are redirected from the storefront to `/admin`. The sign-in page only follows a `redirect` that starts with a single `/`.

## Decisions
- **JWT bearer tokens, not cookie sessions** — the React app runs on another origin (port 5173) and the API stays stateless.
- **Security-stamp check on every request** — a signature alone would accept a token until it expires; one small query per request makes role changes, deactivation and password changes take effect at once.
- **Same message for unknown email and wrong password; deactivation revealed only after a correct password** — the API doesn't confirm which emails have accounts.
- **Lockout through Identity (5 attempts, 5 minutes)** — the same protection `SignInManager` gives, without using cookie sign-in.
- **Public registration can only create Customers** — no role field exists to over-post; staff accounts are created by admins (spec 006).
- **Passwords skip the global JSON trimming** (`RawStringConverter`) — they are compared exactly as typed.
- **Token in `localStorage`** (spec 001 planned `sessionStorage`) — the session survives reloads and new tabs; the XSS trade-off is accepted for this project and listed in tasks.
- **No refresh tokens** — after 8 hours the user signs in again; keeps the flow simple.

## Out of Scope
- Staff invitations, temporary passwords and forced password change (spec 013).
- Customer "forgot password" / password reset by email, email confirmation, two-factor authentication, external logins.
- Refresh tokens and server-side token revocation lists.
