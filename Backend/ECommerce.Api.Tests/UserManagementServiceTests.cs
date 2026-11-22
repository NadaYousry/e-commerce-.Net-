using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Admin;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Tests;

public sealed class UserManagementServiceTests : IdentityTestBase
{
    private UserManagementService Service => new(Db, UserManager, RoleManager);

    [Fact]
    public async Task CreateUser_TrimsInput_AndLinksRoleThroughUserRolesTable()
    {
        var created = await Service.CreateAsync(new CreateUserRequest
        {
            DisplayName = "  New Admin  ",
            Email = "  new.admin@example.com ",
            Password = Password,
            Role = AppRoles.Admin,
        });

        Assert.Equal("New Admin", created.DisplayName);
        Assert.Equal("new.admin@example.com", created.Email);
        Assert.Equal(AppRoles.Admin, created.Role);

        // The role is a row in AspNetUserRoles pointing at AspNetRoles, not text on the user.
        var adminRoleId = await Db.Roles.Where(r => r.Name == AppRoles.Admin).Select(r => r.Id).SingleAsync();
        Assert.True(await Db.UserRoles.AnyAsync(link => link.UserId == created.Id && link.RoleId == adminRoleId));
    }

    [Fact]
    public async Task CreateUser_RejectsUnknownRole_AndDuplicateEmail()
    {
        await CreateUserAsync("taken@example.com");

        var badRole = await Assert.ThrowsAsync<RequestValidationException>(() => Service.CreateAsync(new CreateUserRequest
        {
            DisplayName = "Someone", Email = "someone@example.com", Password = Password, Role = "SuperUser",
        }));
        var duplicate = await Assert.ThrowsAsync<RequestValidationException>(() => Service.CreateAsync(new CreateUserRequest
        {
            DisplayName = "Someone", Email = "taken@example.com", Password = Password, Role = AppRoles.Customer,
        }));

        Assert.True(badRole.Errors.ContainsKey("Role"));
        Assert.True(duplicate.Errors.ContainsKey(nameof(CreateUserRequest.Email)));
        Assert.False(await Db.Users.AnyAsync(user => user.Email == "someone@example.com"));
    }

    [Fact]
    public async Task List_ReturnsRolesAndFiltersByRoleAndSearch()
    {
        await CreateUserAsync("admin@example.com", AppRoles.Admin);
        await CreateUserAsync("shopper@example.com");

        var all = await Service.ListAsync(null, null);
        var admins = await Service.ListAsync(null, AppRoles.Admin);
        var search = await Service.ListAsync("  SHOP ", null);

        Assert.Equal(AppRoles.Admin, all.Single(u => u.Email == "admin@example.com").Role);
        Assert.Equal(AppRoles.Customer, all.Single(u => u.Email == "shopper@example.com").Role);
        Assert.Equal("admin@example.com", Assert.Single(admins).Email);
        Assert.Equal("shopper@example.com", Assert.Single(search).Email);
    }

    [Fact]
    public async Task ChangeRole_ReplacesRole_AndInvalidatesExistingTokens()
    {
        var admin = await CreateUserAsync("admin@example.com", AppRoles.Admin);
        var shopper = await CreateUserAsync("shopper@example.com");
        var stampBefore = shopper.SecurityStamp;

        var promoted = await Service.ChangeRoleAsync(admin.Id, shopper.Id, AppRoles.Admin);

        Assert.Equal([AppRoles.Admin], promoted.Roles);
        var reloaded = await UserManager.FindByIdAsync(shopper.Id.ToString());
        Assert.NotEqual(stampBefore, reloaded!.SecurityStamp);
    }

    [Fact]
    public async Task ChangeRole_RejectsChangingOwnRole()
    {
        var admin = await CreateUserAsync("admin@example.com", AppRoles.Admin);
        await CreateUserAsync("other.admin@example.com", AppRoles.Admin);

        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ChangeRoleAsync(admin.Id, admin.Id, AppRoles.Customer));
        Assert.True(await UserManager.IsInRoleAsync(admin, AppRoles.Admin));
    }

    [Fact]
    public async Task ChangeRole_AndDeactivate_KeepAtLeastOneActiveAdmin()
    {
        var lastAdmin = await CreateUserAsync("admin@example.com", AppRoles.Admin);
        // An inactive admin doesn't count as someone who can still manage the store.
        await CreateUserAsync("inactive.admin@example.com", AppRoles.Admin, isActive: false);
        var callerId = Guid.NewGuid();

        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ChangeRoleAsync(callerId, lastAdmin.Id, AppRoles.Customer));
        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.SetActiveAsync(callerId, lastAdmin.Id, false));
    }

    [Fact]
    public async Task SetActive_DeactivatesUser_AndRotatesSecurityStamp_ButNotSelf()
    {
        var admin = await CreateUserAsync("admin@example.com", AppRoles.Admin);
        var shopper = await CreateUserAsync("shopper@example.com");
        var stampBefore = shopper.SecurityStamp;

        var result = await Service.SetActiveAsync(admin.Id, shopper.Id, false);

        Assert.False(result.IsActive);
        Assert.NotEqual(stampBefore, (await UserManager.FindByIdAsync(shopper.Id.ToString()))!.SecurityStamp);
        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.SetActiveAsync(admin.Id, admin.Id, false));
    }

    [Fact]
    public async Task UpdateDetails_TrimsAndRejectsEmailUsedByAnotherUser()
    {
        var first = await CreateUserAsync("first@example.com");
        await CreateUserAsync("second@example.com");

        var updated = await Service.UpdateDetailsAsync(first.Id, new UpdateUserRequest { DisplayName = "  First Person ", Email = " first.new@example.com " });
        Assert.Equal("First Person", updated.DisplayName);
        Assert.Equal("first.new@example.com", updated.Email);

        await Assert.ThrowsAsync<RequestValidationException>(() =>
            Service.UpdateDetailsAsync(first.Id, new UpdateUserRequest { DisplayName = "First", Email = "second@example.com" }));
    }

    [Fact]
    public async Task Operations_ThrowNotFound_ForMissingUser()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => Service.ChangeRoleAsync(Guid.NewGuid(), Guid.NewGuid(), AppRoles.Admin));
        Assert.Null(await Service.GetAsync(Guid.NewGuid()));
    }
}
