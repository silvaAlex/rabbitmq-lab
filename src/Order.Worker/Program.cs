using Order.Worker;
using Shared.Contracts;
using Shared.Observability;

EnvironmentLoader.Load();

var builder = Host.CreateApplicationBuilder(args);

builder.Configuration.AddEnvironmentVariables();
builder.Services.AddAppTelemetry(builder.Configuration, "order-worker");
builder.Services.AddOrderWorker(builder.Configuration);

var host = builder.Build();
host.Run();
