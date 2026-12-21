using Order.Api.Application.Orders;

namespace Order.Api.Endpoints;

public static class OrderEndpoints
{
    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/", () => "Ecommerce is running. POST /orders para criar um pedido com Transactional Outbox.");

        app.MapPost("/orders", async (
            CreateOrderRequest request,
            OrderService orders,
            HttpContext http,
            CancellationToken ct) =>
        {
            var command = new CreateOrderCommand(
                request.CustomerId,
                request.Items.Select(item => new CreateOrderItem(item.ProductId, item.Quantity, item.UnitPrice)).ToList());

            var result = await orders.CreateAsync(command, GetOrCreateOrderId(http), ct);

            return result.Kind switch
            {
                CreateOrderResultKind.ValidationError =>
                    Results.BadRequest(new { Error = result.Error }),
                CreateOrderResultKind.Conflict =>
                    Results.Conflict(new { Error = result.Error, OrderId = result.OrderId }),
                CreateOrderResultKind.Created =>
                    Results.Accepted($"/orders/{result.OrderId}", new { Id = result.OrderId, Total = result.Total }),
                _ => throw new InvalidOperationException($"Unexpected result kind: {result.Kind}")
            };
        });

        app.MapGet("/orders/{id:guid}", async (Guid id, OrderService orders, CancellationToken ct) =>
        {
            var order = await orders.GetByIdAsync(id, ct);
            return order is null ? Results.NotFound() : Results.Ok(order);
        });

        return app;
    }

    private static Guid GetOrCreateOrderId(HttpContext http)
    {
        if (http.Request.Headers.TryGetValue("Idempotency-Key", out var value) &&
            Guid.TryParse(value, out var id))
        {
            return id;
        }

        return Guid.NewGuid();
    }
}
