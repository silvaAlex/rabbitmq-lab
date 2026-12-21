using Notification.Worker;
using Shared.Contracts;
using Shared.Observability;

EnvironmentLoader.Load();

var builder = Host.CreateApplicationBuilder(args);

builder.Configuration.AddEnvironmentVariables();
builder.Services.AddAppTelemetry(builder.Configuration, "notification-worker");
builder.Services.AddNotificationWorker(builder.Configuration);
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
