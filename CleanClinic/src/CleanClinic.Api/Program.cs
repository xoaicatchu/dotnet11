using CleanClinic.Api;
using CleanClinic.Application.Abstractions;
using CleanClinic.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("Default") ?? "Data Source=cleanclinic.db");
builder.Services.AddClinicAuth(builder.Configuration);
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ConflictExceptionHandler>();

var app = builder.Build();
await app.Services.InitializeDatabaseAsync(
    app.Configuration["Demo:Password"] ?? throw new InvalidOperationException("Thiếu cấu hình Demo:Password"));

app.UseExceptionHandler();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapOpenApi();
app.MapAuthEndpoints();
app.MapClinicEndpoints();

app.Run();

public partial class Program;
