using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Features.Catalog;

/// <summary>The public catalogue. Inactive products are never returned here.</summary>
[ApiController]
[Route("api/[controller]")]
public sealed class ProductsController(IProductCatalogService catalogService) : ControllerBase
{
    // GET /api/products?search=&categoryId=&minPrice=&maxPrice=&inStock=&onSale=&sort=
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductListItemResponse>>> GetProducts([FromQuery] ProductQuery query) =>
        Ok(await catalogService.SearchAsync(query, includeInactive: false));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProductDetailsResponse>> GetProduct(int id)
    {
        var product = await catalogService.GetDetailsAsync(id, includeInactive: false);
        return product is null ? NotFound() : Ok(product);
    }
}
