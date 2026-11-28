# Sky Insight — дизайн и готовые части интерфейса

Дата снимка: 28 ноября 2026 года.
Источник: [design/modern/pinterest.html](design/modern/pinterest.html).
Логика приложения: [docs/CURRENT_LOGIC.md](docs/CURRENT_LOGIC.md).

## Визуальный стиль

Рабочий интерфейс с серым фоном, тёмным текстом, тонкими разделителями и округлыми кнопками. Шрифт Manrope загружается локально из design/modern/fonts/. Файлы объявлены для весов 400–600; некоторые элементы запрашивают 650.

Тема определяется data-theme на html. Цвета задаются переменными --desk, --rail, --rail-ink, --panel, --ink, --line, --quiet, --mark, --on-mark, --pick, --on-pick. Светлая основа --desk: #F4F5F6, тёмная: #27282B. Акцент иллюстраций #537bea; часть акцентов тёмной темы мятная. Итоговый вид определяется порядком правил: ниже сохранён полный снимок CSS со всеми переопределениями.

## Части для повторного использования

- Навигация: .rail, .nav-label, .side-pane. Раскрывающиеся подписи, активные пункты, анимированное выделение.
- Заголовки: .illustrated-heading и .page-art. SVG 98 × 90 с круглой подложкой, контуром currentColor, синим акцентом и точкой; на узком экране 78 × 72. Темы рисунков: гарнитура, регламент, график, экспорт, история, колл-центр, серверы, импорт и журнал.
- Кнопки: .solid, .add-server, .center-add-button, .call-back. Сохранять состояния disabled и focus-visible.
- Серверы: .server-columns, .server-info, .server-icon, .access-state. Общий ряд .server-actions: добавление слева, проверка справа.
- Выбор модели: .model-picker, .picker-trigger, .picker-options, .picker-option, .picker-chevron. Для работы нужны обработчики меню и обновления значений.
- Яндекс: монохромный SVG serverSymbol, круг currentColor и буква цвета фона.
- Звонки: .call-journal, .call-table-scroll, .call-table. Таблица с ФИО, названием, длительностью, датой, регламентом, исходом и кнопкой подробностей.
- Подробности звонка: .call-facts, .call-audio, .cols, .line, .player. Карточка заменяет таблицу и имеет возврат к списку. Импортированный файл подключается к нативному audio.
- Импорт: .import-card, .drop-button, .import-file, .queue-table, .batch-toolbar. Карточки файлов, drag-over, удаление и этапы обработки.
- Начать обработку: #start-import, справа снизу, минимум 240 × 60, отступ 32 px; на узком экране 16 px.
- Плавающий прогресс: #import-float, переменная --progress и состояние busy.
- Колл-центры и регламенты: .storage-columns, .regulation-library. Две колонки; до 700 px одна. Собственная иллюстрация регламентов.
- Диалоги: #server-dialog, #center-dialog, формы и backdrop.
- Статистика: .metric, .chart-row, .chart-track, .chart-fill.
- Обратная связь: .note, .hint, .banner, пустые состояния и статусы ошибок.

## Анимации и переходы

- screen-enter: появление раздела, 0,25 с, opacity и translateY из 5 px.
- Смена темы: цвета за 0,35 с; элементы переключателя за 0,25 с.
- Навигация: ширина за 0,3 с cubic-bezier(.2,.7,.2,1), переходы подписей и цвета.
- picker-open: меню за 0,2 с, translateY из -6 px и scale из 0,98. Стрелка меняется за 0,22 с.
- model-spin: вращение за 0,7 с, бесконечно при checking.
- status-result: результат за 0,35 с, opacity из 0,25 и scale из 0,9.
- server-pulse: пульсация иконки за 1,2 с при aria-busy=true.
- import-glow: пульсация тени за 2 с во время обработки.
- selection-orbit: вращение градиентного выделения, @property --selection-angle и conic-gradient. Позднее правило задаёт цикл 4 с.
- prefers-reduced-motion отключает переходы и перечисленные анимации. Переносить эти правила вместе с компонентами.

Изменение background градиента не гарантирует плавную интерполяцию прогресса. Анимация загрузки показывает состояние интерфейса, а не подтверждает выполнение серверной операции.

## Порядок повторного использования

1. Взять HTML нужного блока из исходного интерфейса.
2. Подключить CSS-переменные, базовые правила и шрифты с корректными путями.
3. Перенести стили компонента, keyframes, адаптивность и reduced-motion.
4. Сохранить hidden, aria-current, aria-pressed, aria-expanded, aria-busy и focus-visible.
5. Подключить обработчики состояния отдельно от демонстрационных данных.

Это основа для сайта, а не изолированная библиотека: JavaScript зависит от глобальных ID и общих функций. Простые кнопки, формы, SVG и таблицы переносятся легче; навигация, импорт и выбор моделей требуют адаптации логики.

Наличие оформленного блока не означает готовность AI-анализа, экспорта, хранения или адаптеров. Полный визуальный и интерактивный аудит всех экранов ещё не проведён.

## Меню итоговой сборки

Логотип — кнопка открытия меню. В закрытом виде остаётся компактный логотип; пункты появляются по нажатию. Меню занимает высоту содержимого и раскрывается поверх интерфейса. Фон использует backdrop-filter: blur(22px) saturate(130%) и полупрозрачную заливку темы. Закрытие — выбор раздела, клик снаружи или Escape. Переключатель темы закреплён снизу.

Общие параметры движения: --motion-fast: 180ms, --motion-base: 260ms, --motion-ease: cubic-bezier(.2,.7,.2,1). Reduced-motion отключает движение.

Значок EXE и трея: src/SkyInsight/Assets/SkyInsight.ico. Трей позволяет открыть окно или выйти; при закрытии приложения значок удаляется.

Исходник дизайна: design/modern/pinterest.html; публикуемая копия: Web/index.html внутри папки сборки. Для повторной публикации использовать команду из src/README.md.

## Заставка запуска

Начальная тема — тёмная. Оригинал анимации импортирован из Sky_Insight_Orbit_Colors/10_mint_dark.svg в design/modern/assets/intro-logo.svg. Сохранены рост столбцов, появление точек, оборот кольца и диагональный блик. Фон SVG согласован с темой #27282B. Логотип исчезает с 3,85 с; с 4,2 с однотонный фон растворяется одновременно с появлением интерфейса за 0,85 с. Reduced-motion пропускает заставку.

## Полный снимок CSS

Стили сохранены в исходном порядке, включая переопределения. Для выделения чистой библиотеки сначала сравнить результат в браузере, затем объединить повторные правила.

