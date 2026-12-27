namespace Library.Services;

public sealed class ReaderPolicy(LibraryDb db)
{
    private const int LoanLimit = 5;

    public async Task CheckAsync(int userId, DateTime now, bool borrowing, CancellationToken ct)
    {
        var loans = db.Loans.Where(l => l.UserId == userId && l.ReturnedAt == null);
        if (await loans.AnyAsync(l => l.DueAt < now, ct))
            throw new ConflictException("Сначала верните просроченные книги.");
        if (borrowing && await loans.CountAsync(ct) >= LoanLimit)
            throw new ConflictException($"Лимит в {LoanLimit} выдач исчерпан.");
    }
}
