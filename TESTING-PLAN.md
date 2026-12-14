# План тестування TemplateProcessor

## Поточний стан

У проєкті `TemplateProcessor.Tests` (xUnit, net10.0) є 19 тестів:

- `ReportBuilderTests` — 15 тестів `ExcelReportBuilder` (інтеграційні, через `ExcelReportBuilder.Build`);
- `TemplateEngineTests` — 4 тести `OpenXmlExcelTemplateEngine` (інтеграційні, через рендер потоку);
- `TestWorkbook` / `ResultBook` — допоміжні хелери для побудови шаблону та читання результату.

Непкриті зони: `DefaultTemplateValidator`, `TemplateDescriptor`, `TemplateParser`,
`DefaultTemplateValueAccessor`, `CellAddress`, `CellRange`, `ExcelFormula`, `TextMeasurer`,
`ExcelSheet`, `ExcelCellContent`, `ExcelHelper`, а також значна частина сценаріїв
`ExcelReportBuilder` і `OpenXmlExcelTemplateEngine`.

## Інфраструктура (before tests)

1. `InternalsVisibleTo("TemplateProcessor.Tests")` у `TemplateProcessor.Core.csproj` та
   `TemplateProcessor.Excel.csproj` — щоб unit-тести мали доступ до internal-класів:
   `TemplateParser`, `TemplateParseModel`, `ITemplateParser`, `ExcelFormula`, `ExcelSheet`,
   `ExcelCellContent`, `TextMeasurer`.
2. `AssemblyInfo.cs` у тестах — `CollectionBehavior(DisableTestParallelization = true)`,
   бо частина тестів працює з `CultureInfo.CurrentCulture`.
3. Розширення `TestWorkbook`:
   - `AddSheetInline` — клітинки з inline-рядками (поряд з shared strings);
   - `WithFormula` — клітинки з формулою;
   - `WithMerge` — об'єднані клітинки;
   - `WithHiddenSheet` — стан аркуша (hidden);
   - `WithDefinedName(name, text, localSheetId)` — іменовані діапазони з `LocalSheetId`;
   - `WithStylesheet(customize)` — частина стилів (Fonts/CellFormats/NumberingFormats);
   - завжди емітує `SheetViews`/`BookViews` (для перевірок вибору вкладки).
4. Розширення `ResultBook`: `MergedRanges`, `IsTabSelected`, `ActiveTab`,
   `FullCalculationOnLoad`, `DefinedNamesDetailed`.
5. Новий хелпер `OpenWorkbook` — відкриття побудованого шаблону в режимі `update`
   для unit-тестів internal-класів (`ExcelSheet`, `ExcelCellContent`) без перезапису файлу.

## Частина I — Unit-тести

### Група 1. `DefaultTemplateValidator` — `ValidatorTests.cs`

- `IsTemplate`: `{{Account}}`, `{{Account.Name}}`, `{{ x }}`, формат `{{x|N2}}`,
  `_private`; негативи: `{{}}` (довжина 4), `{Account}`, `{{Account}`, `Account}}`, порожній рядок.
- `HasTemplates`: один шаблон, кілька шаблонів, формат, порожній/звичайний текст,
  недійсні шляхи (`{{123}}`, `{{a b}}`), порожній результат для false.

### Група 2. `TemplateDescriptor` — `TemplateDescriptorTests.cs`

- `AddIndexesForAllCollections`: zero-based, з конвертером (`i + 1`), повторний виклик
  не дублює `*_index`, порожня колекція, відсутність колекцій.
- `AddIndexForCollectionByKey`: один ключ, конвертер, значення за індексами.

### Група 3. `TemplateParser` (internal) — `TemplateParserTests.cs`

- `TryParse`: корінь без ланцюжка; ланцюжок властивостей; формат; формат не обрізається
  (`" N2"`); колекція (`IsCollection`); невідомий корінь → false; текст без дужок → false;
  `{{}}` → false; корінь з пробілами `{{ Account.Name }}` → false (quirk);
  порожній формат `{{x|}}` → `IndexOutOfRangeException` (quirk).

### Група 4. `DefaultTemplateValueAccessor` — `TemplateValueAccessorTests.cs`

- `GetValue`: кореневий об'єкт; властивість; вкладений ланцюжок; відсутня властивість → null;
  ланцюжок через null → null; форматування `IFormattable` (invariant); формат на
  не-IFormattable; null-сутність; `{{ Account.Name }}` з пробілами → `ArgumentException`;
  колекційний корінь → `MemberAccessException`; невідомий корінь → `ArgumentException`.
- `GetCollection`: ланцюжок по елементах; форматування кожного елемента; ланцюжок по
  скалярних елементах (`{{tags.Length}}`); скалярний корінь → `MemberAccessException`;
  невідомий корінь → `ArgumentException`.
