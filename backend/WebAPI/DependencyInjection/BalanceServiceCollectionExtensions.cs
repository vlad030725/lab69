using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WebAPI.Configuration;
using WebAPI.Services;
using WebAPI.Services.Decorators;
using WebAPI.Services.Factories;
using WebAPI.Services.Strategies;

namespace WebAPI.DependencyInjection
{
    /// <summary>
    /// Методы расширения регистрации зависимостей решателя материального баланса в DI-контейнере.
    /// Объединяют паттерны Dependency Injection, Options, Strategy, Factory и Decorator.
    /// </summary>
    public static class BalanceServiceCollectionExtensions
    {
        public static IServiceCollection AddBalanceSolvingServices(
            this IServiceCollection services,
            IConfiguration? configuration = null,
            Action<BalanceSolverOptions>? configureOptions = null)
        {
            ArgumentNullException.ThrowIfNull(services);

            var optionsBuilder = services.AddOptions<BalanceSolverOptions>();
            if (configuration is not null)
            {
                optionsBuilder.Bind(configuration.GetSection(BalanceSolverOptions.SectionName));
            }

            if (configureOptions is not null)
            {
                optionsBuilder.Configure(configureOptions);
            }

            // Стратегия решения задачи квадратичного программирования
            services.AddScoped<IQpSolverStrategy, GoldfarbIdnaniSolverStrategy>();

            // Стратегии поиска грубых ошибок (паттерн Strategy)
            services.AddScoped<SinglePassGrossErrorDetectionStrategy>();
            services.AddScoped<IterativeGrossErrorDetectionStrategy>();
            services.AddScoped<TreeSearchGrossErrorDetectionStrategy>();
            services.AddScoped<OriginalTreeGrossErrorDetectionStrategy>();

            services.AddScoped<IGrossErrorDetectionStrategy>(sp => sp.GetRequiredService<SinglePassGrossErrorDetectionStrategy>());
            services.AddScoped<IGrossErrorDetectionStrategy>(sp => sp.GetRequiredService<IterativeGrossErrorDetectionStrategy>());
            services.AddScoped<IGrossErrorDetectionStrategy>(sp => sp.GetRequiredService<TreeSearchGrossErrorDetectionStrategy>());
            services.AddScoped<IGrossErrorDetectionStrategy>(sp => sp.GetRequiredService<OriginalTreeGrossErrorDetectionStrategy>());

            // Фабрика выбора стратегии (паттерн Factory)
            services.AddScoped<IGrossErrorStrategyFactory, GrossErrorStrategyFactory>();

            // Основной сервис и логирующий декоратор (паттерн Decorator)
            services.AddScoped<BalanceService>(sp =>
                new BalanceService(
                    sp.GetRequiredService<IQpSolverStrategy>(),
                    sp.GetRequiredService<IGrossErrorStrategyFactory>(),
                    sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<BalanceSolverOptions>>(),
                    sp.GetRequiredService<ILogger<BalanceService>>()));
            services.AddScoped<IBalanceService>(sp =>
                new LoggingBalanceServiceDecorator(
                    sp.GetRequiredService<BalanceService>(),
                    sp.GetRequiredService<ILogger<LoggingBalanceServiceDecorator>>()));

            return services;
        }
    }
}
