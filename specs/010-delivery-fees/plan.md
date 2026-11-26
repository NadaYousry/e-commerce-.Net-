# Delivery Fees Plan

## Approach
One small table and one calculator behind an interface. Checkout asks the calculator for a quote using the merchandise total from `OrderPricingService`, and copies the result onto the order.

## Backend
| File | Responsibility |
|---|---|
| `Domain/DeliveryCountry.cs` | Entity and `Seed` data for the six countries. |
| `Features/Delivery/DeliveryFeeCalculator.cs` | `IDeliveryFeeCalculator`, `CountryDeliveryFeeCalculator`, `DeliveryQuote`, `DeliveryCountryResponse`. |
| `Features/Delivery/DeliveryController.cs` | `GET /api/delivery/countries` (public). |
| `Features/Checkout/CheckoutService.cs` | Uses the calculator in `GetSummaryAsync` and `PlaceOrderAsync`; `BuildOrder` copies fee, country name and code. |
| `Infrastructure/Persistence/Configurations/OrderConfiguration.cs` | `DeliveryCountryConfiguration` (key, lengths, precision, seed). |

## Data Model
- `DeliveryCountries` — `CountryCode` (PK, 2 chars), `Name` (max 100), `Fee` (decimal 18,2), `FreeDeliveryThreshold` (nullable decimal 18,2), `DeliveryEstimate` (max 60), `IsActive` (default true), `SortOrder`.
- `Orders.DeliveryFee` (decimal 18,2), `Orders.Country` (max 100), `Orders.CountryCode` (nullable, max 2) — snapshot, no foreign key.
- Migration `DeliveryCountries` creates and seeds the table, adds `Orders.CountryCode` and back-fills `EG` for existing Egyptian orders.

## API Contract
| Method | Endpoint | Access | Purpose |
|---|---|---|---|
| GET | `/api/delivery/countries` | Public | Active countries for the picker (code, name, estimate). |
| GET | `/api/checkout/summary?country=EG` | Customer | Cart priced with that country's fee (see `009-checkout-and-payments`). |

## Frontend
- `pages/CheckoutPage.jsx` — loads the country list, shows the estimate as a hint under the picker, calls the summary whenever the country changes, shows the fee ("Choose a country" until one is picked), and a "spend X more for free delivery" note when `amountUntilFreeDelivery > 0`.
- The cart page shows no delivery fee.

## Background Work
None.

## Risks and Trade-offs
- Fees can only be changed in the database; there is no admin screen or endpoint.
- The free-delivery threshold compares the total after discounts, so a discount can push an order below the threshold.
- Orders created before the migration with a country other than "Egypt" keep a null `CountryCode`.
