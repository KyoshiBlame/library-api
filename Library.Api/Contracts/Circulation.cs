using System.ComponentModel.DataAnnotations;

namespace Library.Contracts;

public record BookRequest([Range(1, int.MaxValue)] int BookId);
public record LoanResponse(int Id, int BookId, int UserId, DateTime BorrowedAt, DateTime DueAt, LoanStatus Status);
public record ReturnResponse(int Id, int BookId, int UserId, LoanStatus Status, DateTime? ReturnedAt);
public record BookSummary(int Id, string Title);
public record LoanDetails(int Id, BookSummary Book, DateTime BorrowedAt, DateTime DueAt,
    DateTime? ReturnedAt, LoanStatus Status, bool IsOverdue);
public record ReservationResponse(int Id, int BookId, int UserId, DateTime CreatedAt, DateTime? ExpiresAt,
    ReservationStatus Status)
{
    public static ReservationResponse From(Reservation r) =>
        new(r.Id, r.BookId, r.UserId, r.CreatedAt, r.ExpiresAt, r.Status);
}