- `IsCollectionTemplate`: колекція/scalar/невідомий.
- `GetPropertyValue` (protected virtual): перехоплення у підкласі (`{{Account.Shout}}`).

### Група 5. `CellAddress` — `CellAddressTests.cs`

- `Parse`: `A1`, `B7`, `AA10`, `$C$5`, `a3`, `XFD1048576`.
- `ColumnIndex` / `ColumnName`: A=1, Z=26, AA=27, AZ=52, BA=53, ZZ=702, AAA=703, XFD=16384;
  round-trip Parse↔ColumnName.
- `Offset`, `Coordinate`, `MoveAlong`, `ShiftedForInsert` (до/після точки вставки, обидві осі),
  `ToString`, рівність структур.

### Група 6. `CellRange` — `CellRangeTests.cs`

- `TryParse`: одинарна клітинка, діапазон, `$`-форми, lowercase; негативи:
  `A1:B2:C3`, `1A`, `A`, `""`, `A1:`, `:A1`, `A1B2`.
- `Everything`, `Row`, `Columns`, `Between`.
- `Contains(address)` (усі сторони), `Contains(range)` (обидва кінці; часткове перекриття → false).
- `IsInsideSheet` (межі колони/рядка).
- `Offset`, `ShiftedForInsert` (ріст діапазону що закінчується на лінії вставки vs без зростання;
  зсув діапазону праворуч/нижче), `ToString`.

### Група 7. `ExcelFormula` (internal) — `ExcelFormulaTests.cs`

- `Copy`: зміщення діапазону; зафіксовані `$A$1`; частково зафіксовані `A$1`, `$A1`;
  від'ємні зміщення; кілька посилань; багатолітерні колони; рядки-літерали у функціях
  (`SUMIF(A1:A5,">100")`); нульове зміщення.
- `Copy` не чіпає кваліфіковані іменами аркуша посилання (`Sheet1!A1`, `'My Sheet'!A1`).
- `ShiftForInsert`: ріст діапазону що закінчується на лінії вставки (rows/columns);
  без зростання; діапазон що перетинає лінію; зафіксовані посилання до/після лінії;
  діапазон із зафіксованою першою точкою.

### Група 8. `TextMeasurer` + `TextFont` (internal) — `TextMeasurerTests.cs`

- `TextFont` зберігає значення.
- `ColumnWidth`: порожній текст → лише паддінг (> 0); ріст із довжиною;.max по рядках
  многорядкового тексту; bold не вужчий за regular; коректний `Dispose`.

### Група 9. `ExcelSheet` (internal) — `ExcelSheetTests.cs`

Unit-рівень на DOM аркуша (шаблон будує `TestWorkbook`, відкриває `OpenWorkbook`):

- `Cells(range)` фільтрує по рядках і стовпцях; `FindCell` (існуюча/відсутня).
- `InsertRowCopies`: зсув рядків нижче якоря, clones із правильними `RowIndex`/посиланнями,
  копіювання формул зі зсувом (`SUM(A1:B1)` → `SUM(A2:B2)`), копіювання merges рядка якоря,
  `copies <= 0` → no-op.
- `InsertColumnCopies`: зсув клітинок праворуч, клонування блоку width-а, зсув формули
  клітинки праворуч від блоку, копіювання merges.
- `CopyRange`: копіює клітинки з перекриттям існуючих цілей, копіює merges.
- `MergedRanges`: парсинг, ігнор merges-одинаκów.
- Ширини колонок: default 8.43, явні ширини, `WidenColumns` (збільшує, не звужує,
  пропускає hidden, округлення до 2 знаків).
- `SetTabSelected`, `RewriteFormulas`.

### Група 10. `ExcelCellContent` (internal) — `ExcelCellContentTests.cs`

- `ReadText`: shared string / inline / число / формула → null.
- `IsEmpty`: формула → false; клітинка без значення → true; null → true.
- `ContainsKey`: ключ, чужий ключ, формула, змішаний текст.
- `ReplaceKeys`: лише ключ (типування + `WasFilled`), змішаний текст, відсутнє значення,
  дата у змішаному тексті (`dd.MM.yyyy`).
- `ClearKeys`: лише ключ → порожньо; змішаний текст → видаляє ключ.
- `Write`: числа (int/long/double/decimal/float — invariant), bool (`1`/`0` + Boolean),
  дата (OADate), формула (`{row}` → номер рядка), null/порожній рядок → порожньо,
  перезапис попереднього вмісту.
