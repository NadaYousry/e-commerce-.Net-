using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Catalog;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Features.ProductImages;

/// <summary>
/// Step 1 of adding images: upload them before (or without) a product. The response gives each image an id;
/// the browser shows its own local preview and sends the ids with "Create product" (or "Add images").
/// </summary>
[ApiController]
[Route("api/admin/uploads/images")]
[Authorize(Roles = AppRoles.CatalogManagers)]
public sealed class AdminUploadsController(ITemporaryUploadService uploads) : ControllerBase
{
    // multipart/form-data with one or more "files" parts. 5 files x 5 MB fits under this limit.
    [HttpPost]
    [RequestSizeLimit(30 * 1024 * 1024)]
    public async Task<ActionResult<IReadOnlyList<TemporaryUploadResponse>>> Upload([FromForm] List<IFormFile> files, CancellationToken cancellationToken) =>
        Ok(await uploads.UploadAsync(User.GetUserId(), files, cancellationToken));

    [HttpDelete("{uploadId:guid}")]
    public async Task<IActionResult> Delete(Guid uploadId)
    {
        await uploads.DeleteAsync(User.GetUserId(), uploadId);
        return NoContent();
    }
}

/// <summary>Images of an existing product (edit page).</summary>
[ApiController]
[Route("api/admin/products/{productId:int}/images")]
[Authorize(Roles = AppRoles.CatalogManagers)]
public sealed class AdminProductImagesController(IProductImageService imageService) : ControllerBase
{
    // Attaches images uploaded with POST /api/admin/uploads/images.
    [HttpPost]
    public async Task<ActionResult<IReadOnlyList<ProductImageResponse>>> Attach(int productId, [FromBody] AttachImagesRequest request) =>
        Ok(await imageService.AddUploadsAsync(User.GetUserId(), productId, request.Images));

    [HttpPut("{imageId:int}/primary")]
    public async Task<ActionResult<IReadOnlyList<ProductImageResponse>>> SetPrimary(int productId, int imageId) =>
        Ok(await imageService.SetPrimaryAsync(productId, imageId));

    [HttpDelete("{imageId:int}")]
    public async Task<ActionResult<IReadOnlyList<ProductImageResponse>>> Delete(int productId, int imageId) =>
        Ok(await imageService.DeleteAsync(productId, imageId));
}
