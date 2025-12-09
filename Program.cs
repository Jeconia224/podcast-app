using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.FileProviders;
using System.IO;
using Podcast.Services;
using Microsoft.EntityFrameworkCore;
using Podcast.Data;

var builder = WebApplication.CreateBuilder(args);

// Add configuration from multiple sources
builder.Configuration
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
    .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables(); // CRITICAL for Render deployment

// Add Controllers
builder.Services.AddControllers();

// Enable HttpClient factory
builder.Services.AddHttpClient();

// Enable Memory Caching
builder.Services.AddMemoryCache();

// Add Podcast Service
builder.Services.AddScoped<IPodcastService, PodcastService>();

// Database Configuration
var connectionString = Environment.GetEnvironmentVariable("DATABASE_URL");
if (!string.IsNullOrEmpty(connectionString))
{
    // Render provides PostgreSQL connection string
    // Convert to SQL Server format or use PostgreSQL
    Console.WriteLine("Using environment variable DATABASE_URL");

    // Option 1: If you want to use PostgreSQL on Render
    // builder.Services.AddDbContext<ApplicationDbContext>(options =>
    //     options.UseNpgsql(connectionString));

    // Option 2: If Render provides SQL Server
    builder.Services.AddDbContext<ApplicationDbContext>(options =>
        options.UseSqlServer(connectionString));
}
else
{
    // Local development - use appsettings.json
    builder.Services.AddDbContext<ApplicationDbContext>(options =>
        options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));
}

// Enable CORS
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

// Add Swagger (optional - disable in production if you want)
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();
}

var app = builder.Build();

// Configure the HTTP request pipeline
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Enable CORS
app.UseCors();

// 1. Enable default files (index.html, default.html, etc.)
app.UseDefaultFiles();

// 2. Enable static files (css, js, images)
app.UseStaticFiles();

// Add routing
app.UseRouting();

// Map controllers
app.MapControllers();

// Make sure wwwroot exists
var wwwrootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
if (!Directory.Exists(wwwrootPath))
{
    Directory.CreateDirectory(wwwrootPath);
    Console.WriteLine($"Created wwwroot directory at: {wwwrootPath}");
}

// Health check endpoint for Render
app.MapGet("/health", () => Results.Ok(new { status = "Healthy", timestamp = DateTime.UtcNow }));

// Fallback to HomePage.html for client-side routing
app.MapFallbackToFile("HomePage.html");

// Set the port for Render
var port = Environment.GetEnvironmentVariable("PORT") ?? "8080";
app.Urls.Add($"http://0.0.0.0:{port}");

Console.WriteLine($"Application starting on port: {port}");
Console.WriteLine($"Environment: {app.Environment.EnvironmentName}");

app.Run();