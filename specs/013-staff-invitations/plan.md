# Staff Invitations Plan

## Approach
Add a `MustChangePassword` flag to users. Admin-created staff get it set and receive an invitation email whose link carries an Identity password-reset token. Accepting the link resets the password; signing in with the temporary password returns a token without roles until the password is changed. Resending refreshes the security stamp so earlier links die.

## Backend
| File | Responsibility |
|---|---|
| `Domain/ApplicationUser.cs` | `MustChangePassword` property. |
| `Features/Auth/StaffInvitation.cs` | `LinkLifetime` (3 days). |
| `Features/Admin/UserManagementService.cs` | `CreateAsync` (staff role check, `MustChangePassword = true`, user + role + invitation in one transaction), `ResendInvitationAsync` (pending, active, staff only; new stamp, new email), `QueueInvitationAsync` (generates the reset token after any stamp change), `InvitationPending` in responses. |
| `Features/Admin/AdminUsersController.cs` | `POST /api/admin/users` and `POST /api/admin/users/{id}/invitation`, `[Authorize(Roles = AppRoles.Admin)]`. |
| `Features/Auth/AuthService.cs` | `LoginAsync` (token without roles while `MustChangePassword`), `AcceptInvitationAsync`, `ChangePasswordAsync`, `CompletePasswordChangeAsync`, `NewPasswordErrors`. |
| `Features/Auth/AuthController.cs` | `POST /api/auth/accept-invitation` (anonymous) and `POST /api/auth/change-password` (`[Authorize]` without roles). |
| `Features/Notifications/NotificationEmails.cs` | `QueueStaffInvitationAsync`: link, role description, inviter name; key `staff-invitation:{userId}:{ticks}`. |
| `Infrastructure/Email/Templates/StaffInvitationEmail.html` | The invitation email. |
| `Extensions/ServiceCollectionExtensions.cs` | `AddDefaultTokenProviders()` and `TokenLifespan = StaffInvitation.LinkLifetime`. |

## Data Model
- **AspNetUsers.MustChangePassword** (`INTEGER`, not null; migration `StaffInvitations` adds it as `false` for every existing user).
- **AspNetUsers.SecurityStamp** (Identity): changes on password reset, password change and resend, which invalidates earlier links and tokens.
- **EmailOutbox**: one `StaffInvitation` row per send (spec 012).
- No invitations table: the link's validity comes from the signed token and the stamp.

## API Contract
| Method | Endpoint | Access | Purpose |
|---|---|---|---|
| POST | `/api/admin/users` | Admin | Create an Admin or Editor with a temporary password and send the invitation. |
| POST | `/api/admin/users/{id}/invitation` | Admin | Resend the invitation to a pending, active staff user. |
| GET | `/api/admin/users`, `/api/admin/users/{id}` | Admin | Includes `invitationPending`. |
| POST | `/api/auth/accept-invitation` | Public | `{ userId, token, newPassword }` → full `AuthResponse`. |
| POST | `/api/auth/login` | Public | With a temporary password: token without roles, `mustChangePassword: true`. |
| POST | `/api/auth/change-password` | Signed in (any token) | `{ currentPassword, newPassword }` → new full `AuthResponse`. |

## Frontend
- `src/pages/AdminUserFormPage.jsx`: "Temporary password" field with the shared password rules; role picker limited to staff roles (`roles.js`); success toast says an invitation is on its way.
- `src/pages/AdminUsersPage.jsx`: "Invitation pending" badge and a "Resend invite" button (with confirmation) for active pending users.
- `src/pages/SetPasswordPage.jsx`: reads `user` and `token` from the URL, calls `accept-invitation`, signs in and opens `/admin`.
- `src/App.jsx`: `/set-password` is always reachable; when the signed-in user has `mustChangePassword`, only `ChangePasswordPage` is shown.
- `src/pages/ChangePasswordPage.jsx`: calls `change-password`, signs in with the new token; also offers sign out.
- `src/components/NewPasswordFields.jsx`: new password + confirmation with the live password rules, shared by both pages.

## Background Work
None of its own. The invitation email is sent by `EmailOutboxWorker` (spec 012).

## Risks and Trade-offs
- The 3-day lifespan applies to every Identity data-protection token in the app, not just invitations (there is no other reset flow today).
- Changing a pending user's email through `PUT /api/admin/users/{id}` refreshes the security stamp, so the earlier link stops working, but no new invitation is sent automatically; the admin has to resend.
- The admin chooses and could share the temporary password; it is only safe because it must be changed before the account can do anything.
- The restricted token is still a valid sign-in for `change-password` and `logout` for up to 8 hours.
