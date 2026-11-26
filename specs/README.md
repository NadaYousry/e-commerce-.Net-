# Specs

This project is built with **spec-driven development**, in the style of GitHub's Spec Kit: every feature is written down as a spec, a plan and a task list, and an AI coding assistant (Claude Code) implements it from those files. The specs are plain Markdown in this folder. The Spec Kit CLI (`specify`) and its `.specify/` templates are not installed.

## The loop

| Step | File | What it answers |
|---|---|---|
| 1. Specify | `spec.md` | **What and why:** goal, user stories, acceptance criteria, decisions, out of scope. No code. |
| 2. Plan | `plan.md` | **How:** backend files, data model, API contract, frontend, background work, risks. |
| 3. Tasks | `tasks.md` | **Steps:** a checklist small enough to implement and review one at a time. |
| 4. Implement | the code | The AI works through `tasks.md`, one task at a time, against the spec. |
| 5. Validate | tests + `tasks.md` | Run the tests, tick the tasks, and update the spec if the behaviour changed. |

**Review gate:** a feature isn't implemented until its spec, plan and tasks have been reviewed, and the next feature doesn't start until the current one works (see `001-project-foundation/tasks.md`).

**Why it helps with AI:** the spec gives the assistant fixed requirements and decisions to follow instead of guesses, the tasks keep each change small and reviewable, and the acceptance criteria say how to check its work.

## Specs

| # | Spec | Status | Migrations |
|---|---|---|---|
| 001 | [Project foundation](001-project-foundation/spec.md) | Implemented, then extended (revisions listed) | — |
| 002 | [Database design](002-database-design/spec.md) · [current data model](002-database-design/data-model.md) | Implemented; data model kept current | `InitialCreate` |
| 003 | [Backend foundation](003-backend-foundation/spec.md) | Implemented (revisions listed) | `InitialCreate` |
| 004 | [Authentication and roles](004-authentication-and-roles/spec.md) | Implemented · as-built | — |
| 005 | [Product catalog](005-product-catalog/spec.md) | Implemented · as-built | `ProductCatalog` |
| 006 | [Admin users and dashboard](006-admin-users-and-dashboard/spec.md) | Implemented · as-built | `UserManagement` |
| 007 | [Order lifecycle](007-order-lifecycle/spec.md) | Implemented · as-built | `OrdersDeliveryPayments` |
| 008 | [Server cart](008-server-cart/spec.md) | Implemented · as-built | `GuestCarts` |
| 009 | [Checkout and payments](009-checkout-and-payments/spec.md) | Implemented · as-built | `PaymentConsistency` |
| 010 | [Delivery fees](010-delivery-fees/spec.md) | Implemented · as-built | `DeliveryCountries` |
| 011 | [Product images](011-product-images/spec.md) | Implemented · as-built | `TemporaryUploads` |
| 012 | [Email notifications](012-email-notifications/spec.md) | Implemented · as-built | `EmailOutbox` |
| 013 | [Staff invitations](013-staff-invitations/spec.md) | Implemented · as-built | `StaffInvitations` |
| 014 | [Editor order management](014-editor-order-management/spec.md) | Implemented (spec written with the change) | — |

Specs 001, 004, 006, 007 and 012 were revised where 014 changed their behaviour; each says so in its status line or revisions table.

Specs 006 and 011 were also revised on 2026-11-26 for two small changes: a user's email can no longer be edited (006), and product images are limited to JPG and PNG, with the Images section moved into the product form above the save button (011).

**As-built** means the feature was built first and its spec was written afterwards (2026-11-26) from the code, so the specs match what runs today. Unticked items in those `tasks.md` files are real known gaps, not missing work in progress.

## Adding a new feature

1. Create `specs/015-<short-name>/` with `spec.md`, `plan.md` and `tasks.md`, following the layout of 004–014.
2. Write and review `spec.md` before any code. Add `data-model.md` or an API contract if the feature changes them.
3. Implement task by task; if a schema change is needed, add an EF Core migration (see the README's migration steps).
4. Run `dotnet test Backend/ECommerce.Api.Tests` and `npm run lint` in `frontend/`, tick the tasks, and update the spec where the result differs from the plan.
