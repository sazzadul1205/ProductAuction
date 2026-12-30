using ProductAuction.API.DTOs.Role;
using ProductAuction.API.Services;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Services;

public class RoleServiceTests
{
    [Fact]
    public async Task GetRolesAsync_HidesSuperAdminFromNonSuperAdmin()
    {
        using var harness = new IdentityTestHarness();
        await harness.EnsureRoleAsync("Admin");
        await harness.EnsureRoleAsync("Super Admin");
        await harness.EnsureRoleAsync("Moderator");
        await harness.CreateUserAsync("mod@test.com", roles: "Moderator");

        var service = new RoleService(harness.RoleManager, harness.UserManager);

        var superView = JsonBody.ToElement((await service.GetRolesAsync(isSuperAdmin: true)).Body).GetProperty("data");
        Assert.Equal(3, superView.GetArrayLength());

        var adminView = JsonBody.ToElement((await service.GetRolesAsync(isSuperAdmin: false)).Body).GetProperty("data");
        Assert.Equal(2, adminView.GetArrayLength());
        Assert.DoesNotContain(adminView.EnumerateArray(), r => r.GetProperty("Name").GetString() == "Super Admin");
    }

    [Fact]
    public async Task GetRoleAsync_GuardsSuperAdminAndMissingRoles()
    {
        using var harness = new IdentityTestHarness();
        var superRole = await harness.EnsureRoleAsync("Super Admin");
        var service = new RoleService(harness.RoleManager, harness.UserManager);

        Assert.Equal(404, (await service.GetRoleAsync("missing-id", true)).StatusCode);
        Assert.Equal(404, (await service.GetRoleAsync(superRole.Id, isSuperAdmin: false)).StatusCode);
        Assert.Equal(200, (await service.GetRoleAsync(superRole.Id, isSuperAdmin: true)).StatusCode);
    }

    [Fact]
    public async Task CreateRoleAsync_CreatesNewRoleAndRejectsDuplicates()
    {
        using var harness = new IdentityTestHarness();
        var service = new RoleService(harness.RoleManager, harness.UserManager);

        var created = await service.CreateRoleAsync(new CreateRoleDto { Name = "  Support  " });
        Assert.Equal(201, created.StatusCode);
        Assert.True(await harness.RoleManager.RoleExistsAsync("Support"));

        var dup = await service.CreateRoleAsync(new CreateRoleDto { Name = "Support" });
        Assert.Equal(409, dup.StatusCode);
    }

    [Fact]
    public async Task UpdateRoleAsync_ProtectsSystemRolesRejectsDuplicatesAndRenamesCustomRole()
    {
        using var harness = new IdentityTestHarness();
        var adminRole = await harness.EnsureRoleAsync("Admin");
        var custom1 = await harness.EnsureRoleAsync("Custom1");
        await harness.EnsureRoleAsync("Custom2");
        var service = new RoleService(harness.RoleManager, harness.UserManager);

        Assert.Equal(404, (await service.UpdateRoleAsync("missing", new UpdateRoleDto { Name = "X" })).StatusCode);
        Assert.Equal(400, (await service.UpdateRoleAsync(adminRole.Id, new UpdateRoleDto { Name = "Renamed" })).StatusCode);
        Assert.Equal(409, (await service.UpdateRoleAsync(custom1.Id, new UpdateRoleDto { Name = "Custom2" })).StatusCode);

        var ok = await service.UpdateRoleAsync(custom1.Id, new UpdateRoleDto { Name = "RenamedCustom" });
        Assert.Equal(200, ok.StatusCode);
        Assert.True(await harness.RoleManager.RoleExistsAsync("RenamedCustom"));
    }

    [Fact]
    public async Task DeleteRoleAsync_ProtectsSystemRolesAndAssignedRoles()
    {
        using var harness = new IdentityTestHarness();
        var buyerRole = await harness.EnsureRoleAsync("Buyer");
        var usedRole = await harness.EnsureRoleAsync("Auditor");
        var freeRole = await harness.EnsureRoleAsync("Temp");
        await harness.CreateUserAsync("aud@test.com", roles: "Auditor");
        var service = new RoleService(harness.RoleManager, harness.UserManager);

        Assert.Equal(404, (await service.DeleteRoleAsync("missing")).StatusCode);
        Assert.Equal(400, (await service.DeleteRoleAsync(buyerRole.Id)).StatusCode);
        Assert.Equal(400, (await service.DeleteRoleAsync(usedRole.Id)).StatusCode);

        var ok = await service.DeleteRoleAsync(freeRole.Id);
        Assert.Equal(200, ok.StatusCode);
        Assert.False(await harness.RoleManager.RoleExistsAsync("Temp"));
    }
}