```css
@font-face {
    font-family: Manrope;
    font-style: normal;
    font-weight: 400 600;
    font-display: swap;
    src: url("fonts/manrope-cyrillic.woff2") format("woff2");
    unicode-range: U+0301, U+0400-045F, U+0490-0491, U+04B0-04B1, U+2116;
  }
  @font-face {
    font-family: Manrope;
    font-style: normal;
    font-weight: 400 600;
    font-display: swap;
    src: url("fonts/manrope-cyrillic-ext.woff2") format("woff2");
    unicode-range: U+0460-052F, U+1C80-1C8A, U+20B4, U+2DE0-2DFF, U+A640-A69F, U+FE2E-FE2F;
  }
  @font-face {
    font-family: Manrope;
    font-style: normal;
    font-weight: 400 600;
    font-display: swap;
    src: url("fonts/manrope-latin.woff2") format("woff2");
    unicode-range: U+0000-00FF, U+0131, U+0152-0153, U+02BB-02BC, U+02C6, U+02DA, U+02DC, U+0304, U+0308, U+0329, U+2000-206F, U+20AC, U+2122, U+2191, U+2193, U+2212, U+2215, U+FEFF, U+FFFD;
  }
  @font-face {
    font-family: Manrope;
    font-style: normal;
    font-weight: 400 600;
    font-display: swap;
    src: url("fonts/manrope-latin-ext.woff2") format("woff2");
    unicode-range: U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+0304, U+0308, U+0329, U+1D00-1DBF, U+1E00-1E9F, U+1EF2-1EFF, U+2020, U+20A0-20AB, U+20AD-20C4, U+2113, U+2C60-2C7F, U+A720-A7FF;
  }
  :root {
    --desk: #334155;
    --rail: #142033;
    --rail-ink: #FFFFFF;
    --panel: #FFFFFF;
    --ink: #142033;
    --line: #334155;
    --quiet: #334155;
    --mark: #334155;
    --on-mark: #FFFFFF;
    --pick: rgba(20, 32, 51, 0.5);
    --on-pick: #142033;
  }
  html[data-theme="dark"] {
    --desk: #3A3B3E;
    --rail: #232427;
    --panel: #27282B;
    --ink: #FFFFFF;
    --line: rgba(255, 255, 255, 0.5);
    --quiet: rgba(255, 255, 255, 0.5);
    --mark: #5EEAD4;
    --on-mark: #202124;
    --pick: rgba(255, 255, 255, 0.5);
    --on-pick: #202124;
  }
  * { box-sizing: border-box; }
  [hidden] { display: none !important; }
  html, body { margin: 0; height: 100%; }
  body {
    min-height: 100vh;
    background: var(--desk);
    color: var(--ink);
    font-family: Manrope, sans-serif;
    font-size: 14px;
    padding: 18px;
  }
  ::selection { background: #334155; color: #FFFFFF; }
  html[data-theme="dark"] ::selection { background: #5EEAD4; color: #101B2D; }
  * { scrollbar-color: #334155 transparent; }
  html[data-theme="dark"] * { scrollbar-color: rgba(255, 255, 255, 0.5) transparent; }
  button, input, select { font-family: inherit; }
  button:focus-visible, input:focus-visible, select:focus-visible { outline: 2px solid var(--ink); outline-offset: 2px; }
  .shell { height: calc(100vh - 36px); display: flex; gap: 14px; min-height: 640px; }
  .rail {
    width: 68px;
    flex: none;
    background: var(--rail);
    color: var(--rail-ink);
    border-radius: 22px;
    display: flex;
    flex-direction: column;
    align-items: center;
    padding: 14px 0 16px;
    gap: 8px;
  }
  .logo {
    width: 48px;
    height: 54px;
    margin-bottom: 6px;
    display: grid;
    place-items: center;
    color: #FFFFFF;
    pointer-events: auto;
  }
  html[data-theme="dark"] .logo { color: #5EEAD4; }
  .rail button {
    width: 40px; height: 40px;
    border: 0; border-radius: 12px;
    background: transparent; color: var(--rail-ink);
    display: grid; place-items: center;
    cursor: pointer; padding: 0;
  }
  .rail button:hover,
  .rail button[aria-current="page"] {
    background: rgba(255, 255, 255, 0.5);
    color: #101B2D;
  }
  .rail .spacer { flex: 1; }
  .rail svg, .ico { display: block; flex: none; }
  .side, .main {
    background: var(--panel);
    border-radius: 22px;
    min-height: 0;
  }
  .side { width: 300px; flex: none; display: flex; flex-direction: column; padding: 18px 14px 14px; }
  .who { padding: 4px 8px 12px; flex: none; }
  .who b { display: block; font-size: 15px; font-weight: 600; letter-spacing: -0.03em; }
  .who span { color: var(--quiet); font-size: 12px; }
  .side-pane { flex: 1; min-height: 0; overflow: auto; }
  .label { margin: 14px 8px 6px; font-size: 12px; color: var(--quiet); }
  .dates { display: flex; gap: 14px; margin: 14px 8px 6px; }
  .dates button {
    border: 0; background: transparent; color: var(--quiet);
    font: inherit; font-size: 12px; padding: 0; cursor: pointer;
  }
  .dates button[aria-pressed="true"] { color: var(--ink); font-weight: 600; }
  .search, .item, .sub, .upload, .solid, select, .play {
    font: inherit;
  }
  .search {
    width: 100%;
    border: 1px solid var(--line);
    border-radius: 10px;
    padding: 8px 10px;
    color: var(--quiet);
    margin-bottom: 8px;
    display: flex; align-items: center; gap: 8px;
    background: transparent;
  }
  .search input {
    width: 100%;
    border: 0; padding: 0; margin: 0;
    background: transparent; color: var(--ink);
    font: inherit; outline: none;
  }
  .search input::placeholder { color: var(--quiet); }
  .item, .sub {
    width: 100%; text-align: left;
    background: transparent; color: inherit;
    border: 1px solid transparent; border-radius: 10px;
    cursor: pointer;
    padding: 8px 10px;
    display: flex; justify-content: space-between; align-items: center; gap: 8px;
  }
  .item:hover, .sub:hover { border-color: var(--line); }
  div.item, div.item:hover { cursor: default; border-color: transparent; }
  .item[aria-pressed="true"], .item[aria-current="true"], .sub[aria-current="true"] {
    background: var(--pick);
    color: var(--on-pick);
    border-color: transparent;
  }
  .name { display: inline-flex; align-items: center; gap: 8px; min-width: 0; }
  .count { color: var(--quiet); font-variant-numeric: tabular-nums; }
  .item[aria-pressed="true"] .count, .sub[aria-current="true"] .count { color: inherit; }
  .upload, .solid {
    background: var(--ink);
    color: var(--panel);
    border: 0;
    border-radius: 10px;
    font-weight: 600;
    padding: 8px 12px;
    cursor: pointer;
  }
  html[data-theme="dark"] .upload,
  html[data-theme="dark"] .solid { background: var(--mark); color: var(--on-mark); }
  .upload { width: calc(100% - 16px); margin: 0 8px 4px; }
  .hint { color: var(--quiet); font-size: 12px; margin: 8px; }
  .theme { margin-top: auto; flex: none; display: flex; border: 1px solid var(--line); border-radius: 10px; overflow: hidden; }
  .theme button { flex: 1; background: transparent; color: var(--ink); border: 0; font: inherit; font-size: 13px; padding: 8px 0; cursor: pointer; }
  .theme button[aria-pressed="true"] { background: var(--pick); color: var(--on-pick); }
  .main { flex: 1; padding: 28px 32px 36px; overflow: auto; }
  h1 { margin: 0; font-size: 32px; font-weight: 600; letter-spacing: -0.04em; }
  .meta { margin: 6px 0 0; color: var(--quiet); font-size: 13px; }
  .player { display: flex; align-items: center; gap: 12px; margin: 18px 0 8px; }
  .play {
    width: 36px; height: 36px; flex: none;
    border-radius: 999px;
    border: 1px solid var(--line);
    background: transparent;
    color: var(--ink);
    display: grid; place-items: center;
    cursor: pointer; padding: 0;
  }
  .track { height: 3px; background: var(--line); border-radius: 999px; position: relative; flex: 1; }
  .track i { position: absolute; left: 0; top: -4px; width: 11px; height: 11px; border-radius: 999px; background: var(--ink); }
  html[data-theme="dark"] .track i { background: var(--mark); }
  .clock { color: var(--quiet); font-variant-numeric: tabular-nums; min-width: 96px; text-align: right; }
  .cols { display: grid; grid-template-columns: 1.1fr 0.9fr; gap: 36px; margin-top: 18px; }
  h2 { margin: 0 0 8px; font-size: 15px; font-weight: 600; }
  h2.space { margin-top: 22px; }
  .line, button.line {
    display: block; width: 100%;
    padding: 10px 0;
    border: 0; border-top: 1px solid var(--line); border-radius: 0;
    background: transparent; color: inherit;
    text-align: left; font: inherit;
  }
  button.line { cursor: pointer; }
  .line span, button.line span {
    display: flex; align-items: center; gap: 6px;
    color: var(--quiet); font-size: 12px; margin-bottom: 2px;
    font-variant-numeric: tabular-nums;
  }
  .state { display: flex; align-items: center; gap: 8px; }
  .pill {
    display: inline-flex; align-items: center;
    margin-top: 10px;
    background: var(--ink); color: var(--panel);
    border-radius: 999px; padding: 4px 10px; font-size: 13px;
  }
  html[data-theme="dark"] .pill { background: var(--mark); color: var(--on-mark); }
  .pill.tight { margin: 0; }
  .fix { display: flex; gap: 8px; margin-top: 12px; align-items: center; }
  select {
    flex: 1;
    width: 100%;
    max-width: 320px;
    display: block;
    background: var(--panel);
    color: var(--ink);
    border: 1px solid var(--line);
    border-radius: 10px;
    padding: 8px 10px;
  }
  .fix select { max-width: none; }
  .note { color: var(--quiet); margin: 10px 0 0; }
  .banner { border: 1px solid var(--line); border-radius: 14px; padding: 16px 18px; margin-bottom: 22px; }
  .banner p, .lead { margin: 0; max-width: 62ch; }
  .banner .solid, #empty .solid { margin-top: 14px; }
  table { width: 100%; border-collapse: collapse; margin-top: 18px; }
  th, td { text-align: left; padding: 10px 8px; border-bottom: 1px solid var(--line); font-weight: 400; vertical-align: middle; }
  th { color: var(--quiet); font-size: 12px; font-weight: 600; }
  .bar { display: flex; gap: 12px; align-items: center; margin-bottom: 8px; }
  .bar .solid { margin-left: auto; }
  @media (max-width: 960px) {
    .shell { flex-direction: column; height: auto; }
    .side { width: auto; }
    .cols, .fix { grid-template-columns: 1fr; flex-direction: column; align-items: stretch; }
  }

  .period-presets { display:flex; gap:6px; margin:10px 8px 16px; }
  .period-presets button { flex:1; background:transparent; color:var(--ink); border:1px solid var(--line); border-radius:8px; padding:8px 4px; cursor:pointer; }
  .period-presets button[aria-pressed="true"] { background:var(--mark); color:var(--on-mark); }
  .date-fields { display:grid; grid-template-columns:1fr 1fr; gap:10px; margin:0 8px 24px; }
  .date-fields label { font-size:12px; color:var(--quiet); min-width:0; }
  .date-fields input { display:block; width:100%; min-width:0; margin-top:6px; border:1px solid var(--line); background:transparent; color:var(--ink); border-radius:8px; padding:8px 4px; color-scheme:light; }
  html[data-theme="dark"] .date-fields input { color-scheme:dark; }
  .metrics { display:grid; grid-template-columns:repeat(4,1fr); gap:24px; margin:30px 0 34px; }
  .metric { border-left:2px solid var(--mark); padding-left:16px; }
  .metric strong { display:block; font-size:36px; font-weight:600; letter-spacing:-.05em; margin:8px 0; }
  .metric small { color:var(--quiet); }
  .stats-grid { display:grid; grid-template-columns:1fr 1fr; gap:30px 44px; }
  .stat-block { border-top:1px solid var(--line); padding-top:20px; }
  .chart-row { display:grid; grid-template-columns:minmax(130px,1fr) 1.3fr 30px; gap:14px; align-items:center; margin:16px 0; font-size:13px; }
  .chart-track { height:9px; background:color-mix(in srgb,var(--ink) 10%,transparent); border-radius:4px; overflow:hidden; }
  .chart-fill { height:100%; background:var(--mark); border-radius:4px; }
  .chart-row.secondary .chart-fill { opacity:.48; }
  .chart-row.outline .chart-fill { background:transparent; border:1px solid var(--quiet); }
  .daily-chart { height:158px; display:flex; align-items:end; gap:8px; padding-top:12px; }
  .day-column { flex:1; min-width:0; text-align:center; font-size:11px; color:var(--quiet); }
  .day-bar { width:70%; margin:5px auto 8px; background:var(--mark); border-radius:4px 4px 0 0; min-height:1px; }
  @media(max-width:1200px) { .metrics{grid-template-columns:1fr 1fr} .stats-grid{grid-template-columns:1fr} }

  .rail #theme-toggle { width:44px; height:auto; padding:10px 0 0; display:flex; flex-direction:column; gap:7px; background:transparent; color:#FFFFFF; border-radius:14px; }
  .rail #theme-toggle:hover { background:transparent; color:#FFFFFF; }
  #theme-toggle:focus-visible { outline:2px solid #5EEAD4; outline-offset:4px; }
  .theme-track { display:block; width:20px; height:36px; border:1px solid #8492A5; border-radius:20px; padding:3px; background:#334155; }
  .theme-thumb { display:block; width:12px; height:12px; border-radius:50%; background:#FFFFFF; transform:translateY(0); transition:transform .25s ease,background .25s ease; }
  .sun-rays { opacity:1; transform-origin:12px 12px; transform:scale(1); transition:transform .25s ease,opacity .25s ease; }
  .sun-core { transition:fill .25s ease,stroke .25s ease; }
  .theme-moon { opacity:.25; transform:translateY(0); transition:opacity .25s ease,transform .25s ease; }
  html[data-theme="dark"] .theme-thumb { transform:translateY(16px); background:#5EEAD4; }
  html[data-theme="dark"] .sun-rays { opacity:.45; transform:scale(.72); }
  html[data-theme="dark"] .sun-core { fill:#3A3B3E; stroke:#75767B; }
  html[data-theme="dark"] .theme-moon { opacity:1; transform:translateY(0); color:#5EEAD4; }
  @media(prefers-reduced-motion:reduce) { .theme-thumb,.sun-rays,.sun-core,.theme-moon { transition:none; } }

  /* Animate palette changes without affecting layout or the toggle motion. */
  body, .rail, .side, .main, button, input, select, table, th, td,
  .metric, .stat-block, .chart-track, .chart-fill, .day-bar, .pill,
  .line, .search, .item, .sub, .hint, .meta, .count, .label, .logo,
  h1, h2, p, span, strong, small, label {
    transition: background-color .35s ease, color .35s ease,
                border-color .35s ease, box-shadow .35s ease;
  }
  @media (prefers-reduced-motion: reduce) {
    body, body * { transition: none !important; }
  }
  html[data-theme="dark"] .theme-track { background:#3A3B3E; border-color:#808186; }
  html[data-theme="dark"] .rail button:hover, html[data-theme="dark"] .rail button[aria-current="page"] { color:#202124; }

  :root { --desk:#F4F5F6; --rail:#E5E7E9; --rail-ink:#27282B; }
  html[data-theme="dark"] { --desk:#27282B; --rail:#202124; --rail-ink:#E6E7EA; }
  body { padding:0; }
  .shell { height:100vh; gap:0; min-height:640px; }
  .side,.main { background:transparent; border-radius:0; }
  .rail-hover { position:relative; display:flex; flex:none; margin:12px; }
  .rail-hover::before { content:""; position:absolute; top:-12px; bottom:-12px; left:-12px; width:12px; }
  .side { padding-top:28px; border-right:1px solid color-mix(in srgb,var(--ink) 10%,transparent); }
  .rail {
    width:68px; margin:0; border-radius:22px; align-items:stretch; padding:20px 10px 18px;
    overflow:hidden;
    transition:width .3s cubic-bezier(.2,.7,.2,1),background-color .35s ease,color .35s ease;
  }
  .rail-hover.menu-open .rail { width:184px; }
  .rail .logo { align-self:center; }
  .rail button[data-go] {
    width:100%; height:42px; min-height:42px; display:flex; justify-content:flex-start;
    gap:0; padding:0 14px; overflow:hidden; color:var(--rail-ink);
    transition:background-color .2s ease,color .2s ease;
  }
  .rail button[data-go] svg { flex:none; width:20px; }
  .nav-label {
    display:block; flex:none; white-space:nowrap; max-width:0; opacity:0;
    transform:translateX(-6px); margin-left:0;
    transition:opacity .2s ease,transform .3s ease,max-width .3s ease,margin-left .3s ease;
  }
  .rail-hover.menu-open .nav-label {
    max-width:120px; opacity:1; transform:translateX(0); margin-left:12px;
  }
  .rail button[data-go]:hover,.rail button[data-go][aria-current="page"] {
    background:color-mix(in srgb,var(--rail-ink) 12%,transparent); color:var(--rail-ink);
  }
  html[data-theme="dark"] .rail button[data-go]:hover,
  html[data-theme="dark"] .rail button[data-go][aria-current="page"] {
    background:#35363A; color:#5EEAD4;
  }
  .rail #theme-toggle { align-self:flex-start; margin-left:2px; }
  html[data-theme="light"] .rail #theme-toggle,
  html[data-theme="light"] .rail #theme-toggle:hover { color:#27282B; }
  html[data-theme="light"] .rail .logo { color:#27282B; }
  .main section:not([hidden]) { animation:screen-enter .25s ease both; }
  @keyframes screen-enter { from { opacity:0; transform:translateY(5px); } to { opacity:1; transform:translateY(0); } }
  @media(max-width:960px) {
    .rail-hover.menu-open .rail { width:152px; }
    .side { width:240px; }
  }
  @media(prefers-reduced-motion:reduce) {
    .rail,.nav-label { transition:none; }
    .main section:not([hidden]) { animation:none; }
  }

  .section-tabs { display:flex; flex-wrap:wrap; gap:8px; margin:24px 0 28px; border-bottom:1px solid color-mix(in srgb,var(--ink) 18%,transparent); }
  .section-tabs button { padding:12px 16px; background:transparent; border:0; border-bottom:2px solid transparent; color:var(--quiet); cursor:pointer; }
  .section-tabs button[aria-selected="true"] { color:var(--ink); border-bottom-color:var(--mark); }
  .section-tabs button:hover { color:var(--ink); background:color-mix(in srgb,var(--ink) 5%,transparent); }
  .stats-grid { grid-template-columns:repeat(auto-fit,minmax(min(100%,360px),1fr)); }
  .structured-list { margin:32px 0; }
  .structured-row { display:grid; grid-template-columns:1fr 1fr 1.4fr; gap:24px; align-items:baseline; padding:22px 0; border-bottom:1px solid color-mix(in srgb,var(--ink) 18%,transparent); }
  .structured-row h2,.structured-row p { margin:0; }
  .rail { gap:5px; }
  .rail button[data-go] { min-height:38px; height:38px; }
  @media(max-width:960px) { .structured-row { grid-template-columns:1fr; gap:10px; } }

  .model-settings { display:grid; grid-template-columns:minmax(260px,400px) minmax(300px,1fr); gap:clamp(32px,5vw,96px); margin-top:40px; align-items:start; }
  .model-controls { display:flex; flex-direction:column; align-items:stretch; gap:12px; }
  .model-controls label { font-weight:600; margin-top:12px; }
  .model-controls select { width:100%; min-height:48px; padding:12px 16px; border-radius:12px; background:var(--desk); color:var(--ink); border:1px solid color-mix(in srgb,var(--ink) 28%,transparent); cursor:pointer; transition:border-color .2s,box-shadow .2s; }
  .model-controls select:hover { border-color:var(--ink); }
  .model-controls .note { line-height:1.6; margin:8px 0; }
  .model-check { display:flex; justify-content:center; align-items:center; gap:10px; min-height:48px; padding:12px 20px; border-radius:12px; cursor:pointer; transition:transform .18s,filter .18s; }
  .model-check:hover:not(:disabled) { transform:translateY(-2px); filter:brightness(1.08); }
  .model-check:active:not(:disabled) { transform:translateY(0); }
  .model-check:disabled { cursor:progress; opacity:.75; }
  .catalog-heading { display:flex; align-items:center; justify-content:space-between; gap:16px; padding:12px 0; }
  .catalog-heading h2 { margin:0; }
  .model-row { display:flex; align-items:center; justify-content:space-between; gap:20px; padding:22px 0; border-bottom:1px solid color-mix(in srgb,var(--ink) 14%,transparent); }
  .model-row small { display:block; margin-top:8px; opacity:.6; }
  .access-state { font-size:12px; white-space:nowrap; padding:7px 10px; border-radius:8px; background:color-mix(in srgb,var(--ink) 7%,transparent); }
  .access-state[data-access="yes"] { color:#15806c; background:#5eead433; }
  .access-state[data-access="no"] { color:#d26a60; }
  .check-spinner { display:none; width:16px; height:16px; border:2px solid currentColor; border-right-color:transparent; border-radius:50%; }
  .checking .check-spinner { display:block; animation:model-spin .7s linear infinite; }
  @keyframes model-spin { to { transform:rotate(360deg); } }
  @media(max-width:1100px) { .model-settings { grid-template-columns:1fr; gap:24px; } }
  @media(prefers-reduced-motion:reduce) { .model-check,.model-controls select { transition:none; } .checking .check-spinner { animation:none; } }


  .model-picker { position:relative; }
  .picker-trigger { width:100%; display:flex; align-items:center; gap:12px; min-height:52px; padding:12px 16px; border:1px solid color-mix(in srgb,var(--ink) 24%,transparent); border-radius:14px; background:var(--desk); color:var(--ink); cursor:pointer; text-align:left; font:inherit; transition:border-color .2s,box-shadow .2s; }
  .picker-trigger:hover,.picker-trigger[aria-expanded="true"] { border-color:var(--ink); box-shadow:0 0 0 3px color-mix(in srgb,var(--ink) 6%,transparent); }
  .picker-trigger:disabled { opacity:.5; cursor:default; }
  .picker-trigger .picker-value { flex:1; }
  .picker-chevron { transition:transform .22s; }
  .picker-trigger[aria-expanded="true"] .picker-chevron { transform:rotate(180deg); }
  .picker-options { position:absolute; top:calc(100% + 8px); left:0; right:0; z-index:20; padding:6px; border:1px solid color-mix(in srgb,var(--ink) 18%,transparent); border-radius:14px; background:var(--desk); box-shadow:0 14px 32px #0002; max-height:260px; overflow:auto; animation:picker-open .2s ease both; }
  .picker-option { width:100%; display:flex; align-items:center; gap:10px; border:0; border-radius:9px; background:transparent; color:var(--ink); padding:12px; cursor:pointer; font:inherit; text-align:left; }
  .picker-option:hover,.picker-option:focus-visible,.picker-option[aria-selected="true"] { background:color-mix(in srgb,var(--ink) 9%,transparent); }
  .picker-option[aria-selected="true"]::after { content:"✓"; margin-left:auto; }
  .server-icon { display:grid; place-items:center; width:42px; height:42px; flex:none; border-radius:13px; background:color-mix(in srgb,var(--ink) 7%,transparent); color:var(--ink); }
  .picker-trigger .server-icon { width:26px; height:26px; border-radius:7px; background:transparent; }
  .server-info { display:flex; align-items:center; gap:16px; min-width:0; }
  .access-state { display:inline-flex; align-items:center; gap:7px; color:#8a650f; background:#dba52b20; transition:background .25s,color .25s; }
  .access-state::before { content:""; width:7px; height:7px; border-radius:50%; background:currentColor; flex:none; }
  .access-state[data-access="checking"] { color:#3979ca; background:#3979ca18; }
  .access-state[data-access="checking"]::before { width:10px; height:10px; background:transparent; border:2px solid currentColor; border-right-color:transparent; animation:model-spin .7s linear infinite; }
  .access-state[data-access="no"],.access-state[data-access="error"] { color:#c24f48; background:#c24f4818; }
  .access-state[data-access="yes"] { color:#147864; background:#25ac8520; }
  html[data-theme="dark"] .access-state[data-access="yes"] { color:#5eead4; }
  html[data-theme="dark"] .access-state { color:#e8bc62; }
  html[data-theme="dark"] .access-state[data-access="checking"] { color:#8ebcff; }
  html[data-theme="dark"] .access-state[data-access="error"],html[data-theme="dark"] .access-state[data-access="no"] { color:#ff9b93; }
  .model-row.result-in .access-state { animation:status-result .35s ease both; }
  .model-catalog[aria-busy="true"] .server-icon svg { animation:server-pulse 1.2s ease-in-out infinite; }
  @keyframes picker-open { from { opacity:0; transform:translateY(-6px) scale(.98); } to { opacity:1; transform:translateY(0) scale(1); } }
  @keyframes status-result { from { opacity:.25; transform:scale(.9); } to { opacity:1; transform:scale(1); } }
  @keyframes server-pulse { 50% { opacity:.35; } }
  @media(prefers-reduced-motion:reduce) { .picker-options,.model-row.result-in .access-state,.model-catalog[aria-busy="true"] .server-icon svg,.access-state[data-access="checking"]::before { animation:none; } .picker-trigger,.picker-chevron,.access-state { transition:none; } }

 .sub {flex-wrap:wrap;height:auto!important}.sub .name {white-space:normal}.center-address {display:block;width:100%;padding-left:26px;font-size:11px;opacity:.65;text-align:left} #center-form, .member-form {display:flex;gap:12px;flex-wrap:wrap;margin:20px 0} #center-form label {display:grid;gap:6px} #centers article {padding:20px 0;border-bottom:1px solid var(--line)} #centers input,#center-form input {padding:10px;border:1px solid #aab2bd;border-radius:8px;background:transparent;color:inherit}
 .model-settings.model-controls {display:block;max-width:none;width:100%}.server-columns {display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:32px}.server-columns h2 {margin:24px 0 20px}.server-columns table {width:100%;border-collapse:collapse;margin:24px 0}.server-columns th {text-align:left;font-size:12px;font-weight:500;opacity:.65;padding:12px 0}.server-columns td {padding:18px 0;border-bottom:1px solid var(--line)}.server-columns td:last-child {text-align:right}.server-columns .server-info {gap:10px}.yandex-mark {display:inline-grid;place-items:center;background:#fc3f1d;color:white;border-radius:50%;width:26px;height:26px;font:22px Arial;flex:none}dialog {color:var(--ink);background:var(--bg,#f4f5f6);border:1px solid #aab2bd;border-radius:20px;padding:28px;max-width:540px;width:calc(100% - 48px)}dialog::backdrop {background:#14203366}#server-form {display:grid;gap:14px}#server-form label {display:grid;gap:6px}#server-form input,#server-form select {padding:10px;border:1px solid #aab2bd;border-radius:8px;background:transparent;color:inherit}.form-actions {display:flex;justify-content:flex-end;gap:16px}.model-check {margin-top:16px}@media(max-width:1000px){.server-columns {grid-template-columns:1fr}}

 /* Settings: aligned controls and native table layout. */
 [data-screen="settings"] {max-width:1400px;margin-inline:auto}
 .settings-heading {display:flex;align-items:center;justify-content:space-between;gap:24px;padding-bottom:28px;border-bottom:1px solid color-mix(in srgb,var(--ink) 13%,transparent)}
 .settings-heading h1 {margin:0}.settings-heading .note {margin:8px 0 0;color:var(--muted)}
 .add-server {display:inline-flex;align-items:center;justify-content:center;gap:8px;flex:none;width:auto;padding:12px 18px;min-height:44px;border:1px solid color-mix(in srgb,var(--ink) 22%,transparent);border-radius:10px;background:transparent;color:var(--ink);font:inherit;font-weight:600;cursor:pointer}
 .add-server:hover {background:color-mix(in srgb,var(--ink) 5%,transparent)}
 .model-settings.model-controls {margin-top:28px}
 .server-columns {gap:40px}.server-columns>section {min-width:0}
 .server-columns h2 {font-size:18px;font-weight:650;margin:0 0 22px}
 .server-columns label {display:block;font-size:12px;font-weight:500;margin:0 0 8px;color:var(--muted)}
 .server-columns .picker-trigger {min-height:52px;padding:12px 14px;border-radius:10px}
 .server-columns table {table-layout:fixed;margin:24px 0 0}
 .server-columns thead {border-bottom:1px solid color-mix(in srgb,var(--ink) 15%,transparent)}
 .server-columns th {padding:0 0 12px;opacity:.65;border:0}
 .server-columns th:last-child {width:124px;text-align:right}
 .server-columns tr.model-row {display:table-row;border:0;padding:0}
 .server-columns .model-row td {display:table-cell;padding:20px 0;vertical-align:middle;border:0;border-bottom:1px solid color-mix(in srgb,var(--ink) 13%,transparent)}
 .server-columns .model-row td:first-child {padding-right:12px}
 .server-columns .server-info {gap:12px}.server-info strong {font-size:14px;font-weight:600}.server-info small {font-size:12px;line-height:1.5;margin-top:4px}
 .yandex-mark {display:block;width:28px;height:28px;flex:none;background:transparent;border-radius:0;font:inherit}.yandex-mark .yandex-mark {width:100%;height:100%}
 .server-icon:has(>.yandex-mark) {background:transparent}
 .picker-option {display:flex;align-items:center;gap:10px}.picker-option>.yandex-mark {width:24px;height:24px}
 #model-count {display:block;margin-top:24px;padding-top:20px;border-top:1px solid color-mix(in srgb,var(--ink) 13%,transparent);font-size:12px}
 #ping {display:inline-flex;align-items:center;justify-content:center;min-height:44px;width:auto;padding:12px 20px;border-radius:10px;margin-top:14px}
 #ping-note {font-size:12px;max-width:620px}
 @media(max-width:1100px){.server-columns {grid-template-columns:1fr;gap:32px}.settings-heading {align-items:flex-start;flex-wrap:wrap}.settings-heading h1 {font-size:26px}}

 .page-art {--page-art-accent:#537bea;--page-art-wash:color-mix(in srgb,#537bea 9%,transparent);width:98px;height:90px;margin-bottom:16px;color:var(--ink);flex:none}
 .page-art svg {display:block;width:100%;height:100%}
 .illustrated-heading {min-width:0}.illustrated-heading h1 {margin-top:0}
 [data-screen]>.bar {align-items:flex-end}
 .settings-heading {align-items:flex-end}
 @media(max-width:700px){.page-art {width:78px;height:72px;margin-bottom:12px}}

 #import-people details {margin:20px 0}#import-people summary {cursor:pointer;font-weight:600}#import-people p {font-size:12px;opacity:.6} .operator-add {display:flex;align-items:center;justify-content:space-between;gap:10px;margin:12px 0;font-size:12px}.operator-add button {flex:none;border:1px solid #abb4c2;border-radius:8px;padding:4px 10px;background:transparent;color:inherit;cursor:pointer}
 #import-cards {display:grid;grid-template-columns:repeat(auto-fit,minmax(270px,1fr));gap:20px;margin:28px 0}.import-card {border:1px solid color-mix(in srgb,var(--ink) 20%,transparent);border-radius:16px;padding:22px;min-height:210px}.import-card.drag-over {border-color:#537bea;background:#537bea12}.import-card h2 {font-size:16px;margin:0 0 8px}.import-card .drop-button {width:100%;padding:24px 12px;margin-top:16px;border:1px dashed #97a7bd;border-radius:10px;background:transparent;color:inherit;cursor:pointer}.import-file {display:flex;justify-content:space-between;gap:12px;padding:12px 0;border-bottom:1px solid #97a7bd44;font-size:12px;overflow-wrap:anywhere}.import-file button {background:none;border:0;color:inherit;cursor:pointer}.queue-scroll {overflow:auto}.queue-table {width:100%;border-collapse:collapse;margin-top:20px}.queue-table th,.queue-table td {text-align:left;padding:16px 12px;border-bottom:1px solid #97a7bd44;font-size:13px}.queue-table th {opacity:.6;font-weight:500}.queue-table td:nth-child(2) {overflow-wrap:anywhere;max-width:300px}.batch-toolbar {display:flex;justify-content:space-between;align-items:center;margin-top:28px}#import-float {position:fixed;right:28px;bottom:28px;z-index:100;border:1px solid #537bea;border-radius:24px;padding:16px 24px;background:linear-gradient(90deg,#537bea var(--progress,0%),#23334d var(--progress,0%));color:white;font:inherit;font-weight:600;box-shadow:0 8px 30px #14203333;cursor:pointer;transition:background .4s}#import-float.busy {animation:import-glow 2s ease-in-out infinite}@keyframes import-glow {50% {box-shadow:0 4px 28px #537bea66}}#import-logs article {padding:18px 0;border-bottom:1px solid #97a7bd44}#import-logs small {display:block;opacity:.6;margin-top:6px}@media(prefers-reduced-motion:reduce){#import-float.busy {animation:none}}
.settings-heading .model-check{margin-top:0;display:inline-flex;align-items:center;gap:8px;flex:none}.server-columns>section{display:flex;flex-direction:column;align-items:stretch}.server-columns .add-server{align-self:flex-start;margin:16px 0 0;min-height:40px;padding:10px 14px;line-height:20px}.server-columns .add-server svg{display:block;flex:none}.server-columns table{margin-bottom:auto}.server-columns th:last-child{text-align:right}
 @property --selection-angle {syntax:'<angle>';initial-value:0deg;inherits:false}
 .side-pane .item[aria-pressed="true"],.side-pane .item[aria-current="true"],.side-pane .sub[aria-current="true"] {position:relative;background:transparent;color:var(--ink);border-color:transparent;isolation:isolate}
 .side-pane .item[aria-pressed="true"]::after,.side-pane .item[aria-current="true"]::after,.side-pane .sub[aria-current="true"]::after {content:"";position:absolute;inset:-1px;border-radius:inherit;padding:1.5px;pointer-events:none;background:conic-gradient(from var(--selection-angle),#537bea33,#537bea55,#537bea,#9eb9ff,#537bea55,#537bea33);mask:linear-gradient(#fff 0 0) content-box,linear-gradient(#fff 0 0);mask-composite:exclude;animation:selection-orbit 3.5s linear infinite}
 @keyframes selection-orbit {to {--selection-angle:360deg}}
 @media(prefers-reduced-motion:reduce){.side-pane .item::after,.side-pane .sub::after {animation:none!important}}

 .side-pane {--selection-low:#537bea33;--selection-mid:#537bea55;--selection-main:#537bea;--selection-bright:#9eb9ff}
 html[data-theme="dark"] .side-pane {--selection-low:#67e8c333;--selection-mid:#67e8c355;--selection-main:#67e8c3;--selection-bright:#c0ffea}
 .side-pane .item[aria-pressed="true"]::after,.side-pane .item[aria-current="true"]::after,.side-pane .sub[aria-current="true"]::after {background:conic-gradient(from var(--selection-angle),var(--selection-low),var(--selection-mid),var(--selection-main),var(--selection-bright),var(--selection-mid),var(--selection-low))}
 .center-add-button {display:inline-flex;align-items:center;gap:8px;margin-top:24px;padding:12px 18px;min-height:44px;border:1px solid color-mix(in srgb,var(--ink) 22%,transparent);border-radius:10px;background:transparent;color:var(--ink);font:inherit;font-weight:600;cursor:pointer}.center-add-button:hover {background:color-mix(in srgb,var(--ink) 5%,transparent)}
 #center-dialog {width:min(420px,calc(100vw - 48px));box-sizing:border-box;padding:26px;background:var(--desk);color:var(--ink);border-color:color-mix(in srgb,var(--ink) 18%,transparent)}
 #center-dialog #center-form {display:flex;flex-direction:column;gap:18px;margin:0}
 .center-dialog-heading {display:flex;align-items:center;justify-content:space-between;gap:16px}.center-dialog-heading h2 {font-size:21px;margin:0}
 #close-center {border:0;background:transparent;color:inherit;font-size:24px;line-height:1;cursor:pointer;padding:4px 8px}
 #center-form .note {font-size:12px;line-height:1.6;margin:0;opacity:.65}
 #center-form label {font-size:13px;display:grid;gap:8px}#center-form input {box-sizing:border-box;width:100%;min-height:44px;padding:11px 12px;border-radius:9px}
 #center-form input:focus-visible {outline:2px solid #537bea;outline-offset:2px}
 .center-dialog-actions {display:flex;justify-content:flex-end;gap:10px;margin-top:4px}
 .center-dialog-actions button {width:auto;padding:11px 18px;border-radius:9px;cursor:pointer;font:inherit;font-size:13px}
 #cancel-center {background:transparent;border:1px solid color-mix(in srgb,var(--ink) 20%,transparent);color:inherit}
 html[data-theme="dark"] #center-form input:focus-visible {outline-color:#67e8c3}

 [data-screen="settings"] {--server-accent:#537bea}
 html[data-theme="dark"] [data-screen="settings"] {--server-accent:#67e8c3}
 .server-columns .server-icon,.picker-trigger .server-icon,.picker-option .server-icon {display:inline-grid;place-items:center;flex:0 0 34px;width:34px;height:34px;border-radius:9px;background:color-mix(in srgb,var(--server-accent) 10%,transparent);color:var(--ink)}
 .server-glyph {display:block;width:23px;height:23px;color:var(--ink)}
 .picker-option .server-icon {flex-basis:30px;width:30px;height:30px}

 /* Native rounded background clipping keeps the animated border smooth. */
 .side-pane .item[aria-pressed="true"],.side-pane .item[aria-current="true"],.side-pane .sub[aria-current="true"] {
   border:1px solid transparent;border-radius:11px;
   background:linear-gradient(var(--desk),var(--desk)) padding-box,conic-gradient(from var(--selection-angle),var(--selection-low),var(--selection-mid),var(--selection-main),var(--selection-bright),var(--selection-main),var(--selection-mid),var(--selection-low)) border-box;
   animation:selection-orbit 4s linear infinite;
 }
 .side-pane .item[aria-pressed="true"]::after,.side-pane .item[aria-current="true"]::after,.side-pane .sub[aria-current="true"]::after {content:none}
 @media(prefers-reduced-motion:reduce){.side-pane .item,.side-pane .sub {animation:none!important}}
#import-draft{padding-bottom:100px}#start-import{position:fixed;right:32px;bottom:32px;z-index:20;min-width:240px;min-height:60px;padding:18px 28px;border-radius:14px;font-size:16px;font-weight:650;line-height:24px;box-shadow:0 8px 24px #00000018}@media(max-width:600px){#start-import{right:16px;bottom:16px;min-width:0;min-height:56px;padding:16px 24px}}

.call-journal{width:100%}.call-table-scroll{overflow-x:auto}.call-table{width:100%;border-collapse:collapse;font-size:13px}.call-table th{text-align:left;padding:16px 12px;color:var(--muted);font-size:12px;font-weight:500;border-bottom:1px solid var(--line)}.call-table td{padding:22px 12px;border-bottom:1px solid var(--line);vertical-align:middle}.call-table td:first-child{min-width:180px;font-weight:600}.call-table td:last-child{text-align:right}.call-table button,.call-back{padding:10px 16px;border:1px solid var(--line);border-radius:10px;background:transparent;color:var(--ink);font:inherit;cursor:pointer}.call-table tbody tr:hover{background:color-mix(in srgb,var(--ink) 3%,transparent)}.call-back{margin-bottom:24px}.call-audio{width:100%;margin:20px 0}.call-facts{display:flex;flex-wrap:wrap;gap:24px;margin:20px 0;padding:18px 0;border-block:1px solid var(--line);font-size:13px}.call-facts span{display:grid;gap:5px}.call-facts small{color:var(--muted)}.call-journal .note{margin-bottom:24px}

 .regulation-library {margin-top:40px;padding-top:28px;border-top:1px solid color-mix(in srgb,var(--ink) 16%,transparent);max-width:960px}.regulation-heading {display:flex;align-items:center;justify-content:space-between;gap:20px;flex-wrap:wrap}.regulation-heading h2 {font-size:21px;margin:0 0 8px}.regulation-heading .center-add-button {margin:0;flex:none}.regulation-library .note {font-size:12px;line-height:1.7;opacity:.7}.regulation-current {display:grid;gap:10px;max-width:460px;margin:24px 0;font-size:13px}.regulation-current select {padding:12px;border:1px solid #97a7bd;border-radius:10px;background:var(--desk);color:var(--ink)}.regulation-entry {display:flex;align-items:center;justify-content:space-between;gap:20px;padding:16px 0;border-bottom:1px solid #97a7bd44}.regulation-entry small {display:block;margin-top:6px;opacity:.6}.regulation-entry button {background:transparent;color:inherit;border:1px solid #97a7bd77;border-radius:8px;padding:8px 12px;cursor:pointer}#regulation-text {white-space:pre-wrap;overflow-wrap:anywhere;font:inherit;font-size:13px;line-height:1.7;max-height:360px;overflow:auto}#regulation-preview {margin-top:24px}#regulation-preview summary {cursor:pointer;font-size:13px}
 .page-art{margin-left:-10px}.illustrated-heading{display:block}.bar:has(>.illustrated-heading){align-items:flex-end}.bar:has(>.illustrated-heading)>.pill{margin-bottom:6px}

.storage-columns{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,1fr);gap:48px;align-items:start}.storage-columns>div{min-width:0}.storage-columns .regulation-library{margin:0;padding:0;border:0;max-width:none}.regulation-library .illustrated-heading h2{font-size:30px;line-height:1.25;margin:0 0 12px;letter-spacing:-1px}.regulation-heading{align-items:flex-start}.regulation-heading>div{width:100%}.storage-columns #open-center,.regulation-heading .center-add-button{margin-top:24px}.regulation-library .note{line-height:1.7}@media(max-width:700px){.storage-columns{grid-template-columns:1fr;gap:40px}}
.model-catalog>.add-server{display:inline-flex;margin:20px 0 0;min-height:44px;align-items:center;gap:8px}.model-catalog>.add-server svg{display:block;flex:none}
.server-actions{display:flex;align-items:center;justify-content:space-between;gap:16px;margin-top:20px}.server-actions .add-server,.server-actions .model-check{margin:0;min-height:44px;display:inline-flex;align-items:center;justify-content:center;gap:8px}.server-actions .add-server svg{flex:none}@media(max-width:480px){.server-actions{flex-wrap:wrap}}

:root{--motion-fast:180ms;--motion-base:260ms;--motion-ease:cubic-bezier(.2,.7,.2,1)}
.rail-hover{width:68px;align-self:stretch;display:block}
.rail-hover::before{display:none}
.rail{position:absolute;top:0;left:0;height:auto;min-height:0;width:68px;z-index:50;gap:8px;padding:12px 10px;box-shadow:0 8px 28px #1420330a;transition:width var(--motion-base) var(--motion-ease),background-color var(--motion-base) var(--motion-ease)}
.rail-hover.menu-open .rail{width:200px;background:color-mix(in srgb,var(--desk) 78%,transparent);backdrop-filter:blur(22px) saturate(130%);-webkit-backdrop-filter:blur(22px) saturate(130%);border:1px solid color-mix(in srgb,var(--ink) 12%,transparent);box-shadow:0 16px 44px #14203324}
.rail .logo{padding:0;margin:0;min-height:54px;width:44px;background:transparent;border:0;color:var(--rail-ink);cursor:pointer}
.rail button[data-go]{display:none}
.rail-hover.menu-open .rail button[data-go]{display:flex;animation:screen-enter var(--motion-base) var(--motion-ease) both}
.rail .spacer{display:none}
.rail #theme-toggle{position:fixed;bottom:28px;left:26px;margin:0;z-index:51}
.nav-label,.picker-chevron,button,input,select{transition-duration:var(--motion-fast);transition-timing-function:var(--motion-ease)}
.main section:not([hidden]),.picker-options,.model-row.result-in .access-state{animation-duration:var(--motion-base);animation-timing-function:var(--motion-ease)}
@media(prefers-reduced-motion:reduce){*,*::before,*::after{animation:none!important;transition:none!important}}

#startup{position:fixed;inset:0;z-index:1000;display:grid;place-items:center;background:#27282B;pointer-events:all;animation:intro-background .85s 4.2s ease both}
#startup img{width:min(620px,80vw);height:auto;animation:intro-logo-out .55s 3.85s ease both}
@keyframes intro-logo-out{to{opacity:0;transform:scale(.97)}}
@keyframes intro-background{to{opacity:0;visibility:hidden}}
body>.shell{animation:interface-reveal .85s 4.2s ease both}
@keyframes interface-reveal{from{opacity:0}to{opacity:1}}
@media(prefers-reduced-motion:reduce){#startup{display:none!important}body>.shell{animation:none}}
#menu-toggle{pointer-events:auto;display:grid;place-items:center;width:40px;height:40px;min-height:40px;max-height:40px;padding:7px;margin:0;align-self:flex-start;border-radius:10px;flex:none;line-height:1}#menu-toggle svg{display:block;width:26px;height:26px;pointer-events:none}.rail{padding:8px;width:56px;border-radius:16px}.rail-hover{width:56px}.rail #theme-toggle{left:20px}
```


