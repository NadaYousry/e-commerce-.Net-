# Email Notifications Plan

## Approach
Each business service calls `INotificationEmails` inside its own transaction, after saving its changes. `NotificationEmails` reads the saved data back, renders a template and inserts an `EmailOutbox` row in that transaction. A hosted worker later picks up due rows and sends them over SMTP, recording each attempt. Deciding, rendering and sending are three separate classes.

## Backend
| File | Responsibility |
|---|---|
| `Domain/EmailOutboxMessage.cs` | `EmailOutboxMessage` entity and `EmailStatus` (`Pending`, `Sent`, `Failed`). |
| `Features/Notifications/NotificationEmails.cs` | Which email for which event, its data, its deduplication key; requires an open transaction; skips and logs emails that fail to build. |
| `Infrastructure/Email/EmailTemplateRenderer.cs` | `EmailTemplateModel` (`Set` encoded, `SetHtml` raw), one-pass placeholder replacement, `_Layout` wrapping, plain-text copy, embedded template loading. |
| `Infrastructure/Email/EmailOutboxWorker.cs` | `EmailOutboxProcessor.SendDueAsync` (batch, attempts, backoff, `Failed` after max attempts, save per message) and `EmailOutboxWorker` (hosted service on a `PeriodicTimer`, new DI scope per round). |
| `Infrastructure/Email/SmtpEmailSender.cs` | `IEmailSender` and the MailKit implementation (connect, optional authenticate, send, disconnect). |
| `Infrastructure/Email/EmailOptions.cs` | `Email` settings: `Enabled`, sender, `StoreName`, `StorefrontUrl`, `Smtp`, `Outbox`. |
| `Infrastructure/Email/Templates/*.html` | `_Layout`, `WelcomeEmail`, `OrderConfirmationEmail`, `OrderItemRow`, `OrderCancellationEmail`, `OrderOutForDeliveryEmail` (spec 014), `StaffInvitationEmail`, embedded through `ECommerce.Api.csproj` as `EmailTemplates.{name}.html`. |
| `Infrastructure/Persistence/Configurations/OrderConfiguration.cs` | `EmailOutboxConfiguration` (table name, lengths, text status, number-stored `NextAttemptAtUtc`, indexes). |
| Callers | `Auth/AuthService.RegisterAsync` (welcome), `Checkout/CheckoutService` (confirmation for cash orders and after a successful card payment), `Orders/OrderService` (cancellation, out for delivery), `Admin/UserManagementService` (staff invitation). |
| `Extensions/ServiceCollectionExtensions.cs` | `AddInfrastructure` registers the options, renderer, sender, processor and worker; `AddFeatures` registers `NotificationEmails`. |

## Data Model
- **EmailOutbox** (migration `EmailOutbox`): `Id`, `Type` (≤ 50), `DeduplicationKey` (≤ 120, unique), `ToAddress` (≤ 256), `ToName` (≤ 160), `Subject` (≤ 200), `HtmlBody`, `TextBody`, `Status` (text, ≤ 16), `Attempts`, `NextAttemptAtUtc` (stored as a 64-bit number so `<= now` runs in SQL), `LastError` (≤ 1000), `CreatedAtUtc`, `SentAtUtc`.
- Index `(Status, NextAttemptAtUtc)` for the worker's query.
- No foreign keys: the table is a queue and a log. Rows are never deleted.

## API Contract
There is no email endpoint. Emails are side effects of other endpoints:

| Method | Endpoint | Access | Email queued |
|---|---|---|---|
| POST | `/api/auth/register` | Public | Welcome |
| POST | `/api/checkout` | Customer | Order confirmation (cash on delivery, or a card payment that succeeded) |
| POST | `/api/orders/{id}/payments` | Customer | Order confirmation when the retried payment succeeds |
| POST | `/api/orders/{id}/cancel` | Customer | Order cancellation |
| PUT | `/api/admin/orders/{id}/status` | Admin, Editor | Order cancellation when the new status is `Cancelled`; out for delivery when it is `OutForDelivery` (spec 014) |
| POST | `/api/admin/users`, `/api/admin/users/{id}/invitation` | Admin | Staff invitation |

## Frontend
No frontend code sends email. Links inside emails open storefront pages built from `Email:StorefrontUrl`: `/orders/{id}` (order emails), `/set-password?user=…&token=…` and `/login` (invitation).

## Background Work
`EmailOutboxWorker` is a `BackgroundService`. It returns at start-up with a log message if `Email:Enabled` is false. Otherwise it runs `EmailOutboxProcessor.SendDueAsync` immediately and then on every tick of a `PeriodicTimer` (`PollIntervalSeconds`, at least 1). Each round uses a new DI scope (fresh `DbContext`); an exception in a round is logged and the next tick tries again. Tests turn sending off with `Email:Enabled = false`.

Development settings: `appsettings.json` has `Email:Enabled = false` and SMTP `localhost:1025` with security `None` (Mailpit). `appsettings.Development.json` turns sending on. Mailpit is started with `tools/mailpit.ps1` or `docker compose up -d mailpit`; the inbox is at `http://localhost:8025`.

## Risks and Trade-offs
- **User-secrets override the SMTP settings.** In Development, `Email:Smtp:*` and `Email:FromAddress` from user-secrets replace `appsettings.json`. If they point at a real provider (for example a Gmail account), development emails, including test registrations, are sent for real and never reach Mailpit.
- The worker has no row locking. Running two API instances against the same database could send a message twice.
- `Sent` and `Failed` rows are kept forever, and their full HTML bodies make the table grow.
- A `Failed` email can only be retried by changing its row in the database.
- One SMTP connection per message is simple but slow for large batches.
- Emails show data as it was when queued; a later change (for example a corrected address) isn't reflected.
