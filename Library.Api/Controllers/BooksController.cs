using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Library.Controllers;

[ApiController]
[Route("api/books")]
public sealed class BooksController(IBookService service) : ControllerBase
{
    [HttpGet]
    public Task<CatalogPage> Search([FromQuery] CatalogQuery query, CancellationToken ct) =>
        service.SearchAsync(query, ct);

    [HttpPost]
    [Authorize(Roles = Roles.Librarian)]
    public Task<BookResponse> Create(CreateBookRequest request, CancellationToken ct) =>
        service.CreateAsync(request, ct);

    [HttpPut("{id:int}")]
    [Authorize(Roles = Roles.Librarian)]
    public Task<BookResponse> Update(int id, UpdateBookRequest request, CancellationToken ct) =>
        service.UpdateAsync(id, request, ct);
}
