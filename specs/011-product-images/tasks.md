# Product Images Tasks

- [x] Add the `TemporaryUpload` entity, its configuration (number-stored `ExpiresAtUtc`, indexes, cascade from users) and the `TemporaryUploads` migration.
- [x] Add `IFileStorage` and `LocalFileStorage` with generated file names, `temp` and `products` folders and a path-traversal guard.
- [x] Add `FileChangeSet` to undo created files on failure and delete replaced files only after a commit.
- [x] Validate uploads by extension, content type, size and file signature (`ImageUploadValidator`).
- [x] Implement `POST /api/admin/uploads/images` with per-request, per-file and per-user limits and a 30 MB request limit.
- [x] Implement `DELETE /api/admin/uploads/images/{id}`, limited to the uploader.
- [x] Attach uploads when creating a product, in one transaction with the product, keeping order and the chosen main image.
- [x] Attach uploads to an existing product, set the main image and delete images on the edit page.
- [x] Enforce one main image per product in the database and promote the next image when the main one is deleted.
- [x] Serve only `uploads/products` as static files.
- [x] Remove expired uploads and stray temporary files with `TemporaryUploadCleanupTask` in `MaintenanceWorker`.
- [x] Build `PendingImageUploader` (object-URL previews), `ProductImageManager`, `imageUpload.js` and the storefront `ImageCarousel`.
- [x] Accept only JPG and PNG (server validator and client checks), and move the Images section into the product form above the save button.
- [ ] Sweep `uploads/products` for files that no `ProductImages` row refers to (only `uploads/temp` is cleaned today).
- [ ] Make the file delete after a committed image or upload delete best effort, as `FileChangeSet` does, so a file error can't fail a request whose database change already succeeded.
- [ ] Allow reordering the images of an existing product (`SortOrder` is only set when images are attached).

## Validation
`Backend/ECommerce.Api.Tests/ProductImageTests.cs` (`ProductImageTests`): validator accepts real files and rejects mismatched signatures, disallowed types and oversized files; uploads are private with generated names; an invalid file saves nothing; per-admin limit; only the uploader can delete; cleanup removes expired uploads and stray files but keeps fresh ones; create attaches in order with the chosen main image and removes temporary files; first image becomes main by default; other admins' and expired uploads are rejected; a failed create leaves no product and no copied files and the uploads can be retried; the edit page adds images and keeps the main image; set-main and delete-main promotion; per-product image limit.
