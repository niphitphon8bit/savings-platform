using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Savings.Domain;

namespace Savings.Api.Errors;

/// <summary>
/// Turns known exceptions into RFC 9457 problem details, in one place instead of a try/catch per endpoint.
/// Anything else falls through to the default handler: a 500 with no internal details.
/// </summary>
public sealed class ProblemExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        var (status, title, code) = exception switch
        {
            DomainException { Kind: ErrorKind.Invalid } e => (StatusCodes.Status400BadRequest, e.Message, e.Code),
            DomainException e => (StatusCodes.Status422UnprocessableEntity, e.Message, e.Code),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict,
                "The account was changed by another request. Try again.", "concurrent_update"),
            _ => (0, "", ""),
        };
        if (status == 0)
            return false;

        http.Response.StatusCode = status;
        return await problems.TryWriteAsync(new()
        {
            HttpContext = http,
            Exception = exception,
            ProblemDetails = { Status = status, Title = title, Extensions = { ["code"] = code } },
        });
    }
}
