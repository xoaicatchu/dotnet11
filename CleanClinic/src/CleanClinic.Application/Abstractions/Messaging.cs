using CleanClinic.Domain.Common;
using MediatR;

namespace CleanClinic.Application.Abstractions;

// CQRS trên MediatR: command đổi trạng thái, query chỉ đọc. Controller gọi ISender.Send của MediatR.
public interface IBaseCommand;
public interface ICommand : IRequest<Result>, IBaseCommand;
public interface ICommand<T> : IRequest<Result<T>>, IBaseCommand;
public interface IQuery<T> : IRequest<Result<T>>;

public interface ICommandHandler<TCommand> : IRequestHandler<TCommand, Result> where TCommand : ICommand;
public interface ICommandHandler<TCommand, T> : IRequestHandler<TCommand, Result<T>> where TCommand : ICommand<T>;
public interface IQueryHandler<TQuery, T> : IRequestHandler<TQuery, Result<T>> where TQuery : IQuery<T>;

// Bọc domain event thành notification của MediatR, để Domain không phải tham chiếu MediatR.
public sealed record DomainEventNotification<TEvent>(TEvent Event) : INotification where TEvent : IDomainEvent;

// Cổng ra hạ tầng. Infrastructure hiện thực, Application chỉ biết interface.
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken ct);
}

// Hạ tầng ném khi ràng buộc unique trong DB chặn một ghi trùng mà handler không kịp thấy.
public sealed class ConflictException(string message) : Exception(message);
