namespace Order.Api.Application.Orders;

public enum CreateOrderResultKind
{
    Created,
    ValidationError,
    Conflict
}

public sealed record CreateOrderResult(
    CreateOrderResultKind Kind,
    Guid? OrderId = null,
    decimal? Total = null,
    string? Error = null)
{
    public static CreateOrderResult Created(Guid orderId, decimal total) =>
        new(CreateOrderResultKind.Created, orderId, total);

    public static CreateOrderResult ValidationError(string error) =>
        new(CreateOrderResultKind.ValidationError, Error: error);

    public static CreateOrderResult Conflict(Guid orderId, string error) =>
        new(CreateOrderResultKind.Conflict, orderId, Error: error);
}
