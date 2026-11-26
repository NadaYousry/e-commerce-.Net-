# Email Notifications Tasks

- [x] Add the `EmailOutboxMessage` entity, its configuration (unique `DeduplicationKey`, `(Status, NextAttemptAtUtc)` index) and the `EmailOutbox` migration.
- [x] Add `EmailOptions` (`Enabled`, sender, storefront URL, SMTP, outbox) with credentials kept out of `appsettings.json`.
- [x] Build `EmailTemplateRenderer`: embedded templates, encoded `{{Name}}` and raw `{{{Name}}}`, one-pass replacement, error on a missing value, shared layout and plain-text copy.
- [x] Write the templates: `_Layout`, `WelcomeEmail`, `OrderConfirmationEmail`, `OrderItemRow`, `OrderCancellationEmail`, `StaffInvitationEmail` (`OrderOutForDeliveryEmail` added by spec 014).
- [x] Implement `NotificationEmails`: one method per email type, required transaction, deduplication keys, build failures logged and skipped.
- [x] Queue the welcome email in the registration transaction.
- [x] Queue the order confirmation for cash orders at checkout and for card orders only after a successful payment.
- [x] Queue the cancellation email in the status-change transaction, with refund or "nothing charged" details.
- [x] Queue the out-for-delivery email in the status-change transaction (spec 014).
- [x] Queue staff invitations when staff are created and when an invitation is resent.
- [x] Implement `EmailOutboxProcessor`: due batch, attempt count, exponential backoff, `Failed` after 6 attempts, save after each message.
- [x] Run the processor from the `EmailOutboxWorker` hosted service on a timer, only when `Email:Enabled` is true.
- [x] Send through MailKit with `SmtpEmailSender` behind `IEmailSender`.
- [x] Add Mailpit for development (`tools/mailpit.ps1`, `docker-compose.yml`).
- [ ] Clean up old `Sent` and `Failed` outbox rows (the table only grows).
- [ ] Provide a way to see and re-send `Failed` emails without editing the database.

## Validation
`Backend/ECommerce.Api.Tests/EmailTests.cs`:
- `EmailTemplateTests`: placeholders are filled, the layout is applied and a text copy is built; values are HTML-encoded and never read as placeholders; a missing value is an error.
- `EmailNotificationTests` (HTTP): registration queues one welcome email; a failed registration queues nothing; a cash order queues a confirmation with the saved data; a failed card payment sends no confirmation and the successful retry sends exactly one; cancellation emails include refund details or say nothing was charged; an editor moving an order to out for delivery queues exactly one out-for-delivery email (spec 014).
- `EmailOutboxTests`: due emails are sent and marked `Sent`; a failed send is retried later and then given up.

`Backend/ECommerce.Api.Tests/StaffInvitationTests.cs` covers the invitation email (see spec 013).
