using WebAPI.Services;
using WebAPI.Services.Decorators;
using WebAPI.Services.Strategies;

internal class Program
{
    private static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);

        // Configure console logging with timestamps
        builder.Logging.ClearProviders();
        builder.Logging.AddSimpleConsole(options =>
        {
            options.TimestampFormat = "[yyyy-MM-dd HH:mm:ss] ";
            options.SingleLine = true;
        });

        // Add services to the container.
        builder.Services.AddControllers();
        builder.Services.AddScoped<IQpSolverStrategy, GoldfarbIdnaniSolverStrategy>();
        builder.Services.AddScoped<BalanceService>();
        builder.Services.AddScoped<IBalanceService>(sp =>
            new LoggingBalanceServiceDecorator(
                sp.GetRequiredService<BalanceService>(),
                sp.GetRequiredService<ILogger<LoggingBalanceServiceDecorator>>()));

        // Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen();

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

        app.UseHttpsRedirection();

        app.UseCors("AllowAll");

        app.UseAuthorization();

        app.MapControllers();

        app.Run();
    }
}
