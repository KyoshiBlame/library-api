using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Library.Integrations;

public record Edition(string Title, string? Description, int? Year, string[] Authors);

public interface IOpenLibraryClient
{
    Task<Edition> LookupAsync(string isbn, CancellationToken ct);
}

public sealed class OpenLibraryClient(HttpClient client, ILogger<OpenLibraryClient> logger) : IOpenLibraryClient
{
    private record Reference(string Key);
    private record Contributor(string? Name, string? Key, Reference? Author);
    private record Record(string? Title, Contributor[]? Authors, Reference[]? Works,
        [property: JsonPropertyName("number_of_pages"), JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] int? Pages,
        [property: JsonPropertyName("publish_date")] string? PublishDate);

    public async Task<Edition> LookupAsync(string isbn, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            var book = await ReadAsync<Record>($"isbn/{isbn}.json", timeout.Token);
            if (string.IsNullOrWhiteSpace(book.Title)) throw new JsonException("Missing title");
            var authors = await AuthorsAsync(book, timeout.Token);
            var year = Regex.Match(book.PublishDate ?? "", @"\b[1-9]\d{3}\b").Value;
            return new(book.Title.Trim(), book.Pages?.ToString(), int.TryParse(year, out var y) ? y : null, authors);
        }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.NotFound)
        {
            throw new MissingException("Запись не найдена в Open Library.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or IOException
            or OperationCanceledException or Polly.ExecutionRejectedException)
        {
            logger.LogWarning(e, "Open Library lookup failed for ISBN {Isbn}", isbn);
            throw new ExternalServiceException(e);
        }
    }

    private async Task<string[]> AuthorsAsync(Record book, CancellationToken ct)
    {
        var authors = book.Authors;
        if (authors is not { Length: > 0 } && book.Works?.FirstOrDefault()?.Key is { } work &&
            Regex.IsMatch(work, @"^/works/OL[0-9]+W$"))
            authors = (await ReadAsync<Record>(work + ".json", ct)).Authors;

        var names = new HashSet<string>();
        foreach (var entry in authors ?? [])
        {
            var name = entry?.Name;
            var key = entry?.Author?.Key ?? entry?.Key;
            if (string.IsNullOrWhiteSpace(name) && key != null && Regex.IsMatch(key, @"^/authors/OL[0-9]+A$"))
                name = (await ReadAsync<Contributor>(key + ".json", ct)).Name;
            if (string.IsNullOrWhiteSpace(name)) throw new JsonException("Missing author name");
            names.Add(name.Trim());
        }
        return names.ToArray();
    }

    private async Task<T> ReadAsync<T>(string path, CancellationToken ct) where T : class =>
        await client.GetFromJsonAsync<T>(path, ct) ?? throw new JsonException("Empty record");
}
