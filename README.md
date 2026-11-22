# E-Commerce (.NET + React)

An online store with an **ASP.NET Core Web API** backend and a **React** frontend. Prices are in Egyptian pounds (EGP).

**Customers** can:

- Browse products by category, search by name, filter by price, availability and offers, and sort by price
- See offers (percentage or fixed discounts) and out-of-stock products at a glance
- Browse every product image in a gallery
- Add products to a cart, which is saved in the browser and priced live by the API
- Register, sign in, and check out with cash on delivery or a mock card payment, with delivery fees
- Retry a failed card payment, follow each order on a delivery tracker, and cancel orders that haven't shipped

**Admins** only see the **Admin dashboard**, never the storefront:

- **Overview:** revenue, orders by status, low stock and recent orders
- **Products:** create and edit products, offers and stock, and upload images (one is the main image)
- **Categories:** create, rename and delete categories
- **Orders:** see every order and move it through the delivery statuses
- **Users:** create users with a role, edit their details, change roles, and deactivate or reactivate accounts

---

## Tech stack

### Backend (`Backend/`)

| Area | Tool |
|---|---|
| Framework | .NET 10, ASP.NET Core Web API (controllers) |
| Database | SQLite (a single file, `ecommerce.db`) |
| ORM and migrations | Entity Framework Core 10, `dotnet-ef` (local tool) |
| Users and roles | ASP.NET Core Identity (`AspNetUsers`, `AspNetRoles`, `AspNetUserRoles`); roles **Admin** and **Customer** |
| Authentication | JWT bearer tokens, checked against the user's security stamp and active flag on every request |
| API docs | OpenAPI and Swagger UI (Development only) |
| Validation | DataAnnotations; incoming JSON strings are trimmed globally; errors are returned as ProblemDetails |
| Tests | xUnit with an in-memory SQLite database per test; `Microsoft.AspNetCore.Mvc.Testing` for HTTP tests of the real API; coverlet for coverage |

### Frontend (`frontend/`)

| Area | Tool |
|---|---|
| UI | React 19 |
| Build and dev server | Vite 8 with `@vitejs/plugin-react` |
| Linting | oxlint |
| Styling | Plain CSS with design tokens (`src/styles`), no framework; fonts: Fraunces and Inter (Google Fonts) |
| Routing | A small custom router (`src/router.jsx`) built on the History API |
| State | React Context (`src/store.jsx`), saved to `localStorage` |
| HTTP | `fetch`, wrapped in `src/api.js` (one place that signs out on 401), plus `useApiQuery` for loading data |
| Forms and validation | A custom `useForm` hook and the rules in `src/validation.js` |

