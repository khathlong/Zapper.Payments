using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Scalar.AspNetCore;
using Zapper.Payments.Api.Endpoints;
using Zapper.Payments.Api.ErrorHandling;
using Zapper.Payments.Application.Persistence;
using Zapper.Payments.Infrastructure.Configuration;
using Zapper.Payments.Infrastructure.Observability;
using Zapper.Payments.Infrastructure.Persistence;
using Zapper.Payments.Infrastructure.Security;

if (args is ["--health-check"])
{
    return await ContainerHealthProbe.CheckHttpAsync();
}

var builder = WebApplication.CreateBuilder(args);

builder.AddObservability("zapper-payments-api");

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddWebhookOptions(builder.Configuration);
builder.Services.AddSubmissionOptions(builder.Configuration);
builder.Services.AddSingleton<BasicAuthVerifier>();
builder.Services.AddSingleton<HmacSignatureVerifier>();
builder.Services.AddPaymentsDatabase(builder.Configuration.GetRequired(EnvironmentVariables.PaymentsDbConnection));

builder.Services.AddApiProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddValidation();
builder.Services.AddOpenApi();

// Database only: Acme is never part of a health check.
builder.Services.AddHealthChecks().AddDbContextCheck<PaymentsDbContext>(tags: ["ready"]);

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapOpenApi();
app.MapScalarApiReference("/scalar");

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains("ready") });

app.MapPaymentEndpoints();
app.MapWebhookEndpoints();
app.MapReportEndpoints();

await app.RunAsync();
return 0;
