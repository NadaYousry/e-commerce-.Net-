# Authentication and Roles Plan

## Approach
Use ASP.NET Core Identity (`AddIdentityCore`, no cookie sign-in) for users, roles, password hashing, lockout and security stamps, and issue our own JWTs. Validation is the standard JWT bearer handler plus one extra check (`OnTokenValidated`) against the user row. The controller only reads HTTP; `AuthService` holds every rule and throws typed exceptions that `ApiExceptionHandler` turns into ProblemDetails.

## Backend
| File | Responsibility |
|---|---|
| `Features/Auth/AuthController.cs` | `register`, `login`, `logout` (plus invitation endpoints from spec 013). Passes the guest cart hash from the cookie. |
| `Features/Auth/AuthService.cs` | Register (Customer only, one transaction with the welcome email), login with lockout, logout (cart move), building `AuthResponse`. |
| `Features/Auth/JwtTokenService.cs` | Builds the claims (including `security_stamp`) and signs the token with HMAC-SHA256. |
| `Features/Auth/JwtSettings.cs` | Key, issuer, audience, expiry; `GetSigningKey()` refuses keys under 32 bytes. |
| `Features/Auth/IdentityErrorMapper.cs` | Maps Identity error codes to `Password` / `Email` form fields. |
| `Extensions/ServiceCollectionExtensions.cs` | `AddIdentityAndJwt`: password rules, lockout (5 / 5 min), JWT validation parameters, `OnTokenValidated`. |
| `Domain/AppRoles.cs` | Role names, `CatalogManagers`, `OrderManagers` (spec 014), `Staff`, `IsStaff()`. |
| `Domain/ApplicationUser.cs` | `IdentityUser<Guid>` + `DisplayName`, `IsActive`, `MustChangePassword`, `CreatedAtUtc`. |
| `Common/ClaimsPrincipalExtensions.cs` | `GetUserId()` from the validated token. |
| `Infrastructure/Persistence/Seeding/RoleSeeder.cs` | Creates missing roles at every start-up. |
| `Infrastructure/Persistence/Seeding/DevelopmentAdminSeeder.cs` | Development-only admin account from `SeedAdmin` settings. |

## Data Model
- Identity tables in the same SQLite database: `AspNetUsers`, `AspNetRoles`, `AspNetUserRoles` (many-to-many), plus Identity's claims, logins and tokens tables.
- `AspNetUsers.DisplayName` (required, max 120); unique index `EmailIndex` on `NormalizedEmail`.
- `AspNetUsers.SecurityStamp` changes on role, email, active-flag and password changes; the token carries a copy.
- `AspNetUsers.AccessFailedCount` / `LockoutEnd` drive the lockout.
- Users → Orders is `Restrict` (users with orders are never deleted).

## API Contract
| Method | Endpoint | Access | Purpose |
|---|---|---|---|
| POST | `/api/auth/register` | Public | Create a Customer, merge the guest cart, return a token (201). |
| POST | `/api/auth/login` | Public | Check password and lockout, merge the guest cart for customers, return a token. |
| POST | `/api/auth/logout` | Signed in | Move the customer's cart to the guest cookie (204). |

`AuthResponse`: `token`, `email`, `displayName`, `roles`, `cartNotices?`, `mustChangePassword`.

## Frontend
- `src/store.jsx`: `readSession()` drops expired tokens; `signIn()` stores token and user; `logout()` calls the API, then clears the session; `endSession()` clears the session and opens `/login?expired=1&redirect=…`; a timer calls `endSession()` at the token's `exp`; `onUnauthorized(endSession)` handles 401s.
- `src/api.js`: adds `Authorization: Bearer <token>`; calls the registered 401 handler only for requests that sent a token.
- `src/pages/AuthPage.jsx`: login and register tabs, ProblemDetails field errors, safe `redirect` handling, staff sent to `/admin`.
- `src/components/RequireStaff.jsx` and `src/App.jsx`: UI guards; staff never see the storefront.
- `src/validation.js`: `PASSWORD_RULES` mirror the Identity password options.

## Background Work
None. The token check runs per request; the welcome email is sent by the outbox worker (spec 012).

## Risks and Trade-offs
- A token copied before sign-out keeps working until it expires (up to 8 hours), because sign-out doesn't change the security stamp.
- `localStorage` is readable by any script on the page; an XSS bug could steal the token. An HttpOnly cookie (or a backend-for-frontend) would avoid this.
- One extra database query per authenticated request for the stamp check.
- `JwtSettings.ExpiryHours` defaults to 1 in code but is 8 in `appsettings.json`; the configured value wins.
