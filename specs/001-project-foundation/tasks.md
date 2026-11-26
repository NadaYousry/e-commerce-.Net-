# Project and Phase Tasks

> Updated 2026-11-26 to match the code. Tasks done after their original wording changed are marked *(superseded: …)*. Features built after Phase 5 are listed in Phase 7, each with its own spec.

## Phase 1: Foundation
- [x] Record scope, user stories, acceptance criteria, and approved design decisions.
- [x] Select a simple frontend/backend architecture and document trade-offs.
- [x] Define initial entities, relationships, and database integrity rules.
- [x] Break the work into reviewable feature phases.
- [x] Review and approve the foundation and database specifications.
- [x] Set EGP as the currency, specify checkout address fields, and approve Development-only mock-card outcomes plus COD.

## Phase 2: Backend Fundamentals
- [x] Specify the backend foundation setup, .NET version, configuration, middleware, persistence model, and migration workflow in `specs/003-backend-foundation/`.
- [x] Implement and validate the backend foundation using `specs/003-backend-foundation/tasks.md`.
- [x] Explain EF Core migration creation, generated operations, inspection, application, and migration history before applying the initial schema.
- [x] Implement API/SQLite/EF Core foundation and migrations; validate a fresh database.
- [x] Product API: DTOs, service, controller, seeding, and retrieval tests. *(Spec written as-built: `specs/005-product-catalog/`.)*
- [x] Authentication: registration, login, JWT, lockout and security tests. *(Spec written as-built: `specs/004-authentication-and-roles/`.)*
- [x] Explain the backend request lifecycle. *(Documented in the README and `docs/atelier-presentation.html`.)*

## Phase 3: Frontend Implementation
- [x] Vite/React structure, routing, CSS approach, and API error/loading conventions. *(Superseded: no separate spec; a small History-API router and plain CSS with design tokens, documented in the README.)*
- [x] Implement app shell and responsive navigation.
- [x] Implement auth pages, token context, and protected routes. *(Without frontend tests; see the open task below.)*
- [x] Implement product listing, search, product detail, and stock-aware cart with EGP prices.
- [x] Validate cart behavior, including quantity bounds and persistence. *(Superseded: the cart moved to the server; covered by `CartTests`.)*
- [ ] Add frontend tests (Vitest + React Testing Library) for cart state, route protection and API error/loading states. Planned in `plan.md`, never added.

## Phase 4: Integration
- [x] API base URL, CORS, token attachment, and error mapping. *(Superseded: `fetch` wrapper in `src/api.js` instead of Axios; `VITE_API_BASE`; CORS with credentials for the cart cookie.)*
- [x] Integrate product/auth flows and verify browser-to-API behavior.
- [x] Verify unauthenticated checkout sends the user to login and back (`/login?redirect=/checkout`).

## Phase 5: Checkout and Payment
- [x] Specify checkout request/response, EGP amounts, address fields, separate order/payment status transitions, transaction behavior, and payment simulation. *(Spec written as-built: `specs/009-checkout-and-payments/`.)*
- [x] Explain that the server, not the browser, owns prices, stock and totals.
- [x] Implement server-side price/stock validation, order snapshots, payment records, and atomic stock updates.
- [x] Implement checkout summary/confirmation and COD/mock-card success/decline UI.
- [x] Test ownership, stale stock, accepted order stock changes, failed payment, and repeat submissions. *(`CheckoutServiceTests`, `PaymentTests`, `OrderServiceTests`.)*

## Phase 6: Validation and Learning Documentation
- [x] Run backend, frontend, and end-to-end checks; record remaining limitations. *(174 backend tests pass; limitations are listed in each spec's tasks.md.)*
- [x] Write root README with setup, migrations, seed data, tests, and run instructions.
- [x] Document architecture, ERD, API examples, authentication flow, and checkout/payment flow. *(README, `specs/002-database-design/data-model.md`, `docs/atelier-presentation.html`.)*
- [ ] Add a .NET glossary and React-to-backend concept comparisons.
- [ ] Provide the phase summary and next step after each completed phase.

## Phase 7: Store Enhancements (specs written as-built, 2026-11-26)
- [x] Authentication and roles: `specs/004-authentication-and-roles/`
- [x] Product catalog, categories and offers: `specs/005-product-catalog/`
- [x] Admin users and dashboard: `specs/006-admin-users-and-dashboard/`
- [x] Order lifecycle: `specs/007-order-lifecycle/`
- [x] Server cart: `specs/008-server-cart/`
- [x] Checkout and card payments: `specs/009-checkout-and-payments/`
- [x] Delivery fees: `specs/010-delivery-fees/`
- [x] Product images: `specs/011-product-images/`
- [x] Email notifications: `specs/012-email-notifications/`
- [x] Staff invitations: `specs/013-staff-invitations/`
- [x] Switch frontend linting from oxlint to ESLint (`frontend/eslint.config.js`).
- [x] Bring specs 001–003 up to date with the code and add `specs/README.md`.

## Per-Feature Workflow Gate
Before implementation of any feature: write/review `spec.md`, clarify only necessary decisions, write `plan.md` and `tasks.md`, and add `data-model.md` or `api-contract.md` when relevant. After implementation, validate against acceptance criteria and update the docs to match behavior. Do not begin the next major feature until the current feature works and its concepts have been explained.

> Phase 7 features were built before their specs were written; their specs record what was built. New features should follow the gate above again (see `specs/README.md`).
