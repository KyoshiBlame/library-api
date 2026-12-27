namespace Library.Domain;

public sealed class Book
{
    public int Id { get; set; }
    public string Title { get; set; } = null!;
    public string? Isbn { get; set; }
    public string? Description { get; set; }
    public int? PublicationYear { get; set; }
    public int TotalCopies { get; private set; }
    public int AvailableCopies { get; private set; }
    public DateTime CreatedAt { get; set; }
    public List<Author> Authors { get; set; } = [];
    public List<Category> Categories { get; set; } = [];

    public void TakeCopy()
    {
        if (AvailableCopies == 0) throw new ConflictException("Свободных экземпляров нет.");
        AvailableCopies--;
    }

    public void Resize(int total)
    {
        var occupied = TotalCopies - AvailableCopies;
        if (total < occupied) throw new ConflictException("Экземпляры выданы или удерживаются по брони.");
        TotalCopies = total;
        AvailableCopies = total - occupied;
    }

    public void ReleaseCopy()
    {
        if (AvailableCopies >= TotalCopies) throw new InvalidOperationException("Все экземпляры уже свободны.");
        AvailableCopies++;
    }
}
