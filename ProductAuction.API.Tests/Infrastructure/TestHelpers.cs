using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using System.Text.Json;

namespace ProductAuction.API.Tests.Infrastructure;

public static class ActionResultHelper
{
    public static (int StatusCode, object? Body) Unwrap(IActionResult result)
    {
        if (result is ForbidResult)
            return (403, null);
        var obj = Assert.IsAssignableFrom<ObjectResult>(result);
        return (obj.StatusCode ?? 200, obj.Value);
    }
}

public static class TestFiles
{
    public static IFormFile CreateFile(string name = "file.jpg", byte[]? content = null, string contentType = "image/jpeg")
    {
        content ??= new byte[] { 1, 2, 3, 4 };
        var stream = new MemoryStream(content);
        return new FormFile(stream, 0, stream.Length, name, name)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }
}

public static class JsonBody
{
    public static JsonElement ToElement(object? body) =>
        JsonSerializer.SerializeToElement(body);
}

public static class ControllerTestHelper
{
    public static void SetUser(ControllerBase controller, string? userId, string? email = null, params string[] roles)
    {
        var claims = new List<Claim>();
        if (userId != null)
            claims.Add(new Claim(ClaimTypes.NameIdentifier, userId));
        if (email != null)
            claims.Add(new Claim(ClaimTypes.Email, email));
        foreach (var role in roles)
            claims.Add(new Claim(ClaimTypes.Role, role));

        var identity = userId != null || email != null || roles.Length > 0
            ? new ClaimsIdentity(claims, "TestAuth")
            : new ClaimsIdentity();

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identity)
            }
        };
    }
}

public sealed class SignalingScopeFactory : IServiceScopeFactory
{
    private readonly IServiceScopeFactory _inner;
    private readonly TaskCompletionSource<bool> _firstCycleDone = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _scopeCount;

    public SignalingScopeFactory(IServiceScopeFactory inner)
    {
        _inner = inner;
    }

    public Task FirstCycleCompleted => _firstCycleDone.Task;

    public IServiceScope CreateScope()
    {
        var innerScope = _inner.CreateScope();
        var isFirst = Interlocked.Increment(ref _scopeCount) == 1;
        return new SignalingScope(innerScope, isFirst ? () => _firstCycleDone.TrySetResult(true) : null);
    }

    private sealed class SignalingScope : IServiceScope
    {
        private readonly IServiceScope _inner;
        private readonly Action? _onDispose;

        public SignalingScope(IServiceScope inner, Action? onDispose)
        {
            _inner = inner;
            _onDispose = onDispose;
        }

        public IServiceProvider ServiceProvider => _inner.ServiceProvider;

        public void Dispose()
        {
            _inner.Dispose();
            _onDispose?.Invoke();
        }
    }
}
