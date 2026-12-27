using Library.Domain;
using Xunit;

namespace Library.Tests;

public class DomainTests
{
    [Fact]
    public void ReturnedLoanCannotBeReturnedTwice()
    {
        var now = DateTime.UtcNow;
        var loan = new Loan(1, 2, now);
        loan.Return(now);
        Assert.Equal(LoanStatus.RETURNED, loan.Status);
        Assert.Throws<ConflictException>(() => loan.Return(now));
    }

    [Fact]
    public void ReadyHoldHasFixedWindowAndCannotBeReused()
    {
        var now = DateTime.UtcNow;
        var reservation = new Reservation();
        reservation.Hold(now);
        Assert.Equal(now.AddHours(48), reservation.ExpiresAt);
        reservation.Fulfill();
        Assert.Throws<ConflictException>(reservation.Cancel);
        Assert.Throws<ConflictException>(reservation.Expire);
        Assert.Throws<ConflictException>(() => reservation.Hold(now));
    }

    [Fact]
    public void StockReductionPreservesOccupiedCopies()
    {
        var book = new Book();
        book.Resize(3);
        book.TakeCopy();
        book.Resize(1);
        Assert.Equal(0, book.AvailableCopies);
        Assert.Throws<ConflictException>(() => book.Resize(0));
        Assert.Throws<ConflictException>(book.TakeCopy);
        book.ReleaseCopy();
        Assert.Throws<InvalidOperationException>(book.ReleaseCopy);
    }
}
