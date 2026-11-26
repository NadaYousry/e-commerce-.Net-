# Product Catalog Specification

> **Status:** Implemented — as-built spec written 2026-11-26 from the current code. **Migrations:** `InitialCreate` (Products), `ProductCatalog` (categories, offers, `FinalPrice`, product images table).

## Goal
Let shoppers find products by name, category, price, stock and offers, and let admins and editors manage products, offers, stock and categories. Prices and discounts are calculated only on the server, and stock changes only through atomic database updates.

## User Stories
1. As a shopper, I can search products by name and filter by category, price range, "in stock" and "on sale", and sort by newest, price or name.
2. As a shopper, I can open a product and see its price, discounted price, offer, stock state, category and every image.
3. As a shopper, I never see products the store has hidden.
4. As an admin or editor, I can create, edit, hide and delete products, including a percentage or fixed-amount offer and the stock level.
5. As an admin or editor, I can create, rename and delete categories.
6. As an admin or editor, I see hidden products in the dashboard list so I can manage them.
7. As the store, I never sell more units than are in stock, even when two orders arrive at the same moment.

## Acceptance Criteria
- `GET /api/products` returns active products only. Filters are optional and combine:
  - `search`: trimmed, max 100 characters, case-insensitive match on the name with `%`, `_` and `\` matched literally.
  - `categoryId`.
  - `minPrice` / `maxPrice`: 0–1,000,000 on the **discounted** price; minimum above maximum returns 400.
  - `inStock=true`: stock above 0.
  - `onSale=true`: a discount is set.
- Sort values are `newest` (default, newest id first), `priceAsc`, `priceDesc` and `name`, with ties broken by id.
- The list is one SQL query that includes the category and the main image URL.
- `GET /api/products/{id}` returns 404 for a missing or inactive product. Images are ordered main image first, then `SortOrder`, then id.
- `GET /api/categories` lists categories alphabetically; each product count includes active products only.
- Admin and editor endpoints (`/api/admin/products`, `/api/admin/categories`) accept the same filters and include inactive products. Every other role gets 403.
- Product fields:
  - Name: 2–200 characters.
  - Description: 10–2000 characters.
  - Price: 0.01–1,000,000.
  - Stock: 0–100,000.
  - Category: must exist (otherwise 400 on `CategoryId`).
- Offer rules (`ProductPricing.Validate`):
  - A percentage **or** a fixed amount, never both.
  - The percentage is above 0 and at most 90.
  - The amount is above 0 and below the price.
  - The final price is at least 0.01.
- `FinalPrice` is calculated by `Product.SetPricing()` only; the price fields have private setters. A percentage is rounded to 2 decimals, half away from zero.
- `PUT /api/admin/products/{id}` replaces the product's fields. Images of an existing product are managed through the product image endpoints (spec 011).
- `DELETE /api/admin/products/{id}` returns **409** if any order item references the product, asking to mark it inactive instead.
- Otherwise the product is deleted, its image rows and cart lines go with it (cascade), and its image files are deleted after the commit.
- Category names are 2–100 characters and unique ignoring case. A duplicate returns 400 on `Name`. A blank description is stored as null.
- Deleting a category that still has products returns **409** with the product count. The "General" category (id 1) is seeded by the model.
- Stock changes only through `InventoryService`:
  - `TryTakeAsync` is one `UPDATE … WHERE IsActive AND StockQuantity >= @qty` and returns false when no row matched.
  - `ReturnAsync` adds units back.
- In Development, `DevelopmentProductSeeder` adds sample categories and products matched by name, so it can run on every start-up without duplicates or overwriting edits.

## Decisions
- **Store `FinalPrice` as whole piastres (INTEGER)** — SQLite keeps decimals as TEXT, which can't be compared or sorted numerically; an integer column makes price filters and sorting exact and indexable.
- **Calculate the discounted price on the server only** — the request has no `FinalPrice` field, so it can't be over-posted.
- **Hide instead of delete once a product has been ordered** — `OrderItems → Products` is `Restrict` so order history always points to a real product.
- **Categories → Products is `Restrict`** — the service checks first to return a clear message.
- **Case-insensitive unique category names** — `NOCASE` collation, so "Bags" and "bags" can't both exist.
- **Atomic stock updates** — a read-then-write would let two orders take the last unit.
- **Projection queries** — one SQL statement per list instead of loading entities and their relations (no N+1).

## Out of Scope
- Uploading and arranging product images (spec 011).
- Pagination, product variants (size/colour), reviews and ratings, full-text search, multi-currency.
