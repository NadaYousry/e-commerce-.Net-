# Editor Order Management Tasks

- [x] Add `AppRoles.OrderManagers` and protect `AdminOrdersController` with it.
- [x] Record the acting staff member (admin or editor) in the status history.
- [x] Write `OrderOutForDeliveryEmail.html`.
- [x] Add `QueueOrderOutForDeliveryAsync` with key `order-out-for-delivery:{orderId}`, built only for orders that are `OutForDelivery`.
- [x] Queue it from `ChangeStatusAsync` in the status-change transaction.
- [x] Share the payment and address blocks between the confirmation and out-for-delivery emails.
- [x] Add order count, orders by status and recent orders to `GET /api/admin/stats/catalog`, without revenue or customer counts.
- [x] Frontend: Orders section for all staff, shared order cards on both overviews, "Manage orders" quick action, editor role texts.
- [x] Update the Editor description in the staff invitation email.
- [x] Update the README, specs 001, 004, 006, 007 and 012, and the presentation.
- [ ] Mask or limit customer contact details for editors, if a stricter privacy rule is ever needed.

## Validation
- `AuthorizationTests.Editor_ManagesCatalogAndOrders_ButNotUsersOrRevenue` — editors get 200 on `/api/admin/orders` and the catalog stats, which contain `orderCount`, `ordersByStatus` and `recentOrders` but not `revenue` or `customerCount`; 403 on admin stats, users and roles; no cart or customer orders.
- `EmailNotificationTests.OutForDelivery_SetByAnEditor_QueuesOneEmailWithTheAmountToHaveReady` — an editor moves a cash order Preparing → Shipped (no email) → OutForDelivery → Delivered; exactly one `OrderOutForDelivery` email is queued, with the subject, the amount to have ready, the address and the order link.
- `dotnet test Backend/ECommerce.Api.Tests`: 174 passed. `npm run build` and `npm run lint` in `frontend/`: no errors.
