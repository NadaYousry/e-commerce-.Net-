# Checkout and Payments Tasks

- [x] Add order totals, payment details and status history (migration `OrdersDeliveryPayments`).
- [x] Add `Orders.PaymentStatus`, `CheckoutId` and the one-Pending-attempt index (migration `PaymentConsistency`).
- [x] Implement the checkout summary per country.
- [x] Implement `PlaceOrderAsync` from the server cart with database prices, delivery fee and snapshots in one transaction.
- [x] Make checkout idempotent per `checkoutId` (check before and inside the transaction, plus unique index).
- [x] Confirm cash-on-delivery orders immediately with an atomic stock take and a confirmation email.
- [x] Implement the three-step card payment (start attempt, gateway outside a transaction, complete attempt).
- [x] Take stock only after a successful charge; refund when stock sold out or the order was cancelled meanwhile.
- [x] Recover attempts left Pending by a crash after 10 minutes.
- [x] Add the retry endpoint `POST /api/orders/{id}/payments`.
- [x] Validate cards with the shared `CardNumberPattern` (backend attribute, `CardValidator`, frontend `CARD_NUMBER_PATTERN`) plus Luhn and expiry; store only the last 4 digits.
- [x] Add `IPaymentGateway` with `MockPaymentGateway`, enabled only by `Payments:MockGatewayEnabled`.
- [x] Build the checkout page, card fields, payment result page and retry form.
- [ ] Show all five mock test cards in `cardPayment.js` (expired and processing-error cards are missing).

## Validation
- `CheckoutServiceTests` — COD confirmation and stock, free delivery above threshold, out-of-stock refusal, blank address line stored as null, card success stores only last 4, decline keeps the order Pending, retry after decline, paying a paid order, second successful payment rejected by the database, retry when stock sold out, card-number pattern accept/reject, invalid card rejected before saving, another customer's order.
- `PaymentTests` — success and failure persistence, same `checkoutId` returns the same order, parallel attempt refused, crashed attempt times out, gateway error recorded as failure, sold out during charge refunds, one Pending attempt per order.
- `PaymentApiTests` (in `PaymentTests.cs`) — card number failing the pattern returns 400 with no order; statuses sent by the browser are ignored and a repeated `checkoutId` returns the same order.
- `EmailTests` — confirmation emails only for confirmed orders.
