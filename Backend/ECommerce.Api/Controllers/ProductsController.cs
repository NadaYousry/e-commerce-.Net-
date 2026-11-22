using ECommerce.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class ProductsController(IProductCatalogService catalogService) : ControllerBase
{
    // GET /api/products?search=&categoryId=&minPrice=&maxPrice=&inStock=&onSale=&sort=
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductListItemResponse>>> GetProducts([FromQuery] ProductQuery query)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        return Ok(await catalogService.SearchAsync(query, includeInactive: false));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProductDetailsResponse>> GetProduct(int id)
    {
        var product = await catalogService.GetDetailsAsync(id, includeInactive: false);
        return product is null ? NotFound() : Ok(product);
    }
}
