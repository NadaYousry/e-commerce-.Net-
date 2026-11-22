using System.ComponentModel.DataAnnotations;
using ECommerce.Api.Data;
using ECommerce.Api.Entities;
using ECommerce.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Controllers;

// Only the fields listed here can be set by the client; Id, FinalPrice, images etc. can't be over-posted.
public sealed record ProductUpsertRequest(
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Name must be between 2 and 200 characters.")]
    string Name,
    [Required(ErrorMessage = "Description is required.")]
    [StringLength(2000, MinimumLength = 10, ErrorMessage = "Description must be between 10 and 2000 characters.")]
    string Description,
    [Range(0.01, 1_000_000, ErrorMessage = "Price must be between 0.01 and 1,000,000.")]
    decimal Price,
    [Range(0, 100_000, ErrorMessage = "Stock must be a whole number between 0 and 100,000.")]
    int StockQuantity,
    [Range(1, int.MaxValue, ErrorMessage = "Choose a category.")]
    int CategoryId,
    decimal? DiscountPercent = null,
    decimal? DiscountAmount = null,
    bool IsActive = true);

[ApiController]
[Route("api/admin/products")]
[Authorize(Roles = AppRoles.Admin)]
public sealed class AdminProductsController(
    ECommerceDbContext dbContext,
    IProductCatalogService catalogService,
    IFileStorage fileStorage) : ControllerBase
{
    // Unlike the public endpoint, admins also see inactive products.
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductListItemResponse>>> GetProducts([FromQuery] ProductQuery query)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        return Ok(await catalogService.SearchAsync(query, includeInactive: true));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProductDetailsResponse>> GetProduct(int id)
    {
        var product = await catalogService.GetDetailsAsync(id, includeInactive: true);
        return product is null ? NotFound() : Ok(product);
    }

    [HttpPost]
    public async Task<ActionResult<ProductDetailsResponse>> CreateProduct([FromBody] ProductUpsertRequest request)
    {
        if (!ModelState.IsValid || !await ValidateBusinessRulesAsync(request))
        {
            return ValidationProblem(ModelState);
        }

        var product = new Product
        {
            Name = request.Name.Trim(),
            Description = request.Description.Trim(),
            StockQuantity = request.StockQuantity,
            CategoryId = request.CategoryId,
            IsActive = request.IsActive,
        };
        product.SetPricing(request.Price, request.DiscountPercent, request.DiscountAmount);

        dbContext.Products.Add(product);
        await dbContext.SaveChangesAsync();

        var created = await catalogService.GetDetailsAsync(product.Id, includeInactive: true);
        return CreatedAtAction(nameof(GetProduct), new { id = product.Id }, created);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ProductDetailsResponse>> UpdateProduct(int id, [FromBody] ProductUpsertRequest request)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var product = await dbContext.Products.FindAsync(id);
        if (product is null)
        {
            return NotFound();
        }

        if (!await ValidateBusinessRulesAsync(request))
        {
            return ValidationProblem(ModelState);
        }

        product.Name = request.Name.Trim();
        product.Description = request.Description.Trim();
        product.StockQuantity = request.StockQuantity;
        product.CategoryId = request.CategoryId;
        product.IsActive = request.IsActive;
        product.SetPricing(request.Price, request.DiscountPercent, request.DiscountAmount);

        await dbContext.SaveChangesAsync();

        return Ok(await catalogService.GetDetailsAsync(id, includeInactive: true));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteProduct(int id)
    {
        var product = await dbContext.Products.Include(product => product.Images).SingleOrDefaultAsync(product => product.Id == id);
        if (product is null)
        {
            return NotFound();
        }

        // Order history references products, so ordered products can only be hidden, not removed.
        if (await dbContext.OrderItems.AnyAsync(item => item.ProductId == id))
        {
            return Problem(
                title: $"'{product.Name}' appears in existing orders and can't be deleted. Mark it as inactive to hide it from the store instead.",
                statusCode: StatusCodes.Status409Conflict);
        }

        var storedFiles = product.Images.Where(image => image.StorageKey is not null).Select(image => image.StorageKey!).ToList();

        // Image rows are removed by the database's cascade delete.
        dbContext.Products.Remove(product);
        await dbContext.SaveChangesAsync();

        foreach (var key in storedFiles)
        {
            await fileStorage.DeleteAsync(key);
        }

        return NoContent();
    }

    private async Task<bool> ValidateBusinessRulesAsync(ProductUpsertRequest request)
    {
        if (!await dbContext.Categories.AnyAsync(category => category.Id == request.CategoryId))
        {
            ModelState.AddModelError(nameof(ProductUpsertRequest.CategoryId), "Choose an existing category.");
        }

        foreach (var (field, messages) in ProductPricing.Validate(request.Price, request.DiscountPercent, request.DiscountAmount))
        {
            foreach (var message in messages)
            {
                ModelState.AddModelError(field, message);
            }
        }

        return ModelState.IsValid;
    }
}
