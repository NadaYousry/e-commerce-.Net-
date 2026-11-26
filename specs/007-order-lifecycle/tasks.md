# Order Lifecycle Tasks

- [x] Extend `OrderStatus` to the full delivery path plus Cancelled, stored as text.
- [x] Add `OrderStatusRules` (admin transitions, customer cancel window, `HoldsStock`).
- [x] Add `OrderStatusHistory` with `ChangedByUserId`, written on every change and at checkout.
- [x] Add migration `OrdersDeliveryPayments` and back-fill existing orders.
- [x] Implement `ChangeStatusAsync` with a conditional status update in one transaction.
- [x] Return stock on cancellation only when the order held stock.
- [x] Refund succeeded payments and cancel pending ones on cancellation; settle cash on delivery when Delivered.
- [x] Keep `Orders.PaymentStatus` in step with the payment rows.
- [x] Queue the cancellation email in the same transaction.
- [x] Queue the out-for-delivery email in the same transaction, and let editors use the staff order endpoints (spec 014).
- [x] Scope customer queries by user id (404 for other customers' orders).
- [x] Add admin list with status filter and search, and details with `NextStatuses`.
- [x] Build customer orders list, details with tracker and cancel; admin orders list and status buttons.
- [ ] Paginate the admin orders list (it currently returns every matching order).

## Validation
- `OrderServiceTests` — delivery path and COD settlement, invalid transitions, no manual confirm of unpaid card orders, stock return and refund on cancel, Pending cancel adds no stock, customer cannot cancel shipped orders, customers see only their own orders, admin filter and search.
- `EmailTests` — cancellation and out-for-delivery email content.
- `AuthorizationTests` — role checks on the customer and staff order endpoints (editors allowed since spec 014).
