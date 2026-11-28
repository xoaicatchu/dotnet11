using System.Collections.Concurrent;
using System.Diagnostics;
using CleanClinic.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CleanClinic.Application.Abstractions;

// Mediator tự viết (khoảng 30 dòng) thay cho MediatR, vì MediatR đã chuyển sang giấy phép thương mại.
internal sealed class Sender(IServiceProvider services) : ISender
{
    private static readonly ConcurrentDictionary<Type, object> Wrappers = new();

    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken ct = default)
    {
        var wrapper = (Wrapper<TResponse>)Wrappers.GetOrAdd(request.GetType(), type =>
            Activator.CreateInstance(typeof(Wrapper<,>).MakeGenericType(type, typeof(TResponse)))!);
        return wrapper.Handle(request, services, ct);
    }

    private abstract class Wrapper<TResponse>
    {
        public abstract Task<TResponse> Handle(IRequest<TResponse> request, IServiceProvider services, CancellationToken ct);
    }

    private sealed class Wrapper<TRequest, TResponse> : Wrapper<TResponse> where TRequest : IRequest<TResponse>
    {
        public override Task<TResponse> Handle(IRequest<TResponse> request, IServiceProvider services, CancellationToken ct)
        {
            var typed = (TRequest)request;
            var handler = services.GetRequiredService<IRequestHandler<TRequest, TResponse>>();
            Func<Task<TResponse>> next = () => handler.Handle(typed, ct);

            // Behavior đăng ký trước bọc ngoài cùng.
            foreach (var behavior in services.GetServices<IPipelineBehavior<TRequest, TResponse>>().Reverse())
            {
                var inner = next;
                next = () => behavior.Handle(typed, inner, ct);
            }
            return next();
        }
    }
}

internal sealed class LoggingBehavior<TRequest, TResponse>(ILogger<LoggingBehavior<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : IRequest<TResponse>
{
    public async Task<TResponse> Handle(TRequest request, Func<Task<TResponse>> next, CancellationToken ct)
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

// Kiểm tra hình thức dữ liệu trước khi vào handler. Luật nghiệp vụ nằm ở Domain, không nằm ở đây.
internal sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : IRequest<TResponse>
{
    public async Task<TResponse> Handle(TRequest request, Func<Task<TResponse>> next, CancellationToken ct)
    {
        var fields = validators.SelectMany(v => v.Validate(request))
            .GroupBy(f => f.Field)
            .ToDictionary(g => g.Key, g => g.Select(f => f.Message).ToArray());

        return fields.Count == 0 ? await next() : ResultFactory.Failure<TResponse>(Error.Validation(fields));
    }
}

// Command thành công thì lưu một lần ở cuối. Handler không tự gọi SaveChanges. Query không đi qua đây.
internal sealed class UnitOfWorkBehavior<TRequest, TResponse>(IUnitOfWork unitOfWork)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : IRequest<TResponse>
{
    public async Task<TResponse> Handle(TRequest request, Func<Task<TResponse>> next, CancellationToken ct)
    {
        var response = await next();
        if (request is ICommandMarker && response is Result { IsSuccess: true })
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
        services.AddScoped<ISender, Sender>();
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(UnitOfWorkBehavior<,>));

        // Tự quét handler, validator, domain event handler trong assembly này.
        Type[] contracts = [typeof(IRequestHandler<,>), typeof(IValidator<>), typeof(IDomainEventHandler<>)];
        foreach (var type in typeof(DependencyInjection).Assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }))
            foreach (var contract in type.GetInterfaces().Where(i => i.IsGenericType && contracts.Contains(i.GetGenericTypeDefinition())))
                services.AddScoped(contract, type);

        return services;
    }
}
