using static Library.Domain.ReservationStatus;

namespace Library.Services;

public interface IReservationService
{
    Task<ReservationResponse> ReserveAsync(int bookId, CancellationToken ct);
    Task<ReservationResponse> CancelAsync(int id, CancellationToken ct);
}

public sealed class ReservationService(LibraryDb db, ICurrentUser user, ReservationQueue queue,
    ReaderPolicy policy, TimeProvider clock) : IReservationService
{
    public async Task<ReservationResponse> ReserveAsync(int bookId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        await queue.ExpireAsync(bookId, now, ct);
        var book = await db.Books.FindAsync([bookId], ct) ?? throw new MissingException("Книга не найдена.");
        await policy.CheckAsync(user.Id, now, borrowing: false, ct);
        if (book.AvailableCopies > 0) throw new ConflictException("Книга доступна без брони.");
        if (await db.Reservations.AnyAsync(r => r.UserId == user.Id && r.BookId == bookId &&
            (r.Status == WAITING || r.Status == READY), ct))
            throw new ConflictException("Бронь уже есть.");

        var hold = new Reservation { UserId = user.Id, BookId = bookId, CreatedAt = now };
        db.Reservations.Add(hold);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ReservationResponse.From(hold);
    }

    public async Task<ReservationResponse> CancelAsync(int id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var hold = await db.Reservations.Include(r => r.Book).SingleOrDefaultAsync(r => r.Id == id, ct)
            ?? throw new MissingException("Бронь не найдена.");
        user.RequireAccess(hold.UserId);
        await queue.ExpireAsync(hold.BookId, now, ct);
        var held = hold.Status == READY;
        hold.Cancel();
        if (held)
        {
            hold.Book.ReleaseCopy();
            await queue.AllocateAsync(hold.Book, now, ct);
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ReservationResponse.From(hold);
    }
}
