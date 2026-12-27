using System.Text.RegularExpressions;
using Library.Integrations;
using Microsoft.Data.Sqlite;

namespace Library.Services;

public interface IBookService
{
    Task<CatalogPage> SearchAsync(CatalogQuery filter, CancellationToken ct);
    Task<BookResponse> CreateAsync(CreateBookRequest request, CancellationToken ct);
    Task<BookResponse> UpdateAsync(int id, UpdateBookRequest request, CancellationToken ct);
}

public sealed class BookService(LibraryDb db, ReservationQueue queue, IOpenLibraryClient source,
    TimeProvider clock) : IBookService
{
    private IQueryable<Book> Books => db.Books.Include(b => b.Authors).Include(b => b.Categories).AsSplitQuery();

    public async Task<CatalogPage> SearchAsync(CatalogQuery filter, CancellationToken ct)
    {
        await queue.RefreshAsync(ct);
        var query = Books.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            // SQLite lower() only handles ASCII by default.
            var connection = (SqliteConnection)db.Database.GetDbConnection();
            connection.CreateFunction<string?, string?>("lower", s => s?.ToLowerInvariant(), isDeterministic: true);
            var term = filter.Search.Trim().ToLowerInvariant();
            query = query.Where(b => b.Title.ToLower().Contains(term) ||
                (b.Description != null && b.Description.ToLower().Contains(term)));
        }
        if (filter.Isbn != null)
        {
            var code = Normalize(filter.Isbn);
            query = query.Where(b => b.Isbn == code);
        }
        if (filter.CategoryId.HasValue)
            query = query.Where(b => b.Categories.Any(c => c.Id == filter.CategoryId));
        if (filter.AuthorId.HasValue)
            query = query.Where(b => b.Authors.Any(a => a.Id == filter.AuthorId));
        if (filter.Available.HasValue)
            query = query.Where(b => (b.AvailableCopies > 0) == filter.Available);

        var total = await query.CountAsync(ct);
        var books = await query.OrderBy(b => b.Id).Skip((filter.Page - 1) * filter.Limit)
            .Take(filter.Limit).ToListAsync(ct);
        return new(books.Select(BookResponse.From).ToArray(), total, filter.Page, filter.Limit);
    }

    public async Task<BookResponse> CreateAsync(CreateBookRequest request, CancellationToken ct)
    {
        var isbn = request.Isbn == null ? null : Normalize(request.Isbn);
        Edition? edition = null;
        if (isbn != null)
        {
            await CheckIsbnAsync(isbn, ct);
            edition = await source.LookupAsync(isbn, ct);
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (isbn != null) await CheckIsbnAsync(isbn, ct);
        var book = new Book
        {
            Isbn = isbn,
            Title = edition?.Title ?? request.Title!.Trim(),
            Description = edition == null ? request.Description : edition.Description,
            PublicationYear = edition == null ? request.PublicationYear : edition.Year,
            CreatedAt = clock.GetUtcNow().UtcDateTime,
            Authors = edition == null ? await ResolveAsync(db.Authors, request.AuthorIds, ct)
                : await ImportAuthorsAsync(edition.Authors, ct),
            Categories = await ResolveAsync(db.Categories, request.CategoryIds, ct)
        };
        book.Resize(request.TotalCopies!.Value);
        db.Books.Add(book);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return BookResponse.From(book);
    }

    public async Task<BookResponse> UpdateAsync(int id, UpdateBookRequest request, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        await queue.ExpireAsync(id, now, ct);
        var book = await Books.SingleOrDefaultAsync(b => b.Id == id, ct)
            ?? throw new MissingException("Книга не найдена.");
        book.Resize(request.TotalCopies!.Value);
        book.Title = request.Title.Trim();
        book.Description = request.Description;
        book.PublicationYear = request.PublicationYear;
        book.Authors = await ResolveAsync(db.Authors, request.AuthorIds, ct);
        book.Categories = await ResolveAsync(db.Categories, request.CategoryIds, ct);
        await queue.AllocateAsync(book, now, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return BookResponse.From(book);
    }

    private async Task<List<Author>> ImportAuthorsAsync(string[] names, CancellationToken ct)
    {
        var known = await db.Authors.Where(a => names.Contains(a.Name)).ToDictionaryAsync(a => a.Name, ct);
        return names.Select(name => known.TryGetValue(name, out var author) ? author : new Author { Name = name }).ToList();
    }

    private static async Task<List<T>> ResolveAsync<T>(DbSet<T> set, int[] ids, CancellationToken ct) where T : class
    {
        if (ids.Length == 0) return [];
        var keys = ids.Distinct().ToArray();
        var items = await set.Where(x => keys.Contains(EF.Property<int>(x, "Id"))).ToListAsync(ct);
        if (items.Count != keys.Length) throw new ValidationException("Неизвестный автор или категория.");
        return items;
    }

    private async Task CheckIsbnAsync(string isbn, CancellationToken ct)
    {
        if (await db.Books.AnyAsync(b => b.Isbn == isbn, ct))
            throw new ConflictException("ISBN уже есть в каталоге.");
    }

    private static string Normalize(string isbn)
    {
        var value = isbn.Replace("-", "").Replace(" ", "").ToUpperInvariant();
        if (!Regex.IsMatch(value, @"\A(?:[0-9]{9}[0-9X]|[0-9]{13})\z"))
            throw new ValidationException("Ожидается ISBN-10 или ISBN-13.");
        return value;
    }
}
