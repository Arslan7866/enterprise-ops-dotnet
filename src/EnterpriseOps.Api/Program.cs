using System.Text;
using System.Text.Json.Serialization;
using EnterpriseOps.Api;
using EnterpriseOps.Application.Common;
using EnterpriseOps.Application.Contracts;
using EnterpriseOps.Domain.Events;
using EnterpriseOps.Infrastructure.Auth;
using EnterpriseOps.Infrastructure.Modules;
using EnterpriseOps.Infrastructure.Persistence;
using EnterpriseOps.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

var connectionString = builder.Configuration.GetConnectionString("Default") ?? "Data Source=enterprise-ops.db";
builder.Services.AddDbContext<AppDbContext>(o => o.UseSqlite(connectionString));

builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwt.SigningKey) || jwt.SigningKey.Length < 32)
    throw new InvalidOperationException("Jwt:SigningKey must be configured with at least 32 characters.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<StockLedger>();
builder.Services.AddScoped<IInventoryService, InventoryService>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<ISalesOrderService, SalesOrderService>();
builder.Services.AddScoped<IInvoiceService, InvoiceService>();
builder.Services.AddScoped<IPurchaseOrderService, PurchaseOrderService>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<IAnalyticsService, AnalyticsService>();

// Domain event pipeline and the built-in modules that listen to it.
builder.Services.AddScoped<IDomainEventPublisher, DomainEventPublisher>();
builder.Services.AddDomainEventHandler<OrderStatusChangedEvent, OrderAuditHandler>();
builder.Services.AddDomainEventHandler<InvoiceStatusChangedEvent, OrderAuditHandler>();
builder.Services.AddDomainEventHandler<LowStockDetectedEvent, LowStockAlertHandler>();
builder.Services.AddDomainEventHandler<StockChangedEvent, WebhookDispatchHandler>();
builder.Services.AddDomainEventHandler<LowStockDetectedEvent, WebhookDispatchHandler>();
builder.Services.AddDomainEventHandler<OrderStatusChangedEvent, WebhookDispatchHandler>();
builder.Services.AddDomainEventHandler<InvoiceStatusChangedEvent, WebhookDispatchHandler>();
builder.Services.AddHttpClient<IWebhookTransport, HttpWebhookTransport>();

builder.Services.AddControllers().AddJsonOptions(o =>
{
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? new[] { "http://localhost:5173" })
    .AllowAnyHeader()
    .AllowAnyMethod()));

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Enterprise Ops API",
        Version = "v1",
        Description = "Inventory ledger, sales orders, CRM invoices and analytics for multiple tenants."
    });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var (status, title) = error switch
    {
        NotFoundException => (StatusCodes.Status404NotFound, "Not found"),
        InsufficientStockException => (StatusCodes.Status409Conflict, "Insufficient stock"),
        BusinessRuleException => (StatusCodes.Status422UnprocessableEntity, "Business rule violation"),
        AuthException => (StatusCodes.Status401Unauthorized, "Authentication failed"),
        DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Record changed by another user"),
        _ => (StatusCodes.Status500InternalServerError, "Unexpected error")
    };

    if (status == 500) app.Logger.LogError(error, "Unhandled exception");

    context.Response.StatusCode = status;
    await context.Response.WriteAsJsonAsync(new ProblemDetails
    {
        Status = status,
        Title = title,
        Detail = status == 500 ? "Something went wrong while processing the request." : error?.Message
    });
}));

app.UseSwagger();
app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "Enterprise Ops API v1"));

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok", time = DateTime.UtcNow }));

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    if (builder.Configuration.GetValue("Seed:Enabled", true))
        await DbSeeder.SeedAsync(db);
}

app.Run();

public partial class Program { }
