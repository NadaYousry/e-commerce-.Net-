# Product Images Specification

> **Status:** Implemented — as-built spec written 2026-11-26 from the current code. **Migrations:** `20261122161737_TemporaryUploads` (the `ProductImages` table itself comes from `20261122130204_ProductCatalog`). **Revised 2026-11-26:** only JPG and PNG are accepted (WebP removed), and the Images section is part of the product form, above the save button.

## Goal
Let admins and editors add, preview, arrange and remove product images on the "New product" form before the product exists, and manage the images of an existing product on its edit page. Uploaded files wait in private temporary storage and only become public once a product that uses them is saved. Files and database rows must never disagree: a saved row never points at a missing file.

## User Stories
1. As an admin or editor, I can drop up to 5 JPG or PNG images at a time in the Images section of the "New product" form (above the "Create product" button) and see previews immediately, before the product is saved.
2. As an admin or editor, I can choose which image is the main one and remove images I no longer want before saving.
3. As an admin or editor, when I save a new product, its images are attached in the order I arranged them, with the main image I chose (or the first one if I chose none).
4. As an admin or editor, I can add images to an existing product, make another image the main one, or delete an image on the product's edit page.
5. As a shopper, I can browse every image of a product in a gallery on its page.
6. As the store owner, I don't want abandoned uploads to fill the server's disk.

## Acceptance Criteria
- `POST /api/admin/uploads/images` (Admin or Editor) accepts `multipart/form-data` with one or more `files` parts; the request is limited to 30 MB.
- At most 5 files per request (`ImageUpload:MaxFilesPerUpload`), each at most 5 MB (`ImageUpload:MaxFileSizeBytes`), and an empty file is rejected.
- Each file must be JPG or PNG (WebP, GIF and every other type are rejected). The extension, the declared content type and the file's first bytes (its signature) must all agree; `.jpeg` is saved as `.jpg`.
- Every file in a request is validated before any is saved; if one fails, nothing is stored (400 with all errors under `Files`).
- A user can hold at most 30 unexpired, unattached uploads (`MaxPendingUploadsPerUser`).
- Accepted files are saved under `uploads/temp/{random}.{ext}`; the original file name is kept only as display text (no folders, no control characters, at most 120 characters). Each gets a `TemporaryUploads` row that expires 24 hours later (`TemporaryUploadLifetimeHours`). The response returns id, file name, size, content type and expiry.
- Files in `uploads/temp` are never reachable by URL. Only `uploads/products` is served, at `/uploads/products/{name}`.
- `DELETE /api/admin/uploads/images/{id}` removes the row and the file. Another user's upload id returns 404, exactly like an unknown id.
- `POST /api/admin/products` with `images: [{ uploadId, isPrimary }]`, and `POST /api/admin/products/{id}/images` on the edit page, accept only the caller's own unexpired uploads; any other id fails the whole request with "Some images are no longer available".
- The same upload id twice, or more than one image marked main, is rejected. A product can have at most 10 images (`MaxImagesPerProduct`).
- On attach, each file is copied to `uploads/products`, a `ProductImages` row is added with an increasing `SortOrder`, and the `TemporaryUploads` row is deleted, all in the caller's transaction. A product without a main image gets the chosen one, or the first. A product that already has one keeps it.
- If the save fails, the copied files are deleted and the temporary uploads stay valid for a retry. Temporary files are deleted only after the commit.
- `PUT /api/admin/products/{id}/images/{imageId}/primary` makes that image the only main image. `DELETE /api/admin/products/{id}/images/{imageId}` deletes the row, promotes the next image (by `SortOrder`, then id) if the main one was deleted, and deletes the file after the commit.
- The database allows at most one main image per product (`IX_ProductImages_ProductId_Primary`).
- Expired uploads and stray temporary files (no row, older than 24 hours) are removed by a background job that runs every 60 minutes by default.
- Frontend: the file picker offers only `.jpg`, `.jpeg` and `.png`, and `checkFiles()` rejects any other type or extension at once ("Only JPG or PNG images can be uploaded."). The Images section sits inside the product form, after "Visible in the store" and before the error message and the save button, on both the new and the edit page.

## Decisions
- Upload before the product exists — the admin sees and arranges images while filling in the form, and a failed product save doesn't lose the uploads.
- Send files as `multipart/form-data` (raw bytes), not base64 in JSON — base64 is about a third larger (a 5 × 5 MB batch would exceed the 30 MB limit), needs a second decoded copy in memory, and is slower to parse.
- Preview from the browser's own copy (`URL.createObjectURL`) — instant, no base64 data URL, and temporary files never need a public URL.
- Check the file signature, not only the extension and content type — both of those are chosen by the client; the first bytes identify the real format.
- Generate the stored file name on the server — the uploaded name could contain path characters or collide.
- Copy (not move) temp → products — if the database save fails, the temporary upload is still intact for a retry.
- `FileChangeSet` around database transactions — files can't join a transaction, so files created during a failed save are deleted and files to remove are deleted only after a successful commit. The worst case is a leftover file, which the cleanup job removes.
- Hard delete images and temporary uploads — they have no history value.
- Files live on disk behind `IFileStorage`, with only `Url` and `StorageKey` in the database — the database stays small, static-file middleware serves images, and cloud storage is one new class.

## Out of Scope
- Image resizing, thumbnails, compression or format conversion.
- Cloud storage (Azure Blob, S3); only `LocalFileStorage` exists.
- Reordering the images of an existing product.
- Virus scanning beyond the file-signature check.
