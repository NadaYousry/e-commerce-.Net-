# Server Cart Specification

> **Status:** Implemented — as-built spec written 2026-11-26 from the current code. **Migrations:** `GuestCarts`. Replaces the browser-only (`localStorage`) cart described in `001-project-foundation`.

## Goal
Keep every cart in the database, for anonymous visitors and signed-in customers alike, so prices and stock are always checked by the server and the cart survives refreshes and sign-in. A guest is identified by an HttpOnly cookie, a customer by their token.

## User Stories
1. As a visitor, I can add products to a cart without an account, and the cart is still there after a refresh.
2. As a visitor, I can change quantities, remove a product and empty the cart.
3. As a visitor who then signs in or registers, I find my guest items in my account cart, with a notice if anything was capped or removed.
4. As a customer who signs out, I still see my cart on this browser.
5. As a shopper, I see prices, discounts and totals that come from the server, and notices when the server adjusts a quantity.
6. As an admin or editor, I have no cart.

## Acceptance Criteria
- The first "add" by a visitor sets `cart_guest`: 32 random bytes (43 characters, base64url), `HttpOnly`, `SameSite=Lax`, `Secure` on HTTPS, `Path=/api`, expiring after `Cart:GuestCartLifetimeDays` (30). Each change renews it.
- Viewing an empty cart sets no cookie and creates no cart. A malformed cookie is ignored.
- The database stores only the SHA-256 hash (hex) of the token in `Carts.GuestTokenHash`.
- `CartOwnerResolver` decides the owner: a signed-in Customer by user id; a signed-in non-customer gets 403 ("Only customer accounts have a shopping cart."); a request with a rejected `Authorization` header gets 401 instead of the guest cart.
- Adding the same product again adds to the quantity. Quantities are capped at the current stock and at `CartRules.MaxQuantityPerLine` (1000), with a notice. A cart holds at most `CartRules.MaxDistinctProducts` (100) products.
- Adding an inactive or missing product returns 404; adding an out-of-stock product returns 409.
- Setting quantity 0 removes the line. Removing a product that isn't in the cart succeeds.
- Every response is the whole cart priced by `OrderPricingService` from the database (lines, issues, subtotal, discount, total in EGP) plus notices. There is no delivery fee in the cart.
- Sign-in or registration of a Customer merges the guest cart into the account cart: quantities are added, capped at stock, inactive or missing products are dropped, out-of-stock lines are kept and flagged; the response carries the notices. Staff sign-ins do not merge.
- Sign-out moves (not copies) the account cart to the browser's guest cookie, so signing in again does not double quantities.
- A cart has exactly one owner, enforced by `CK_Carts_ExactlyOneOwner`; there is at most one cart per user and one per guest token.
- Guest carts not updated for 30 days are deleted by `GuestCartCleanupTask`.
- On first load, the frontend sends any cart left in `localStorage` by earlier versions to the server once, then deletes it.

## Decisions
- Server cart instead of `localStorage` — one source of truth for price and stock, and the cart follows the account.
- Hash the guest token — a database leak does not yield working cookies.
- The token only identifies a cart — it never signs anyone in or gives access to orders.
- `SameSite=Lax` + `Path=/api` + explicit CORS origins with credentials — other sites cannot send the cookie with their POSTs, and it is only sent to the API.
- Each change runs in a transaction — on SQLite this takes the write lock, so two quick clicks cannot create two carts.
- Move on sign-out — keeps the cart visible after signing out. Accepted trade-off: on a shared browser the next customer who signs in there receives those items (kept by the product owner's decision on 2026-11-25).

## Out of Scope
- Saved-for-later lists or wish lists.
- Carts for staff accounts.
- Sharing a cart between browsers for a guest (only signed-in customers share across devices).
