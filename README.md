# E-Commerce (.NET + React)

An online store with an **ASP.NET Core Web API** backend and a **React** frontend. Prices are in Egyptian pounds (EGP).

**Customers** can:

- Browse products by category, search by name, filter by price, availability and offers, and sort by price
- See offers (percentage or fixed discounts) and out-of-stock products at a glance
- Browse every product image in a gallery
- Add products to a cart **without an account**. The cart is stored on the server, survives refreshes and signing out, and is merged into their account cart when they sign in
- Check out with cash on delivery or a mock card payment. The delivery fee appears once they choose their country
- See a clear payment success or failure screen, retry a failed card payment, follow each order on a delivery tracker, and cancel orders that haven't shipped
- Receive emails: a welcome email, an order confirmation, an "out for delivery" notice and a cancellation confirmation

**Admins** only see the **Admin dashboard**, never the storefront:

- **Overview:** revenue, orders by status, low stock and recent orders
- **Products:** create and edit products, offers and stock. Images (JPG or PNG only, up to 5 MB each) are uploaded, previewed and arranged in the form, right above the save button, *before* the product is saved
- **Categories:** create, rename and delete categories
- **Orders:** see every order and move it through the delivery statuses
- **Users:** add staff accounts (**Admin** or **Editor**), edit their display name (an account's email can't be changed after it is created), switch staff between Admin and Editor, and deactivate or reactivate accounts. Customer accounts can't be created here: customers register on the store themselves
- **Staff invitations:** a new staff member gets an email with a one-time link (valid 3 days) to set their own password. They can also sign in with the temporary password the admin chose, but must change it before anything else works. Admins can resend the invitation while it's pending

**Editors** also work only in the dashboard, limited to the catalog and orders:

- **Overview:** order count and orders in progress, recent orders, orders by status, catalog health (active, hidden and out-of-stock products, empty categories, products without images) and low stock
- **Products**, **Categories** and **Orders:** the same screens as admins, including moving orders through the delivery statuses
- No access to revenue, customer stats or users

---

## Tech stack

### Backend (`Backend/`)

| Area | Tool |
|---|---|
| Framework | .NET 10, ASP.NET Core Web API (controllers) |
| Database | SQLite (a single file, `ecommerce.db`) |
| ORM and migrations | Entity Framework Core 10, `dotnet-ef` (local tool) |
| Users and roles | ASP.NET Core Identity; roles **Admin**, **Editor** and **Customer**; account lockout after 5 wrong passwords |
| Authentication | JWT bearer tokens, checked against the user's security stamp and active flag on every request |
| Email | HTML templates in the API, a transactional outbox table and a background sender using MailKit (SMTP). Mailpit in development |
| API docs | OpenAPI and Swagger UI (Development only) |
| Validation | DataAnnotations; incoming JSON strings are trimmed globally; every error is returned as ProblemDetails |
| Tests | xUnit with an in-memory SQLite database per test; `Microsoft.AspNetCore.Mvc.Testing` for HTTP tests of the real API |

### Frontend (`frontend/`)

| Area | Tool |
|---|---|
| UI | React 19 |
| Build and dev server | Vite 8 with `@vitejs/plugin-react` |
| Linting | ESLint (`eslint.config.js`): JavaScript recommended rules plus the React Hooks and React Refresh plugins |
| Styling | Plain CSS with design tokens (`src/styles/base.css`): a navy and royal-blue theme; fonts Plus Jakarta Sans and Inter |
| Routing | A small custom router (`src/router.jsx`) built on the History API |
| State | React Context (`src/store.jsx`). The session token is kept in `localStorage`; the cart lives on the server |
| HTTP | `fetch`, wrapped in `src/api.js` (sends the cart cookie, signs out on 401), plus `useApiQuery` for loading data |

