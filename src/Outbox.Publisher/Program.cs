using Outbox.Publisher;
using Shared.Contracts;
using Shared.Observability;

EnvironmentLoader.Load();

var builder = Host.CreateApplicationBuilder(args);

builder.Configuration.AddEnvironmentVariables();
builder.Services.AddAppTelemetry(builder.Configuration, "outbox-publisher");
builder.Services.AddOutboxPublisher(builder.Configuration);

var host = builder.Build();
host.Run();
