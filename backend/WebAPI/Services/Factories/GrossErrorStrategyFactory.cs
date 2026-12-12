using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WebAPI.Configuration;
using WebAPI.Models;
using WebAPI.Services.Strategies;

namespace WebAPI.Services.Factories
{
    /// <summary>
    /// Реализация фабрики стратегий поиска грубых ошибок, получающая все стратегии из DI-контейнера.
    /// </summary>
    public class GrossErrorStrategyFactory : IGrossErrorStrategyFactory
    {
        private readonly SinglePassGrossErrorDetectionStrategy _singlePassStrategy;
        private readonly IterativeGrossErrorDetectionStrategy _iterativeStrategy;
        private readonly TreeSearchGrossErrorDetectionStrategy _treeSearchStrategy;
        private readonly OriginalTreeGrossErrorDetectionStrategy _originalTreeStrategy;
        private readonly BalanceSolverOptions _options;

        [ActivatorUtilitiesConstructor]
        public GrossErrorStrategyFactory(
            SinglePassGrossErrorDetectionStrategy singlePassStrategy,
            IterativeGrossErrorDetectionStrategy iterativeStrategy,
            TreeSearchGrossErrorDetectionStrategy treeSearchStrategy,
            OriginalTreeGrossErrorDetectionStrategy originalTreeStrategy,
            IOptions<BalanceSolverOptions> options)
        {
            ArgumentNullException.ThrowIfNull(singlePassStrategy);
            ArgumentNullException.ThrowIfNull(iterativeStrategy);
            ArgumentNullException.ThrowIfNull(treeSearchStrategy);
            ArgumentNullException.ThrowIfNull(originalTreeStrategy);
            ArgumentNullException.ThrowIfNull(options);

            _singlePassStrategy = singlePassStrategy;
            _iterativeStrategy = iterativeStrategy;
            _treeSearchStrategy = treeSearchStrategy;
            _originalTreeStrategy = originalTreeStrategy;
            _options = options.Value;
        }

        public GrossErrorStrategyFactory()
            : this((BalanceSolverOptions?)null)
        {
        }

        public GrossErrorStrategyFactory(BalanceSolverOptions? options)
        {
            _options = options ?? new BalanceSolverOptions();
            var wrapped = Options.Create(_options);
            _singlePassStrategy = new SinglePassGrossErrorDetectionStrategy(wrapped);
            _iterativeStrategy = new IterativeGrossErrorDetectionStrategy(wrapped);
            _treeSearchStrategy = new TreeSearchGrossErrorDetectionStrategy(wrapped);
            _originalTreeStrategy = new OriginalTreeGrossErrorDetectionStrategy(wrapped);
        }

        public IGrossErrorDetectionStrategy SelectStrategy(GlobalTestResult globalTest)
        {
            ArgumentNullException.ThrowIfNull(globalTest);

            var severelyUnbalancedNodes = globalTest.Residuals.Count(
                residual => Math.Abs(residual) > _options.SevereNodeResidualThreshold);

            return severelyUnbalancedNodes > 1
                ? GetStrategy(_options.MultiErrorStrategy)
                : _singlePassStrategy;
        }

        public IGrossErrorDetectionStrategy GetStrategy(string strategyKey)
        {
            if (string.IsNullOrWhiteSpace(strategyKey))
            {
                return _treeSearchStrategy;
            }

            return strategyKey.Trim().ToLowerInvariant() switch
            {
                "singlepass" or "singlepassgrosserrordetectionstrategy" => _singlePassStrategy,
                "iterative" or "iterativegrosserrordetectionstrategy" => _iterativeStrategy,
                "originaltree" or "original" or "originaltreegrosserrordetectionstrategy" => _originalTreeStrategy,
                "treesearch" or "tree" or "treesearchgrosserrordetectionstrategy" => _treeSearchStrategy,
                _ => throw new ArgumentException($"Неизвестная стратегия поиска грубых ошибок: '{strategyKey}'", nameof(strategyKey))
            };
        }
    }
}
