using EventPulseAI.API.Endpoints;
using EventPulseAI.API.Hubs;
using EventPulseAI.Application.Common.Behaviors;
using EventPulseAI.Application.Common.Interfaces;
using EventPulseAI.Application.Features.Events;
using EventPulseAI.Infrastructure.AI;
using EventPulseAI.Infrastructure.Caching;
using EventPulseAI.Infrastructure.Notifications;
using EventPulseAI.Infrastructure.Payments;
using EventPulseAI.Infrastructure.Persistence;
using EventPulseAI.Infrastructure.Storage;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Win32;
using Scalar.AspNetCore;
using StackExchange.Redis;
using System.Security.Claims;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("Postgres connection string is missing in User Secrets.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString, npgsqlOptions =>
    {
        npgsqlOptions.UseVector();
        npgsqlOptions.CommandTimeout(60);
    }));

var auth0Domain = builder.Configuration["Auth0:Domain"]
    ?? throw new InvalidOperationException("Auth0:Domain missing.");
var auth0Audience = builder.Configuration["Auth0:Audience"]
    ?? throw new InvalidOperationException("Auth0:Audience missing.");

// 1. Add JWT Bearer Authentication
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = $"https://{auth0Domain}/";
        options.Audience = auth0Audience;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            NameClaimType = ClaimTypes.NameIdentifier,
            // Maps Auth0's custom roles array directly into .NET [Authorize(Roles = "...")]
            RoleClaimType = "https://eventpulse.com"
        };
    });

// 2. Define Role-Based Authorization Policies
builder.Services.AddAuthorizationBuilder()                                               
    .AddPolicy("AdminOnly", policy => policy.RequireRole("PlatformAdmin"))
    .AddPolicy("OrganizerOnly", policy => policy.RequireRole("Organizer", "PlatformAdmin"))
    .AddPolicy("ScannerAccess", policy => policy.RequireRole("ScannerStaff", "Organizer", "PlatformAdmin"));

// 1.Automatically registers CreateEventValidator, CreateVenueValidator, etc.
builder.Services.AddValidatorsFromAssembly(typeof(CreateEventCommand).Assembly);

// 2. Registers MediatR + the automatic ValidationBehavior pipeline
builder.Services.AddMediatR(cfg =>
{
    cfg.RegisterServicesFromAssembly(typeof(CreateEventCommand).Assembly);
    cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
});

builder.Services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
builder.Services.AddSingleton<IAiEmbeddingService, GeminiEmbeddingService>();
builder.Services.AddSingleton<IImageStorageService, CloudinaryStorageService>();

var redisConnectionString = builder.Configuration.GetConnectionString("Redis")
    ?? throw new InvalidOperationException("Upstash Redis connection string is missing.");

// Upstash Redis requires AbortOnConnectFail = false for serverless TLS connections
var redisOptions = ConfigurationOptions.Parse(redisConnectionString);
redisOptions.AbortOnConnectFail = false;

builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisOptions));
builder.Services.AddScoped<ISeatLockService, RedisSeatLockService>();
builder.Services.AddScoped<ISeatNotificationService, SignalRSeatNotificationService>();
builder.Services.AddSignalR();

builder.Services.AddScoped<IPaymentGateway, StripePaymentGateway>();
builder.Services.AddScoped<IPaymentGatewayFactory, PaymentGatewayFactory>();

builder.Services.AddSingleton<ITicketGeneratorService, TicketGeneratorService>();
builder.Services.AddScoped<INotificationService, EmailSmsNotificationService>();

builder.Services.AddSingleton<IAiCopilotService, GeminiCopilotService>();
builder.Services.AddHostedService<OutboxProcessorService>();

builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo("/root/.aspnet/DataProtection-Keys"))
    .SetApplicationName("EventPulseAI");

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference(options =>
    {
        options.WithTitle("EventPulse AI — API Reference")
               .WithTheme(ScalarTheme.Purple);
    });
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.UseExceptionHandler(exceptionApp =>
{
    exceptionApp.Run(async context =>
    {
        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        if (exception is ValidationException validationException)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            var errors = validationException.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(e => e.Key, e => e.Select(error => error.ErrorMessage).ToArray());

            await context.Response.WriteAsJsonAsync(new
            {
                Status = 400,
                Title = "Validation failed",
                Errors = errors
            });
            return;
        }

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(new
        {
            Status = 500,
            Title = "An unexpected server error occurred"
        });
    });
});

app.MapEventEndpoints();

app.MapBookingEndpoints();

app.MapOperationsEndpoints();

app.MapHub<SeatHub>("/hubs/seats");

app.Run();
