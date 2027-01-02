using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Role;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class RoleControllerTests
{
    [Fact]
    public async Task GetRoles_HidesSuperAdminFromNonSuperAdmin()
    {
        using var harness = new IdentityTestHarness();
        await harness.EnsureRoleAsync("Admin");
        await harness.EnsureRoleAsync("Super Admin");
        await harness.EnsureRoleAsync("Moderator");
        await harness.CreateUserAsync("mod@test.com", roles: "Moderator");

        var controller = new RoleController(harness.RoleManager, harness.UserManager);

        ControllerTestHelper.SetUser(controller, "sa", roles: "Super Admin");
        var superView = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetRoles()).Body).GetProperty("data");
        Assert.Equal(3, superView.GetArrayLength());

        ControllerTestHelper.SetUser(controller, "ad", roles: "Admin");
        var adminView = JsonBody.ToElement(ActionResultHelper.Unwrap(await controller.GetRoles()).Body).GetProperty("data");
        Assert.Equal(2, adminView.GetArrayLength());
        Assert.DoesNotContain(adminView.EnumerateArray(), r => r.GetProperty("Name").GetString() == "Super Admin");
    }

    [Fact]
    public async Task GetRole_GuardsSuperAdminAndMissingRoles()
    {
        using var harness = new IdentityTestHarness();
        var superRole = await harness.EnsureRoleAsync("Super Admin");
        var controller = new RoleController(harness.RoleManager, harness.UserManager);

        ControllerTestHelper.SetUser(controller, "sa", roles: "Super Admin");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.GetRole("missing-id")).StatusCode);
        Assert.Equal(200, ActionResultHelper.Unwrap(await controller.GetRole(superRole.Id)).StatusCode);

        ControllerTestHelper.SetUser(controller, "ad", roles: "Admin");
        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.GetRole(superRole.Id)).StatusCode);
    }

    [Fact]
    public async Task CreateRole_CreatesNewRoleAndRejectsDuplicates()
    {
        using var harness = new IdentityTestHarness();
        var controller = new RoleController(harness.RoleManager, harness.UserManager);

        var (createdStatus, _) = ActionResultHelper.Unwrap(await controller.CreateRole(new CreateRoleDto { Name = "  Support  " }));
        Assert.Equal(201, createdStatus);
        Assert.True(await harness.RoleManager.RoleExistsAsync("Support"));

        var (dupStatus, _) = ActionResultHelper.Unwrap(await controller.CreateRole(new CreateRoleDto { Name = "Support" }));
        Assert.Equal(409, dupStatus);
    }

    [Fact]
    public async Task UpdateRole_ProtectsSystemRolesRejectsDuplicatesAndRenamesCustomRole()
    {
        using var harness = new IdentityTestHarness();
        var adminRole = await harness.EnsureRoleAsync("Admin");
        var custom1 = await harness.EnsureRoleAsync("Custom1");
        await harness.EnsureRoleAsync("Custom2");
        var controller = new RoleController(harness.RoleManager, harness.UserManager);

        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.UpdateRole("missing", new UpdateRoleDto { Name = "X" })).StatusCode);
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.UpdateRole(adminRole.Id, new UpdateRoleDto { Name = "Renamed" })).StatusCode);
        Assert.Equal(409, ActionResultHelper.Unwrap(await controller.UpdateRole(custom1.Id, new UpdateRoleDto { Name = "Custom2" })).StatusCode);

        var (okStatus, _) = ActionResultHelper.Unwrap(await controller.UpdateRole(custom1.Id, new UpdateRoleDto { Name = "RenamedCustom" }));
        Assert.Equal(200, okStatus);
        Assert.True(await harness.RoleManager.RoleExistsAsync("RenamedCustom"));
    }

    [Fact]
    public async Task DeleteRole_ProtectsSystemRolesAndAssignedRoles()
    {
        using var harness = new IdentityTestHarness();
        var buyerRole = await harness.EnsureRoleAsync("Buyer");
        var usedRole = await harness.EnsureRoleAsync("Auditor");
        var freeRole = await harness.EnsureRoleAsync("Temp");
        await harness.CreateUserAsync("aud@test.com", roles: "Auditor");
        var controller = new RoleController(harness.RoleManager, harness.UserManager);

        Assert.Equal(404, ActionResultHelper.Unwrap(await controller.DeleteRole("missing")).StatusCode);
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.DeleteRole(buyerRole.Id)).StatusCode);
        Assert.Equal(400, ActionResultHelper.Unwrap(await controller.DeleteRole(usedRole.Id)).StatusCode);

        var (okStatus, _) = ActionResultHelper.Unwrap(await controller.DeleteRole(freeRole.Id));
        Assert.Equal(200, okStatus);
        Assert.False(await harness.RoleManager.RoleExistsAsync("Temp"));
    }
}
