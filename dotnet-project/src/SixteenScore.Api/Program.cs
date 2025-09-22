using Amazon.DynamoDBv2;
using SixteenScore.Api.Configuration;
using SixteenScore.Api.Extensions;
using SixteenScore.Api.Repositories;
using SixteenScore.Api.Services;
using Serilog;
using Slugify;
using System.Security.Authentication;

// Create builder first
var builder = WebApplication.CreateBuilder(args);

// Load .env file BEFORE configuring anything else
// The .env file is in the project root, not in the src/SixteenScore.Api directory
var projectRoot = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "..", ".."));
var envPath = Path.Combine(projectRoot, ".env");
DotNetEnv.Env.Load(envPath);

// Add environment variables AFTER loading .env - this ensures .env variables are included
builder.Configuration.AddEnvironmentVariables();

// Configure Serilog from environment variables with enhanced logging
var logDirectory = Environment.GetEnvironmentVariable("SERILOG_LOG_DIRECTORY") ?? "logs";
var minimumLevel = Enum.Parse<Serilog.Events.LogEventLevel>(
    Environment.GetEnvironmentVariable("SERILOG_MINIMUM_LEVEL") ?? "Information");
var consoleLevel = Enum.Parse<Serilog.Events.LogEventLevel>(
    Environment.GetEnvironmentVariable("SERILOG_CONSOLE_LEVEL") ?? "Information");
var fileLevel = Enum.Parse<Serilog.Events.LogEventLevel>(
    Environment.GetEnvironmentVariable("SERILOG_FILE_LEVEL") ?? "Debug");
var enableConsole = bool.Parse(Environment.GetEnvironmentVariable("SERILOG_ENABLE_CONSOLE") ?? "true");
var enableFile = bool.Parse(Environment.GetEnvironmentVariable("SERILOG_ENABLE_FILE") ?? "true");

var loggerConfig = new LoggerConfiguration()
    .MinimumLevel.Is(minimumLevel)
    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("System", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", Serilog.Events.LogEventLevel.Information)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("Application", "16Score-API")
    .Enrich.WithProperty("Environment", builder.Environment.EnvironmentName);

if (enableConsole)
{
    loggerConfig.WriteTo.Console(
        restrictedToMinimumLevel: consoleLevel,
        outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] [{Application}] {Message:lj} {Properties:j}{NewLine}{Exception}");
}

if (enableFile)
{
    // Ensure logs directory exists
    Directory.CreateDirectory(logDirectory);

    // Debug level file logging
    loggerConfig.WriteTo.File(
        Path.Combine(logDirectory, "debug", "sixteenscore-api-debug-.log"),
        restrictedToMinimumLevel: Serilog.Events.LogEventLevel.Debug,
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 7,
        outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} {Level:u3}] [{Application}] {SourceContext} {Message:lj} {Properties:j}{NewLine}{Exception}");

    // Info level file logging
    loggerConfig.WriteTo.File(
        Path.Combine(logDirectory, "info", "sixteenscore-api-info-.log"),
        restrictedToMinimumLevel: Serilog.Events.LogEventLevel.Information,
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 14,
        outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} {Level:u3}] [{Application}] {Message:lj} {Properties:j}{NewLine}{Exception}");

    // Warning/Error level file logging
    loggerConfig.WriteTo.File(
        Path.Combine(logDirectory, "errors", "sixteenscore-api-errors-.log"),
        restrictedToMinimumLevel: Serilog.Events.LogEventLevel.Warning,
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30,
        outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} {Level:u3}] [{Application}] {SourceContext} {Message:lj} {Properties:j}{NewLine}{Exception}");
}

Log.Logger = loggerConfig.CreateLogger();

builder.Host.UseSerilog();

// Add services to the container
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Use camelCase for JSON property names to match Lambda expectations
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        // Ensure all DateTime values are serialized as Indian timezone (IST +05:30)
        options.JsonSerializerOptions.Converters.Add(new SixteenScore.Api.Converters.IndianTimeZoneConverter());
        options.JsonSerializerOptions.Converters.Add(new SixteenScore.Api.Converters.IndianNullableTimeZoneConverter());
        options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        // Note: Enum converters are handled by custom converters in the models
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new() { Title = "16Score API", Version = "v1" });
    c.IncludeXmlComments(Path.Combine(AppContext.BaseDirectory, "SixteenScore.Api.xml"));
});

// Configuration
builder.Services.Configure<DynamoDbConfig>(
    builder.Configuration.GetSection(DynamoDbConfig.SectionName));
