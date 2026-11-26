# Product Catalog Tasks

- [x] Add categories with case-insensitive unique names and the seeded "General" category.
- [x] Migrate existing products into "General", move `ImageUrl` into `ProductImages` and back-fill `FinalPrice` (`ProductCatalog` migration).
- [x] Add offers: percentage or fixed amount, validated by `ProductPricing`, with `FinalPrice` calculated only on the server.
- [x] Store `FinalPrice` as INTEGER piastres and index it, so price filters and sorting run in SQL.
- [x] Implement the public catalog: search, category, price range, in stock, on sale and four sort orders in one projected query.
- [x] Return 404 for inactive products on the public details endpoint.
- [x] Implement admin/editor product create, update and delete; refuse to delete ordered products (409) and suggest hiding them.
- [x] Implement admin/editor category create, rename and delete; refuse to delete categories that still have products (409).
- [x] Route every stock change through `InventoryService` with single-statement atomic updates.
- [x] Seed Development sample categories and products idempotently by name.
- [x] Frontend: storefront filters in the URL, product cards and details page, admin product and category screens.
- [ ] Add pagination to `GET /api/products` and `GET /api/admin/products`; both return every matching product today.
- [ ] Use one low-stock level everywhere: `ProductCard` and `AdminProductsPage` use 3, `ProductDetailsPage` uses 5 (and the dashboard uses 3, spec 006).

## Validation
- `ProductCatalogServiceTests` — case-insensitive and literal-`%` search, combined filters, price sorting on the discounted price, inactive products hidden from the storefront.
- `ProductsControllerTests` — only active products listed; 404 for missing or inactive products.
- `ProductAdminServiceTests` — create/update, server-calculated final price, invalid discounts, unknown category, delete removing image rows and files, 404 for missing products.
- `ProductPricingTests` — discount calculation and validation.
- `CategoryAndCartTests` — duplicate category names ignoring case, blank description stored as null, delete refused while products use the category, storefront counts ignoring hidden products.
