using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductAuction.API.DTOs.Role;
using ProductAuction.API.Services.Interfaces;

namespace ProductAuction.API.Controllers;

[Route("api/admin/roles")]
[ApiController]
[Authorize(Roles = "Admin,Super Admin")]
public class RoleController : ControllerBase
{
    private readonly IRoleService _roleService;

    public RoleController(IRoleService roleService)
    {
        _roleService = roleService;
    }

    [HttpGet]
    public async Task<IActionResult> GetRoles()
    {
        var isSuperAdmin = User.IsInRole("Super Admin");
        var result = await _roleService.GetRolesAsync(isSuperAdmin);
        return StatusCode(result.StatusCode, result.Body);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetRole(string id)
    {
        var isSuperAdmin = User.IsInRole("Super Admin");
        var result = await _roleService.GetRoleAsync(id, isSuperAdmin);
        return StatusCode(result.StatusCode, result.Body);
    }

    [HttpPost]
    public async Task<IActionResult> CreateRole([FromBody] CreateRoleDto dto)
    {
        var result = await _roleService.CreateRoleAsync(dto);
        return StatusCode(result.StatusCode, result.Body);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateRole(string id, [FromBody] UpdateRoleDto dto)
    {
        var result = await _roleService.UpdateRoleAsync(id, dto);
        return StatusCode(result.StatusCode, result.Body);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteRole(string id)
    {
        var result = await _roleService.DeleteRoleAsync(id);
        return StatusCode(result.StatusCode, result.Body);
    }
}
