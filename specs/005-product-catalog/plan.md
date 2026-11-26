# Product Catalog Plan

## Approach
One read service (`ProductCatalogService`) serves both the storefront and the dashboard; the only difference is `includeInactive`. Writes go through `ProductAdminService` and `CategoryService`. Pricing rules live in the domain (`ProductPricing`, `Product.SetPricing`), and stock lives behind `InventoryService` so no other code changes it directly.

## Backend
| File | Responsibility |
|---|---|
| `Features/Catalog/ProductsController.cs` | Public `GET /api/products` and `GET /api/products/{id}` (active products only). |
| `Features/Catalog/AdminProductsController.cs` | Admin/editor product list, details, create, update, delete. |
| `Features/Catalog/CategoriesController.cs` | `CategoryService` plus the public and admin category controllers. |
| `Features/Catalog/ProductCatalogService.cs` | `ProductQuery` binding/validation, filtering, sorting and projections. |
| `Features/Catalog/ProductAdminService.cs` | Create (with staged images from spec 011), update, delete-or-refuse. |
| `Features/Catalog/InventoryService.cs` | `TryTakeAsync`, `ReturnAsync`, `IsAvailableAsync`: single-statement stock updates. |
| `Domain/Product.cs` | Product entity; `SetPricing()` is the only way to change prices. |
| `Domain/ProductPricing.cs` | `CalculateFinalPrice()` and `Validate()` offer rules. |
| `Domain/Category.cs` | Category entity; `GeneralCategoryId = 1`. |
| `Infrastructure/Persistence/Configurations/CatalogConfiguration.cs` | Column limits, `FinalPrice` converter, indexes, collation, delete behaviour, "General" seed. |
| `Infrastructure/Persistence/Seeding/DevelopmentProductSeeder.cs` | Idempotent Development sample data. |

## Data Model
- **Products**:
  - Name (200, indexed), Description (2000).
  - Price (18,2), DiscountPercent (5,2), DiscountAmount (18,2).
  - **FinalPrice** stored as INTEGER piastres, indexed.
  - CurrencyCode (default `EGP`), StockQuantity, IsActive (indexed), CategoryId (FK, indexed).
- **Categories**:
  - Name (100, `NOCASE`, unique), Description (500).
  - Row id 1 "General" seeded with `HasData`.
- **Delete behaviour:**

  | Relation | On delete |
  |---|---|
  | Categories → Products | `Restrict` |
  | Products → OrderItems | `Restrict` |
  | Products → ProductImages | `Cascade` |
  | Products → CartItems | `Cascade` |
- **Migration `ProductCatalog`** (hand-edited):
  - Creates "General" and moves existing products into it.
  - Copies each old `ImageUrl` into `ProductImages` as the main image before dropping the column.
  - Back-fills `FinalPrice` from `Price`.

## API Contract
| Method | Endpoint | Access | Purpose |
|---|---|---|---|
| GET | `/api/products?search=&categoryId=&minPrice=&maxPrice=&inStock=&onSale=&sort=` | Public | Storefront list. |
| GET | `/api/products/{id}` | Public | Product details with all images. |
| GET | `/api/categories` | Public | Categories with visible product counts. |
| GET | `/api/admin/products` (same filters), `/api/admin/products/{id}` | Admin, Editor | Includes inactive products. |
| POST | `/api/admin/products` | Admin, Editor | Create; body may include `images: [{ uploadId, isPrimary }]` (spec 011). |
| PUT | `/api/admin/products/{id}` | Admin, Editor | Replace the product's fields. |
| DELETE | `/api/admin/products/{id}` | Admin, Editor | Delete if never ordered, else 409. |
| GET POST | `/api/admin/categories` | Admin, Editor | List all / create. |
| PUT DELETE | `/api/admin/categories/{id}` | Admin, Editor | Rename / delete when empty. |

## Frontend
- `pages/HomePage.jsx`:
  - Filters live in the URL query string and are sent with `toQueryString()`.
  - Changing a filter calls `navigate(…, { replace: true, scroll: false })`.
  - Categories come from `GET /api/categories`.
- `components/ProductCard.jsx`: price, offer badge (`discountLabel()`), "Only N left" when stock ≤ 3, "Sold out" when stock is 0.
- `pages/ProductDetailsPage.jsx`: `GET /api/products/{id}`, image carousel, "Only N left" when stock ≤ 5.
- `pages/AdminProductsPage.jsx`: admin list with search and category filter, stock badges (≤ 3), delete with a confirm dialog.
- `pages/AdminProductFormPage.jsx`: create and edit (`POST` / `PUT`), live price preview, image uploader (spec 011).
- `pages/AdminCategoriesPage.jsx`: create, rename, delete categories.
- `useApiQuery.js` handles loading and error state and ignores late responses.

## Background Work
None. Development sample data is seeded once per start-up (idempotent).

## Risks and Trade-offs
- The product list has no pagination; fine for a small catalog, slow for thousands of products.
- `LIKE` search only matches inside the name, not the description, and has no ranking.
- The "low stock" level is hard-coded in several places with two different values (3 and 5).
