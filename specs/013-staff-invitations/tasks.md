# Staff Invitations Tasks

- [x] Add `ApplicationUser.MustChangePassword` and the `StaffInvitations` migration (false for existing users).
- [x] Register Identity's default token providers with a 3-day lifespan (`StaffInvitation.LinkLifetime`).
- [x] Create staff with a temporary password and `MustChangePassword = true`, limited to Admin and Editor roles.
- [x] Queue the invitation email (set-password link with a password-reset token) in the same transaction as the new account.
- [x] Write `StaffInvitationEmail.html`.
- [x] Implement `POST /api/auth/accept-invitation`: one message for every invalid link, 403 for deactivated users, password errors under `NewPassword`.
- [x] Issue a token without roles while `MustChangePassword` is true.
- [x] Implement `POST /api/auth/change-password`, returning a new full token and retiring the old one.
- [x] Implement `POST /api/admin/users/{id}/invitation` with a new security stamp, for active pending staff only.
- [x] Return `invitationPending` in admin user responses.
- [x] Build `SetPasswordPage`, `ChangePasswordPage` and `NewPasswordFields`, and force the change-password screen in `App.jsx`.
- [x] Add the "Invitation pending" badge and "Resend invite" action to `AdminUsersPage`, and the temporary password field to `AdminUserFormPage`.
- [ ] Send a new invitation automatically when an admin changes a pending user's email (today the old link stops working and the admin must resend).

## Validation
`Backend/ECommerce.Api.Tests/StaffInvitationTests.cs` (`StaffInvitationTests`, HTTP): creating staff queues an invitation with a set-password link; a failed creation queues nothing; the temporary password signs in but only changing the password is allowed; changing it unlocks the dashboard and retires the old token; the link sets the password, signs in and works only once; a tampered token and weak passwords are rejected; resending retires the old link; existing and self-registered users are never asked to change their password.

Related: `AuthorizationTests` and `UserManagementServiceTests` cover the admin-only access and staff-role rules.
