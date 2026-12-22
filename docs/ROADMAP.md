# Roadmap

| Этап | Результат | Статус |
|---|---|---|
| 0. Фикстуры | `tests/Fixtures/LegacyShop`: Web API 2 + OWIN + Web Forms, WCF, EF6 + EDMX, чистая netstandard-библиотека | ✅ 0.1.0 |
| 1. Каркас | CLI `lms`, загрузка .sln/.slnx/.csproj без сборки, JSON-отчёт | ✅ 0.1.0 |
| 2. Детекторы | Project, FileArtifact, Config, Code (Roslyn syntax), Package; 40 правил | ✅ 0.1.0 |
| — Инженерная основа | CPM, analyzers (Recommended, warnings as errors), SourceLink, ADR, CI/CD, Dependabot | ✅ 0.2.0 |
| — Архитектура | Async DI-пайплайн, `IMigrationScanner`, LoggerMessage, параллельный анализ, Ctrl+C | ✅ 0.2.0 |
| 3. Пакеты онлайн | NuGet V3 (несколько фидов), ретраи, кеш с TTL, `--offline` | ✅ 0.2.0 |
| 5a. SARIF | SARIF 2.1.0 для GitHub Code Scanning | ✅ 0.2.0 |
| 4. Калибровка | Команда `lms calibrate`: подбор hoursPerPoint по фактическим часам прошлой миграции | ✅ 0.3.0 |
| 5b. HTML | Однофайловый HTML-дашборд (`-f html`): плитки, effort-бары P50/P90, фильтр находок, baseline | ✅ 0.3.0 |
| 6. Baseline | `--baseline <json>`: diff с прошлым прогоном по fingerprint, `--fail-on-new` для PR-гейтов | ✅ 0.3.0 |
| 7. Глубокий режим | `--deep`: семантическая модель без MSBuild (Roslyn + reference assemblies .NET Framework с NuGet), LMS310; анализ vendored DLL по HintPath (LMS607/608) — ADR 0005 | ✅ 0.5.0 |
| 8. AI-слой | `lms mcp`: MCP-сервер (stdio) с `scan_solution`, `get_findings`, `explain_finding`, `get_packages` и промптом `plan_migration` (LLM-план миграции) | ✅ 0.4.0 |

## Бэклог / известные ограничения

- Приватные фиды: один `nuget.config` (`--nuget-config`), без credential providers и зашифрованных `Password` (ADR 0006).
- LMS210 классифицирует контракты в пределах проекта: контракт из общей библиотеки, прокси к которому лежит в другом
  проекте решения, считается серверным.
- Синтаксический анализ LMS110 сверяет имена типов из корня `System.Web` по списку, а не по символам: одноимённый
  тип из другого namespace (редкость) засчитается как System.Web. Точный ответ даёт `--deep`.
- `--deep`: компиляция без MSBuild — не вычисляются условия/импорты MSBuild и генерируемый код. Доступность API
  проверяется по runtime инструмента или по `--target`; пакеты вне shared framework (например,
  `System.ServiceModel.*`) не учитываются.
- Оценка в `--deep` выше, чем в обычном режиме: LMS110 считает каждое использование типа, а не один `using` на файл
  (BlogEngine.NET: 2254 ч против 1569 ч P50). Калибровать `hoursPerPoint` нужно в том же режиме, в котором сканируют.
- LMS300 срабатывает на любой класс с базовым `MarshalByRefObject`, даже если remoting в решении не используется.
- VB.NET-проекты пропускаются с предупреждением; MSBuild Condition/Import не вычисляются.
