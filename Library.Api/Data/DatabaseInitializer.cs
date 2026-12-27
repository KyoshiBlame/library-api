using Microsoft.AspNetCore.Identity;

namespace Library.Data;

public sealed class DatabaseInitializer(LibraryDb db, IPasswordHasher<User> hasher,
    IConfiguration config, TimeProvider clock)
{
    public async Task InitializeAsync(CancellationToken ct)
    {
        await db.Database.MigrateAsync(ct);
        var password = config["Librarian:Password"];
        if (string.IsNullOrWhiteSpace(password)) return;

        var email = (config["Librarian:Email"] ?? "admin@example.org").Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email, ct)) return;
        var admin = new User
        {
            Email = email, Name = "Библиотекарь", Role = Roles.Librarian,
            CreatedAt = clock.GetUtcNow().UtcDateTime
        };
        admin.PasswordHash = hasher.HashPassword(admin, password);
        db.Users.Add(admin);
        await db.SaveChangesAsync(ct);
    }
}
