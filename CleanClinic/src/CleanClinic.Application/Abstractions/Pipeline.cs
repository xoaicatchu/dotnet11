using System.Diagnostics;
using CleanClinic.Domain.Common;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CleanClinic.Application.Abstractions;

// Ba pipeline behavior của MediatR, chạy quanh mọi handler theo thứ tự: log -> validate -> unit of work.
internal sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var name = typeof(TRequest).Name;
        var watch = Stopwatch.StartNew();
        var response = await next();

        if (response is Result { IsFailure: true } failed)
            logger.LogWarning("{Request} thất bại: {Code} ({Ms} ms)", name, failed.Error!.Code, watch.ElapsedMilliseconds);
        else
            logger.LogInformation("{Request} xong ({Ms} ms)", name, watch.ElapsedMilliseconds);
        return response;
    }
}

// Chạy các validator FluentValidation của request. Chỉ kiểm hình thức; luật nghiệp vụ nằm ở Domain.
internal sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var fields = validators.SelectMany(v => v.Validate(request).Errors)
            .GroupBy(f => char.ToLowerInvariant(f.PropertyName[0]) + f.PropertyName[1..])
            .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).ToArray());

        return fields.Count == 0 ? await next() : ResultFactory.Failure<TResponse>(Error.Validation(fields));
    }
}

// Command thành công thì lưu một lần ở cuối. Handler không tự gọi SaveChanges. Query không lưu gì.
internal sealed class UnitOfWorkBehavior<TRequest, TResponse>(IUnitOfWork unitOfWork)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var response = await next();
        if (request is IBaseCommand && response is Result { IsSuccess: true })
            await unitOfWork.SaveChangesAsync(ct);
        return response;
    }
}

internal static class ResultFactory
{
    public static TResponse Failure<TResponse>(Error error)
    {
        if (typeof(TResponse) == typeof(Result)) return (TResponse)(object)Result.Failure(error);

        var valueType = typeof(TResponse).GetGenericArguments()[0];
        var method = typeof(Result).GetMethods().Single(m => m.Name == nameof(Result.Failure) && m.IsGenericMethodDefinition);
        return (TResponse)method.MakeGenericMethod(valueType).Invoke(null, [error])!;
    }
}

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;

        services.AddMediatR(config =>
        {
            config.RegisterServicesFromAssembly(assembly);      // mọi request handler và notification handler
            config.AddOpenBehavior(typeof(LoggingBehavior<,>));
            config.AddOpenBehavior(typeof(ValidationBehavior<,>));
            config.AddOpenBehavior(typeof(UnitOfWorkBehavior<,>));
        });
        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);
        return services;
    }
}
