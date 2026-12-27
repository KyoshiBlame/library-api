namespace Library.Domain;

public sealed class Reservation
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int BookId { get; set; }
    public Book Book { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public DateTime? ExpiresAt { get; private set; }
    public ReservationStatus Status { get; private set; } = ReservationStatus.WAITING;

    public void Hold(DateTime now)
    {
        Transition(ReservationStatus.WAITING, ReservationStatus.READY);
        ExpiresAt = now.AddHours(48);
    }

    public void Fulfill() => Transition(ReservationStatus.READY, ReservationStatus.FULFILLED);
    public void Expire() => Transition(ReservationStatus.READY, ReservationStatus.EXPIRED);

    public void Cancel()
    {
        if (Status is not (ReservationStatus.READY or ReservationStatus.WAITING))
            throw new ConflictException("Бронь уже закрыта.");
        Status = ReservationStatus.CANCELLED;
    }

    private void Transition(ReservationStatus from, ReservationStatus to)
    {
        if (Status != from) throw new ConflictException("Недопустимый переход статуса брони.");
        Status = to;
    }
}
