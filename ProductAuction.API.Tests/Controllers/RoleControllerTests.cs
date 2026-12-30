using Microsoft.AspNetCore.Mvc;
using Moq;
using ProductAuction.API.Common;
using ProductAuction.API.Controllers;
using ProductAuction.API.DTOs.Role;
using ProductAuction.API.Services.Interfaces;
using ProductAuction.API.Tests.Infrastructure;

namespace ProductAuction.API.Tests.Controllers;

public class RoleControllerTests
{
    private readonly Mock<IRoleService> _serviceMock = new();
    private readonly RoleController _controller;

    public RoleControllerTests()
    {
        _controller = new RoleController(_serviceMock.Object);
    }

    [Theory]
    [InlineData("Super Admin", true)]
    [InlineData("Admin", false)]
    public async Task GetRoles_ForwardsIsSuperAdmin(string role, bool expected)
    {
        ControllerTestHelper.SetUser(_controller, "u-1", "u@test.com", role);
        _serviceMock.Setup(s => s.GetRolesAsync(expected)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetRoles());
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetRolesAsync(expected), Times.Once);
    }

    [Theory]
    [InlineData("Super Admin", true)]
    [InlineData("Admin", false)]
    public async Task GetRole_ForwardsIdAndIsSuperAdmin(string role, bool expected)
    {
        ControllerTestHelper.SetUser(_controller, "u-1", "u@test.com", role);
        _serviceMock.Setup(s => s.GetRoleAsync("r-1", expected)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.GetRole("r-1"));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.GetRoleAsync("r-1", expected), Times.Once);
    }

    [Fact]
    public async Task CreateRole_Returns201FromService()
    {
        var dto = new CreateRoleDto { Name = "Support" };
        _serviceMock.Setup(s => s.CreateRoleAsync(dto)).ReturnsAsync(ServiceResult.Created(new { id = "r-2" }));

        var res = Assert.IsType<ObjectResult>(await _controller.CreateRole(dto));
        Assert.Equal(201, res.StatusCode);
        _serviceMock.Verify(s => s.CreateRoleAsync(dto), Times.Once);
    }

    [Fact]
    public async Task UpdateRole_ForwardsIdAndDto()
    {
        var dto = new UpdateRoleDto { Name = "Updated" };
        _serviceMock.Setup(s => s.UpdateRoleAsync("r-1", dto)).ReturnsAsync(ServiceResult.Ok(new { ok = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.UpdateRole("r-1", dto));
        Assert.Equal(200, res.StatusCode);
        _serviceMock.Verify(s => s.UpdateRoleAsync("r-1", dto), Times.Once);
    }

    [Fact]
    public async Task DeleteRole_ForwardsId()
    {
        _serviceMock.Setup(s => s.DeleteRoleAsync("r-1")).ReturnsAsync(ServiceResult.BadRequest(new { err = true }));

        var res = Assert.IsType<ObjectResult>(await _controller.DeleteRole("r-1"));
        Assert.Equal(400, res.StatusCode);
        _serviceMock.Verify(s => s.DeleteRoleAsync("r-1"), Times.Once);
    }
}
