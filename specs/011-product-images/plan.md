# Product Images Plan

## Approach
Two steps. First the browser uploads files to private temporary storage and gets ids back. Then the product form sends those ids with "Create product" (or the edit page sends them to the product's images endpoint). The server copies the files to public product storage and records them in the same transaction as the product change. A `FileChangeSet` keeps files and rows consistent, and an hourly maintenance task removes anything left behind.

## Backend
| File | Responsibility |
|---|---|
| `Features/ProductImages/ProductImageControllers.cs` | `AdminUploadsController` (upload, delete temporary upload; 30 MB request limit) and `AdminProductImagesController` (attach, set main, delete). Both `[Authorize(Roles = AppRoles.CatalogManagers)]`. |
| `Features/ProductImages/ImageUploadValidator.cs` | `ImageUploadOptions` (limits) and the extension + content type + signature check for JPG and PNG. |
| `Features/ProductImages/TemporaryUploadService.cs` | `UploadAsync` (limits, validate all, save files + rows, roll back files on failure), `DeleteAsync` (own uploads only), `DeleteExpiredAsync` (expired rows, then their files and stray files). |
| `Features/ProductImages/ProductImageService.cs` | `StageUploadsAsync` (checks, copy temp → products, add `ProductImages` rows, delete `TemporaryUploads` rows), `AddUploadsAsync`, `SetPrimaryAsync`, `DeleteAsync`. |
| `Features/ProductImages/TemporaryUploadCleanupTask.cs` | `IMaintenanceTask` that calls `DeleteExpiredAsync`. |
| `Features/Catalog/ProductAdminService.cs` | `CreateAsync` runs the product insert and `StageUploadsAsync` in one transaction; `DeleteAsync` deletes a product's image files after the commit. |
| `Infrastructure/FileStorage/FileStorage.cs` | `IFileStorage`, `LocalFileStorage` (generated names, path-traversal guard), `StorageFolders` (`products`, `temp`), `FileStorageOptions`, `FileChangeSet`. |
| `Infrastructure/BackgroundJobs/MaintenanceWorker.cs` | Hosted service that runs every `IMaintenanceTask` each `Maintenance:IntervalMinutes` (60), each run in a new DI scope. |
| `Extensions/WebApplicationExtensions.cs` | `UseProductImages` serves only `uploads/products` at `/uploads/products`. |
| `Extensions/ServiceCollectionExtensions.cs` | Registers the services, options (`ImageUpload`, `FileStorage`, `Maintenance`) and the cleanup task. |

## Data Model
- **TemporaryUploads** (migration `TemporaryUploads`): `Id` (Guid, PK), `UploadedByUserId` (FK → AspNetUsers, cascade delete), `StorageKey` (≤ 260), `ContentType` (≤ 50), `SizeBytes`, `OriginalFileName` (≤ 120), `CreatedAtUtc`, `ExpiresAtUtc` (stored as a 64-bit number so `ExpiresAtUtc <= now` runs in SQL). Indexes on `ExpiresAtUtc` and `UploadedByUserId`.
- **ProductImages**: `Id`, `ProductId` (FK → Products, cascade delete), `Url` (≤ 2048), `StorageKey` (≤ 260, null for external URLs), `IsPrimary`, `SortOrder`. Index `(ProductId, SortOrder)`; unique filtered index `IX_ProductImages_ProductId_Primary` on `ProductId` where `IsPrimary = 1`.
- Rows are hard deleted. A `TemporaryUploads` row is deleted when its image is attached, removed or expired.

## API Contract
| Method | Endpoint | Access | Purpose |
|---|---|---|---|
| POST | `/api/admin/uploads/images` | Admin, Editor | Upload 1–5 files (`multipart/form-data`, field `files`). Returns `[{ id, fileName, sizeBytes, contentType, expiresAtUtc }]`. |
| DELETE | `/api/admin/uploads/images/{uploadId}` | Admin, Editor (uploader only) | Remove an unattached upload. 204, or 404 if not yours. |
| POST | `/api/admin/products` | Admin, Editor | Create a product; body includes `images: [{ uploadId, isPrimary }]` in display order. |
| POST | `/api/admin/products/{id}/images` | Admin, Editor | Attach uploads to an existing product. Returns the product's images. |
| PUT | `/api/admin/products/{id}/images/{imageId}/primary` | Admin, Editor | Make an image the main one. Returns the images. |
| DELETE | `/api/admin/products/{id}/images/{imageId}` | Admin, Editor | Delete an image. Returns the remaining images. |
| GET | `/uploads/products/{name}` | Public | The image file (static files). |

## Frontend
- `src/imageUpload.js`: accepted types (`image/jpeg`, `image/png`) and extensions (`.jpg`, `.jpeg`, `.png`), the picker's `ACCEPT_ATTRIBUTE`, 5 MB and 10-image limits; `checkFiles()` for instant feedback (type and extension must both match); `uploadTemporary()` sends files in batches of 5 as `FormData`.
- `src/components/PendingImageUploader.jsx` ("New product"): uploads on drop, previews with `URL.createObjectURL` (revoked on removal and when leaving the page), choose main, replace or remove (calls `DELETE /api/admin/uploads/images/{id}`).
- `src/pages/AdminProductFormPage.jsx`: renders the Images section inside the form, just above the save button; blocks saving while uploads are in progress or failed; sends the upload ids with the product.
- `src/components/ProductImageManager.jsx` (edit page): uploads then attaches, make main, delete with a confirmation.
- `src/components/ui/ImageCarousel.jsx`: the storefront gallery on the product page (keyboard navigation).
- `src/api.js`: for a `FormData` body it doesn't set `Content-Type`, so the browser adds the multipart boundary.

## Background Work
`TemporaryUploadCleanupTask` runs inside `MaintenanceWorker` every 60 minutes (disabled in tests with `Maintenance:Enabled = false`). It lists stray files first (files in `uploads/temp` with no row and older than 24 hours), deletes expired rows, then deletes their files and the strays. Rows go before files, so a crash in between leaves only files, which the next run removes. A temporary file therefore lives at most about 25 hours.

## Risks and Trade-offs
- Local disk only: running more than one API instance would need shared or cloud storage.
- File deletes after a commit are best effort; a file that can't be deleted stays until a cleanup finds it. Only `uploads/temp` is swept, so a leftover file in `uploads/products` is never removed automatically.
- Deleting a temporary upload or a product image calls `IFileStorage.DeleteAsync` directly after the database change. If that delete throws, the request fails even though the row is already gone.
- The signature check proves the format, not that the image is harmless. Images are served as static files, never executed.
