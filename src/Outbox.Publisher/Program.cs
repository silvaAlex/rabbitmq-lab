using Outbox.Publisher;
using Shared.Contracts;

EnvironmentLoader.Load();

var builder = Host.CreateApplicationBuilder(args);

builder.Configuration.AddEnvironmentVariables();
builder.Services.AddOutboxPublisher(builder.Configuration);

var host = builder.Build();
host.Run();