---

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download). The version is pinned in `global.json`.
- [Node.js](https://nodejs.org/) 20.19 or newer, or 22.12 or newer, which Vite 8 requires.

---

## Getting started

Run the backend and the frontend in two separate terminals. Start both from the repository root.

### 1. Run the backend API

```bash
# Install the EF Core CLI listed in dotnet-tools.json
dotnet tool restore

# Create or update the SQLite database (only needed the first time, and after new migrations)
dotnet tool run dotnet-ef database update --project Backend/ECommerce.Api/ECommerce.Api.csproj

# Start the API
dotnet run --project Backend/ECommerce.Api/ECommerce.Api.csproj
```

- The API runs at **http://localhost:5249**.
- Swagger UI is at **http://localhost:5249/swagger**. To call protected endpoints, click **Authorize** and paste a token from `POST /api/auth/login`.
- In Development, the first startup adds sample products and a default admin account.

### 2. Run the frontend

```bash
cd frontend
npm install
npm run dev
```

- The app runs at **http://localhost:5173**.
- The frontend calls the API at `http://localhost:5249` by default. To use another address, set `VITE_API_BASE` (for example in `frontend/.env.local`). The API only accepts requests from the origins listed in `Cors:AllowedOrigins` in `appsettings.json` (`http://localhost:5173` by default).

### 3. Sign in

| Account | Email | Password |
|---|---|---|
| Admin | `admin@ecommerce.local` | `Admin@12345` |

The admin account is set in `Backend/ECommerce.Api/appsettings.Development.json` and is created only in Development. Admins land on the **Admin dashboard** after signing in. To shop, register a new account: public registration always creates a **Customer**.

> These credentials and the JWT key in `appsettings.json` are for local development only. Replace them before deploying anywhere.

### 4. Pay with a test card

Card payments go through a **mock gateway**. It's enabled by `Payments:MockGatewayEnabled`, which is `true` only in `appsettings.Development.json`. No real money moves and card numbers are never stored, only the last 4 digits.

| Card number | Result |
|---|---|
| `4242 4242 4242 4242` | Payment succeeds |
| `4000 0000 0000 0002` | Declined |
| `4000 0000 0000 9995` | Insufficient funds |
| `4000 0000 0000 0069` | Expired card |
| `4000 0000 0000 0119` | Processing error |

Use any future expiry date and any 3-digit security code. When a payment fails, the order stays **Pending**: no stock is taken, and the customer can retry from the order page.

---

## Configuration (`appsettings.json`)

| Setting | Default | Purpose |
|---|---|---|
| `Delivery:FlatFee` | `75` | Delivery fee in EGP |
| `Delivery:FreeDeliveryThreshold` | `3000` | Orders worth at least this much after discounts ship free (`null` turns this off) |
| `Payments:MockGatewayEnabled` | `false` (`true` in Development) | Allows mock card payments |
| `FileStorage:RootPath` | `uploads` | Folder for uploaded product images (relative to the API project) |
| `FileStorage:RequestPath` | `/uploads` | URL path the images are served from |
| `ImageUpload:MaxFileSizeBytes` | `5242880` (5 MB) | Largest image accepted |
| `ImageUpload:MaxFilesPerUpload` / `MaxImagesPerProduct` | `5` / `10` | Upload limits |
| `Cors:AllowedOrigins` | `["http://localhost:5173"]` | Frontend origins allowed to call the API |

Uploaded images are saved under `Backend/ECommerce.Api/uploads/`, which is git-ignored. Each file is checked by extension, content type, size and file signature, and saved under a generated name. Storage goes through `IFileStorage`, so moving to cloud storage means writing one new class and changing one line in `Program.cs`.

---

## Other commands

| Task | Command (from the repository root) |
|---|---|
| Run backend tests | `dotnet test Backend/ECommerce.Api.Tests` |
| Add an EF Core migration | `dotnet tool run dotnet-ef migrations add <Name> --project Backend/ECommerce.Api/ECommerce.Api.csproj` |
| Lint the frontend | `cd frontend && npm run lint` |
| Production build of the frontend | `cd frontend && npm run build` (output goes to `frontend/dist`) |
| Preview the production build | `cd frontend && npm run preview` |

### Database migrations

Migrations are applied manually with `dotnet tool run dotnet-ef database update ...` (see step 1). **Stop the API first and back up `Backend/ECommerce.Api/ecommerce.db`.** These migrations were hand-edited so that existing data is kept:

| Migration | What it changes in existing data |
|---|---|
| `ProductCatalog` | Creates a **General** category and moves existing products into it. Copies each product's `ImageUrl` into `ProductImages` as its main image before the column is dropped. Calculates `FinalPrice`. |
| `UserManagement` | Keeps existing users active and fills in `CreatedAtUtc`. Creates the **Admin** and **Customer** roles if missing, and links every user without a role to **Customer**. |
| `OrdersDeliveryPayments` | Sets each existing order's `Total` to its `Subtotal` (no delivery fee or discount back then), copies its payment method from its payment, sets `OriginalUnitPrice` on each line, and adds an initial status history entry. |

Existing users are signed out once after updating, because tokens now carry a security stamp that older tokens don't have.

---

## API overview

| Method | Endpoint | Access |
|---|---|---|
| `POST` | `/api/auth/register`, `/api/auth/login` | Public (registration always creates a Customer) |
| `GET` | `/api/products?search=&categoryId=&minPrice=&maxPrice=&inStock=&onSale=&sort=` | Public (active products only). `sort` is `newest`, `priceAsc`, `priceDesc` or `name` |
| `GET` | `/api/products/{id}`, `/api/categories` | Public |
| `POST` | `/api/cart/quote` | Public. Prices a cart: discounts, delivery fee, totals and stock problems |
| `POST` | `/api/checkout` | Customer |
| `GET` | `/api/orders`, `/api/orders/{id}` | Customer (own orders only; anyone else's order returns 404) |
| `POST` | `/api/orders/{id}/payments` | Customer. Retries a failed card payment |
| `POST` | `/api/orders/{id}/cancel` | Customer, while the order is Pending or Confirmed |
| `GET` `POST` `PUT` `DELETE` | `/api/admin/products`, `/api/admin/categories` | Admin |
| `POST` `PUT` `DELETE` | `/api/admin/products/{id}/images`, `.../images/{imageId}/primary`, `.../images/{imageId}` | Admin |
| `GET` `PUT` | `/api/admin/orders`, `/api/admin/orders/{id}`, `/api/admin/orders/{id}/status` | Admin |
| `GET` `POST` `PUT` | `/api/admin/users`, `/api/admin/users/{id}`, `/api/admin/users/{id}/role`, `/api/admin/users/{id}/status` | Admin |
| `GET` | `/api/admin/roles`, `/api/admin/stats` | Admin |

**How access is enforced.** Every endpoint is protected on the server with `[Authorize(Roles = ...)]`; hiding buttons in the UI is only a convenience. Admins can't use checkout (403). Tokens carry the user's Identity *security stamp*, and every request checks it and the user's active flag. So a role change, email change or deactivation signs that user out immediately. Admins can't change their own role or status, and the last active admin can't be removed.

**Order lifecycle.** Pending → Confirmed → Preparing → Shipped → OutForDelivery → Delivered, or Cancelled. A Pending order is confirmed only by a successful payment (card), or immediately when cash on delivery is chosen. Stock is taken at confirmation. Cancelling returns it and refunds any card payment. Allowed transitions are defined in `OrderStatusRules`.

**Money rules.** The client only sends product ids, quantities, an address and a payment method. Prices, discounts, delivery fee and totals are always calculated on the server, stored on the order, and charged as stored. A failed payment never takes stock, and the database allows at most one successful payment per order.

---

## Project structure

```
Backend/
  ECommerce.Api/            ASP.NET Core Web API
    Controllers/            Auth, products, categories, cart, checkout/orders, admin (products, images, categories, orders, users, stats)
    Data/                   EF Core DbContext (Identity + store tables)
    Entities/               Product, Category, ProductImage, Order, OrderItem, Payment, OrderStatusHistory, ApplicationUser, roles
    Migrations/             EF Core migrations
    Seeding/                Roles (always); sample catalog and admin account (Development only)
    Services/               Catalog, pricing & delivery, checkout & payments, orders, users, file storage, validation helpers
  ECommerce.Api.Tests/      xUnit tests, including HTTP tests that run the real API in memory
frontend/
  src/
    components/             Layouts, product card, image manager, order parts, card fields
    components/ui/          Reusable UI: icons, dialogs, toasts, skeletons, empty states, carousel, price
    pages/                  Store, cart, checkout, orders, auth and admin pages
    styles/                 Design tokens and base styles, components, layouts
    api.js  router.jsx  store.jsx  useApiQuery.js  useCartQuote.js  useForm.js  validation.js
specs/                      Feature specs, plans and task lists
```
