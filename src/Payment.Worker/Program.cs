using Payment.Worker;
using Shared.Contracts;
using Shared.Observability;

EnvironmentLoader.Load();

var builder = Host.CreateApplicationBuilder(args);

builder.Configuration.AddEnvironmentVariables();
builder.Services.AddAppTelemetry(builder.Configuration, "payment-worker");
builder.Services.AddPaymentWorker(builder.Configuration);

var host = builder.Build();
host.Run();
