# Editor Order Management Specification

> **Status:** Implemented 2026-11-26. **Migrations:** none (no schema change).

## Goal
Let editors run day-to-day fulfilment alongside admins: see every order, move it along the delivery path and follow the order numbers on their overview. Tell customers when their order leaves for delivery, so they can be ready to receive it (and have the cash ready for cash on delivery). Revenue, customer counts and user management stay admin-only.

## User Stories
1. As an editor, I can list all orders, filter them by status and search them, exactly like an admin.
2. As an editor, I can open an order and move it to the next allowed status, with the same rules as an admin.
3. As an editor, my overview shows the number of orders and how many are in progress, the five most recent orders and orders by status, next to the catalog health I already had.
4. As a customer, I receive an email when my order is out for delivery, with the delivery address and what I still have to pay.
5. As a customer, I still receive the order confirmation email when my order is confirmed (unchanged, spec 009 and 012).

## Acceptance Criteria
- `GET /api/admin/orders`, `GET /api/admin/orders/{id}` and `PUT /api/admin/orders/{id}/status` allow **Admin and Editor** (`AppRoles.OrderManagers`). Customers get 403, anonymous calls 401.
- Editors use the same transitions as admins (`OrderStatusRules.NextStatusesForAdmin`, spec 007): they can't confirm a Pending order by hand, and any other invalid move returns 409.
- The status history records the editor as `ChangedByUserId`.
- `GET /api/admin/stats/catalog` (Admin, Editor) also returns `orderCount`, `ordersByStatus` and `recentOrders` (the five newest). It never returns `revenue` or `customerCount`; `GET /api/admin/stats` stays Admin-only.
- Moving an order to `OutForDelivery` (only possible from `Shipped`) queues an `OrderOutForDelivery` email in the same transaction as the status change:
  - Subject `Order #{id} is out for delivery`.
  - Order number, time it left, item count and total, delivery name and address with phone, and payment: "Pay on delivery" with "Please have {total} ready for the courier." for cash orders, "Payment successful" with "Paid by card ending in {last4}." for card orders.
  - A "Track your order" link to `/orders/{id}`.
  - Deduplication key `order-out-for-delivery:{orderId}`, so the email is queued at most once per order.
  - Built only when the order's saved status is `OutForDelivery`; a build failure is logged and skipped and never fails the status change (spec 012).
- No email for `Preparing`, `Shipped` or `Delivered`.
- Frontend:
  - The **Orders** sidebar section and order pages are open to all staff; **Users** stays Admin-only.
  - The editor overview shows the **Orders** tile ("N in progress" = Pending through OutForDelivery), **Recent orders**, **Orders by status**, the catalog checklist, low stock and a "Manage orders" quick action.
  - The sidebar label for editors is "Editor dashboard"; role texts (`roles.js`, the invitation email) say editors manage the catalog and orders.

## Decisions
- **Editors reuse the admin order screens and rules** — one set of transitions, one service method, no editor-specific copy of the order pages.
- **A separate `OrderManagers` role constant** — it has the same value as `CatalogManagers` today, but the two permissions can now change independently.
- **Order numbers on the editor overview, but no revenue or customer counts** — editors need to see the order workload, not the business figures. The extra fields are added to the existing `/stats/catalog` response instead of a new endpoint.
- **Email only for Out for delivery** — the moment the customer has to act (be home, have cash ready). Preparing and Shipped would add mail without asking anything of the customer; Delivered is something they already know.
- **Same outbox as every other email** — the email exists only if the status change committed (spec 012).

## Out of Scope
- Emails for Preparing, Shipped or Delivered.
- Courier tracking numbers or delivery time windows in the email.
- Finer-grained staff permissions (for example an orders-only role).
- Letting editors see revenue, customer counts or users.
