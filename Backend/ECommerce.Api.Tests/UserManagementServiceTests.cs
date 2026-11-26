using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Admin;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.Api.Tests;

public sealed class UserManagementServiceTests : IdentityTestBase
{
    private UserManagementService Service => new(Db, UserManager, RoleManager, TestCheckout.Emails(Db));

    [Fact]
    public async Task CreateUser_TrimsInput_AndLinksRoleThroughUserRolesTable()
    {
        var created = await Service.CreateAsync(Guid.NewGuid(), new CreateUserRequest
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

        var badRole = await Assert.ThrowsAsync<RequestValidationException>(() => Service.CreateAsync(Guid.NewGuid(), new CreateUserRequest
        {
            DisplayName = "Someone", Email = "someone@example.com", Password = Password, Role = "SuperUser",
        }));
        var duplicate = await Assert.ThrowsAsync<RequestValidationException>(() => Service.CreateAsync(Guid.NewGuid(), new CreateUserRequest
        {
            DisplayName = "Someone", Email = "taken@example.com", Password = Password, Role = AppRoles.Editor,
        }));

        Assert.True(badRole.Errors.ContainsKey("Role"));
        Assert.True(duplicate.Errors.ContainsKey(nameof(CreateUserRequest.Email)));
        Assert.False(await Db.Users.AnyAsync(user => user.Email == "someone@example.com"));
    }

    [Fact]
    public async Task CreateUser_AcceptsEditor()
    {
        var created = await Service.CreateAsync(Guid.NewGuid(), new CreateUserRequest
        {
            DisplayName = "Catalog Editor", Email = "editor@example.com", Password = Password, Role = AppRoles.Editor,
        });

        Assert.Equal(AppRoles.Editor, created.Role);
        Assert.Equal([AppRoles.Editor], created.Roles);
    }

    [Fact]
    public async Task CreateUser_RejectsCustomerRole_BecauseCustomersRegisterThemselves()
    {
        var error = await Assert.ThrowsAsync<RequestValidationException>(() => Service.CreateAsync(Guid.NewGuid(), new CreateUserRequest
        {
            DisplayName = "Shopper", Email = "shopper@example.com", Password = Password, Role = AppRoles.Customer,
        }));

        Assert.True(error.Errors.ContainsKey("Role"));
        Assert.False(await Db.Users.AnyAsync(user => user.Email == "shopper@example.com"));
    }

    [Fact]
    public async Task GetRoles_MarksOnlyStaffRolesAsAssignable()
    {
        var roles = await Service.GetRolesAsync();

        Assert.True(roles.Single(r => r.Name == AppRoles.Admin).IsAssignable);
        Assert.True(roles.Single(r => r.Name == AppRoles.Editor).IsAssignable);
        Assert.False(roles.Single(r => r.Name == AppRoles.Customer).IsAssignable);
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
        var editor = await CreateUserAsync("editor@example.com", AppRoles.Editor);
        var stampBefore = editor.SecurityStamp;

        var promoted = await Service.ChangeRoleAsync(admin.Id, editor.Id, AppRoles.Admin);

        Assert.Equal([AppRoles.Admin], promoted.Roles);
        var reloaded = await UserManager.FindByIdAsync(editor.Id.ToString());
        Assert.NotEqual(stampBefore, reloaded!.SecurityStamp);

        var demoted = await Service.ChangeRoleAsync(admin.Id, editor.Id, AppRoles.Editor);
        Assert.Equal([AppRoles.Editor], demoted.Roles);
    }

    [Fact]
    public async Task ChangeRole_KeepsCustomersAndStaffSeparate()
    {
        var admin = await CreateUserAsync("admin@example.com", AppRoles.Admin);
        var shopper = await CreateUserAsync("shopper@example.com");
        var editor = await CreateUserAsync("editor@example.com", AppRoles.Editor);

        // A customer can't be promoted to staff...
        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ChangeRoleAsync(admin.Id, shopper.Id, AppRoles.Editor));
        // ...and staff can't be turned into customers.
        var toCustomer = await Assert.ThrowsAsync<RequestValidationException>(() => Service.ChangeRoleAsync(admin.Id, editor.Id, AppRoles.Customer));

        Assert.True(toCustomer.Errors.ContainsKey("Role"));
        Assert.True(await UserManager.IsInRoleAsync(shopper, AppRoles.Customer));
        Assert.True(await UserManager.IsInRoleAsync(editor, AppRoles.Editor));
    }

    [Fact]
    public async Task ChangeRole_RejectsChangingOwnRole()
    {
        var admin = await CreateUserAsync("admin@example.com", AppRoles.Admin);
        await CreateUserAsync("other.admin@example.com", AppRoles.Admin);

        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ChangeRoleAsync(admin.Id, admin.Id, AppRoles.Editor));
        Assert.True(await UserManager.IsInRoleAsync(admin, AppRoles.Admin));
    }

    [Fact]
    public async Task ChangeRole_AndDeactivate_KeepAtLeastOneActiveAdmin()
    {
        var lastAdmin = await CreateUserAsync("admin@example.com", AppRoles.Admin);
        // An inactive admin doesn't count as someone who can still manage the store.
        await CreateUserAsync("inactive.admin@example.com", AppRoles.Admin, isActive: false);
        var callerId = Guid.NewGuid();

        await Assert.ThrowsAsync<BusinessRuleException>(() => Service.ChangeRoleAsync(callerId, lastAdmin.Id, AppRoles.Editor));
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
    public async Task UpdateDetails_TrimsNameAndKeepsEmail()
    {
        var first = await CreateUserAsync("first@example.com");

        var updated = await Service.UpdateDetailsAsync(first.Id, new UpdateUserRequest { DisplayName = "  First Person " });
        Assert.Equal("First Person", updated.DisplayName);
        Assert.Equal("first@example.com", updated.Email);
    }

    [Fact]
    public async Task Operations_ThrowNotFound_ForMissingUser()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => Service.ChangeRoleAsync(Guid.NewGuid(), Guid.NewGuid(), AppRoles.Admin));
        Assert.Null(await Service.GetAsync(Guid.NewGuid()));
    }
}
