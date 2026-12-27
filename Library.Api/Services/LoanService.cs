namespace Library.Services;

public interface ILoanService
{
    Task<LoanResponse> BorrowAsync(int bookId, CancellationToken ct);
    Task<ReturnResponse> ReturnAsync(int id, CancellationToken ct);
    Task<List<LoanDetails>> ListAsync(int userId, string? filter, CancellationToken ct);
}

public sealed class LoanService(LibraryDb db, ICurrentUser user, ReservationQueue queue,
    ReaderPolicy policy, TimeProvider clock) : ILoanService
{
    public async Task<LoanResponse> BorrowAsync(int bookId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        await queue.ExpireAsync(bookId, now, ct);
        var book = await db.Books.FindAsync([bookId], ct) ?? throw new MissingException("Книга не найдена.");
        await policy.CheckAsync(user.Id, now, borrowing: true, ct);
        var hold = await db.Reservations.SingleOrDefaultAsync(r => r.UserId == user.Id &&
            r.BookId == bookId && r.Status == ReservationStatus.READY, ct);
        if (hold == null) book.TakeCopy();
        else hold.Fulfill();

        var loan = new Loan(user.Id, bookId, now);
        db.Loans.Add(loan);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(loan.Id, bookId, user.Id, loan.BorrowedAt, loan.DueAt, loan.Status);
    }

    public async Task<ReturnResponse> ReturnAsync(int id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var loan = await db.Loans.Include(l => l.Book).SingleOrDefaultAsync(l => l.Id == id, ct)
            ?? throw new MissingException("Выдача не найдена.");
        user.RequireAccess(loan.UserId);
        await queue.ExpireAsync(loan.BookId, now, ct);
        loan.Return(now);
        loan.Book.ReleaseCopy();
        await queue.AllocateAsync(loan.Book, now, ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(id, loan.BookId, loan.UserId, loan.Status, loan.ReturnedAt);
    }

    public async Task<List<LoanDetails>> ListAsync(int userId, string? filter, CancellationToken ct)
    {
        user.RequireAccess(userId);
        if (!await db.Users.AnyAsync(u => u.Id == userId, ct))
            throw new MissingException("Читатель не найден.");
        var now = clock.GetUtcNow().UtcDateTime;
        var loans = db.Loans.AsNoTracking().Where(l => l.UserId == userId);
        loans = filter switch
        {
            null => loans,
            "active" => loans.Where(l => l.ReturnedAt == null),
            "overdue" => loans.Where(l => l.ReturnedAt == null && l.DueAt < now),
            "history" => loans.Where(l => l.ReturnedAt != null),
            _ => throw new ValidationException("Неизвестный фильтр.")
        };
        return await loans.OrderByDescending(l => l.Id).Select(l => new LoanDetails(l.Id,
            new BookSummary(l.Book.Id, l.Book.Title), l.BorrowedAt, l.DueAt, l.ReturnedAt,
            l.Status, l.ReturnedAt == null && l.DueAt < now)).ToListAsync(ct);
    }
}
