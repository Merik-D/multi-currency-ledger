using LedgerApi.Domain;
using LedgerApi.Features.Rates;
using LedgerApi.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Ledger") ?? "Data Source=ledger.db"));
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient(NbuExchangeRateService.HttpClientName, client =>
    client.Timeout = TimeSpan.FromSeconds(5));
builder.Services.AddScoped<NbuExchangeRateService>();
builder.Services.AddScoped<RequestLoggingMiddleware>();
builder.Services.AddScoped<ApiKeyAuthenticationMiddleware>();
builder.Services.AddApiKeyRateLimiting();
builder.Services.AddControllers();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("ApiKey", new OpenApiSecurityScheme
    {
        Description = "Enter the API key used in the X-API-Key header.",
        Name = "X-API-Key",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("ApiKey", document)] = []
    });
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    DatabaseInitializer.Initialize(dbContext);
}

app.UseMiddleware<RequestLoggingMiddleware>();
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsJsonAsync(new { error = "An unexpected server error occurred." });
}));
app.UseMiddleware<ApiKeyAuthenticationMiddleware>();
app.UseRateLimiter();

app.UseSwagger();
app.UseSwaggerUI();

app.MapControllers();

app.Run();

public partial class Program;
