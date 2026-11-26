# Data Model

> **Updated 2026-11-26 to match the code.** The original design (approved before the first migration) had five tables: users, products, orders, order items and one payment per order. The model has since grown through nine more migrations. This file now describes the **current** schema. The original decisions are kept in `spec.md` with their revisions. The source of truth is `Backend/ECommerce.Api/Domain/*` plus `Infrastructure/Persistence/Configurations/*`.

## Entity Relationship Diagram

```mermaid
erDiagram
    AspNetUsers ||--o{ AspNetUserRoles : has
    AspNetRoles ||--o{ AspNetUserRoles : grants
    AspNetUsers ||--o{ Orders : places
    AspNetUsers ||--o| Carts : owns
    AspNetUsers ||--o{ TemporaryUploads : uploads
    Categories ||--o{ Products : groups
    Products ||--o{ ProductImages : shows
    Products ||--o{ CartItems : "in carts"
    Products ||--o{ OrderItems : "ordered as"
    Carts ||--o{ CartItems : contains
    Orders ||--|{ OrderItems : contains
    Orders ||--o{ Payments : "paid by"
    Orders ||--o{ OrderStatusHistory : records

    AspNetUsers {
        guid Id PK
        string Email UK "unique NormalizedEmail"
        string DisplayName
        bool IsActive
        bool MustChangePassword
        string SecurityStamp
        datetimeoffset CreatedAtUtc
    }
    Categories {
        int Id PK
        string Name UK "NOCASE; General = 1"
        string Description
    }
    Products {
        int Id PK
        int CategoryId FK
        string Name
        decimal Price
        decimal DiscountPercent
        decimal DiscountAmount
        long FinalPrice "piastres"
        int StockQuantity
        bool IsActive
        string CurrencyCode "EGP"
    }
    ProductImages {
        int Id PK
        int ProductId FK
        string Url
        string StorageKey
        bool IsPrimary "one per product"
        int SortOrder
    }
    Carts {
        int Id PK
        guid UserId FK "or guest"
        string GuestTokenHash UK "SHA-256"
        long UpdatedAtUtc
    }
    CartItems {
        int Id PK
        int CartId FK
        int ProductId FK
        int Quantity
    }
    Orders {
        int Id PK
        guid UserId FK
        guid CheckoutId "unique per user"
        string OrderStatus
        string PaymentMethod
        string PaymentStatus
        decimal Subtotal
        decimal DiscountTotal
        decimal DeliveryFee
        decimal Total
        string Country
        string CountryCode
    }
    OrderItems {
        int Id PK
        int OrderId FK
        int ProductId FK
        string ProductName "snapshot"
        decimal OriginalUnitPrice
        decimal UnitPrice
        int Quantity
        decimal LineTotal
    }
    Payments {
        int Id PK
        int OrderId FK
        string PaymentMethod
        string PaymentStatus
        decimal Amount
        string CardLast4
        string GatewayReference
    }
    OrderStatusHistory {
        int Id PK
        int OrderId FK
        string Status
        datetimeoffset ChangedAtUtc
        guid ChangedByUserId
    }
    DeliveryCountries {
        string CountryCode PK
        decimal Fee
        decimal FreeDeliveryThreshold
        string DeliveryEstimate
        bool IsActive
    }
    TemporaryUploads {
        guid Id PK
        guid UploadedByUserId FK
        string StorageKey
        long ExpiresAtUtc
    }
    EmailOutbox {
        int Id PK
        string DeduplicationKey UK
        string Type
        string Status
        int Attempts
        long NextAttemptAtUtc
    }
```

`DeliveryCountries` and `EmailOutbox` have no foreign keys. An order **copies** the country name, code and fee instead of referencing the country, so later fee changes never alter existing orders. The outbox is a standalone queue.

## Tables

