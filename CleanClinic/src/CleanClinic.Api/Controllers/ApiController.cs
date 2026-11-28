using CleanClinic.Application.Abstractions;
using CleanClinic.Domain.Common;
using MediatR;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CleanClinic.Api.Controllers;

// Controller chỉ làm 3 việc: nhận HTTP, gửi command/query qua MediatR, đổi Result thành HTTP. Không có logic nghiệp vụ.
[ApiController]
public abstract class ApiController(ISender sender) : ControllerBase
{
    protected ISender Sender => sender;

    protected IActionResult ToResult(Result result) => result.IsSuccess ? NoContent() : ToProblem(result.Error!);

    protected IActionResult ToResult<T>(Result<T> result) => result.IsSuccess ? Ok(result.Value) : ToProblem(result.Error!);

    protected ObjectResult ToProblem(Error error)
    {
        var status = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status422UnprocessableEntity,
        };
        var problem = Problem(title: error.Message, statusCode: status);
        var details = (ProblemDetails)problem.Value!;
        details.Extensions["code"] = error.Code;
        details.Extensions["errors"] = error.Fields;
        return problem;
    }
}

internal sealed class ConflictExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        if (exception is not ConflictException) return false;

        context.Response.StatusCode = StatusCodes.Status409Conflict;
        return await problems.TryWriteAsync(new()
        {
            HttpContext = context,
            ProblemDetails = new() { Status = StatusCodes.Status409Conflict, Title = exception.Message, Extensions = { ["code"] = "Conflict" } },
        });
    }
}