- `DisplayText`: bool → "FALSE"; загальний формат; вбудований percent (id 9);
  custom percent; вбудована дата (id 14) → "dd.MM.yyyy"; custom дата; інший custom →
  `#,##0.00`; формула → null; нечислове значення → raw.
- Стилі дат (`DateStyleFor`): додає формат 14; кешує на вхідний стиль; зберігає
  наявний дат-стиль.
- `DefaultFont` (Calibri 11 без stylesheet), `FontOf` за `StyleIndex`.

### Група 11. `ExcelHelper` — `ExcelHelperTests.cs`

- `GetCellValue`: shared string, число, клітинка без значення → null.
- `ReplaceInExcel`: заміна в усіх клітинках; inline-клітинки ігноруються.
- `SetCellValue`: створення `SharedStringTablePart` якщо відсутня; дедуплікація однакового тексту.

## Частина II — Інтеграційні тести

### Група 12. `ExcelReportBuilder` — розширення `ReportBuilderTests.cs`

Ланцюжок: `TestWorkbook.Build()` → `ExcelReportBuilder.Build(bytes, fill)` → `ResultBook`.

- `ReplaceKeys`: scoped по аркушу; невідомий аркуш → no-op (ключі очищуються); null-значення;
  короткий список (зайві клітинки очищуються); довгий список (зайве ігнорується);
  сирота-ключ у змішаному тексті; inline-строки; типи чисел invariant;
  `FullCalculationOnLoad` after build.
- `FillDown`: один рядок (без копій); невідомий аркуш/ключ → no-op; зсув merges;
  формула в рядку якоря копіюється зі зсувом; формула під якорем; `LocalSheetId`
  визначених імен.
- `FillAcross`: одна колонка; три колонки.
- `RepeatColumnBlock`: width 1; невідомий аркуш → no-op; зсув defined names.
- `RenameSheet`: дублікат імені → `InvalidOperationException`; невідомий аркуш → no-op;
  unquoted defined name; формула на іншому аркуші.
- `DeleteSheet`: видалення defined names аркуша; зменшення `LocalSheetId`;
  вибір першого видимого аркуша (`IsTabSelected`, `ActiveTab`).
- `AutoFitColumns`: стеля 100; лише заповнені клітинки; merges (розподіл ширини);
  кілька аркушів.

### Група 13. `OpenXmlExcelTemplateEngine` — розширення `TemplateEngineTests.cs`

- Кілька шаблонів в одній клітинці; scalar + колекція в одному рядку; ланцюжки
  (scalar і колекція); форматування (scalar і колекція, invariant).
- Колекція скалярів; один елемент; порожня колекція (рядок лишається, ключ очищується);
  індекси без конвертера (zero-based); null-елемент колекції (шаблон лишається).
- Невідомий шаблон лишається в клітинці; шаблон з пробілами `{{ a.B }}` лишається (quirk);
  inline-клітинки ігноруються.
- Кілька аркушів; кілька рядків-колекцій у одному аркуші; збереження otочуючого тексту.
- `Render(templatePath, outputPath)` — файловий варіант.

## Структура тестового проєкту

```
TemplateProcessor.Tests/
├── AssemblyInfo.cs                  # вимкнення паралелізації тестів
├── Helpers/
│   └── TestWorkbook.cs              # TestWorkbook, OpenWorkbook, ResultBook
├── Unit/
│   ├── Core/                        # групи 1–4
│   │   ├── ValidatorTests.cs
│   │   ├── TemplateDescriptorTests.cs
│   │   ├── TemplateParserTests.cs
│   │   └── TemplateValueAccessorTests.cs
│   └── Excel/                       # групи 5–11
│       ├── CellAddressTests.cs
│       ├── CellRangeTests.cs
│       ├── ExcelFormulaTests.cs
│       ├── TextMeasurerTests.cs
│       ├── ExcelSheetTests.cs
│       ├── ExcelCellContentTests.cs
│       └── ExcelHelperTests.cs
└── Integration/                     # групи 12–13
    ├── ReportBuilderTests.cs
    └── TemplateEngineTests.cs
```

## Підсумок (реалізовано)

| Частина | Групи | Тести |
|---|---|---|
| Unit | 1–11 | 214 |
| Інтеграція | 12–13 | 49 нових (+ 19 наявних) |
| **Разом** | | **282** |

Файли unit-тестів: `ValidatorTests`, `TemplateDescriptorTests`, `TemplateParserTests`,
`TemplateValueAccessorTests`, `CellAddressTests`, `CellRangeTests`, `ExcelFormulaTests`,
`TextMeasurerTests`, `ExcelSheetTests`, `ExcelCellContentTests`, `ExcelHelperTests`.

Інтеграційні тести розширили наявні `ReportBuilderTests` (+31) та `TemplateEngineTests` (+18).