using Order.Api;
using Order.Api.Endpoints;
using Shared.Contracts;
using Shared.Observability;

EnvironmentLoader.Load();

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddEnvironmentVariables();
builder.Services.AddAppTelemetry(builder.Configuration, "order-api");
builder.Services.AddApiServices(builder.Configuration);

var app = builder.Build();

app.UseHttpsRedirection();
app.MapOrderEndpoints();

app.Run();

public partial class Program { }
