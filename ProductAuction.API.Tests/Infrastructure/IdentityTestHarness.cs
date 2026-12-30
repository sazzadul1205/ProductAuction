using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using ProductAuction.API.Data;

namespace ProductAuction.API.Tests.Infrastructure;

public sealed class IdentityTestHarness : IDisposable
{
    public ServiceProvider ServiceProvider { get; }
    private readonly IServiceScope _scope;

    public AppDbContext Db { get; }
    public UserManager<IdentityUser> UserManager { get; }
    public RoleManager<IdentityRole> RoleManager { get; }

    public IdentityTestHarness(string? dbName = null)
    {
        dbName ??= Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddDbContext<AppDbContext>(o =>
            o.UseInMemoryDatabase(dbName)
             .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        services.AddIdentityCore<IdentityUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        ServiceProvider = services.BuildServiceProvider();
        _scope = ServiceProvider.CreateScope();
        Db = _scope.ServiceProvider.GetRequiredService<AppDbContext>();
        UserManager = _scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        RoleManager = _scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    }

    public async Task<IdentityRole> EnsureRoleAsync(string roleName)
    {
        var existing = await RoleManager.FindByNameAsync(roleName);
        if (existing != null) return existing;

        var role = new IdentityRole(roleName);
        var result = await RoleManager.CreateAsync(role);
        if (!result.Succeeded)
            throw new InvalidOperationException($"Failed to create role '{roleName}': {string.Join(", ", result.Errors.Select(e => e.Description))}");
        return role;
    }

    public async Task<IdentityUser> CreateUserAsync(
        string email,
        string password = "Test@1234!",
        string? userName = null,
        params string[] roles)
    {
        var user = new IdentityUser
        {
            UserName = userName ?? email,
            Email = email,
            EmailConfirmed = true
        };

        var createResult = await UserManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
            throw new InvalidOperationException($"Failed to create user '{email}': {string.Join(", ", createResult.Errors.Select(e => e.Description))}");

        foreach (var role in roles)
        {
            await EnsureRoleAsync(role);
            var addRoleResult = await UserManager.AddToRoleAsync(user, role);
            if (!addRoleResult.Succeeded)
                throw new InvalidOperationException($"Failed to assign role '{role}' to '{email}': {string.Join(", ", addRoleResult.Errors.Select(e => e.Description))}");
        }

        return user;
    }

    public void Dispose()
    {
        _scope.Dispose();
        ServiceProvider.Dispose();
    }
}
