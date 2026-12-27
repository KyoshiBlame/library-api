using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;

namespace Library.Contracts;

public class CatalogQuery
{
    [MaxLength(500)] public string? Search { get; set; }
    public string? Isbn { get; set; }
    [FromQuery(Name = "category_id")] public int? CategoryId { get; set; }
    [FromQuery(Name = "author_id")] public int? AuthorId { get; set; }
    public bool? Available { get; set; }
    [Range(1, 20000000)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int Limit { get; set; } = 20;
}

public class CreateBookRequest : IValidatableObject
{
    [Required, Range(0, int.MaxValue)] public int? TotalCopies { get; init; }
    public string? Isbn { get; init; }
    public string? Title { get; init; }
    public string? Description { get; init; }
    public int? PublicationYear { get; init; }
    public int[] AuthorIds { get; init; } = [];
    public int[] CategoryIds { get; init; } = [];

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Isbn != null) yield break;
        if (string.IsNullOrWhiteSpace(Title) || Title.Length > 500)
            yield return new ValidationResult("Без ISBN требуется название до 500 символов.", [nameof(Title)]);
        if (PublicationYear is < 1 or > 9999)
            yield return new ValidationResult("Некорректный год издания.", [nameof(PublicationYear)]);
    }
}

public record UpdateBookRequest(
    [Required, Range(0, int.MaxValue)] int? TotalCopies,
    [Required, MaxLength(500)] string Title,
    string? Description, [Range(1, 9999)] int? PublicationYear,
    [Required] int[] AuthorIds, [Required] int[] CategoryIds);

public record NamedItem(int Id, string Name);
public record BookResponse(int Id, string Title, string? Isbn, string? Description, int? PublicationYear,
    int TotalCopies, int AvailableCopies, NamedItem[] Authors, NamedItem[] Categories)
{
    public static BookResponse From(Book book) => new(book.Id, book.Title, book.Isbn, book.Description,
        book.PublicationYear, book.TotalCopies, book.AvailableCopies,
        book.Authors.OrderBy(a => a.Id).Select(a => new NamedItem(a.Id, a.Name)).ToArray(),
        book.Categories.OrderBy(c => c.Id).Select(c => new NamedItem(c.Id, c.Name)).ToArray());
}

public record CatalogPage(BookResponse[] Items, int Total, int Page, int Limit);
