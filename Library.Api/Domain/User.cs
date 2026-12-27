namespace Library.Domain;

public sealed class User
{
    public int Id { get; set; }
    public required string Email { get; set; }
    public required string Name { get; set; }
    public string PasswordHash { get; set; } = null!;
    public string Role { get; set; } = Roles.Reader;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; }
}
