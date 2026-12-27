using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Library.Controllers;

[ApiController]
[Authorize]
[Route("api/reservations")]
public sealed class ReservationsController(IReservationService service) : ControllerBase
{
    [HttpPost]
    [Authorize(Roles = Roles.Reader)]
    public Task<ReservationResponse> Reserve(BookRequest request, CancellationToken ct) =>
        service.ReserveAsync(request.BookId, ct);

    [HttpDelete("{id:int}")]
    public Task<ReservationResponse> Cancel(int id, CancellationToken ct) =>
        service.CancelAsync(id, ct);
}
