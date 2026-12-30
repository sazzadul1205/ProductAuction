using Microsoft.Extensions.Configuration;
using ProductAuction.API.Services;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace ProductAuction.API.Tests.Services;

public class JwtTokenServiceTests
{
    private static JwtTokenService CreateService()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = "ThisIsASecretKeyForTestingPurposesOnly123456!",
                ["Jwt:Issuer"] = "TestIssuer",
                ["Jwt:Audience"] = "TestAudience"
            })
            .Build();
        return new JwtTokenService(config);
    }

    [Fact]
    public void GenerateAccessToken_ContainsExpectedIssuerAudienceClaimsAndExpiry()
    {
        var service = CreateService();
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "user-123"),
            new Claim(ClaimTypes.Email, "user@example.com"),
            new Claim(ClaimTypes.Role, "Buyer")
        };

        var before = DateTime.UtcNow.AddHours(2).AddMinutes(-1);
        var tokenString = service.GenerateAccessToken(claims);
        var after = DateTime.UtcNow.AddHours(2).AddMinutes(1);

        var handler = new JwtSecurityTokenHandler();
        var jwt = handler.ReadJwtToken(tokenString);

        Assert.Equal("TestIssuer", jwt.Issuer);
        Assert.Contains("TestAudience", jwt.Audiences);
        Assert.Equal("user-123", jwt.Claims.First(c => c.Type == ClaimTypes.NameIdentifier).Value);
        Assert.Equal("user@example.com", jwt.Claims.First(c => c.Type == ClaimTypes.Email).Value);
        Assert.Equal("Buyer", jwt.Claims.First(c => c.Type == ClaimTypes.Role).Value);
        Assert.InRange(jwt.ValidTo, before, after);
    }

    [Fact]
    public void GenerateRefreshToken_ReturnsUnique64ByteBase64Tokens()
    {
        var service = CreateService();

        var t1 = service.GenerateRefreshToken();
        var t2 = service.GenerateRefreshToken();

        Assert.False(string.IsNullOrWhiteSpace(t1));
        Assert.False(string.IsNullOrWhiteSpace(t2));
        Assert.NotEqual(t1, t2);
        Assert.Equal(64, Convert.FromBase64String(t1).Length);
        Assert.Equal(64, Convert.FromBase64String(t2).Length);
    }
}