## Обновление UX/UI и ключей Yandex — 28 ноября 2026

Итоговый слой оформления: [product.css](design/modern/assets/product.css).
Поведение форм: [product.js](design/modern/assets/product.js).
Оба файла поставляются в Web/assets вместе с исходным интерфейсом.

Общие правила: графитовые поверхности, Manrope, поля от 44 px, единые состояния фокуса и disabled, вторичный текст через --muted, тонкие разделители через --border. Формы ключей показывают состояния сохранения, проверки, отмены и ошибки.

Звонки: ровные столбцы, короткое действие «Подробнее», сообщение при пустом поиске.
Импорт: единые карточки файлов, обозначение зоны перетаскивания и таблица этапов.
Серверы: независимые формы SpeechKit и AI Studio, импорт TXT/JSON, удаление, проверка.
Статистика: согласованные отступы метрик и разделителей.
Данные: пустое состояние колл-центров, регламенты справа, согласованные формы.
Регламенты: переход к библиотеке.
История и отчёты: явно обозначено, какие функции ещё не подключены.
Логи: пустое состояние и описание событий сеанса.

Результат проверен в Edge/Playwright и в Windows/WebView2. Полная готовность продукта требует реальных интеграционных проверок с ключами и реализации анализа, экспорта и постоянной очереди; оформление не означает готовность этих функций.


