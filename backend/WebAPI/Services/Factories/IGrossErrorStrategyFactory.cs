using WebAPI.Models;
using WebAPI.Services.Strategies;

namespace WebAPI.Services.Factories
{
    /// <summary>
    /// Фабрика и селектор стратегий поиска грубых ошибок (паттерны Factory и Strategy).
    /// </summary>
    public interface IGrossErrorStrategyFactory
    {
        /// <summary>
        /// Динамически выбирает стратегию поиска грубых ошибок на основе результатов глобального теста и настроек.
        /// </summary>
        IGrossErrorDetectionStrategy SelectStrategy(GlobalTestResult globalTest);

        /// <summary>
        /// Возвращает стратегию по символьному ключу ("SinglePass", "Iterative", "TreeSearch", "OriginalTree").
        /// </summary>
        IGrossErrorDetectionStrategy GetStrategy(string strategyKey);
    }
}
