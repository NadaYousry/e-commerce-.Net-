# Authentication and Roles Tasks

- [x] Configure Identity Core with GUID keys, unique email, password rules and lockout (5 attempts, 5 minutes).
- [x] Validate the JWT signing key at start-up (at least 32 bytes) and configure issuer, audience, lifetime and 1-minute clock skew.
- [x] Issue HMAC-SHA256 tokens with user id, email, display name, roles and the security stamp.
- [x] Reject tokens of deleted or deactivated users and tokens whose security stamp is out of date (`OnTokenValidated`).
- [x] Implement registration that always creates a Customer, in one transaction with the role link and the welcome email.
- [x] Implement login with lockout, a single message for unknown email and wrong password, and the deactivated-account check after a correct password.
- [x] Merge the guest cart into the customer's cart on registration and sign-in; keep signing in if the merge fails.
- [x] Implement logout that moves the customer's cart to the browser's guest cookie.
- [x] Add Admin, Editor and Customer roles (`AppRoles`, `CatalogManagers`; `OrderManagers` added by spec 014) and seed them at every start-up.
- [x] Seed a Development admin account from configuration.
- [x] Protect every endpoint with `[Authorize(Roles = ...)]` and read the user id only from the token.
- [x] Frontend: store the session, sign out at token expiry, end the session on 401, and return to the original page after signing in again.
- [x] Frontend: keep staff in the dashboard and non-staff out of it (`RequireStaff`, `App.jsx`).
- [ ] Revoke the token on sign-out (for example by updating the security stamp), so a copied token stops working at once.
- [ ] Move the token out of `localStorage` (HttpOnly cookie or backend-for-frontend) to remove the XSS exposure.
- [ ] Add a customer "forgot password" flow; today only staff invitations use password-reset tokens.
- [ ] Align the `JwtSettings.ExpiryHours` code default (1) with the configured value (8).

## Validation
- `AuthServiceTests` — registration, login, identical error for wrong password and unknown email, lockout, deactivated account, weak password and duplicate email, short signing key.
- `AuthorizationTests` — 401 for anonymous calls, role boundaries for Customer / Editor / Admin, registration always creating a Customer, deactivation and role changes invalidating old tokens.
- `IdentityTestBase` — shared Identity setup for these tests.
