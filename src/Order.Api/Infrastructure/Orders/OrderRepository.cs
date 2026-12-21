using Npgsql;
using Order.Api.Application.Orders;
using Shared.Contracts.Orders;
using Shared.Persistence;

namespace Order.Api.Infrastructure.Orders;

public sealed class OrderRepository(
    IDbConnectionFactory connectionFactory,
    OrderStore orders,
    OutboxStore outbox) : IOrderRepository
{
    public async Task<OrderResponse?> GetByIdAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        var row = await orders.GetAsync(orderId, cancellationToken);
        return row is null ? null : new OrderResponse(row.Id, row.CustomerId, row.Total, row.Status);
    }

    public async Task CreateOrderWithOutboxAsync(OrderDraft draft, CancellationToken cancellationToken = default)
    {
        await using var connection = connectionFactory.Create();
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            await orders.CreateAsync(draft.OrderId, draft.CustomerId, draft.Total, connection, transaction, cancellationToken);
            await outbox.AppendAsync(
                connection,
                transaction,
                new OrderPlacedEvent(draft.OrderId, draft.OccurredAt),
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (PostgresException ex) when (ex.SqlState == "23505")
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new OrderConflictException(draft.OrderId);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }
}
