using CleanClinic.Api;
using CleanClinic.Api.Controllers;
using CleanClinic.Application.Abstractions;
using CleanClinic.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration.GetConnectionString("Default") ?? "Data Source=cleanclinic.db");
builder.Services.AddClinicAuth(builder.Configuration);
// Thiếu trường thì để validator của Application báo lỗi theo một format, MVC không tự chặn trước.
builder.Services.AddControllers(o => o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true);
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
app.MapControllers();

app.Run();

public partial class Program;
