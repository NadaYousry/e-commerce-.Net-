using System.ComponentModel.DataAnnotations;
using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Features.Catalog;

public sealed record CategoryResponse(int Id, string Name, string? Description, int ProductCount);

public sealed record CategoryUpsertRequest(
    [Required(ErrorMessage = "Name is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Name must be between 2 and 100 characters.")]
    string Name,
    [StringLength(500, ErrorMessage = "Description must be 500 characters or fewer.")]
    string? Description);

public interface ICategoryService
{
    /// <param name="storefront">True: product counts only include products shoppers can see.</param>
    Task<IReadOnlyList<CategoryResponse>> ListAsync(bool storefront);
    Task<CategoryResponse> CreateAsync(CategoryUpsertRequest request);
    Task<CategoryResponse> UpdateAsync(int id, CategoryUpsertRequest request);
    Task DeleteAsync(int id);
}

public sealed class CategoryService(ECommerceDbContext dbContext) : ICategoryService
{
    public async Task<IReadOnlyList<CategoryResponse>> ListAsync(bool storefront) =>
        await dbContext.Categories
            .AsNoTracking()
            .OrderBy(category => category.Name)
            .Select(category => new CategoryResponse(
                category.Id,
                category.Name,
                category.Description,
                category.Products.Count(product => !storefront || product.IsActive)))
            .ToListAsync();

    public async Task<CategoryResponse> CreateAsync(CategoryUpsertRequest request)
    {
        var name = request.Name.Trim();
        await EnsureNameIsUniqueAsync(name, excludeId: null);

        var category = new Category { Name = name, Description = TextNormalizer.TrimToNull(request.Description) };
        dbContext.Categories.Add(category);
        await dbContext.SaveChangesAsync();
        return new CategoryResponse(category.Id, category.Name, category.Description, 0);
    }

    public async Task<CategoryResponse> UpdateAsync(int id, CategoryUpsertRequest request)
    {
        var category = await dbContext.Categories.FindAsync(id) ?? throw new NotFoundException("Category not found.");
        var name = request.Name.Trim();
        await EnsureNameIsUniqueAsync(name, excludeId: id);

        category.Name = name;
        category.Description = TextNormalizer.TrimToNull(request.Description);
        await dbContext.SaveChangesAsync();

        var productCount = await dbContext.Products.CountAsync(product => product.CategoryId == id);
        return new CategoryResponse(category.Id, category.Name, category.Description, productCount);
    }

    public async Task DeleteAsync(int id)
    {
        var category = await dbContext.Categories.FindAsync(id) ?? throw new NotFoundException("Category not found.");

        // The foreign key is "Restrict", so the database would refuse anyway; this gives a clear message first.
        var productCount = await dbContext.Products.CountAsync(product => product.CategoryId == id);
        if (productCount > 0)
        {
            throw new BusinessRuleException($"'{category.Name}' still has {productCount} product(s). Move them to another category first.");
        }

        dbContext.Categories.Remove(category);
        await dbContext.SaveChangesAsync();
    }

    private async Task EnsureNameIsUniqueAsync(string name, int? excludeId)
    {
        // The Name column uses NOCASE collation, so this comparison is case-insensitive in SQLite.
        if (await dbContext.Categories.AnyAsync(category => category.Name == name && category.Id != excludeId))
        {
            throw new RequestValidationException(nameof(CategoryUpsertRequest.Name), "A category with this name already exists.");
        }
    }
}

[ApiController]
[Route("api/categories")]
public sealed class CategoriesController(ICategoryService categories) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CategoryResponse>>> GetCategories() => Ok(await categories.ListAsync(storefront: true));
}

[ApiController]
[Route("api/admin/categories")]
[Authorize(Roles = AppRoles.CatalogManagers)]
public sealed class AdminCategoriesController(ICategoryService categories) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CategoryResponse>>> GetCategories() => Ok(await categories.ListAsync(storefront: false));

    [HttpPost]
    public async Task<ActionResult<CategoryResponse>> CreateCategory([FromBody] CategoryUpsertRequest request)
    {
        var created = await categories.CreateAsync(request);
        return Created($"/api/admin/categories/{created.Id}", created);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<CategoryResponse>> UpdateCategory(int id, [FromBody] CategoryUpsertRequest request) =>
        Ok(await categories.UpdateAsync(id, request));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteCategory(int id)
    {
        await categories.DeleteAsync(id);
        return NoContent();
    }
}
