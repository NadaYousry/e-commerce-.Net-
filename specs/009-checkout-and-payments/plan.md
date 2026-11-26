# Checkout and Payments Plan

## Approach
`CheckoutService` owns order creation and card charging. Prices come from `OrderPricingService`, fees from `IDeliveryFeeCalculator`, stock changes from `IInventoryService`, emails from `INotificationEmails`, and the charge from `IPaymentGateway`. Each step that writes runs in a short transaction; the gateway call runs outside one.

## Backend
| File | Responsibility |
|---|---|
| `Features/Checkout/CheckoutController.cs` | `GET checkout/summary`, `POST checkout`, `POST orders/{id}/payments` (`[Authorize(Roles = Customer)]`). |
| `Features/Checkout/CheckoutService.cs` | `GetSummaryAsync`, `PlaceOrderAsync`, `PayAsync`, `ChargeAsync`, `StartAttemptAsync`, `CompleteAttemptAsync`, `RefundAsync`, `BuildOrder`. |
| `Features/Checkout/CardDetails.cs` | `CardDetailsRequest` (validation attributes) and `CardValidator` (pattern, Luhn, expiry; returns digits only). |
| `Features/Checkout/OrderPricingService.cs` | Quotes lines from the database and flags issues. |
| `Common/ValidationRules.cs` | `CardNumberPattern`, shared with the frontend. |
| `Infrastructure/Payments/PaymentGateway.cs` | `IPaymentGateway`, `MockPaymentGateway` (decline cards), `PaymentOptions`. |
| `Features/Catalog/InventoryService.cs` | `TryTakeAsync` (atomic), `IsAvailableAsync`. |
| `Domain/Payment.cs` | `PaymentMethod`, `PaymentStatus`, `Payment`. |

## Data Model
- `Orders` — `CheckoutId` (nullable GUID), `PaymentMethod`, `PaymentStatus` (text, default Pending), `Subtotal`, `DiscountTotal`, `DeliveryFee`, `Total`, `CurrencyCode`, address snapshot.
- `IX_Orders_UserId_CheckoutId` — unique on `(UserId, CheckoutId)` where `CheckoutId IS NOT NULL`.
- `OrderItems` — `ProductName`, `OriginalUnitPrice`, `UnitPrice`, `Quantity`, `LineTotal` snapshots; `Products → OrderItems` is `Restrict`.
- `Payments` — `PaymentMethod`, `PaymentStatus` (text), `Amount`, `CurrencyCode`, `CreatedAtUtc`, `ProcessedAtUtc`, `CardLast4` (max 4), `FailureReason`, `GatewayReference`; `Orders → Payments` is `Restrict`.
- `IX_Payments_OrderId_Pending` — unique on `OrderId` where `PaymentStatus = 'Pending'`.
- `IX_Payments_OrderId_Succeeded` — unique on `OrderId` where `PaymentStatus = 'Succeeded'`.
- Migration `OrdersDeliveryPayments` added totals, payment details and the Succeeded index; `PaymentConsistency` added `Orders.PaymentStatus` (filled from each order's latest attempt), `CheckoutId` and the Pending index.

## API Contract
| Method | Endpoint | Access | Purpose |
|---|---|---|---|
| GET | `/api/checkout/summary?country=EG` | Customer | Cart priced with that country's delivery fee. |
| POST | `/api/checkout` | Customer | Create the order from the server cart; card orders are charged in the same request. Returns 201 with the order. |
| POST | `/api/orders/{id}/payments` | Customer | `{ card }` — retry a card payment. |

Mock test cards: `4242 4242 4242 4242` succeeds; `4000 0000 0000 0002` declined; `…9995` insufficient funds; `…0069` expired; `…0119` processing error.

## Frontend
- `pages/CheckoutPage.jsx` — creates a `checkoutId` with `crypto.randomUUID()` when the page opens, loads `/api/delivery/countries`, calls the summary when the country changes, posts `/api/checkout`, then opens `/orders/{id}/payment`.
- `components/CardFields.jsx`, `cardPayment.js` — card inputs, formatting, test-card shortcuts, `toCardPayload`, mapping of `Card.*` errors to fields.
- `validation.js` — `validateCard`: `CARD_NUMBER_PATTERN`, Luhn, `MM/YY` expiry, CVC.
- `pages/PaymentResultPage.jsx` — success or failure screen from the saved order.
- `components/RetryPayment.jsx` — card form that posts `/api/orders/{id}/payments`.

## Background Work
None for payments. The confirmation email is queued in the transaction and sent later by the email outbox worker. A crashed Pending attempt is recovered lazily at the next attempt, not by a job.

## Risks and Trade-offs
- Refunds are only recorded; a real gateway needs a refund call and a status check for timed-out attempts (using the idempotency key).
- Raw card numbers reach the API because the gateway is a mock; a real integration must use provider tokens.
- The frontend test-card list (`cardPayment.js`) shows three of the five mock cards.
