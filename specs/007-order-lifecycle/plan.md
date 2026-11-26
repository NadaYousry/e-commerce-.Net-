# Order Lifecycle Plan

## Approach
All status rules live in one domain class (`OrderStatusRules`). `OrderService.ChangeStatusAsync` is the only code that changes an order's status after checkout, and it applies every side effect of a move in a single transaction.

## Backend
| File | Responsibility |
|---|---|
| `Domain/Order.cs` | `OrderStatus` enum and the `Order` entity (status, payment status, totals, address snapshot). |
| `Domain/OrderStatusHistory.cs` | History entity and `OrderStatusRules`: `DeliveryPath`, admin transitions, `CustomerCanCancel`, `HoldsStock`. |
| `Features/Orders/OrderService.cs` | List/get for customers and admins, `CancelByCustomerAsync`, `UpdateStatusByAdminAsync`, `ChangeStatusAsync`. |
| `Features/Orders/OrdersController.cs` | Customer endpoints (`[Authorize(Roles = Customer)]`). |
| `Features/Orders/AdminOrdersController.cs` | Staff endpoints (`[Authorize(Roles = AppRoles.OrderManagers)]`: Admin and Editor, spec 014). |
| `Features/Catalog/InventoryService.cs` | `ReturnAsync` puts stock back on cancellation. |
| `Features/Notifications/NotificationEmails.cs` | `QueueOrderCancellationAsync`, `QueueOrderOutForDeliveryAsync` (spec 014). |

## Data Model
- `Orders.OrderStatus` — text, max 32, indexed (`IX_Orders_OrderStatus`) for the admin filter.
- `Orders.PaymentStatus` — kept in step with the payment rows inside `ChangeStatusAsync`.
- `OrderStatusHistory` — `Id`, `OrderId` (FK, cascade on order delete), `Status` (text), `ChangedAtUtc`, `ChangedByUserId` (nullable). Index on `OrderId`.
- `Payments` — status changed to `Refunded`, `Cancelled` or `Succeeded` by the transitions above; `Orders → Payments` is `Restrict`.
- Migration `OrdersDeliveryPayments` created `OrderStatusHistory`, added `Total`, `DiscountTotal`, `DeliveryFee`, `PaymentMethod`, `OriginalUnitPrice` and payment detail columns, and back-filled existing orders (Total = Subtotal, an initial history row).

## API Contract
| Method | Endpoint | Access | Purpose |
|---|---|---|---|
| GET | `/api/orders` | Customer | Own orders, newest first. |
| GET | `/api/orders/{id}` | Customer | Own order details; 404 for others. |
| POST | `/api/orders/{id}/cancel` | Customer | Cancel while Pending or Confirmed. |
| GET | `/api/admin/orders?status=&search=` | Admin, Editor | All orders, filter by status, search by `#id`, name, email or delivery name. |
| GET | `/api/admin/orders/{id}` | Admin, Editor | Details with customer and `NextStatuses`. |
| PUT | `/api/admin/orders/{id}/status` | Admin, Editor | `{ "status": "Shipped" }`; validated against `OrderStatusRules`. |

## Frontend
- `pages/OrdersPage.jsx` — `useApiQuery('/api/orders')`.
- `pages/OrderDetailsPage.jsx` — loads the order, shows the tracker, cancels with `POST /cancel`, links to the payment page when `canPay`.
- `components/OrderParts.jsx` and `orderStatus.js` — status labels, tones, tracker steps (`DELIVERY_PATH`), payment labels.
- `pages/AdminOrdersPage.jsx` — status filter and debounced search through `toQueryString`.
- `pages/AdminOrderDetailsPage.jsx` — one button per entry in `nextStatuses`, `PUT /status`.

## Background Work
None. The cancellation and out-for-delivery emails are queued in the transaction and sent later by the email outbox worker (see the email feature).

## Risks and Trade-offs
- Refunds are only recorded; going live needs a real gateway refund call and handling of refund failures.
- An admin can cancel a Preparing order but not a Shipped one; returns after shipping are not modelled.
- Status lists are not paginated; the admin list loads every matching order.
