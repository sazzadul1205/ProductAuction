using Microsoft.AspNetCore.Identity;
using ProductAuction.API.Common;
using ProductAuction.API.DTOs.Role;

namespace ProductAuction.API.Services.Interfaces
{
    public interface IRoleService
    {
        Task<ServiceResult> GetRolesAsync(bool isSuperAdmin);
        Task<ServiceResult> GetRoleAsync(string id, bool isSuperAdmin);
        Task<ServiceResult> CreateRoleAsync(CreateRoleDto dto);
        Task<ServiceResult> UpdateRoleAsync(string id, UpdateRoleDto dto);
        Task<ServiceResult> DeleteRoleAsync(string id);
    }
}
