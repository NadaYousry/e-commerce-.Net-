using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Features.Catalog;

/// <summary>Product management for admins and editors. HTTP only: every rule lives in ProductAdminService.</summary>
[ApiController]
[Route("api/admin/products")]
[Authorize(Roles = AppRoles.CatalogManagers)]
public sealed class AdminProductsController(IProductCatalogService catalogService, IProductAdminService productAdminService) : ControllerBase
{
    // Unlike the public endpoint, admins and editors also see inactive products.
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductListItemResponse>>> GetProducts([FromQuery] ProductQuery query) =>
        Ok(await catalogService.SearchAsync(query, includeInactive: true));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProductDetailsResponse>> GetProduct(int id)
    {
        var product = await catalogService.GetDetailsAsync(id, includeInactive: true);
        return product is null ? NotFound() : Ok(product);
    }

    // Body: the product fields plus "images": [{ "uploadId": "...", "isPrimary": true }, ...] from earlier uploads.
    [HttpPost]
    public async Task<ActionResult<ProductDetailsResponse>> CreateProduct([FromBody] ProductUpsertRequest request)
    {
        var created = await productAdminService.CreateAsync(User.GetUserId(), request);
        return CreatedAtAction(nameof(GetProduct), new { id = created.Id }, created);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ProductDetailsResponse>> UpdateProduct(int id, [FromBody] ProductUpsertRequest request) =>
        Ok(await productAdminService.UpdateAsync(id, request));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteProduct(int id)
    {
        await productAdminService.DeleteAsync(id);
        return NoContent();
    }
}
