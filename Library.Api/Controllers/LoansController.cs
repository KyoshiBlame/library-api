using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Library.Controllers;

[ApiController]
[Authorize]
[Route("api/loans")]
public sealed class LoansController(ILoanService service) : ControllerBase
{
    [HttpPost]
    [Authorize(Roles = Roles.Reader)]
    public Task<LoanResponse> Borrow(BookRequest request, CancellationToken ct) =>
        service.BorrowAsync(request.BookId, ct);

    [HttpPost("{id:int}/return")]
    public Task<ReturnResponse> Return(int id, CancellationToken ct) =>
        service.ReturnAsync(id, ct);

    [HttpGet("~/api/users/{id:int}/loans")]
    public Task<List<LoanDetails>> List(int id, [FromQuery] string? filter, CancellationToken ct) =>
        service.ListAsync(id, filter, ct);
}
