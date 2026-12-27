using Microsoft.AspNetCore.Diagnostics;

namespace Library.Configuration;

public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception error, CancellationToken ct)
    {
        var status = error switch
        {
            ValidationException => 400,
            LoginException => 401,
            AccessDeniedException => 403,
            MissingException => 404,
            ConflictException => 409,
            ExternalServiceException => 503,
            _ => 500
        };
        if (status == 500) logger.LogError(error, "Unhandled error on {Path}", context.Request.Path);
        var detail = status == 500 ? "Внутренняя ошибка сервиса." : error.Message;
        await Results.Problem(statusCode: status, detail: detail).ExecuteAsync(context);
        return true;
    }
}