builder.Services.Configure<LambdaConfig>(
    builder.Configuration.GetSection(LambdaConfig.SectionName));
builder.Services.Configure<S3Config>(
    builder.Configuration.GetSection(S3Config.SectionName));
builder.Services.Configure<CdnConfig>(
    builder.Configuration.GetSection(CdnConfig.SectionName));

// AWS Services
builder.Services.AddAWSService<IAmazonDynamoDB>();

// HTTP Client for Lambda with enhanced TLS/SSL configuration
builder.Services.AddHttpClient<ILambdaIntegrationService, LambdaIntegrationService>(client =>
{
    var lambdaConfig = builder.Configuration.GetSection(LambdaConfig.SectionName).Get<LambdaConfig>();
    client.BaseAddress = new Uri(lambdaConfig?.BaseUrl ?? "");
    client.Timeout = TimeSpan.FromSeconds(lambdaConfig?.TimeoutSeconds ?? 30);
    // Add User-Agent for better AWS compatibility
    client.DefaultRequestHeaders.Add("User-Agent", "16Score-DotNet-API/1.0");
})
.ConfigurePrimaryHttpMessageHandler(() =>
{
    var handler = new HttpClientHandler();

    // Configure TLS/SSL for AWS API Gateway compatibility
    handler.SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;

    if (builder.Environment.IsDevelopment())
    {
        // For development: bypass SSL validation
        handler.ServerCertificateCustomValidationCallback = (sender, cert, chain, sslPolicyErrors) => true;
    }

    // Additional settings for better compatibility
    handler.UseCookies = false;
    handler.UseProxy = false;

    return handler;
});

// Application Services
builder.Services.AddScoped<IArticleRepository, DynamoDbArticleRepository>();
builder.Services.AddScoped<IArticleService, ArticleService>();
builder.Services.AddScoped<ILambdaIntegrationService, LambdaIntegrationService>();

// Article Deletion Services
builder.Services.AddScoped<IArticleDeletionService, ArticleDeletionService>();
builder.Services.AddScoped<IS3ImageArchivalService, S3ImageArchivalService>();

// Image Upload Services
builder.Services.AddScoped<IImageUploadService, ImageUploadService>();

// AWS S3 for image archival
builder.Services.AddAWSService<Amazon.S3.IAmazonS3>();

// External Dependencies
builder.Services.AddSingleton<SixteenScore.Api.Services.ISlugHelper, SixteenScore.Api.Services.SlugHelper>();
builder.Services.AddHttpClient();

// AutoMapper
builder.Services.AddAutoMapper(typeof(Program));

// CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

// Validation - FluentValidation is optional for now
// builder.Services.AddFluentValidationAutoValidation();

var app = builder.Build();

// Configure the HTTP request pipeline
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "16Score API V1");
        c.RoutePrefix = "swagger";
    });
}

app.UseHttpsRedirection();
app.UseCors("AllowAll");
app.UseAuthorization();
app.MapControllers();

// Health check endpoint
app.MapGet("/health", () => new { Status = "Healthy", Timestamp = DateTime.UtcNow });

// Lambda health check endpoint
app.MapGet("/health/lambda", async (ILambdaIntegrationService lambdaService) =>
{
    var isHealthy = await lambdaService.IsLambdaHealthyAsync();
    return new { Status = isHealthy ? "Healthy" : "Unhealthy", Service = "Lambda", Timestamp = DateTime.UtcNow };
});

try
{
    Log.Information("🚀 Starting 16Score API on {Environment}", builder.Environment.EnvironmentName);
    Log.Information("📂 Log Directory: {LogDirectory}", logDirectory);
    Log.Information("🔧 Configuration loaded from .env file");
    Log.Information("🌐 Application URL: {Url}", Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? "Not specified");
    Log.Information("🗄️  DynamoDB Table: {TableName}", Environment.GetEnvironmentVariable("DynamoDb__TableName"));
    Log.Information("☁️  AWS Region: {Region}", Environment.GetEnvironmentVariable("AWS_REGION"));
    Log.Information("🚀 Lambda URL: {LambdaUrl}", Environment.GetEnvironmentVariable("Lambda__BaseUrl"));
    Log.Information("📦 S3 Image Bucket: {ImageBucket}", Environment.GetEnvironmentVariable("AWS__S3__ImageBucket"));
    Log.Information("🌍 CDN Base URL: {CdnUrl}", Environment.GetEnvironmentVariable("CDN__BaseUrl"));

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "💥 Application terminated unexpectedly");
}
finally
{
    Log.Information("🛑 Shutting down 16Score API");
    Log.CloseAndFlush();
}