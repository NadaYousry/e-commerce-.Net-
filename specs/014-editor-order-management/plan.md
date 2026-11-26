# Editor Order Management Plan

## Approach
Widen the role check on the existing admin order endpoints instead of adding new ones, so editors get exactly the admin behaviour. Add the order figures the editor needs to the existing catalog stats response. Queue the new email from `OrderService.ChangeStatusAsync`, the one place every status change goes through, next to the cancellation email.

## Backend
| File | Change |
|---|---|
| `Domain/AppRoles.cs` | `OrderManagers = "Admin,Editor"`; Editor description updated. |
| `Features/Orders/AdminOrdersController.cs` | `[Authorize(Roles = AppRoles.OrderManagers)]` instead of `Admin`. |
| `Features/Orders/OrderService.cs` | `UpdateStatusByAdminAsync(staffId, …)` (parameter renamed; the id goes to the history). `ChangeStatusAsync` queues `QueueOrderOutForDeliveryAsync` when the new status is `OutForDelivery`. |
| `Features/Notifications/NotificationEmails.cs` | `QueueOrderOutForDeliveryAsync` (key `order-out-for-delivery:{orderId}`). Shared helpers `PaymentSummary` and `AddressLines`, also used by the confirmation. Editor text in the staff invitation updated. |
| `Infrastructure/Email/Templates/OrderOutForDeliveryEmail.html` | The new email: order line, message, payment and delivery-address panel, "Track your order" button. |
| `Features/Admin/AdminDashboard.cs` | `CatalogStatsResponse` gains `OrderCount`, `OrdersByStatus`, `RecentOrders`. Shared `GetOrdersByStatusAsync` and `GetRecentOrdersAsync` used by both stats methods. |

## Data Model
No schema change. The email is a new `Type` value (`OrderOutForDelivery`) in `EmailOutbox`; the unique `DeduplicationKey` index already prevents duplicates.

## API Contract
| Method | Endpoint | Access | Change |
|---|---|---|---|
| GET | `/api/admin/orders?status=&search=` | Admin, **Editor** | Was Admin only. |
| GET | `/api/admin/orders/{id}` | Admin, **Editor** | Was Admin only. |
| PUT | `/api/admin/orders/{id}/status` | Admin, **Editor** | Was Admin only. Moving to `OutForDelivery` queues the email. |
| GET | `/api/admin/stats/catalog` | Admin, Editor | Adds `orderCount`, `ordersByStatus`, `recentOrders`. |

## Frontend
- `components/AdminLayout.jsx`: the Orders section uses `STAFF_ROLES`; the editor label is "Editor dashboard".
- `components/RequireStaff.jsx`: comment updated (only Users is admin-only).
- `pages/AdminOverviewPage.jsx`: `OrdersTile`, `RecentOrdersCard` and `OrdersByStatusCard` shared by the admin and editor overviews; `countInProgress` replaces the inline sum; the editor overview adds them and a "Manage orders" quick action. The separate "Out of stock" tile moves into the Active products hint (it is still in the checklist).
- `roles.js`: `ROLE_ACCESS` and `ROLE_HINTS` for Editor.
- `AdminOrdersPage.jsx` and `AdminOrderDetailsPage.jsx` are unchanged; they already render whatever `nextStatuses` the API returns.

## Background Work
None of its own. `EmailOutboxWorker` sends the new email like the others (spec 012).

## Risks and Trade-offs
- Editors now see customers' names, emails, phone numbers and addresses on orders. They need them to fulfil orders, but it widens who can read personal data.
- Editors can cancel Confirmed and Preparing orders, which refunds card payments (recorded only, spec 007).
- The out-for-delivery email shows the address as it was at checkout; there is no way to change an order's address.
- `CatalogManagers` and `OrderManagers` have the same value; a future split must update the frontend `SECTIONS` roles too.
