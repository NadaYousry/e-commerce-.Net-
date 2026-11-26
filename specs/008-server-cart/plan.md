# Server Cart Plan

## Approach
The controller only works out who is asking (`CartOwnerResolver`) and passes a `CartOwner` to `CartService`, which holds every rule and never touches HTTP. Pricing is delegated to the same `OrderPricingService` checkout uses.

## Backend
| File | Responsibility |
|---|---|
| `Features/Carts/CartController.cs` | `GET`, add, set quantity, remove, clear; picks the cookie mode per action. |
| `Features/Carts/CartIdentity.cs` | `CartOwner`, `CartOptions`, `GuestCartCookie` (issue, renew, hash), `GuestTokenMode`, `CartOwnerResolver`. |
| `Features/Carts/CartService.cs` | Cart rules, stock caps, notices, merge on sign-in, move on sign-out, checkout lines, clear, abandoned-cart delete. |
| `Features/Carts/GuestCartCleanupTask.cs` | Maintenance task that deletes guest carts older than the lifetime. |
| `Features/Checkout/OrderPricingService.cs` | Prices lines from the database and flags `Unavailable`, `OutOfStock`, `InsufficientStock`. |
| `Features/Auth/AuthController.cs`, `AuthService.cs` | Pass the guest token hash to register/login (merge) and logout (move). |
| `Domain/Cart.cs` | `Cart`, `CartItem`, `CartRules`. |
| `Infrastructure/Persistence/Configurations/CartConfiguration.cs` | Check constraint, indexes, cascades, `UpdatedAtUtc` stored as a number. |
| `Extensions/ServiceCollectionExtensions.cs` | CORS policy with explicit origins and `AllowCredentials()`. |

## Data Model
- `Carts` — `Id`, `UserId` (nullable FK to users, cascade), `GuestTokenHash` (nullable, max 64), `CreatedAtUtc`, `UpdatedAtUtc` (stored as a 64-bit number, indexed for the cleanup query).
- `CK_Carts_ExactlyOneOwner` — `("UserId" IS NULL) <> ("GuestTokenHash" IS NULL)`.
- `IX_Carts_UserId` unique where `UserId IS NOT NULL`; `IX_Carts_GuestTokenHash` unique where `GuestTokenHash IS NOT NULL`.
- `CartItems` — `Id`, `CartId` (cascade), `ProductId` (cascade: deleting a never-ordered product removes it from carts), `Quantity`, `AddedAtUtc`; unique `(CartId, ProductId)`.

## API Contract
| Method | Endpoint | Access | Purpose |
|---|---|---|---|
| GET | `/api/cart` | Guest (cookie) or Customer | The priced cart; never sets a cookie. |
| POST | `/api/cart/items` | Guest or Customer | `{ productId, quantity }`; creates the cookie if needed. |
| PUT | `/api/cart/items/{productId}` | Guest or Customer | `{ quantity }` (0 removes). |
| DELETE | `/api/cart/items/{productId}` | Guest or Customer | Remove one product. |
| DELETE | `/api/cart` | Guest or Customer | Empty the cart. |

Admins and Editors get 403 on all of these. Merge and move happen inside `POST /api/auth/login`, `/register` and `/logout`.

## Frontend
- `store.jsx` — holds the last cart the API returned; reloads it when the token changes (start, sign-in, sign-out); `addToCart`, `setQuantity`, `removeFromCart` call the API and replace the cart with the response; staff see an empty cart; `importLegacyCartOnce` uploads an old `localStorage` cart once.
- `api.js` — every request uses `credentials: 'include'`, so the cookie reaches the API on another port.
- `pages/CartPage.jsx`, `components/ProductCard.jsx`, `pages/ProductDetailsPage.jsx` — cart screen and "Add to cart".
- The store must be opened as `localhost`, not `127.0.0.1`, for the cookie to be sent.

## Background Work
`GuestCartCleanupTask` runs inside `MaintenanceWorker` every `Maintenance:IntervalMinutes` (60) and deletes guest carts with `UpdatedAtUtc` older than 30 days, items first, in one transaction.

## Risks and Trade-offs
- Shared browsers: sign-out moves the cart to the browser, so the next customer to sign in there receives it. Accepted.
- Out-of-stock lines are kept in the cart (flagged) so they come back when restocked; checkout refuses them until then.
- `SameSite=Lax` cookies need the API and store on the same site (`localhost`) in development.
