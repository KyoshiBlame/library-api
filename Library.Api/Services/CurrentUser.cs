namespace Library.Services;

public interface ICurrentUser
{
    int Id { get; }
    void RequireAccess(int ownerId);
}

public class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private System.Security.Claims.ClaimsPrincipal Principal =>
        accessor.HttpContext?.User ?? throw new LoginException();

    public int Id => int.Parse(Principal.FindFirst("sub")!.Value);

    public void RequireAccess(int ownerId)
    {
        if (Id != ownerId && !Principal.IsInRole(Roles.Librarian)) throw new AccessDeniedException();
    }
}
