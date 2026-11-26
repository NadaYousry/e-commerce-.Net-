# Staff Invitations Specification

> **Status:** Implemented — as-built spec written 2026-11-26 from the current code. **Migrations:** `20261124100846_StaffInvitations`.

## Goal
Let an admin add staff (Admin or Editor) without ever knowing the password the staff member will use. The admin sets a temporary password; the new user gets an email with a one-time link to choose their own password. If they sign in with the temporary password instead, they must change it before they can do anything else.

## User Stories
1. As an admin, I can create an Admin or Editor account with a name, email, role and temporary password, and the person is emailed an invitation.
2. As an invited staff member, I can open the link in the email, choose my password and land in the dashboard already signed in.
3. As an invited staff member, I can sign in with the temporary password, but I am shown only the "change your password" screen until I change it.
4. As an admin, I can see which staff members haven't set their password yet and resend their invitation; older links stop working.
5. As an existing user or a customer who registered, I am never asked to change my password.

## Acceptance Criteria
- `POST /api/admin/users` (Admin only) accepts display name, email, temporary password and role. The role must be `Admin` or `Editor`; customer accounts can't be created here. A duplicate email is rejected.
- The new user is saved with `MustChangePassword = true`. The user row, the role link and the invitation email are saved in one transaction; if creation fails, no invitation is queued.
- The invitation contains `{StorefrontUrl}/set-password?user={id}&token={token}`. The token is an ASP.NET Core Identity password-reset token valid for 3 days (`StaffInvitation.LinkLifetime`, applied through `DataProtectionTokenProviderOptions.TokenLifespan`).
- `POST /api/auth/accept-invitation` (anonymous) takes `userId`, `token` and `newPassword`. It sets the password, clears `MustChangePassword`, and returns a normal token with the user's roles.
- An unknown user, a user who already set a password, a tampered or expired token and a used link all return the same 400 message under `Token`. A deactivated user gets 403. Password-rule failures are returned under `NewPassword`.
- Setting the password issues a new security stamp, so the link and any token from the temporary password stop working.
- Signing in with the temporary password succeeds, but the returned token has no role claims and `mustChangePassword: true`. Every `[Authorize(Roles = …)]` endpoint refuses it; only `change-password` and `logout` accept it.
- `POST /api/auth/change-password` takes `currentPassword` and `newPassword`. The new password must differ from the current one; a wrong current password is reported under `CurrentPassword`. On success it clears `MustChangePassword` and returns a new token with roles; the old token stops working.
- `POST /api/admin/users/{id}/invitation` (Admin only) resends the invitation only to an active staff user whose `MustChangePassword` is still true. It issues a new security stamp first, so only the newest link works, and queues a new email.
- User list and detail responses include `invitationPending` (true while `MustChangePassword` is true).
- Existing users (migration default `false`) and self-registered customers are never asked to change their password.

## Decisions
- Temporary password plus a link — the admin can tell the person a password directly, and the link lets them skip it; either way the admin never knows the final password.
- Identity password-reset tokens for the link — signed, expiring, and tied to the security stamp, so a used link or an older link stops working without a separate tokens table.
- A token with no roles while the password is temporary — the API refuses everything except changing the password, without a special check in each controller.
- New security stamp on resend — only the latest email works, so a forwarded or old email is useless.
- Invitation queued through the outbox in the same transaction — there is never an invitation for an account that wasn't created (spec 012).
- Staff-only roles in admin creation — shoppers create their own accounts through registration, and shopper accounts never become back-office logins.

## Out of Scope
- Self-service "forgot password" for any user.
- Inviting customers.
- Choosing the link lifetime per invitation.
- Two-factor authentication.