---

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download). The version is pinned in `global.json`.
- [Node.js](https://nodejs.org/) 20.19 or newer, or 22.12 or newer, which Vite 8 requires.

---

## Getting started

Run the backend and the frontend in two separate terminals (three with Mailpit). Start them from the repository root.

### 1. Run the backend API

```bash
# Install the EF Core CLI listed in dotnet-tools.json
dotnet tool restore

# Create or update the SQLite database (the first time, and after new migrations)
dotnet tool run dotnet-ef database update --project Backend/ECommerce.Api/ECommerce.Api.csproj

# Start the API
dotnet run --project Backend/ECommerce.Api/ECommerce.Api.csproj
```

- The API runs at **http://localhost:5249**. Swagger UI is at **http://localhost:5249/swagger**.
- In Development, the first startup adds sample products and a default admin account.
- The JWT signing key for Development is in `appsettings.Development.json`. In any other environment the API **refuses to start** until you set a key of at least 32 bytes:
  `dotnet user-secrets set "JwtSettings:Key" "<a long random value>" --project Backend/ECommerce.Api` or the `JwtSettings__Key` environment variable.

### 2. Run the frontend

```bash
cd frontend
npm install
npm run dev
```

- The app runs at **http://localhost:5173**. Open it as `localhost` (not `127.0.0.1`), so the cart cookie is sent to the API.
- To point at another API, set `VITE_API_BASE` (for example in `frontend/.env.local`). The API only accepts the origins in `Cors:AllowedOrigins`.

### 3. See the emails (optional)

```powershell
powershell -ExecutionPolicy Bypass -File tools/mailpit.ps1     # or: docker compose up -d mailpit
```

Mailpit is a fake mail server: the API sends to `localhost:1025` and you read every email at **http://localhost:8025**. Nothing reaches a real inbox. If Mailpit isn't running, nothing breaks: emails wait in the `EmailOutbox` table and are retried.

### 4. Sign in

| Account | Email | Password |
|---|---|---|
| Admin | `admin@ecommerce.local` | `Admin@12345` |

Admins land on the **Admin dashboard**. To shop, register a new account: public registration always creates a **Customer**.

> These credentials and the Development JWT key are for local development only.

### 5. Pay with a test card

Card payments go through a **mock gateway**, enabled by `Payments:MockGatewayEnabled` (only in Development). Card numbers are never stored, only the last 4 digits.

| Card number | Result |
|---|---|
| `4242 4242 4242 4242` | Payment succeeds |
| `4000 0000 0000 0002` | Declined |
| `4000 0000 0000 9995` | Insufficient funds |
| `4000 0000 0000 0069` | Expired card |
| `4000 0000 0000 0119` | Processing error |

Use any future expiry date and any 3-digit security code. When a payment fails, the order stays **Pending** with payment status **Failed**: nothing is charged, no stock is taken, and the customer can retry.

---

## How the main features work

### Cart for guests and customers
- A visitor's first "Add to cart" makes the API set a `cart_guest` cookie: 256 random bits, **HttpOnly** (scripts can't read it) and **SameSite=Lax**. The database stores only a SHA-256 hash of it.
- Signed-in customers are identified by their token instead.
- `CartOwnerResolver` decides which cart a request uses. The guest token only identifies a cart: it never signs anyone in.
- **Sign in or register:** the guest cart is merged into the account's cart. Quantities are added together and capped at the stock, products no longer sold are dropped, and the response lists what changed.
- **Sign out:** the cart moves to the browser's guest cookie, so it is still there.
- Guest carts untouched for 30 days are deleted by a background job.

### Payments
Every card attempt is a `Payment` row; the order also stores its own `PaymentStatus` (Pending, Succeeded, Failed, Refunded, Cancelled). Only the backend sets statuses. A card payment runs in three steps:
1. Save a *Pending* attempt. A unique index allows one per order, so a second click can't charge twice.
2. Call the gateway, outside any database transaction.
3. Record the result. Stock is taken **only** after a successful charge, with an atomic `UPDATE ... WHERE stock >= quantity`.

