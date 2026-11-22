using ECommerce.Api.Entities;
using ECommerce.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Controllers;

[ApiController]
[Route("api/admin/products/{productId:int}/images")]
[Authorize(Roles = AppRoles.Admin)]
public sealed class AdminProductImagesController(IProductImageService imageService) : ControllerBase
{
    // multipart/form-data with one or more "files" parts. 5 files x 5 MB fits under this limit.
    [HttpPost]
    [RequestSizeLimit(30 * 1024 * 1024)]
    public async Task<ActionResult<IReadOnlyList<ProductImageResponse>>> Upload(int productId, [FromForm] List<IFormFile> files, CancellationToken cancellationToken)
    {
        return Ok(await imageService.AddImagesAsync(productId, files, cancellationToken));
    }

    [HttpPut("{imageId:int}/primary")]
    public async Task<ActionResult<IReadOnlyList<ProductImageResponse>>> SetPrimary(int productId, int imageId)
    {
        return Ok(await imageService.SetPrimaryAsync(productId, imageId));
    }

    [HttpDelete("{imageId:int}")]
    public async Task<ActionResult<IReadOnlyList<ProductImageResponse>>> Delete(int productId, int imageId)
    {
        return Ok(await imageService.DeleteAsync(productId, imageId));
    }
}
