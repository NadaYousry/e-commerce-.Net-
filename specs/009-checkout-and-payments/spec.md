# Checkout and Payments Specification

> **Status:** Implemented — as-built spec written 2026-11-26 from the current code. **Migrations:** `OrdersDeliveryPayments`, `PaymentConsistency`. Supersedes the "declined card cancels the order" and "one payment per order" rules in `001-project-foundation` and `002-database-design`.

## Goal
Turn the customer's server cart into an order priced entirely by the server, and take payment by cash on delivery or a mock card. A card payment can never charge twice, never holds a database transaction while the gateway works, and a declined card leaves the order unpaid so the customer can try again.

## User Stories
1. As a customer, I can choose a delivery country and see the fee and total before I order.
2. As a customer, I can place an order with cash on delivery and get it confirmed immediately.
3. As a customer, I can pay by card; if it is declined I see why, my order stays open and I can retry.
4. As a customer, a double click or network retry never creates a second order or a second charge.
5. As a customer, I am never charged for something that sold out while I was paying; the charge is refunded.
6. As a customer, I receive an order confirmation email only when the order is confirmed.

## Acceptance Criteria
- Checkout and payment endpoints require the Customer role; the user id always comes from the token.
- The checkout request carries address, payment method, optional card and a `checkoutId` (UUID). It has no items, prices, totals or statuses; such extra fields are ignored.
- Repeating a checkout with the same `checkoutId` returns the existing order (checked before and again inside the transaction; unique index `IX_Orders_UserId_CheckoutId`).
- Inside one transaction: read the cart lines from the database (empty cart → 400), quote them from the database (any line issue → 409), look up the delivery fee for the country (unsupported → 400), build the order with price and address snapshots, save it, clear the cart, and commit.
- Cash on delivery: stock is taken in that transaction with an atomic `UPDATE … WHERE StockQuantity >= qty`; the order becomes Confirmed with a Pending COD payment and the confirmation email is queued before the commit.
- Card: the order is saved as Pending, then charged in three steps, each its own short transaction:
  1. `StartAttemptAsync` — order must be a Pending, unpaid card order; Pending attempts older than `Payments:PendingAttemptTimeoutMinutes` (10) are marked Failed; a newer Pending attempt returns 409; stored totals are re-checked; stock availability is checked (shortage → attempt Failed, no charge); a Pending `Payment` with `CardLast4` is inserted. The unique index on Pending attempts turns a parallel attempt into 409.
  2. Gateway call outside any transaction, with the stored amount and idempotency key `payment-{id}`. A gateway exception is recorded as a failed payment, not a 500.
  3. `CompleteAttemptAsync` — declined: payment and order `PaymentStatus` Failed, order stays Pending, stock untouched. Succeeded: in one transaction take stock, mark payment and order Succeeded, order Confirmed, add history, queue the confirmation email. If an item sold out or the order was cancelled meanwhile: roll back stock and mark the payment Refunded.
- `POST /api/orders/{id}/payments` retries a card payment for the customer's own order (another customer's order → 404).
- Card details: number matches `ValidationRules.CardNumberPattern` (`^(?:\d[ -]?){11,18}\d$`) and passes Luhn; expiry is in the future; CVC is 3–4 digits; holder name 2–100 characters. Only the last 4 digits are stored.
- Card payments work only when `Payments:MockGatewayEnabled` is true (Development); otherwise the request is refused with a field error on `PaymentMethod`.
- At most one Pending and at most one Succeeded payment per order, enforced by filtered unique indexes.

## Decisions
- Server-side pricing only — the browser can't change what it pays.
- `checkoutId` idempotency key plus unique index — safe against double submits without locks held across requests.
- Three short transactions for card payments — SQLite has one writer; holding it during a slow gateway call would block every other write in the shop.
- Take stock only after a successful charge — a declined card never reserves stock.
- Declined orders stay Pending (not Cancelled) — the customer can retry from the order page.
- Same card-number pattern in backend (`ValidationRules.CardNumberPattern`, `[RegularExpression]` and `CardValidator`) and frontend (`CARD_NUMBER_PATTERN`) — a request sent around the frontend is still refused.
- `IPaymentGateway` interface — going live means one new class; real gateways honour the idempotency key.

## Out of Scope
- Real payment providers, 3-D Secure, saved cards, partial or manual refunds.
- Taxes, coupons and multi-currency.
- Sending raw card numbers in production (a real integration would send a provider token instead).