## Итоговый этап: общий диспетчер подключений и постоянная очередь

Основной HTML: design/modern/pinterest.html.
Оформление всех страниц: design/modern/assets/product.css.
Поведение общих элементов: design/modern/assets/product.js.
Новые подключения, очередь и карточки: design/modern/assets/connections.js.

Единый диалог подключения содержит провайдера, назначение, название, модель с подсказками, адрес, каталог/scope, тип авторизации, скрытое поле ключа, тайм-аут, включение и разрешение обработки. Доступны импорт ключа, редактирование, удаление, пробная проверка и список моделей аккаунта.

Открытие диалога и списка моделей использует общий picker-open; добавление строки — screen-enter. Все новые движения подчиняются motion-base/motion-ease и reduced-motion. Уведомления отображаются в общей области, включая сообщения с других вкладок.

В Windows включён режим data-native: демонстрационные звонки и старая форма импорта скрыты. Используются постоянная очередь, локальное аудио, результаты, версии, правки руководителя и статистика из SQLite. Запуск обработки закреплён справа снизу.

Закрытие окна сворачивает приложение в трей. Выход через меню трея завершает процесс. Непроверенные подключения видны в списке, но не выбираются для реальной обработки.


## 0.2.1 — библиотека регламентов

Правая колонка «Данные» в Windows использует нативный импорт TXT/DOCX/PDF. Поля названия и кодировки, список версий, просмотр извлечённого текста и архивирование оформлены общими компонентами. В импорте звонка вместо textarea отображается выбор сохранённой версии. Код: RegulationStore.cs, connections.js, product.css.


