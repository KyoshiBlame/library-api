using System.ComponentModel.DataAnnotations;

namespace Library.Contracts;

public record RegisterRequest(
    [Required, EmailAddress, MaxLength(254)] string Email,
    [Required, StringLength(256, MinimumLength = 8)] string Password,
    [Required, MaxLength(120)] string Name);

public record LoginRequest([Required] string Email, [Required, MaxLength(256)] string Password);
public record RegisteredUser(int Id, string Email, string Name, string Role, bool IsActive, DateTime CreatedAt);
public record UserInfo(int Id, string Email, string Name, string Role);
public record LoginResponse(string Token, UserInfo User);
