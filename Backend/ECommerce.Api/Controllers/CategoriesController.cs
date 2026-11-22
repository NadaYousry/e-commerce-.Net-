using System.ComponentModel.DataAnnotations;
using ECommerce.Api.Data;
using ECommerce.Api.Entities;
using ECommerce.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Controllers;

public sealed record CategoryResponse(int Id, string Name, string? Description, int ProductCount);

public sealed record CategoryUpsertRequest(
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Name must be between 2 and 100 characters.")]
    string Name,
    [StringLength(500, ErrorMessage = "Description must be 500 characters or fewer.")]
    string? Description);

[ApiController]
[Route("api/categories")]
public sealed class CategoriesController(ECommerceDbContext dbContext) : ControllerBase
{
    // Storefront: ProductCount only counts products shoppers can see.
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CategoryResponse>>> GetCategories()
    {
        return Ok(await dbContext.Categories
            .AsNoTracking()
            .OrderBy(category => category.Name)
            .Select(category => new CategoryResponse(
                category.Id,
                category.Name,
                category.Description,
                category.Products.Count(product => product.IsActive)))
            .ToListAsync());
    }
}

[ApiController]
[Route("api/admin/categories")]
[Authorize(Roles = AppRoles.Admin)]
public sealed class AdminCategoriesController(ECommerceDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CategoryResponse>>> GetCategories()
    {
        return Ok(await dbContext.Categories
            .AsNoTracking()
            .OrderBy(category => category.Name)
            .Select(category => new CategoryResponse(category.Id, category.Name, category.Description, category.Products.Count))
            .ToListAsync());
    }

    [HttpPost]
    public async Task<ActionResult<CategoryResponse>> CreateCategory([FromBody] CategoryUpsertRequest request)
    {
        var name = request.Name.Trim();
        if (!ModelState.IsValid || !await EnsureNameIsUniqueAsync(name, excludeId: null))
        {
            return ValidationProblem(ModelState);
        }

        var category = new Category { Name = name, Description = TextNormalizer.TrimToNull(request.Description) };
        dbContext.Categories.Add(category);
        await dbContext.SaveChangesAsync();

        return Created($"/api/admin/categories/{category.Id}", new CategoryResponse(category.Id, category.Name, category.Description, 0));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<CategoryResponse>> UpdateCategory(int id, [FromBody] CategoryUpsertRequest request)
    {
        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var category = await dbContext.Categories.FindAsync(id);
        if (category is null)
        {
            return NotFound();
        }

        var name = request.Name.Trim();
        if (!await EnsureNameIsUniqueAsync(name, excludeId: id))
        {
            return ValidationProblem(ModelState);
        }

        category.Name = name;
        category.Description = TextNormalizer.TrimToNull(request.Description);
        await dbContext.SaveChangesAsync();

        var productCount = await dbContext.Products.CountAsync(product => product.CategoryId == id);
        return Ok(new CategoryResponse(category.Id, category.Name, category.Description, productCount));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteCategory(int id)
    {
        var category = await dbContext.Categories.FindAsync(id);
        if (category is null)
        {
            return NotFound();
        }

        // The foreign key is "Restrict", so the database would refuse anyway; this gives a clear message first.
        var productCount = await dbContext.Products.CountAsync(product => product.CategoryId == id);
        if (productCount > 0)
        {
            return Problem(
                title: $"'{category.Name}' still has {productCount} product(s). Move them to another category first.",
                statusCode: StatusCodes.Status409Conflict);
        }

        dbContext.Categories.Remove(category);
        await dbContext.SaveChangesAsync();
        return NoContent();
    }

    private async Task<bool> EnsureNameIsUniqueAsync(string name, int? excludeId)
    {
        // The Name column uses NOCASE collation, so this comparison is case-insensitive in SQLite.
        if (await dbContext.Categories.AnyAsync(category => category.Name == name && category.Id != excludeId))
        {
            ModelState.AddModelError(nameof(CategoryUpsertRequest.Name), "A category with this name already exists.");
            return false;
        }

        return true;
    }
}