## 0.2.2 — справочники

Колл-центры и операторы в EXE загружаются из SQLite. Редактирование — в общем компактном диалоге; архивные записи остаются видимыми и восстанавливаются отдельным действием. В импорте используется сгруппированный select оператора. Реализация: DirectoryStore.cs и connections.js, классы directory-center/directory-operator/directory-editor в product.css.


## 0.2.4 — представление анализа

Карточка разделяет полноту и корректность. Источник требования раскрывается внутри пункта, цитаты с временными метками оформлены как кнопки перехода плеера. Блок охвата показывает оценённые, непроверяемые, неприменимые и требующие проверки пункты. При отсутствии оценённых пунктов выводится «Оценка не сформирована» без нулевого балла. Классы: evidence-link, coverage-summary, analysis-warning, regulation-quote.


## 0.2.5 — экспорт

В списке звонков появились флажки выбора. Окно «Экспорт в Excel» показывает область и число записей, предлагает выбранные, текущие фильтры или все звонки. В истории версии есть отдельная команда экспорта. Во время формирования доступна отмена. Стили: report-export-dialog и version-export-row. Backend: ReportWriter.cs / ClosedXML.


## 0.2.6 — редактор участников

Диалог speaker-editor использует тот же стиль форм. Слева текст исходной строки и переход аудио, справа выбор роли. Страницы по 50 строк, причина разметки и сохранение новой версии. Текст не редактируется и не подменяется выводом модели.


