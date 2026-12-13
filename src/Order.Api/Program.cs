using Shared.Contracts;
using Shared.Contracts.Orders;
using MassTransit;
using Order.Api;

EnvironmentLoader.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddEnvironmentVariables();

builder.Services.AddApiServices(builder.Configuration);

var app = builder.Build();

app.UseHttpsRedirection();

app.MapGet("/", () => "Ecommerce is running. POST /orders para publicar um evento de OrderPlacedEvent.");

app.MapPost("/orders", async (IPublishEndpoint publishEndpoint, CancellationToken ct) =>
{
   var evt = new OrderPlacedEvent(Guid.NewGuid(), DateTime.UtcNow);
   await publishEndpoint.Publish(evt, ct);
   return Results.Accepted(uri: $"/orders/{evt.OrderId}", value: new { Id = evt.OrderId });
});

app.Run();


