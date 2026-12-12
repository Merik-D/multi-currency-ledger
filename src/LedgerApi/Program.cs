using LedgerApi.Domain;
using LedgerApi.Features.System;
using LedgerApi.Infrastructure;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Ledger") ?? "Data Source=ledger.db"));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    DatabaseInitializer.Initialize(dbContext);
}

app.UseSwagger();
app.UseSwaggerUI();

app.MapSystemEndpoints();

app.Run();

public partial class Program;