| Table | Owned by spec | Purpose |
|---|---|---|
| AspNetUsers, AspNetRoles, AspNetUserRoles (+ Identity's other tables) | 004, 006, 013 | Accounts, password hashes, lockout, security stamps, one role per user (Admin, Editor, Customer). |
| Categories | 005 | Product groups. Name unique and case-insensitive. |
| Products | 005 | Catalog, offers, stock. `FinalPrice` is calculated only by `Product.SetPricing()`. |
| ProductImages | 005, 011 | Gallery images; exactly one main image per product. |
| Carts, CartItems | 008 | Server cart for a customer **or** a guest browser. |
| Orders, OrderItems | 007, 009 | Orders with a snapshot of prices, fee, address and country. |
| Payments | 009 | One row per payment attempt. |
| OrderStatusHistory | 007 | One row per status change. |
| DeliveryCountries | 010 | Fee, free-delivery threshold and estimate per country. |
| TemporaryUploads | 011 | Images uploaded before their product exists; expire after 24 h. |
| EmailOutbox | 012 | Emails queued in the same transaction as the change they report. |

## Status Values

Stored as text, so a new value never changes the meaning of existing rows.

- **OrderStatus:** `Pending`, `Confirmed`, `Preparing`, `Shipped`, `OutForDelivery`, `Delivered`, `Cancelled`. Allowed transitions are in `OrderStatusRules` (spec 007).
- **PaymentMethod:** `CashOnDelivery`, `MockCard`.
- **PaymentStatus:** `Pending`, `Succeeded`, `Failed`, `Refunded`, `Cancelled`. It is stored on each `Payments` row (the attempt) and on `Orders` (the order's overall state, kept in step with its attempts).
- **EmailStatus:** `Pending`, `Sent`, `Failed`.

Order status and payment status stay independent, as the original design required. Combinations that occur:

- **Cash on delivery:** `Confirmed` + `Pending`; becomes `Succeeded` when the order is `Delivered`.
- **Card paid:** `Confirmed` + `Succeeded`.
- **Card declined:** `Pending` + `Failed`. The order is kept and can be paid again. This **changed** from the original design, which cancelled the order.
- **Cancelled after payment:** `Cancelled` + `Refunded`.

## Constraints the Database Enforces

| Constraint | Rule |
|---|---|
| `CK_Carts_ExactlyOneOwner` | `("UserId" IS NULL) <> ("GuestTokenHash" IS NULL)` |
| Unique filtered `Carts.UserId`, `Carts.GuestTokenHash` | One cart per customer and per guest token |
| Unique `CartItems (CartId, ProductId)` | Adding a product again increases its quantity |
| Unique filtered `IX_Orders_UserId_CheckoutId` | Repeating a checkout returns the same order |
| Unique filtered `IX_Payments_OrderId_Pending` | At most one payment attempt in progress per order |
| Unique filtered `IX_Payments_OrderId_Succeeded` | An order is never paid twice |
| Unique filtered `IX_ProductImages_ProductId_Primary` | One main image per product |
| Unique `Categories.Name` (NOCASE) | “Bags” and “bags” are the same name |
| Unique `EmailOutbox.DeduplicationKey` | One email per event, even after retries |
| Unique `AspNetUsers.NormalizedEmail` | One account per email |

## Delete Behaviour

| Relation | On delete | Why |
|---|---|---|
| Users → Orders | Restrict | Order history is kept; users are deactivated, never deleted. |
| Categories → Products | Restrict | A category can be deleted only when empty. |
| Products → OrderItems | Restrict | Ordered products can only be hidden (`IsActive = false`). |
| Orders → Payments | Restrict | The money trail is kept. |
| Orders → OrderItems, OrderStatusHistory | Cascade | Parts of the order. Orders are never deleted in practice. |
| Products → ProductImages, CartItems | Cascade | A product that was never ordered can be deleted with its images and cart lines. |
| Carts → CartItems | Cascade | |
| Users → Carts, TemporaryUploads | Cascade | |

## SQLite Storage Choices

| Value | Stored as | Why |
|---|---|---|
| `Products.FinalPrice` | INTEGER piastres (EGP × 100) | SQLite stores decimals as TEXT, which can’t be compared or sorted numerically. |
| `Carts.UpdatedAtUtc`, `TemporaryUploads.ExpiresAtUtc`, `EmailOutbox.NextAttemptAtUtc` | 64-bit number (`DateTimeOffsetToBinaryConverter`) | Lets the cleanup jobs and the email worker compare times in SQL, on an index. |
| Enums | Text | Readable rows; adding a value is safe. |
| Money columns | `decimal(18,2)` | Exact amounts. Revenue is summed in memory because SQLite can’t `SUM` TEXT decimals. |
| Guest cart token | SHA-256 hex hash | The cookie value can’t be recovered from the database. |
| Card numbers | Last 4 digits only | No full card number, expiry or CVC is ever stored. |

## Migrations

| Migration | Adds |
|---|---|
| `InitialCreate` | Identity, products, orders, order items, payments (the original five-table design) |
| `ProductCatalog` | Categories, product images, offers, `FinalPrice`; moves products into “General” |
| `UserManagement` | `IsActive`, `CreatedAtUtc`; Customer role for existing users |
| `OrdersDeliveryPayments` | Totals, payment method, original unit price, status history |
| `GuestCarts` | Carts and cart items |
| `PaymentConsistency` | `Orders.PaymentStatus`, `CheckoutId`, one-pending-attempt index |
| `DeliveryCountries` | Delivery countries (seeded), `Orders.CountryCode` |
| `TemporaryUploads` | Temporary image uploads |
| `EmailOutbox` | The email queue |
| `StaffInvitations` | `AspNetUsers.MustChangePassword` |

Several migrations were edited by hand so that existing rows are kept and filled in. Apply them with `dotnet tool run dotnet-ef database update`; the API never migrates by itself.