The checkout page sends a `checkoutId`; repeating a checkout with the same id returns the same order instead of creating a second one.

### Delivery fees
- Fees are per country, in the `DeliveryCountries` table (seeded by a migration: Egypt, Saudi Arabia, UAE, Kuwait, Qatar, Jordan).
- The cart shows no delivery fee. At checkout, choosing a country calls `GET /api/checkout/summary?country=XX`, and the server returns the fee and total.
- The order keeps a copy of the fee, the country name and its code, so later fee changes never alter existing orders.

### Product images before the product exists
```
1. Upload   POST   /api/admin/uploads/images         (JPG/PNG only, validated, private temp storage, returns ids)
2. Preview  done by the browser from its own copy of the file
3. Remove   DELETE /api/admin/uploads/images/{id}   (only the uploader can)
4. Create   POST   /api/admin/products   { ..., images: [{ uploadId, isPrimary }] }
```
Only **JPG and PNG** are accepted: the browser checks the type and extension at once, and the API checks the extension, content type and file signature. On create, files are **copied** to `uploads/products`; the product and image rows are saved and the temporary upload rows deleted in one transaction. If saving fails, the copies are deleted and the uploads can be reused. Temporary files are deleted only after the commit, and a background job removes expired uploads. Only `uploads/products` is served publicly.

### Emails (transactional outbox)
- **The email is queued with the change it reports.** Registration, order confirmation, out for delivery, cancellation and staff invitations each add a row to `EmailOutbox` *inside the same database transaction* as the change. No email ever describes something that was rolled back.
- **Retries can't send twice.** A unique `DeduplicationKey` (for example `order-confirmation:42`) stops a retried operation from queuing a second email.
- **Sending happens separately.** `EmailOutboxWorker` sends queued emails every few seconds and retries with growing delays. SMTP problems never fail an order or a registration.
- **Card orders are confirmed by email only after a successful payment.**
- **Out for delivery.** When an admin or editor moves an order to *Out for delivery*, the customer gets one email with the delivery address and, for cash on delivery, the amount to have ready.
- **Templates** are in `Backend/ECommerce.Api/Infrastructure/Email/Templates`. `{{Name}}` inserts an HTML-encoded value; `{{{Name}}}` inserts HTML the server built.

---

## Configuration (`appsettings.json`)

| Setting | Default | Purpose |
|---|---|---|
| `JwtSettings:Key` | empty (set in Development only) | JWT signing key, at least 32 bytes. Use user-secrets or `JwtSettings__Key` |
| `Cart:GuestCartLifetimeDays` | `30` | Guest carts and their cookie expire after this many days without a change |
| `Payments:MockGatewayEnabled` | `false` (`true` in Development) | Allows mock card payments |
| `Payments:PendingAttemptTimeoutMinutes` | `10` | A payment attempt left Pending this long (server crash) is marked Failed |
| `Email:Enabled` | `false` (`true` in Development) | Whether queued emails are sent |
| `Email:Smtp:Host` / `Port` / `Security` | `localhost` / `1025` / `None` | SMTP server (Mailpit in development). Put `Email:Smtp:UserName` and `Password` in user-secrets, never in this file |
| `Email:FromAddress`, `FromName`, `StoreName`, `StorefrontUrl` | Atelier defaults | Sender and links in emails |
| `FileStorage:RootPath` / `RequestPath` | `uploads` / `/uploads` | Where images are stored and served from |
| `ImageUpload:MaxFileSizeBytes` | `5242880` (5 MB) | Largest image accepted |
| `ImageUpload:MaxFilesPerUpload` / `MaxImagesPerProduct` | `5` / `10` | Upload limits |
| `ImageUpload:TemporaryUploadLifetimeHours` / `MaxPendingUploadsPerUser` | `24` / `30` | Unused uploads expire; caps unsaved uploads per admin |
| `Maintenance:Enabled` / `IntervalMinutes` | `true` / `60` | Background cleanup (guest carts, temporary uploads) |
| `Cors:AllowedOrigins` | `["http://localhost:5173"]` | Frontend origins allowed to call the API (with credentials) |

