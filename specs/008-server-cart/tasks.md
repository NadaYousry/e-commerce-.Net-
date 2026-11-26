# Server Cart Tasks

- [x] Add `Carts` and `CartItems` with the one-owner check constraint and filtered unique indexes (migration `GuestCarts`).
- [x] Implement `GuestCartCookie`: random token, HttpOnly/Lax/Path=/api cookie, SHA-256 hash, renew on change.
- [x] Implement `CartOwnerResolver`: customer by token, guest by cookie, 403 for staff, 401 for a rejected token.
- [x] Implement add, set quantity, remove and clear with stock caps, line and product limits, and notices.
- [x] Price every cart response through `OrderPricingService`.
- [x] Merge the guest cart into the customer cart on login and registration (customers only).
- [x] Move the customer cart to the guest cookie on logout.
- [x] Run cart changes in a transaction (or the caller's), so concurrent adds can't create two carts.
- [x] Add `GuestCartCleanupTask` to the maintenance worker.
- [x] Allow the frontend origin to send credentials (CORS) and send `credentials: 'include'` from `api.js`.
- [x] Move the frontend cart to the server; import the old `localStorage` cart once.
- [x] Hide the cart for staff in the UI.
- [x] Accepted trade-off, not a task: signing out on a shared browser leaves the cart for the next customer who signs in there.

## Validation
- `CartTests` — guest cart with cookie, no cookie for empty view, malformed cookie ignored, stock caps, quantity changes, merge on sign-in (sum, caps, drops), sign-out keeps the cart without doubling, registration keeps the cart, admins have no cart, rejected token gets 401, empty cart can't check out.
- `CartStorageTests` (in `CartTests.cs`) — cleanup deletes only stale guest carts; the database requires exactly one owner.
- `CategoryAndCartTests` — `Quote_FlagsUnavailableLines_AndTotalsOnlyValidOnes` (the pricing every cart response uses).
- `AuthorizationTests` — editors get 403 on `/api/cart`.
