# Database Design Tasks

> Updated 2026-11-26 to match the code.

- [x] Review and approve entity relationships, status values, EGP currency, and address scope.
- [x] Specify separate order/payment status fields and the full name/phone/country/city/street address with optional building/apartment details.
- [x] Teach the Identity-to-JWT request flow and authentication-versus-authorization distinction. *(Spec 004; also the request-pipeline and authentication slides in `docs/atelier-presentation.html`.)*
- [x] Teach EF Core migration creation, inspection, application, and migration history before applying the initial migration.
- [x] Create Identity-backed user and catalog/order/payment entity model.
- [x] Configure EF Core constraints, indexes, precision, and delete rules.
- [x] Register SQLite, Identity, and DbContext in dependency injection.
- [x] Create, inspect, and apply the initial EF Core migration; verify its migration-history entry.
- [x] Implement repeatable development product seeding.
- [x] Add persistence tests for relationships, constraints, and snapshots. *(Constraint tests in `CartTests`, `CheckoutServiceTests`, `PaymentTests`; snapshots in `DeliveryTests` and `CheckoutServiceTests`.)*
- [x] Validate a fresh local database and document migration/reset commands.
- [x] Extend the model through nine further migrations, from `ProductCatalog` to `StaffInvitations`, and update `data-model.md` to the current schema.