Delivery fees are not configuration: they are rows in the `DeliveryCountries` table.

---

## Other commands

| Task | Command (from the repository root) |
|---|---|
| Run backend tests | `dotnet test Backend/ECommerce.Api.Tests` |
| Add an EF Core migration | `dotnet tool run dotnet-ef migrations add <Name> --project Backend/ECommerce.Api/ECommerce.Api.csproj` |
| Lint the frontend | `cd frontend && npm run lint` |
| Production build of the frontend | `cd frontend && npm run build` (output goes to `frontend/dist`) |

### Database migrations

Migrations are applied manually with `dotnet tool run dotnet-ef database update ...` (see step 1). **Stop the API first and back up `Backend/ECommerce.Api/ecommerce.db`.** Some migrations were hand-edited so that existing data is kept:

| Migration | What it changes in existing data |
|---|---|
| `ProductCatalog` | Creates a **General** category and moves existing products into it. Copies each product's `ImageUrl` into `ProductImages` as its main image. Calculates `FinalPrice`. |
| `UserManagement` | Keeps existing users active and fills in `CreatedAtUtc`. Creates the roles if missing and links every user without a role to **Customer**. |
| `OrdersDeliveryPayments` | Sets each existing order's `Total`, payment method, `OriginalUnitPrice` and an initial status history entry. |
| `GuestCarts` | Adds `Carts` and `CartItems`. Existing data is untouched. Carts saved in browsers by earlier versions are uploaded once by the frontend. |
| `PaymentConsistency` | Adds `Orders.PaymentStatus` (filled from each order's latest payment attempt) and `Orders.CheckoutId`, plus the "one Pending attempt per order" index. |
| `DeliveryCountries` | Adds and seeds `DeliveryCountries`, adds `Orders.CountryCode` and sets it to `EG` for existing orders whose country is "Egypt". |
| `TemporaryUploads` | Adds `TemporaryUploads`. |
| `EmailOutbox` | Adds `EmailOutbox`. |
| `StaffInvitations` | Adds `AspNetUsers.MustChangePassword` (false for every existing user, so nobody is asked to change their password). |

Signing in again is needed once after updating: the JWT key is now used in full instead of being cut to 32 characters, so older tokens are no longer valid.

---

## API overview

| Method | Endpoint | Access |
|---|---|---|
| `POST` | `/api/auth/register`, `/api/auth/login` | Public (registration always creates a Customer; the guest cart is merged) |
| `POST` | `/api/auth/logout` | Signed in. Moves the cart to the browser's guest cookie |
| `POST` | `/api/auth/accept-invitation` | Public. Sets an invited staff member's password from the emailed link (`userId`, `token`) and signs them in |
| `POST` | `/api/auth/change-password` | Signed in. The only endpoint (besides logout) a user with a temporary password can use: their token carries no roles until the password is changed |
| `GET` | `/api/products?search=&categoryId=&minPrice=&maxPrice=&inStock=&onSale=&sort=`, `/api/products/{id}`, `/api/categories` | Public |
| `GET` `POST` `PUT` `DELETE` | `/api/cart`, `/api/cart/items`, `/api/cart/items/{productId}` | Guests (cookie) and Customers (token); Admins and Editors get 403 |
| `GET` | `/api/delivery/countries` | Public |
| `GET` | `/api/checkout/summary?country=EG` | Customer. The cart priced with that country's delivery fee |
| `POST` | `/api/checkout` | Customer. Orders the server cart; idempotent per `checkoutId` |
| `POST` | `/api/orders/{id}/payments` | Customer. Retries a failed card payment |
| `GET` | `/api/orders`, `/api/orders/{id}` | Customer (own orders only; anyone else's returns 404) |
| `POST` | `/api/orders/{id}/cancel` | Customer, while the order is Pending or Confirmed |
| `POST` `DELETE` | `/api/admin/uploads/images`, `/api/admin/uploads/images/{id}` | Admin, Editor |
| `GET` `POST` `PUT` `DELETE` | `/api/admin/products`, `/api/admin/categories` | Admin, Editor |
| `POST` `PUT` `DELETE` | `/api/admin/products/{id}/images`, `.../images/{imageId}/primary`, `.../images/{imageId}` | Admin, Editor |
| `GET` | `/api/admin/stats/catalog` | Admin, Editor. Catalog and order numbers; no revenue or customer counts |
| `GET` `PUT` | `/api/admin/orders`, `/api/admin/orders/{id}`, `/api/admin/orders/{id}/status` | Admin, Editor |
| `GET` `POST` `PUT` | `/api/admin/users`, `/api/admin/users/{id}`, `/api/admin/users/{id}/role`, `/api/admin/users/{id}/status`, `/api/admin/users/{id}/invitation` (resend) | Admin. Creating users and changing roles only accept **Admin** or **Editor**; customer accounts keep their role |
| `GET` | `/api/admin/roles`, `/api/admin/stats` | Admin |

**How access is enforced.** Every endpoint is protected on the server with `[Authorize(Roles = ...)]`; hiding buttons in the UI is only a convenience. The user id always comes from the token, never from the request. Tokens carry the user's Identity security stamp, so a role change or deactivation signs that user out immediately.

**Money rules.** The client never sends prices, totals, fees or statuses. Prices, discounts, delivery fee and totals are calculated on the server, stored on the order and charged as stored.

---

## Project structure

The backend is one project organised **by feature**: everything for "cart" is in `Features/Carts`. Controllers only handle HTTP; the rules live in services; services use EF Core's `DbContext` directly, since it already acts as unit of work and repository.

```
Backend/
  ECommerce.Api/
    Program.cs              Composition root: registers services and the middleware pipeline
    Extensions/             AddFeatures(), AddInfrastructure(), AddIdentityAndJwt()... (keeps Program.cs short)
    Domain/                 Entities and pure business rules (pricing, order status transitions)
    Features/
      Auth/                 Register, sign in (with lockout), sign out, JWT
      Carts/                Server cart, guest cookie, merge/move, cleanup job
      Catalog/              Products, categories, product admin, inventory (the only code that changes stock)
      Checkout/             Checkout, checkout summary, card payments
      Delivery/             Countries and delivery fee calculation
      Orders/               Customer and admin order endpoints, status changes, cancellation
      ProductImages/        Temporary uploads, attaching images, upload validation, cleanup job
      Notifications/        Which emails to queue, filled from the saved data
      Admin/                Users and dashboard statistics
    Infrastructure/
      Persistence/          DbContext, one configuration class per entity, seeding
      Email/                Templates, renderer, SMTP sender, outbox worker
      FileStorage/          Local file storage (swap for cloud storage here)
      Payments/             Mock payment gateway (swap for a real one here)
      BackgroundJobs/       Periodic maintenance worker
    Common/                 Error handling (ProblemDetails), validation helpers, JSON converters
    Migrations/             EF Core migrations
  ECommerce.Api.Tests/      xUnit tests, including HTTP tests that run the real API in memory
frontend/
  src/
    components/             Layouts, product card, image uploader and manager, retry payment, order parts
    components/ui/          Reusable UI: icons, dialogs, toasts, skeletons, empty states, carousel, price
    pages/                  Store, cart, checkout, payment result, orders, auth and admin pages
    styles/                 Design tokens (base.css), components, layouts
tools/mailpit.ps1           Starts Mailpit for development emails
specs/                      Spec-driven development: spec, plan and tasks per feature (see specs/README.md)
```
