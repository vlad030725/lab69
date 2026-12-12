using DataService.Data;
using DataService.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddDbContext<PlantDbContext>(options =>
{
    options.UseNpgsql(builder.Configuration.GetConnectionString("PlantDb"));
});
builder.Services.AddScoped<IPlantDataService, PlantDataService>();
builder.Services.AddHttpClient<ISolverClient, SolverClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Solver:BaseUrl"] ?? "http://127.0.0.1:5205");
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.UseCors("AllowAll");
app.MapControllers();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<PlantDbContext>();
    await DbInitializer.InitializeAsync(db);
}

app.Run();
