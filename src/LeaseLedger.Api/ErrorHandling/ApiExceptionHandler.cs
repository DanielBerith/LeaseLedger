using LeaseLedger.Application.Common;
using LeaseLedger.Domain.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace LeaseLedger.Api.ErrorHandling;

/// <summary>
/// Maps exceptions to RFC 9457 problem responses:
/// 400 invalid input, 404 not found, 409 business-rule or concurrency conflict.
/// Every problem carries a stable <c>code</c> (for example <c>Lease.Overlap</c>) for clients to branch on.
/// Anything else falls through to the default 500 handler.
/// </summary>
internal sealed class ApiExceptionHandler(IProblemDetailsService problemDetailsService) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ProblemDetails? problem = exception switch
        {
            DomainException { Kind: DomainErrorKind.Validation } e => Create(StatusCodes.Status400BadRequest, "The request is not valid.", e.Message, e.Code),
            DomainException e => Create(StatusCodes.Status409Conflict, "The request breaks a business rule.", e.Message, e.Code),
            RequestValidationException e => WithCode(
                new HttpValidationProblemDetails(e.Errors.ToDictionary(kv => kv.Key, kv => kv.Value))
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "The request is not valid.",
                    Detail = e.Message,
                },
                "Request.Invalid"),
            NotFoundException e => Create(StatusCodes.Status404NotFound, "Not found.", e.Message, $"{e.Resource}.NotFound"),
            ConcurrencyConflictException e => Create(StatusCodes.Status409Conflict, "Concurrent update.", e.Message, "Concurrency.Conflict"),
            BadHttpRequestException e => Create(e.StatusCode, "Bad request.", e.Message, "Request.Malformed"),
            _ => null,
        };

        if (problem is null)
        {
            return false;
        }

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status400BadRequest;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    private static ProblemDetails Create(int status, string title, string detail, string code) =>
        WithCode(new ProblemDetails { Status = status, Title = title, Detail = detail }, code);

    private static ProblemDetails WithCode(ProblemDetails problem, string code)
    {
        problem.Extensions["code"] = code;
        return problem;
    }
}
