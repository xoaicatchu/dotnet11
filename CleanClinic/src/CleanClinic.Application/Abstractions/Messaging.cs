using CleanClinic.Domain.Common;

namespace CleanClinic.Application.Abstractions;

// CQRS: command đổi trạng thái, query chỉ đọc. Cả hai đi qua ISender và chuỗi IPipelineBehavior.
public interface IRequest<TResponse>;
public interface ICommandMarker;
public interface ICommand : IRequest<Result>, ICommandMarker;
public interface ICommand<T> : IRequest<Result<T>>, ICommandMarker;
public interface IQuery<T> : IRequest<Result<T>>;

public interface IRequestHandler<in TRequest, TResponse> where TRequest : IRequest<TResponse>
{
    Task<TResponse> Handle(TRequest request, CancellationToken ct);
}

public interface ICommandHandler<in TCommand> : IRequestHandler<TCommand, Result> where TCommand : ICommand;
public interface ICommandHandler<in TCommand, T> : IRequestHandler<TCommand, Result<T>> where TCommand : ICommand<T>;
public interface IQueryHandler<in TQuery, T> : IRequestHandler<TQuery, Result<T>> where TQuery : IQuery<T>;

public interface IPipelineBehavior<in TRequest, TResponse> where TRequest : IRequest<TResponse>
{
    Task<TResponse> Handle(TRequest request, Func<Task<TResponse>> next, CancellationToken ct);
}

public interface ISender
{
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken ct = default);
}

public interface IValidator<in T>
{
    IEnumerable<(string Field, string Message)> Validate(T request);
}

public interface IDomainEventHandler<in TEvent> where TEvent : IDomainEvent
{
    Task Handle(TEvent domainEvent, CancellationToken ct);
}

// Cổng ra hạ tầng. Infrastructure hiện thực, Application chỉ biết interface.
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken ct);
}

// Hạ tầng ném khi ràng buộc unique trong DB chặn một ghi trùng mà handler không kịp thấy.
public sealed class ConflictException(string message) : Exception(message);
