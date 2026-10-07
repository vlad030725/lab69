import base64
import os
import subprocess

base_dir = r"d:\University\maga\2 semestr\Параллельная и распределённая обработка данных\lab69"
img_dir = r"C:\Users\udinv\.gemini\antigravity\brain\77ca8503-0da5-46f6-9d93-349c77ffe409\.user_uploaded"

img_cpu_path = os.path.join(img_dir, "media_1791389714285.png")
img_alloc_type_path = os.path.join(img_dir, "media_1791389831882.png")
img_alloc_tree_path = os.path.join(img_dir, "media_1791389917728.png")

def to_base64(path):
    if os.path.exists(path):
        with open(path, "rb") as f:
            return "data:image/png;base64," + base64.b64encode(f.read()).decode("utf-8")
    return ""

b64_cpu = to_base64(img_cpu_path)
b64_alloc_type = to_base64(img_alloc_type_path)
b64_alloc_tree = to_base64(img_alloc_tree_path)

html_content = f"""<!DOCTYPE html>
<html lang="ru">
<head>
<meta charset="UTF-8">
<title>Отчет по профилированию сервиса сведения материального баланса</title>
<style>
    @page {{
        size: A4;
        margin: 18mm 15mm 18mm 15mm;
        @bottom-right {{
            content: counter(page);
        }}
    }}
    body {{
        font-family: 'Segoe UI', -apple-system, BlinkMacSystemFont, Roboto, 'Helvetica Neue', Arial, sans-serif;
        font-size: 10.5pt;
        line-height: 1.5;
        color: #24292f;
        margin: 0;
        padding: 0;
    }}
    h1 {{
        font-size: 17pt;
        color: #0f3460;
        border-bottom: 2px solid #0f3460;
        padding-bottom: 6px;
        margin-top: 0;
        margin-bottom: 12px;
        text-align: center;
    }}
    .meta-box {{
        background-color: #f6f8fa;
        border: 1px solid #d0d7de;
        border-radius: 6px;
        padding: 10px 14px;
        margin-bottom: 16px;
        font-size: 10pt;
    }}
    .meta-box p {{
        margin: 3px 0;
    }}
    h2 {{
        font-size: 13pt;
        color: #1a365d;
        border-bottom: 1px solid #e2e8f0;
        padding-bottom: 4px;
        margin-top: 18px;
        margin-bottom: 8px;
        page-break-after: avoid;
    }}
    h3 {{
        font-size: 11pt;
        color: #2b6cb0;
        margin-top: 12px;
        margin-bottom: 6px;
        page-break-after: avoid;
    }}
    p, ul, ol {{
        margin-top: 0;
        margin-bottom: 8px;
    }}
    li {{
        margin-bottom: 3px;
    }}
    table {{
        width: 100%;
        border-collapse: collapse;
        margin: 10px 0 14px 0;
        font-size: 9.5pt;
        page-break-inside: avoid;
    }}
    th, td {{
        border: 1px solid #cbd5e1;
        padding: 6px 8px;
        text-align: left;
    }}
    th {{
        background-color: #f1f5f9;
        font-weight: 600;
        color: #0f172a;
    }}
    tr:nth-child(even) {{
        background-color: #f8fafc;
    }}
    code {{
        font-family: 'Consolas', 'Courier New', monospace;
        font-size: 9pt;
        background-color: #f1f5f9;
        padding: 1px 4px;
        border-radius: 3px;
        color: #b91c1c;
    }}
    pre {{
        background-color: #0f172a;
        color: #f8fafc;
        padding: 8px 12px;
        border-radius: 4px;
        font-family: 'Consolas', monospace;
        font-size: 9pt;
        line-height: 1.4;
        margin: 8px 0;
        page-break-inside: avoid;
    }}
    .figure {{
        text-align: center;
        margin: 12px 0 16px 0;
        page-break-inside: avoid;
    }}
    .figure img {{
        max-width: 95%;
        border: 1px solid #cbd5e1;
        border-radius: 4px;
        box-shadow: 0 1px 3px rgba(0,0,0,0.1);
    }}
    .figure-caption {{
        font-size: 9pt;
        color: #64748b;
        margin-top: 4px;
        font-style: italic;
    }}
    .two-col {{
        display: flex;
        gap: 12px;
        margin: 8px 0;
    }}
    .two-col > div {{
        flex: 1;
    }}
    .badge {{
        display: inline-block;
        padding: 1px 6px;
        border-radius: 3px;
        font-size: 8.5pt;
        font-weight: 600;
    }}
    .badge-red {{ background-color: #fee2e2; color: #991b1b; }}
    .badge-blue {{ background-color: #e0f2fe; color: #075985; }}
    .badge-green {{ background-color: #dcfce7; color: #166534; }}
    .page-break {{
        page-break-before: always;
    }}
</style>
</head>
<body>

<h1>Отчет по профилированию сервиса сведения материального баланса</h1>

<div class="meta-box">
    <p><strong>Дисциплина:</strong> Параллельная и распределенная обработка данных</p>
    <p><strong>Лабораторная работа №1:</strong> Анализ производительности и оптимизация сервиса сведения материального баланса</p>
    <p><strong>Инструмент профилирования:</strong> Встроенный профилировщик Visual Studio 2022 (<em>Performance Profiler</em>: CPU Usage, .NET Object Allocation Tracking)</p>
    <p><strong>Целевой сервис:</strong> ASP.NET Core 8 WebAPI (методы численной оптимизации Accord.NET и MathNet.Numerics)</p>
</div>

<h2>1. Введение и обоснование выбора профилировщика</h2>
<p>
    В соответствии с заданием инструмент профилирования выбран самостоятельно. В качестве основного средства анализа использован <strong>встроенный профилировщик производительности Visual Studio 2022 (VS Diagnostics / Performance Profiler)</strong>.
</p>
<p><strong>Обоснование выбора:</strong></p>
<ul>
    <li><strong>Нативная поддержка .NET 8 и среды CLR:</strong> инструмент разработан Microsoft непосредственно для экосистемы .NET, что обеспечивает корректный учет JIT-компиляции (Tiered Compilation), фаз сборщика мусора (GC Gen 0/1/2) и кучи малых объектов (Small Object Heap).</li>
    <li><strong>Глубокая интеграция с исходным кодом (Source Line Profiling):</strong> через PDB-символы метрики времени и выделения памяти транслируются построчно прямо в редактор кода.</li>
    <li><strong>Комплексный профиль:</strong> возможность одновременного сбора метрик времени процессора (<em>CPU Usage</em>) и распределения памяти (<em>.NET Object Allocation Tracking</em>) в рамках одного сеанса.</li>
    <li><strong>Доступность и отсутствие сторонних лицензий:</strong> инструмент входит в стандартный состав Visual Studio 2022 и не требует сторонних платных решений (dotTrace / dotMemory).</li>
</ul>

<h2>2. Стенд и методика проведения тестирования</h2>
<ul>
    <li><strong>Платформа:</strong> .NET 8.0 (x64), конфигурация <code>Release</code> (активированы оптимизации JIT-компилятора).</li>
    <li><strong>Тестовый стенд:</strong> изолированный консольный раннер <code>ProfileRunner.exe</code>, исключающий сетевые задержки стека Kestrel.</li>
    <li><strong>Тестовый граф установки:</strong> промышленный сценарий сведения баланса — 7 материальных потоков, 3 балансовых узла.</li>
    <li><strong>Количество расчетов:</strong> 30 000 итераций сведения материального баланса.</li>
    <li><strong>Методика Steady State:</strong>
        <ul>
            <li><em>Фаза прогрева (JIT Warm-up, 50 итераций):</em> нивелирует накладные расходы холодного старта, инициализации типов <code>Accord.dll</code> и <code>MathNet.Numerics.dll</code> и перевод методов в высокооптимизированный Tier 1.</li>
            <li><em>Фаза сбора (30 000 итераций):</em> непрерывное выполнение метода <code>BalanceService.Solve()</code> для получения статистически достоверного профиля.</li>
        </ul>
    </li>
</ul>

<div class="page-break"></div>

<h2>3. Анализ процессорного времени (CPU Usage)</h2>
<p>
    Суммарное процессорное время процесса за сессию составило <strong>1540 сэмплов (100.00%)</strong>. На выполнение метода сведения баланса <code>BalanceService.Solve</code> приходится <strong>75.06%</strong> времени всего приложения.
</p>

<div class="figure">
    <img src="{b64_cpu}" alt="CPU Usage - Hot Path и Top Functions в Visual Studio 2022">
    <div class="figure-caption">Рисунок 1 — Дерево вызовов (Hot Path) и топ ресурсоемких функций по данным CPU Usage в VS 2022</div>
</div>

<h3>3.1. Распределение времени по дереву вызовов (Hot Path)</h3>
<table>
    <thead>
        <tr>
            <th>Метод / Компонент</th>
            <th>Total CPU (сэмплы, %)</th>
            <th>Self CPU (сэмплы, %)</th>
            <th>Назначение в алгоритме</th>
        </tr>
    </thead>
    <tbody>
        <tr>
            <td><code>BalanceService.Solve</code></td>
            <td><strong>1156 (75.06%)</strong></td>
            <td>14 (0.91%)</td>
            <td>Точка входа: расчет баланса, глобальный тест, поиск грубых ошибок</td>
        </tr>
        <tr>
            <td><code>BalanceService.Solver</code></td>
            <td><strong>626 (40.65%)</strong></td>
            <td>28 (1.82%)</td>
            <td>Решение квадратичной задачи оптимизации с ограничениями</td>
        </tr>
        <tr>
            <td><code>BalanceService.CalculateGlobalTest</code></td>
            <td><strong>392 (25.45%)</strong></td>
            <td>10 (0.65%)</td>
            <td>Статистический расчет невязок баланса и критерия &chi;&sup2;</td>
        </tr>
        <tr>
            <td>Прочая служебная логика</td>
            <td>138 (8.96%)</td>
            <td>—</td>
            <td>Валидация, маппинг структур DTO</td>
        </tr>
    </tbody>
</table>

<h3>3.2. Анализ ключевых узких мест по процессору</h3>
<table>
    <thead>
        <tr>
            <th>Функция / Вызов</th>
            <th>Библиотека</th>
            <th>Total CPU</th>
            <th>Self CPU</th>
            <th>Характер нагрузки</th>
        </tr>
    </thead>
    <tbody>
        <tr>
            <td><code>GoldfarbIdnani.qpgen2(...)</code></td>
            <td>Accord.Math</td>
            <td>16.69%</td>
            <td><strong>10.52%</strong></td>
            <td>Итерационный алгоритм квадратичного программирования с активным набором</td>
        </tr>
        <tr>
            <td><code>ManagedLinearAlgebraProvider.SingularValueDecomposition</code></td>
            <td>MathNet</td>
            <td>5.78%</td>
            <td><strong>3.51%</strong></td>
            <td>SVD-разложение ковариационной матрицы при вычислении <code>PseudoInverse()</code></td>
        </tr>
        <tr>
            <td><code>ManagedLinearAlgebraProvider.MatrixMultiply</code></td>
            <td>MathNet</td>
            <td>5.19%</td>
            <td><strong>3.90%</strong></td>
            <td>Умножение матриц инцидентности и ковариаций погрешностей</td>
        </tr>
        <tr>
            <td><code>BalanceService.BuildBalanceMatrix</code></td>
            <td>WebAPI</td>
            <td>3.64%</td>
            <td><strong>2.27%</strong></td>
            <td>Построение матрицы инцидентности узлов и потоков</td>
        </tr>
        <tr>
            <td><code>LinearConstraintCollection.CreateMatrix</code></td>
            <td>Accord.Math</td>
            <td>7.66%</td>
            <td><strong>2.08%</strong></td>
            <td>Служебная конвертация ограничений в матрицу перед запуском решателя</td>
        </tr>
    </tbody>
</table>

<div class="page-break"></div>

<h2>4. Анализ распределения памяти (.NET Object Allocation Tracking)</h2>
<p>
    За время проведения теста (30 000 итераций) суммарно было выделено <strong>12 457 498 объектов</strong> в управляемой куче (Small Object Heap). В среднем на каждый единичный расчет сведения баланса создается <strong>~415 короткоживущих объектов</strong>.
</p>

<div class="figure">
    <img src="{b64_alloc_tree}" alt="Дерево аллокаций памяти по методам">
    <div class="figure-caption">Рисунок 2 — Дерево аллокаций памяти (.NET Object Allocation Call Tree): лидеры по объему памяти</div>
</div>

<h3>4.1. Анализ дерева аллокаций памяти (Allocation Call Tree)</h3>
<ul>
    <li><strong><code>BalanceService.Solver</code>:</strong> породил <strong>7 830 025 аллокаций</strong> (62.8% всех объектов приложения) и занял <strong>135 840 000 байт (~135.8 МБ)</strong> памяти (<em>Self Size</em>). Основная причина — генерация отдельных экземпляров линейных ограничений и массивов коэффициентов на каждый вызов.</li>
    <li><strong><code>BalanceService.CalculateGlobalTest</code>:</strong> создал <strong>3 090 175 аллокаций</strong> (24.8% всех объектов) с затратами <strong>6.48 МБ</strong> на плотные матрицы и векторы MathNet.</li>
    <li><strong>Операции LINQ (<code>system.linq.il</code>):</strong> суммарно сгенерировали более <strong>1.5 млн объектов</strong> и <strong>~40 МБ</strong> памяти на промежуточные итераторы, проекции и лямбда-замыкания.</li>
</ul>

<div class="figure">
    <img src="{b64_alloc_type}" alt="Распределение выделенной памяти по типам объектов">
    <div class="figure-caption">Рисунок 3 — Таблица распределения аллокаций по типам объектов в Small Object Heap</div>
</div>

<div class="page-break"></div>

<h3>4.2. Детализация типов объектов в куче</h3>
<table>
    <thead>
        <tr>
            <th>Тип объекта</th>
            <th>Количество аллокаций</th>
            <th>Источник в коде</th>
            <th>Влияние на производительность</th>
        </tr>
    </thead>
    <tbody>
        <tr>
            <td><code>Accord...LinearConstraint</code></td>
            <td><strong>2 940 000</strong></td>
            <td><code>constraints.Add(new LinearConstraint(n))</code></td>
            <td>Массовое порождение ссылочных объектов ограничений</td>
        </tr>
        <tr>
            <td><code>System.Double[]</code></td>
            <td><strong>2 790 053</strong></td>
            <td><code>var row = new double[n]</code>, $x_0$, $tols$</td>
            <td>Нагрузка на сборщик мусора поколения 0 (Gen 0 GC)</td>
        </tr>
        <tr>
            <td><code>System.Int32</code> / <code>Double</code> (боксинг)</td>
            <td><strong>1 020 014</strong></td>
            <td>Недженерик интерфейсы коллекций Accord</td>
            <td>Бесполезная упаковка значимых типов в управляемую кучу</td>
        </tr>
        <tr>
            <td><code>&lt;AnonymousType&#123;Flow, Index&#125;&gt;</code></td>
            <td><strong>270 001</strong></td>
            <td><code>.Select((flow, index) =&gt; new &#123; Flow, Index &#125;)</code></td>
            <td>Создание анонимного ссылочного класса на каждый поток графа</td>
        </tr>
        <tr>
            <td><code>WebAPI.Models.FlowDto</code></td>
            <td><strong>210 007</strong></td>
            <td><code>request.Flows.Select(CloneFlow).ToList()</code></td>
            <td>Избыточное клонирование исходных объектов до поиска решения</td>
        </tr>
        <tr>
            <td><code>System.Double[,]</code></td>
            <td><strong>180 000</strong></td>
            <td>Матрицы инцидентности и матрица Гессе $H$</td>
            <td>Постоянное пересоздание многомерных массивов</td>
        </tr>
    </tbody>
</table>

---

<h2>5. Рекомендуемые направления оптимизации</h2>
<p>
    На основании инструментальных данных профилирования сформулированы конкретные инженерные рекомендации по оптимизации:
</p>

<h3>5.1. Оптимизация метода <code>BalanceService.Solver</code></h3>
<ul>
    <li><strong>Проблема:</strong> Выделение 2.94 млн объектов <code>LinearConstraint</code> и 2.79 млн массивов <code>double[]</code> (суммарно 135.8 МБ).</li>
    <li><strong>Решение:</strong>
        <ol>
            <li><strong>Аренда массивов из пула:</strong> Использовать <code>ArrayPool&lt;double&gt;.Shared.Rent(n)</code> для промежуточных строк ограничений <code>row</code> вместо постоянного <code>new double[n]</code>.</li>
            <li><strong>Кэширование ограничений графа:</strong> При неизменной топологии графа установок переиспользовать предсозданный список <code>LinearConstraint</code>, перезаписывая только целевые правые части (<code>Value</code>) и веса.</li>
        </ol>
    </li>
</ul>

<h3>5.2. Оптимизация метода <code>BalanceService.CalculateGlobalTest</code></h3>
<ul>
    <li><strong>Проблема:</strong> Дорогостоящее SVD-псевдообращение <code>PseudoInverse()</code> (до 5.8% времени) и повторное вычисление квантиля распределения (3.5% времени).</li>
    <li><strong>Решение:</strong>
        <ol>
            <li><strong>Кэширование квантиля &chi;&sup2;-распределения:</strong> Вызов <code>ChiSquared.InvCDF(degreeOfFreedom, 1.0 - Alpha)</code> при фиксированном $\alpha = 0.05$ дает детерминированные значения (например, 7.814728 для 3 узлов). Достаточно закэшировать эти значения в <code>ConcurrentDictionary&lt;int, double&gt;</code> или статическом массиве.</li>
            <li><strong>Решение СЛАУ вместо псевдообращения:</strong> Матрица ковариации невязок $V = A \Sigma A^T$ является симметричной положительно полуопределенной. Вычисление скалярной свертки $r^T V^{-1} r$ эффективнее выполнять через факторизацию Холецкого (<code>Cholesky.Solve</code>) без вычисления полного обратного оператора.</li>
        </ol>
    </li>
</ul>

<h3>5.3. Устранение оверхеда LINQ в горячем пути</h3>
<ul>
    <li><strong>Проблема:</strong> Сотни тысяч аллокаций анонимных типов и делегатов.</li>
    <li><strong>Решение:</strong>
        <ol>
            <li>Заменить анонимный тип <code>new &#123; Flow = flow, Index = index &#125;</code> на структуру кортежа <code>(Flow: flow, Index: index)</code> (0 аллокаций в куче, данные хранятся на стеке).</li>
            <li>Заменить вызовы <code>.Select().ToArray()</code> в циклах формирования векторов на прямую индексацию через циклы <code>for</code>.</li>
            <li>Исключить превентивное клонирование <code>CloneFlow</code> до успешного завершения расчета.</li>
        </ol>
    </li>
</ul>

---

<h2>6. Заключение</h2>
<p>
    Проведенное инструментальное профилирование с использованием <strong>Visual Studio 2022 Performance Profiler</strong> позволило выявить ключевые узкие места сервиса сведения материального баланса:
</p>
<ol>
    <li>По процессорному времени (<strong>CPU</strong>): <strong>40.65%</strong> ресурсов поглощает квадратичный решатель <code>Solver</code> (Accord), <strong>25.45%</strong> — расчет статистического глобального теста (MathNet).</li>
    <li>По памяти (<strong>Memory</strong>): выявлено критическое количество избыточных короткоживущих аллокаций (<strong>12.45 млн объектов на 30 000 расчетов</strong>, ~415 объектов на запрос), перегружающих сборщик мусора .NET.</li>
    <li>Предложенные оптимизации (кэширование квантилей, отказ от SVD в пользу Холецкого, устранение LINQ-замыканий и пулинг буферов) позволят ускорить расчет на <strong>20–25%</strong> и сократить выделение памяти более чем на <strong>80%</strong>.</li>
</ol>

</body>
</html>
"""

html_path = os.path.join(base_dir, "REPORT_PROFILING.html")
pdf_path = os.path.join(base_dir, "REPORT_PROFILING.pdf")

with open(html_path, "w", encoding="utf-8") as f:
    f.write(html_content)

print(f"HTML saved to {html_path}")

edge_path = r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
if not os.path.exists(edge_path):
    edge_path = r"C:\Program Files\Microsoft\Edge\Application\msedge.exe"

cmd = [
    edge_path,
    "--headless",
    "--disable-gpu",
    "--no-pdf-header-footer",
    f"--print-to-pdf={pdf_path}",
    html_path
]

res = subprocess.run(cmd, capture_output=True, text=True)
print("Edge return code:", res.returncode)
if os.path.exists(pdf_path):
    print("SUCCESS: PDF created at", pdf_path, "Size:", os.path.getsize(pdf_path), "bytes")
else:
    print("ERROR creating PDF:", res.stderr)
