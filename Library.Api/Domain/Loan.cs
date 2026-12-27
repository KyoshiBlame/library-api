namespace Library.Domain;

public sealed class Loan
{
    public int Id { get; private set; }
    public int UserId { get; private set; }
    public int BookId { get; private set; }
    public Book Book { get; private set; } = null!;
    public DateTime BorrowedAt { get; private set; }
    public DateTime DueAt { get; private set; }
    public DateTime? ReturnedAt { get; private set; }
    public LoanStatus Status { get; private set; }

    private Loan() { }

    public Loan(int userId, int bookId, DateTime now)
    {
        UserId = userId;
        BookId = bookId;
        BorrowedAt = now;
        DueAt = now.AddDays(14);
        Status = LoanStatus.ACTIVE;
    }

    public void Return(DateTime now)
    {
        if (ReturnedAt.HasValue) throw new ConflictException("Книга уже возвращена.");
        ReturnedAt = now;
        Status = LoanStatus.RETURNED;
    }
}
