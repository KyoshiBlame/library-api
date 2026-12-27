using static Library.Domain.ReservationStatus;

namespace Library.Services;

public sealed class ReservationQueue(LibraryDb db, TimeProvider clock)
{
    public async Task RefreshAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (!await db.Reservations.AnyAsync(r => r.Status == READY && r.ExpiresAt < now, ct)) return;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await ExpireAsync(null, clock.GetUtcNow().UtcDateTime, ct);
        await tx.CommitAsync(ct);
    }

    public async Task ExpireAsync(int? bookId, DateTime now, CancellationToken ct)
    {
        var query = db.Reservations.Where(r => r.Status == READY && r.ExpiresAt < now);
        if (bookId.HasValue) query = query.Where(r => r.BookId == bookId);
        var expired = await query.Include(r => r.Book).ToListAsync(ct);
        foreach (var group in expired.GroupBy(r => r.Book))
        {
            foreach (var hold in group)
            {
                hold.Expire();
                group.Key.ReleaseCopy();
            }
            await AllocateAsync(group.Key, now, ct);
        }
        // Subsequent eligibility queries in this transaction must see the new states.
        if (expired.Count > 0) await db.SaveChangesAsync(ct);
    }

    public async Task AllocateAsync(Book book, DateTime now, CancellationToken ct)
    {
        if (book.AvailableCopies == 0) return;
        var waiting = await db.Reservations.Where(r => r.BookId == book.Id && r.Status == WAITING)
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id).Take(book.AvailableCopies).ToListAsync(ct);
        foreach (var next in waiting)
        {
            book.TakeCopy();
            next.Hold(now);
        }
    }
}
