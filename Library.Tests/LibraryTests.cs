using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Library.Integrations;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Library.Tests;

public sealed class LibraryTests : IDisposable
{
    readonly string file = Path.Combine(Path.GetTempPath(), $"library-{Guid.NewGuid():N}.db");
    readonly Clock clock = new();
    readonly WebApplicationFactory<Program> app;
    readonly HttpClient guest;

    public LibraryTests()
    {
        app = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:Library", $"Data Source={file};Pooling=False;Foreign Keys=True");
            builder.UseSetting("Librarian:Email", "admin@example.org");
            builder.UseSetting("Librarian:Password", "Demo-Books-2026!");
            builder.ConfigureServices(s =>
            {
                s.AddSingleton<TimeProvider>(clock);
                s.AddHttpClient<IOpenLibraryClient, OpenLibraryClient>()
                    .ConfigurePrimaryHttpMessageHandler(() => new FakeLibrary());
            });
        });
        guest = app.CreateClient();
    }

    public void Dispose()
    {
        app.Dispose();
        File.Delete(file);
    }

    static async Task<JsonElement> Read(HttpResponseMessage response, int status = 200)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True((int)response.StatusCode == status, $"Expected {status}, got {response.StatusCode}: {body}");
        return status == 200 ? JsonSerializer.Deserialize<JsonElement>(body) : default;
    }

    static async Task<JsonElement> Post(HttpClient client, string path, object body, int expected = 200) =>
        await Read(await client.PostAsJsonAsync("/api/" + path, body), expected);

    async Task<HttpClient> Login(string name)
    {
        var client = app.CreateClient();
        var email = name + "@example.org";
        var password = "Demo-Books-2026!";
        if (name != "admin")
        {
            var user = await Post(client, "auth/register", new { name, email, password, role = "LIBRARIAN" });
            Assert.Equal("READER", user.GetProperty("role").GetString());
            Assert.False(user.TryGetProperty("password_hash", out _));
        }
        var result = await Post(client, "auth/login", new { email, password });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", result.GetProperty("token").GetString());
        return client;
    }

    static object Book(int count) => new { title = "Собачье сердце", description = "Повесть",
        publication_year = 1925, total_copies = count, author_ids = new[] { 1 }, category_ids = new[] { 1 } };
    static readonly object First = new { book_id = 1 };
    async Task<int> Available() =>
        (await Read(await guest.GetAsync("/api/books"))).GetProperty("items")[0].GetProperty("available_copies").GetInt32();

    [Fact]
    public async Task AccessAndSearch()
    {
        var docs = await Read(await guest.GetAsync("/swagger/v1/swagger.json"));
        Assert.True(docs.GetProperty("paths").TryGetProperty("/api/books", out _));
        await Post(guest, "auth/register", new { email = "bad", password = "short", name = "" }, 400);
        await Post(guest, "books", Book(1), 401);
        var reader = await Login("one");
        await Post(guest, "auth/register", new { email = "ONE@example.org", password = "password", name = "X" }, 409);
        await Post(guest, "auth/login", new { email = "one@example.org", password = "wrong" }, 401);
        await Post(reader, "books", Book(1), 403);
        var admin = await Login("admin");
        await Post(admin, "loans", First, 403);
        await Post(admin, "books", Book(1));
        await Post(admin, "books", Book(0));
        await Post(reader, "reservations", First, 409);
        var page = await Read(await guest.GetAsync("/api/books?search=ПОВЕСТЬ&category_id=1&author_id=1&available=true&limit=1"));
        Assert.Equal(1, page.GetProperty("total").GetInt32());
        await Read(await guest.GetAsync("/api/books?page=0"), 400);
    }

    [Fact]
    public async Task FifoCancellationAndRedemption()
    {
        var admin = await Login("admin");
        var a = await Login("a");
        var b = await Login("b");
        var c = await Login("c");
        await Post(admin, "books", Book(1));
        await Post(a, "loans", First);
        await Post(b, "reservations", First);
        await Post(b, "reservations", First, 409);
        await Post(c, "reservations", First);
        await Post(b, "loans/1/return", new {}, 403);
        await Post(admin, "loans/1/return", new {});
        await Post(a, "loans/1/return", new {}, 409);
        Assert.Equal(0, await Available());
        await Post(c, "loans", First, 409);
        await Read(await admin.PutAsJsonAsync("/api/books/1", Book(0)), 409);
        await Read(await c.DeleteAsync("/api/reservations/1"), 403);
        await Read(await b.DeleteAsync("/api/reservations/1"));
        await Post(c, "loans", First);
        await Read(await admin.DeleteAsync("/api/reservations/2"), 409);
        await Post(c, "loans/2/return", new {});
        Assert.Equal(1, await Available());
    }

    [Fact]
    public async Task MultipleExpirationsAndNewStock()
    {
        var admin = await Login("admin");
        await Post(admin, "books", Book(0));
        foreach (var name in new[] { "a", "b", "c" })
            await Post(await Login(name), "reservations", First);
        await Read(await admin.PutAsJsonAsync("/api/books/1", Book(2)));
        clock.Advance(TimeSpan.FromHours(48));
        Assert.Equal(0, await Available());
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(1, await Available());
        clock.Advance(TimeSpan.FromHours(49));
        Assert.Equal(2, await Available());
    }

    [Fact]
    public async Task LimitsAndOverdueFilters()
    {
        var admin = await Login("admin");
        var a = await Login("a");
        var b = await Login("b");
        await Post(admin, "books", Book(6));
        await Post(admin, "books", Book(0));
        var loan = await Post(a, "loans", First);
        var id = loan.GetProperty("user_id").GetInt32();
        Assert.Equal(TimeSpan.FromDays(14), loan.GetProperty("due_at").GetDateTime() - loan.GetProperty("borrowed_at").GetDateTime());
        for (int i = 1; i < 5; i++) await Post(a, "loans", First);
        await Post(a, "loans", First, 409);
        await Post(a, "loans/1/return", new {});
        clock.Advance(TimeSpan.FromDays(15));
        await Post(a, "loans", First, 409);
        await Post(a, "reservations", new { book_id = 2 }, 409);
        var path = $"/api/users/{id}/loans";
        await Read(await b.GetAsync(path), 403);
        Assert.Equal(4, (await Read(await a.GetAsync(path + "?filter=overdue"))).GetArrayLength());
        Assert.Equal(1, (await Read(await admin.GetAsync(path + "?filter=history"))).GetArrayLength());
    }

    [Fact]
    public async Task LastCopyCanOnlyBeBorrowedOnce()
    {
        await Post(await Login("admin"), "books", Book(1));
        var clients = new[] { await Login("a"), await Login("b") };
        var results = await Task.WhenAll(clients.Select(c => c.PostAsJsonAsync("/api/loans", First)));
        Assert.Equal(new[] { 200, 409 }, results.Select(r => (int)r.StatusCode).Order());
        Assert.Equal(0, await Available());
    }

    [Fact]
    public async Task ImportUsesRemoteFieldsAndDoesNotSaveFailures()
    {
        var admin = await Login("admin");
        await Post(admin, "books", new { isbn = "0000000001", total_copies = 1 }, 404);
        await Post(admin, "books", new { isbn = "0000000002", total_copies = 1 }, 503);
        await Post(admin, "books", new { isbn = "0000000003", total_copies = 1 }, 503);
        var request = new { isbn = "9780547928227", title = "Ignore", total_copies = 1, author_ids = new[] { 99 } };
        var book = await Post(admin, "books", request);
        Assert.Equal("The Hobbit", book.GetProperty("title").GetString());
        Assert.Equal("300", book.GetProperty("description").GetString());
        Assert.Equal(2012, book.GetProperty("publication_year").GetInt32());
        Assert.Equal("Tolkien", book.GetProperty("authors")[0].GetProperty("name").GetString());
        await Post(admin, "books", request, 409);
        Assert.Equal(1, (await Read(await guest.GetAsync("/api/books"))).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task InvalidMetadataAndUnknownReferencesDoNotCreateBooks()
    {
        var admin = await Login("admin");
        await Post(admin, "books", new { total_copies = 1 }, 400);
        await Post(admin, "books", new { total_copies = -1, title = "A" }, 400);
        await Post(admin, "books", new { total_copies = 1, title = "A", author_ids = new[] { 404 } }, 400);
        await Post(admin, "books", new { total_copies = 1, isbn = "abc" }, 400);
        Assert.Equal(0, (await Read(await guest.GetAsync("/api/books"))).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task ExpirationPromotesNextReaderWithoutCatalogRequest()
    {
        var admin = await Login("admin");
        var first = await Login("first");
        var second = await Login("second");
        await Post(admin, "books", Book(0));
        await Post(first, "reservations", First);
        await Post(second, "reservations", First);
        await Read(await admin.PutAsJsonAsync("/api/books/1", Book(1)));
        clock.Advance(TimeSpan.FromHours(49));
        await Post(second, "loans", First);
        await Read(await first.DeleteAsync("/api/reservations/1"), 409);
        Assert.Equal(0, await Available());
    }

    [Fact]
    public async Task ReturningLastLoanCannotReleaseCancelledWaitingHoldTwice()
    {
        var admin = await Login("admin");
        var reader = await Login("reader");
        await Post(admin, "books", Book(1));
        await Post(reader, "loans", First);
        await Read(await admin.PutAsJsonAsync("/api/books/1", Book(0)), 409);
        await Post(reader, "reservations", First);
        await Read(await admin.DeleteAsync("/api/reservations/1"));
        Assert.Equal(0, await Available());
        await Post(reader, "loans/1/return", new {});
        Assert.Equal(1, await Available());
    }

    [Fact]
    public async Task MissingResourcesAndInvalidFilterHaveDistinctErrors()
    {
        var reader = await Login("reader");
        await Post(reader, "loans", First, 404);
        await Post(reader, "reservations", First, 404);
        await Read(await reader.DeleteAsync("/api/reservations/222"), 404);
        var admin = await Login("admin");
        await Read(await admin.GetAsync("/api/users/1234/loans"), 404);
        await Read(await admin.GetAsync("/api/users/1/loans?filter=unknown"), 400);
    }

    sealed class Clock : TimeProvider
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan span) => now += span;
    }

    sealed class FakeLibrary : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(request.RequestUri!.AbsolutePath switch
            {
                "/isbn/0000000001.json" => new HttpResponseMessage(HttpStatusCode.NotFound),
                "/isbn/0000000002.json" => new HttpResponseMessage(HttpStatusCode.BadGateway),
                "/isbn/0000000003.json" => throw new TaskCanceledException(),
                "/authors/OL1A.json" => new HttpResponseMessage { Content = JsonContent.Create(new { name = "Tolkien" }) },
                "/works/OL1W.json" => new HttpResponseMessage { Content = JsonContent.Create(new
                    { authors = new[] { new { author = new { key = "/authors/OL1A" } } } }) },
                "/isbn/9780547928227.json" => new HttpResponseMessage { Content = JsonContent.Create(new
                    { title = "The Hobbit", number_of_pages = 300, publish_date = "Sep 2012",
                        works = new[] { new { key = "/works/OL1W" } } }) },
                _ => throw new InvalidOperationException()
            });
    }
}
