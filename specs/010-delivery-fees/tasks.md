# Delivery Fees Tasks

- [x] Add the `DeliveryCountries` table and seed six countries (migration `DeliveryCountries`).
- [x] Add `Orders.CountryCode` and back-fill `EG` for existing Egyptian orders.
- [x] Implement `IDeliveryFeeCalculator` / `CountryDeliveryFeeCalculator` with free delivery above the country threshold.
- [x] Expose active countries publicly without fees.
- [x] Add the delivery fee to the checkout summary and refuse unsupported countries.
- [x] Copy fee, country name and code onto the order at checkout.
- [x] Keep the delivery fee out of the cart response.
- [x] Build the country picker, estimate hint, live summary and free-delivery note on the checkout page.
- [ ] Add a way for staff to manage delivery countries and fees (today only through the database).

## Validation
- `DeliveryTests` — public country list with active countries and no fees, cart has no delivery fee, summary adds and changes the fee by country, free above threshold, unsupported countries refused, checkout to an unsupported country creates no order and keeps the cart, orders keep their fee after fees change, summary requires a signed-in customer.
- `CheckoutServiceTests` — `Delivery_IsFree_AboveThreshold`, COD order stores backend totals including the fee.
