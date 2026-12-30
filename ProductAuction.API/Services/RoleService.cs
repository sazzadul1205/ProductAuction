using ProductAuction.API.Services.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ProductAuction.API.Common;
using ProductAuction.API.DTOs.Role;

namespace ProductAuction.API.Services
{
    public class RoleService : IRoleService
    {
        private static readonly HashSet<string> ProtectedRoles = new(StringComparer.OrdinalIgnoreCase)
        {
            "Admin", "Super Admin", "Buyer", "Seller"
        };

        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly UserManager<IdentityUser> _userManager;

        public RoleService(RoleManager<IdentityRole> roleManager, UserManager<IdentityUser> userManager)
        {
            _roleManager = roleManager;
            _userManager = userManager;
        }

        private static bool IsProtected(string? name) => name != null && ProtectedRoles.Contains(name);

        public async Task<ServiceResult> GetRolesAsync(bool isSuperAdmin)
        {
            var roles = await _roleManager.Roles.OrderBy(r => r.Name).ToListAsync();
            if (!isSuperAdmin)
                roles = roles.Where(r => !string.Equals(r.Name, "Super Admin", StringComparison.OrdinalIgnoreCase)).ToList();

            var result = new List<RoleDto>(roles.Count);
            foreach (var r in roles)
            {
                var usersInRole = await _userManager.GetUsersInRoleAsync(r.Name!);
                result.Add(new RoleDto
                {
                    Id = r.Id,
                    Name = r.Name ?? "",
                    IsSystem = IsProtected(r.Name),
                    UserCount = usersInRole.Count
                });
            }

            return ServiceResult.Ok(new
            {
                status = 200,
                message = "Roles retrieved successfully.",
                data = result
            });
        }

        public async Task<ServiceResult> GetRoleAsync(string id, bool isSuperAdmin)
        {
            var role = await _roleManager.FindByIdAsync(id);
            if (role == null)
            {
                return ServiceResult.NotFound(new { status = 404, message = "Role not found." });
            }
            if (!isSuperAdmin && string.Equals(role.Name, "Super Admin", StringComparison.OrdinalIgnoreCase))
            {
                return ServiceResult.NotFound(new { status = 404, message = "Role not found." });
            }

            var usersInRole = await _userManager.GetUsersInRoleAsync(role.Name!);

            return ServiceResult.Ok(new
            {
                status = 200,
                message = "Role retrieved successfully.",
                data = new RoleDto
                {
                    Id = role.Id,
                    Name = role.Name ?? "",
                    IsSystem = IsProtected(role.Name),
                    UserCount = usersInRole.Count
                }
            });
        }

        public async Task<ServiceResult> CreateRoleAsync(CreateRoleDto dto)
        {
            var name = dto.Name.Trim();

            if (await _roleManager.RoleExistsAsync(name))
            {
                return ServiceResult.Conflict(new { status = 409, message = "Role already exists." });
            }

            var res = await _roleManager.CreateAsync(new IdentityRole(name));
            if (!res.Succeeded)
            {
                return ServiceResult.BadRequest(new
                {
                    status = 400,
                    message = "Failed to create role.",
                    errors = res.Errors.Select(e => e.Description)
                });
            }

            var role = await _roleManager.FindByNameAsync(name);

            return new ServiceResult { StatusCode = 201, Body = new
            {
                status = 201,
                message = "Role created successfully.",
                data = new RoleDto
                {
                    Id = role!.Id,
                    Name = role.Name ?? name,
                    IsSystem = IsProtected(name),
                    UserCount = 0
                }
            } };
        }

        public async Task<ServiceResult> UpdateRoleAsync(string id, UpdateRoleDto dto)
        {
            var role = await _roleManager.FindByIdAsync(id);
            if (role == null)
            {
                return ServiceResult.NotFound(new { status = 404, message = "Role not found." });
            }

            if (IsProtected(role.Name))
            {
                return ServiceResult.BadRequest(new
                {
                    status = 400,
                    message = "Admin, Super Admin, Buyer, and Seller roles cannot be renamed."
                });
            }

            var name = dto.Name.Trim();
            var existing = await _roleManager.FindByNameAsync(name);
            if (existing != null && existing.Id != id)
            {
                return ServiceResult.Conflict(new { status = 409, message = "Role name already in use." });
            }

            role.Name = name;
            role.NormalizedName = _roleManager.NormalizeKey(name);

            var res = await _roleManager.UpdateAsync(role);
            if (!res.Succeeded)
            {
                return ServiceResult.BadRequest(new
                {
                    status = 400,
                    message = "Failed to update role.",
                    errors = res.Errors.Select(e => e.Description)
                });
            }

            return ServiceResult.Ok(new { status = 200, message = "Role updated successfully." });
        }

        public async Task<ServiceResult> DeleteRoleAsync(string id)
        {
            var role = await _roleManager.FindByIdAsync(id);
            if (role == null)
            {
                return ServiceResult.NotFound(new { status = 404, message = "Role not found." });
            }

            if (IsProtected(role.Name))
            {
                return ServiceResult.BadRequest(new
                {
                    status = 400,
                    message = "Admin, Super Admin, Buyer, and Seller roles cannot be deleted."
                });
            }

            var usersInRole = await _userManager.GetUsersInRoleAsync(role.Name!);
            if (usersInRole.Count > 0)
            {
                return ServiceResult.BadRequest(new
                {
                    status = 400,
                    message = "Cannot delete a role that is assigned to users."
                });
            }

            var res = await _roleManager.DeleteAsync(role);
            if (!res.Succeeded)
            {
                return ServiceResult.BadRequest(new
                {
                    status = 400,
                    message = "Failed to delete role.",
                    errors = res.Errors.Select(e => e.Description)
                });
            }

            return ServiceResult.Ok(new { status = 200, message = "Role deleted successfully." });
        }
    }
}



