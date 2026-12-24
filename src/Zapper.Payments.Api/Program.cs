using Zapper.Payments.Api;
using Zapper.Payments.Api.Helpers;
using Zapper.Payments.Application;
using Zapper.Payments.Infrastructure;

if (args is ["--health-check"])
{
    return await ApiHealthProbeHelper.CheckAsync();
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.AddInfrastructure("zapper-payments-api");
builder.Services.AddApi(builder.Configuration);

var app = builder.Build();
app.MapApi();

await app.RunAsync();
return 0;
