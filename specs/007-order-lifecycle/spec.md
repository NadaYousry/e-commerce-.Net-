# Order Lifecycle Specification

> **Status:** Implemented — as-built spec written 2026-11-26 from the current code. **Migrations:** `OrdersDeliveryPayments`. **Revised 2026-11-26 by spec 014:** editors manage orders like admins, and moving an order to OutForDelivery emails the customer.

## Goal
Move every order along one delivery path (Pending → Confirmed → Preparing → Shipped → OutForDelivery → Delivered) or to Cancelled, with the side effects of each move (stock, payments, history, email) applied together. Customers follow and cancel their own orders; admins and editors (spec 014) see every order and advance it.

## User Stories
1. As a customer, I can list my orders and open one to see its items, totals, payments and a delivery tracker.
2. As a customer, I can cancel my order while it is Pending or Confirmed, and get a cancellation email that says whether I was refunded.
3. As a customer, I cannot see or change another customer's order.
4. As an admin or editor, I can list all orders, filter them by status and search by order number, customer name, email or delivery name.
5. As an admin or editor, I can move an order to the next allowed status, and the page shows only the moves that are allowed.
6. As a customer, I get an email when my order is out for delivery (spec 014).
7. As staff or a customer, I can see when each status was reached.

## Acceptance Criteria
- `OrderStatus` values are `Pending`, `Confirmed`, `Preparing`, `Shipped`, `OutForDelivery`, `Delivered`, `Cancelled`, stored as text.
- Staff transitions (admins and editors, `OrderStatusRules.NextStatusesForAdmin`): Pending → Cancelled; Confirmed → Preparing or Cancelled; Preparing → Shipped or Cancelled; Shipped → OutForDelivery; OutForDelivery → Delivered; Delivered and Cancelled are final. Any other move returns 409.
- Staff cannot confirm a Pending order by hand; the 409 message says Pending orders are confirmed when the payment succeeds.
- A customer can cancel only while the order is Pending or Confirmed (`CustomerCanCancel`); otherwise 409 ("already shipped…").
- Every change runs in one transaction that starts with a conditional update (`WHERE Id = @id AND OrderStatus = @expected`). If nothing matches, the request returns 409 ("just updated by someone else").
- Cancelling returns stock only if the previous status held stock (`HoldsStock`: Confirmed through Delivered). A Pending order never held stock.
- Cancelling marks Succeeded payments `Refunded` and Pending payments `Cancelled`; the order's `PaymentStatus` becomes `Refunded` if it was paid, otherwise `Cancelled`.
- Moving to Delivered marks Pending cash-on-delivery payments `Succeeded` and sets the order's `PaymentStatus` to `Succeeded`.
- Each change adds an `OrderStatusHistory` row with `ChangedAtUtc` and `ChangedByUserId` (the admin, editor or customer).
- Cancelling queues the cancellation email inside the same transaction. Moving to OutForDelivery queues the out-for-delivery email the same way (spec 014).
- Customer queries filter by the user id from the token; another customer's order id returns 404.
- Order details expose `CanPay`, `CanCancel` (customers) and `NextStatuses` (staff).

## Decisions
- One status field for fulfilment and a separate `PaymentStatus` — an order can be Confirmed with payment still Pending (cash on delivery).
- Conditional update instead of read-then-write — two admins, or an admin and the customer, cannot both apply a change.
- 404 instead of 403 for other customers' orders — the API does not reveal that the order exists.
- Admins cannot confirm Pending orders — confirmation belongs to the payment flow, so an unpaid card order is never confirmed by mistake.
- Refunds are recorded, not executed — the mock gateway has no refund call; a real gateway call would go in `ChangeStatusAsync`.

## Out of Scope
- Partial cancellation or returns after delivery.
- Customer-facing tracking numbers or courier integration.
- Admin editing of order items, prices or address.
