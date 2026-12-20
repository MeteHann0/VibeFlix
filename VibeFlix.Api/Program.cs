using Microsoft.EntityFrameworkCore;
using VibeFlix.Api.Data;
using VibeFlix.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddHttpClient<MlService>(client => client.Timeout = TimeSpan.FromMinutes(10)); 

// React frontend'i (localhost:5173) için CORS izni ekliyoruz
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReactApp", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"),
        o => o.UseVector()));

builder.Services.AddOpenApi();

var app = builder.Build();

// Auto-migrate veritabanını Docker üzerinde ilk açılışta kurmak için
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    dbContext.Database.Migrate();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

// CORS Middleware'ini aktif et
app.UseCors("AllowReactApp");

app.UseAuthorization();
app.MapControllers(); // Controller rotalarını aktif ediyoruz

app.Run();
