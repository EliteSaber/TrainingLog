# TrainingLog

<div align="center">

  <img src="docs/logo.png" width="180" alt="TrainingLog" />

</div>

[![Release](https://img.shields.io/github/v/release/EliteSaber/TrainingLog.svg)](https://github.com/EliteSaber/TrainingLog/releases/latest)

Приложение журнала тренировок (WPF, .NET 10).

## Скачать

Готовые сборки лежат на странице релизов:
https://github.com/EliteSaber/TrainingLog/releases/latest

- `TrainingLog-1.3.0-win-x64.exe` — один файл, нужен .NET 10 Desktop Runtime;
- `TrainingLog-1.3.0-win-x64-selfcontained.zip` — ничего доустанавливать не надо.

Настройки `settings.json` пишутся рядом с программой и при отсутствии создаются при
первом запуске. База SQLite лежит в `%LOCALAPPDATA%\TrainingLog\exercises.db`,
миграции применяются при старте.

exe не подписан, поэтому Windows может показать предупреждение SmartScreen: «Подробнее» →
«Выполнить».

## Требования

- Windows 10/11
- .NET SDK 10.0.x (`dotnet --version`)
- Для Visual Studio: Visual Studio 2026 с workloads **.NET desktop development**
- Для VS Code: расширения [C# Dev Kit](https://marketplace.visualstudio.com/items?itemName=ms-dotnettools.csdevkit) и [C#](https://marketplace.visualstudio.com/items?itemName=ms-dotnettools.csharp)

## Структура решения

```
TrainingLog.sln
Directory.Build.props        общие свойства сборки (Nullable, ImplicitUsings, анализаторы)
src/TrainingLog.Core/        net10.0 — доменная модель, EF Core и репозитории
src/TrainingLog/             net10.0-windows — WPF-приложение (MVVM, CommunityToolkit.Mvvm)
tests/TrainingLog.Tests/     тесты xUnit
.vscode/                     tasks.json, launch.json, extensions.json
docs/logo.png                логотип для шапки этого файла
docs/addDayButtonStates.svg  пример стеклянной кнопки во всех состояниях для светлой темы;
                             стиль — src/TrainingLog/Themes/GlassButton.xaml (ключи
                             GlassButton, GlassButtonIcon и AddDayButton на все кнопки
                             приложения; словарь слит в Resources каждого окна);
                             тёмная тема — src/TrainingLog/Themes/Palette.Dark.xaml,
                             набор токенов тот же
docs/releases/               заметки к релизам: их читает публикация на GitHub
.github/workflows/           тесты на каждом коммите и сборка релиза по тегу
```

MVVM: `CommunityToolkit.Mvvm` 8.2.2 — свойства через `[ObservableProperty]`, команды через `[RelayCommand]`.

Зависимости внедряются контейнером `Microsoft.Extensions.DependencyInjection`, сборка —
в `App.OnStartup`. В `App.xaml` нет `StartupUri`: окно создаётся вручную, иначе в него
не попадут зависимости.

## Данные

SQLite, файл `%LOCALAPPDATA%\TrainingLog\exercises.db`. Схема применяется миграциями EF Core.

Таблицы: `Exercises` (справочник упражнений), `TrainingPlans` и `PlanExercises` (планы и
состав с порядком выполнения), `TrainingSessions`, `ExerciseEntries`, `TrainingSets` (журнал
тренировок: день, упражнения дня, подходы).

Дубликаты по регистру блокирует колонка `NameKey` с уникальным индексом: сравнение строк
в SQLite складывает регистр только для ASCII, поэтому «жим» и «Жим» там разные значения.

На дату приходится ровно одна запись журнала — это уникальный индекс по `Date`. Запись хранит
и ссылку на план, и копию его названия (для упражнений так же), поэтому удаление или
переименование плана и упражнений не стирает историю тренировок.

### Работа с миграциями

Инструмент ставится один раз на машину:

```powershell
dotnet tool install --global dotnet-ef --version "10.*"
```

Добавить миграцию после изменения моделей EF:

```powershell
dotnet ef migrations add <Имя> --project src\TrainingLog.Core --startup-project src\TrainingLog.Core
```

Миграции лежат в `TrainingLog.Core\Migrations`.

## Настройки

Файл `settings.json` лежит рядом с программой и копируется туда при сборке
(`CopyToOutputDirectory`). В нём хранятся:

- `DaysCount` — сколько дней показывать в журнале, годные значения от 1 до 366;
- `DatabaseDirectory` и `DatabaseName` — место базы; меняются в параметрах
  («Обзор…» — директория, «Выбрать файл…» — файл `*.db`), после смены адреса
  приложение предлагает перезапуститься;
- `FontFamily` и `FontSizePercent` — шрифт приложения и размер пресетами;
- `Theme` — тема оформления: `Light`, `Dark` или `System` (тема Windows);
- `NotesExpansion` — когда раскрывать примечание в окне дня при смене упражнения:
  `Collapsed` (свернуто, умолчание), `WhenFilled` (если заполнено), `WhenHint`
  (если есть подсказка прошлого дня), `WhenFilledOrHint` (по любому из двух) или
  `Expanded` (всегда раскрыто). Вручную свернуть или раскрыть можно в любом режиме;
  выбранное в параметрах значение действует при следующем открытии окна дня;
- `PreviousValuesSource` — откуда подтягивать значения прошлого раза в окне дня:
  `SamePlan` (только из последней записи с тем же планом, умолчание) или `AnyPlan`
  (из последнего выполнения каждого упражнения независимо от планов — упражнение,
  повторяющееся в нескольких планах, берётся из последнего такого упражнения;
  записи без плана тоже учитываются). Выбирается в параметрах («Откуда брать
  значения»); действует при следующем открытии окна дня;
- `Hotkeys` — словарь «id команды → комбинация», редактируется во вкладке
  «Горячие клавиши» окна параметров;
- `WindowSizes` — размеры окон по умолчанию, редактируются во вкладке «Окна».
  Число вводится в поле или меняется перетаскиванием: ЛКМ + движение мыши вправо — больше,
  влево — меньше.
  Правка сразу перестраивает открытые окна (предпросмотр, как у шрифта и темы),
  «Сохранить» пишет размеры в файл, а «Отмена» возвращает всё как было.
  Если записи в файле нет, берётся нынешний размер окна.

Правки вносятся через меню-шестерёнку → «Параметры…», кнопка «Сохранить»
записывает файл, и главное окно подхватывает число дней сразу. Кнопка
«Применить» на главном окне отдельно применяет число, введённое в её поле, и в
файл не пишет.

Если файла нет, он создаётся при первом запуске со значением `DaysCount` 3.
Негодный файл (испорченный JSON или день вне 1..366) не мешает запуску:
приложение берёт значение по умолчанию и не переписывает файл, чтобы не
затереть то, что правили руками. В папке без права записи (например, под
`Program Files`) сохранение завершается красной надписью в окне параметров, а
не ошибкой.

Тема оформления выбирается во вкладке «Общие» окна параметров: светлая, тёмная
или системная. «Системная» (по умолчанию) берёт тему Windows и следит за её
сменой на лету — переключили тему в Windows, перекрасилось и приложение.

Файл принадлежит папке программы: `dotnet clean` его удалит, и настройка вернётся к трём дням.

## Visual Studio 2026

1. `File → Open → Project/Solution` → `TrainingLog.sln`
2. Стартовый проект — `TrainingLog`, `Ctrl+F5` (без отладки) или `F5`

## VS Code

1. `code .` в корне репозитория и установить рекомендуемые расширения
2. `Ctrl+Shift+B` — сборка решения
3. `F5` — запуск с отладкой (конфигурация `TrainingLog` в `.vscode/launch.json`)

## Командная строка

```powershell
dotnet restore TrainingLog.sln
dotnet build   TrainingLog.sln -c Debug
dotnet test    TrainingLog.sln
dotnet run --project src\TrainingLog
```

Артефакт: `src\TrainingLog\bin\Debug\net10.0-windows\TrainingLog.exe`
