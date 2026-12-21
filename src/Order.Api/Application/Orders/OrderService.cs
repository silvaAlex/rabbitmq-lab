namespace Order.Api.Application.Orders;

public sealed class OrderService(IOrderRepository repository)
{
    public async Task<CreateOrderResult> CreateAsync(
        CreateOrderCommand command,
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        if (command.Items.Count == 0)
            return CreateOrderResult.ValidationError("At least one item is required.");

        if (command.Items.Any(item => item.Quantity <= 0 || item.UnitPrice <= 0))
            return CreateOrderResult.ValidationError("Quantity and unit price must be positive.");

        var total = command.Items.Sum(item => item.Quantity * item.UnitPrice);
        var draft = new OrderDraft(orderId, command.CustomerId, total, DateTimeOffset.UtcNow);

        try
        {
            await repository.CreateOrderWithOutboxAsync(draft, cancellationToken);
        }
        catch (OrderConflictException)
        {
            return CreateOrderResult.Conflict(orderId, "Order already exists.");
        }

        return CreateOrderResult.Created(orderId, total);
    }

    public Task<OrderResponse?> GetByIdAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        repository.GetByIdAsync(orderId, cancellationToken);
}
