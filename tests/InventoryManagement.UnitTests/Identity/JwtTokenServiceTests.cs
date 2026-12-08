using System.IdentityModel.Tokens.Jwt;
using Identity.Domain.Entities;
using Identity.Infrastructure.Security;
using Microsoft.Extensions.Configuration;

namespace InventoryManagement.UnitTests.Identity;

public class JwtTokenServiceTests
{
    [Fact]
    public void GenerateAccessToken_IncludesCurrentSecurityStamp()
    {
        // Arrange
        var configuration = new ConfigurationManager();
        configuration["Jwt:SecretKey"] = new string('k', 64);
        configuration["Jwt:Issuer"] = "InventoryManagement.Api";
        configuration["Jwt:Audience"] = "InventoryManagement.Client";

        var user = new User
        {
            UserName = "jane.doe",
            Email = "jane.doe@example.com",
            PasswordHash = "hash",
            SecurityStamp = "current-stamp"
        };

        var service = new JwtTokenService(configuration);

        // Act
        var accessToken = service.GenerateAccessToken(user, [], []);
        var token = new JwtSecurityTokenHandler()
            .ReadJwtToken(accessToken.AccessToken);

        // Assert
        Assert.Equal(
            "current-stamp",
            token.Claims.Single(claim => claim.Type == "sstamp").Value);
    }

    [Fact]
    public void ChangePassword_RotatesSecurityStampAndUpdatesPassword()
    {
        // Arrange
        var user = new User
        {
            PasswordHash = "old-hash",
            SecurityStamp = "old-stamp"
        };

        // Act
        user.ChangePassword("new-hash");

        // Assert
        Assert.Equal("new-hash", user.PasswordHash);
        Assert.NotEqual("old-stamp", user.SecurityStamp);
        Assert.False(string.IsNullOrWhiteSpace(user.SecurityStamp));
        Assert.NotNull(user.UpdatedUtc);
    }
}