## Обновление 0.2.7: ручная проверка требований

- Для каждого пункта доступен диалог полноты, корректности и обязательного основания.
- Модельный анализ не изменяется. Ручная оценка хранится по ID требования, с пользователем Windows и датой.
- Правки исхода звонка и требований сохраняют друг друга. Каждое сохранение добавляет снимок в историю результатов.
- XLSX «Проверки» содержит исходную и исправленную полноту, исправленную корректность, основание, автора и дату. Сводные счётчики относятся к исходной оценке модели; это пояснено в книге.
- Проверены сохранность исходного JSON, взаимное сохранение правок, запрет неизвестного пункта и пустого основания, Excel-поля и UI-запрос.
- Пользователь Windows — метка автора, а не реализованная система полномочий. Ролевой доступ и защищённый аудит остаются в ТЗ.


## Обновление 0.2.8: установка и обновление Windows

- Inno Setup EXE для текущего пользователя, .NET включён, полный подписанный установщик WebView2 x64 включён. Наличие WebView2 проверяется до и после установки компонента.
- Ярлык в меню «Пуск», опциональный ярлык на рабочем столе; служба и автозапуск не создаются.
- Установка/удаление блокируются при запущенном приложении без принудительного завершения. Старый EXE в целевом каталоге проверяется на блокировку. Приложение учитывает встречную установку.
- Перед первым открытием БД новой версией делается SQLite BackupDatabase с integrity_check и атомарным маркером версии. WAL включён в снимок; сбой не разрешает продолжать изменения.
- Удаление оставляет пользовательские данные/DPAPI-настройки и общий WebView2.
- Тесты подтвердили WAL-снимок, идемпотентность маркера, новую/повреждённую БД, mutex; изолированная установка, повторная установка, блокировка открытого EXE/приложения и удаление прошли на текущей машине.
- Сценарии сборки и проверки: scripts/build-release.ps1, scripts/installer-check.ps1, tests/Deployment.Check. Описание и источники — installer/README.md.
- Чистая Windows без WebView2, все целевые редакции/политики и слабый ПК ещё не проверены. Сам Sky Insight/Setup пока без сертификата подписи; проверенная подпись Microsoft относится только к включённому компоненту.
