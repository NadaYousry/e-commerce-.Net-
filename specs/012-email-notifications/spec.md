# Email Notifications Specification

> **Status:** Implemented — as-built spec written 2026-11-26 from the current code. **Migrations:** `20261122162542_EmailOutbox`. **Revised 2026-11-26 by spec 014:** adds the out-for-delivery email.

## Goal
Send customers and staff an email when something important happens to their account or order. An email must exist only if the change it reports was committed, must never be sent twice for the same event, and a slow or broken mail server must never fail a registration, an order or a cancellation. Emails are queued in the database inside the business transaction and sent later by a background worker (a transactional outbox).

## User Stories
1. As a new customer, I receive a welcome email after I register.
2. As a customer, I receive an order confirmation with items, totals, delivery address and payment details when my order is confirmed: right away for cash on delivery, and only after a successful payment for cards.
3. As a customer, I receive a cancellation email that says whether I was refunded or charged nothing.
4. As a customer, I receive an email when my order is out for delivery, with the delivery address and what I still have to pay (spec 014).
5. As a new staff member, I receive an invitation email with a link to set my password (see spec 013).
6. As a developer, I can read every email locally in Mailpit without anything reaching a real inbox.
7. As the store owner, I don't lose emails when the mail server is down; they are retried.

## Acceptance Criteria
- `NotificationEmails` queues five email types: `Welcome`, `OrderConfirmation`, `OrderOutForDelivery` (spec 014), `OrderCancellation`, `StaffInvitation`.
- Queuing outside a database transaction throws `InvalidOperationException`; every caller queues inside the transaction of the change it reports (registration, cash checkout, successful card payment, order cancellation, order out for delivery, staff creation and resend).
- Each email has a `DeduplicationKey`: `welcome:{userId}`, `order-confirmation:{orderId}`, `order-cancellation:{orderId}`, `order-out-for-delivery:{orderId}`, `staff-invitation:{userId}:{ticks}`. If the key is already queued, nothing new is added; the database also enforces the key as unique.
- A confirmation is built only for an order whose status is `Confirmed`, a cancellation only for one that is `Cancelled`, and an out-for-delivery email only for one that is `OutForDelivery`. Otherwise the build fails.
- If building an email fails (template bug, wrong order status), the error is logged, the email is skipped, and the business operation still succeeds.
- Email content is read back from the saved data (order, items, payments, history, user) at queue time and stored as rendered HTML and plain text.
- Templates are HTML files embedded in the API assembly. `{{Name}}` inserts an HTML-encoded value; `{{{Name}}}` inserts HTML the server built. Placeholders are replaced in one pass, so inserted text is never read as a placeholder. A placeholder without a value throws instead of sending `{{Name}}`.
- Every email is wrapped in `_Layout.html` (store name, storefront link, year, preheader) and gets a plain-text copy.
- When `Email:Enabled` is true, `EmailOutboxWorker` checks the outbox every `Email:Outbox:PollIntervalSeconds` (10) and sends up to `BatchSize` (20) `Pending` messages whose `NextAttemptAtUtc` has passed, oldest first.
- A sent message becomes `Sent` with `SentAtUtc`. A failed send stores `LastError` (up to 1000 characters) and is retried after 1, 2, 4, 8 and 16 minutes; after `MaxAttempts` (6) attempts it becomes `Failed`.
- The outbox row is saved after each message, so a crash re-sends at most the message in progress.
- When `Email:Enabled` is false, emails are still queued and wait until sending is turned on.
- `SmtpEmailSender` sends through MailKit to `Email:Smtp:Host`/`Port` with `Security`, and authenticates only when `UserName` is set. Credentials are read from user-secrets or environment variables, never from `appsettings.json`.

## Decisions
- Transactional outbox — the email row commits or rolls back with the change, so there is no email about a rolled-back order, and SMTP problems can't fail the request.
- Background sending with retries and backoff — the customer never waits for SMTP, and a mail server outage only delays emails.
- Deduplication key per event — retried requests (double clicks, network retries) can't queue a second email. Invitations include a timestamp because each resend is a new event.
- Render at queue time — the email shows the data as it was when the event happened.
- Templates as embedded resources — they always ship with the code that fills them, and a missing value fails tests instead of reaching a customer.
- Separate classes for deciding (`NotificationEmails`), rendering (`EmailTemplateRenderer`) and sending (`IEmailSender`) — the provider can change without touching features.
- MailKit as the SMTP client — the maintained, recommended .NET SMTP library.
- Mailpit in development — a local SMTP server with a web inbox, so real emails can be tested safely.

## Out of Scope
- Marketing or bulk email, unsubscribe handling.
- Email for order status changes other than confirmation, out for delivery (spec 014) and cancellation (for example preparing, shipped or delivered).
- An admin screen for the outbox, and re-sending failed emails from the UI.
- Provider APIs (SendGrid, Amazon SES); only SMTP is implemented.
