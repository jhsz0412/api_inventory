using System.Text.Json.Serialization;

namespace Identity.Application.DTOs.Users;

public sealed class SessionTokens(LoginResponse response, string refreshToken)
{
    public LoginResponse Response { get; } = response;

    [JsonIgnore]
    public string RefreshToken { get; } = refreshToken;
}
