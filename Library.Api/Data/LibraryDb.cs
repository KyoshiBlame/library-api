using Microsoft.EntityFrameworkCore;

namespace Library.Data;

public sealed class LibraryDb(DbContextOptions<LibraryDb> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder builder) =>
        builder.Properties<DateTime>().HaveConversion<UtcConverter>();

    private sealed class UtcConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(
        value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public DbSet<User> Users => Set<User>();
    public DbSet<Book> Books => Set<Book>();
    public DbSet<Author> Authors => Set<Author>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Loan> Loans => Set<Loan>();
    public DbSet<Reservation> Reservations => Set<Reservation>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<User>().HasIndex(x => x.Email).IsUnique();
        model.Entity<User>().ToTable(t => t.HasCheckConstraint("CK_Role", "Role IN ('READER','LIBRARIAN')"));
        model.Entity<Author>().HasIndex(x => x.Name).IsUnique();
        model.Entity<Category>().HasIndex(x => x.Name).IsUnique();
        model.Entity<Book>().HasIndex(x => x.Isbn).IsUnique();
        model.Entity<Book>().ToTable(t => t.HasCheckConstraint("CK_Stock", "AvailableCopies BETWEEN 0 AND TotalCopies"));
        model.Entity<Book>().HasMany(x => x.Authors).WithMany().UsingEntity("book_authors");
        model.Entity<Book>().HasMany(x => x.Categories).WithMany().UsingEntity("book_categories");

        model.Entity<Loan>().HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        model.Entity<Loan>().Property(x => x.Status).HasConversion<string>();
        model.Entity<Loan>().HasIndex(x => new { x.UserId, x.Status, x.DueAt });
        var reservations = model.Entity<Reservation>();
        reservations.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        reservations.Property(x => x.Status).HasConversion<string>();
        reservations.HasIndex(x => new { x.Status, x.ExpiresAt });
        reservations.HasIndex(x => new { x.BookId, x.Status, x.CreatedAt });
        reservations.HasIndex(x => new { x.UserId, x.BookId }).IsUnique()
            .HasFilter("Status IN ('WAITING','READY')");

        model.Entity<Category>().HasData(new Category { Id = 1, Name = "Классика" },
            new Category { Id = 2, Name = "Фантастика" }, new Category { Id = 3, Name = "Наука" });
        model.Entity<Author>().HasData(new Author { Id = 1, Name = "Михаил Булгаков" },
            new Author { Id = 2, Name = "Жюль Верн" });
    }
}
