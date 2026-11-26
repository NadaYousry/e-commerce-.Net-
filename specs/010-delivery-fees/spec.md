# Delivery Fees Specification

> **Status:** Implemented — as-built spec written 2026-11-26 from the current code. **Migrations:** `DeliveryCountries`. Replaces "no shipping fee is calculated" in `001-project-foundation`.

## Goal
Charge a delivery fee per country, free above a per-country order value, and show it at checkout once the customer picks a country. The fee and country are copied onto the order so later fee changes never alter existing orders.

## User Stories
1. As a customer, I can pick my delivery country from the countries the store delivers to.
2. As a customer, I see the delivery fee, the estimated delivery time and the new total as soon as I pick a country, and how much more I need to spend for free delivery.
3. As a customer, I can't place an order to a country the store doesn't deliver to.
4. As a customer, my order keeps the fee and country it was placed with, even if fees change later.

## Acceptance Criteria
- Countries and fees are rows in `DeliveryCountries`, not configuration.
- Seed data (migration `DeliveryCountries` and `DeliveryCountry.Seed`):

  | Code | Country | Fee (EGP) | Free from (EGP) | Estimate |
  |---|---|---|---|---|
  | EG | Egypt | 75 | 3,000 | 2–5 business days |
  | SA | Saudi Arabia | 450 | 15,000 | 5–8 business days |
  | AE | United Arab Emirates | 450 | 15,000 | 5–8 business days |
  | KW | Kuwait | 500 | — | 6–9 business days |
  | QA | Qatar | 500 | — | 6–9 business days |
  | JO | Jordan | 350 | — | 4–7 business days |

- `GET /api/delivery/countries` is public and returns active countries only, ordered by `SortOrder` then name, with code, name and estimate but no fee.
- The fee is 0 when the merchandise total (after discounts) is at or above the country's `FreeDeliveryThreshold`; the quote also returns `AmountUntilFreeDelivery`.
- An unknown or inactive country code is refused: 400 on `CountryCode` for the summary, 400 on `Address.CountryCode` at checkout, and no order is created.
- The cart response has no delivery fee; it appears only in the checkout summary and the order.
- The order stores `DeliveryFee`, `Country` (name) and `CountryCode`; there is no foreign key to `DeliveryCountries`.
- The migration sets `CountryCode = 'EG'` on existing orders whose free-text country is "Egypt" (case and spaces ignored).

## Decisions
- Fees as data — an admin or a script can change a fee without redeploying.
- Snapshot on the order, no foreign key — an old order keeps the fee it was charged; deleting or changing a country never touches order history.
- Fee hidden from the country list — the fee depends on the cart total, so it is only quoted for the actual cart.
- `IDeliveryFeeCalculator` interface — rules by city, weight or express delivery can be added as another implementation without changing checkout.

## Out of Scope
- Delivery by city or weight, express options, carrier integration and tracking numbers.
- A screen or API for staff to manage countries and fees.
