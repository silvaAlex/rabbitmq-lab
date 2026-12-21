using Inventory.Worker;
using Shared.Contracts;
using Shared.Observability;

EnvironmentLoader.Load();

var builder = Host.CreateApplicationBuilder(args);

builder.Configuration.AddEnvironmentVariables();
builder.Services.AddAppTelemetry(builder.Configuration, "inventory-worker");
builder.Services.AddInventoryWorker(builder.Configuration);

var host = builder.Build();
host.Run();
