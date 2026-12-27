using Microsoft.AspNetCore.Mvc;

namespace Library.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(IAuthService service) : ControllerBase
{
    [HttpPost("register")]
    public Task<RegisteredUser> Register(RegisterRequest request, CancellationToken ct) =>
        service.RegisterAsync(request, ct);

    [HttpPost("login")]
    public Task<LoginResponse> Login(LoginRequest request, CancellationToken ct) =>
        service.LoginAsync(request, ct);
}
