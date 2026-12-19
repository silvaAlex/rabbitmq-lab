using Payment.Worker;
using Shared.Contracts;

EnvironmentLoader.Load();

var builder = Host.CreateApplicationBuilder(args);

builder.Configuration.AddEnvironmentVariables();
builder.Services.AddPaymentWorker(builder.Configuration);

var host = builder.Build();
host.Run();
