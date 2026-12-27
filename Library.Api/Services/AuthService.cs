using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;

namespace Library.Services;

public interface IAuthService
{
    Task<RegisteredUser> RegisterAsync(RegisterRequest request, CancellationToken ct);
    Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct);
}

public sealed class AuthService(LibraryDb db, IPasswordHasher<User> hasher,
    SigningCredentials signing, TimeProvider clock) : IAuthService
{
    public async Task<RegisteredUser> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var user = new User
        {
            Name = request.Name.Trim(),
            Email = request.Email.Trim().ToLowerInvariant(),
            CreatedAt = clock.GetUtcNow().UtcDateTime
        };
        user.PasswordHash = hasher.HashPassword(user, request.Password);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (await db.Users.AnyAsync(x => x.Email == user.Email, ct))
            throw new ConflictException("Email уже занят.");

        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(user.Id, user.Email, user.Name, user.Role, user.IsActive, user.CreatedAt);
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Email == email && x.IsActive, ct);
        if (user == null || hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password)
            == PasswordVerificationResult.Failed) throw new LoginException();

        var token = new JwtSecurityToken("library", "library-api",
            [new Claim("sub", user.Id.ToString()), new Claim("role", user.Role)],
            expires: DateTime.UtcNow.AddHours(2), signingCredentials: signing);
        return new(new JwtSecurityTokenHandler().WriteToken(token),
            new UserInfo(user.Id, user.Email, user.Name, user.Role));
    }
}
