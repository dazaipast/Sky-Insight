# Sky Insight — Windows

Если правка сломала запуск или данные, порядок отката и журнал ветки `cabinet` лежат в [docs/RECOVERY.md](../docs/RECOVERY.md). Папку `%LOCALAPPDATA%\SkyInsight` при откате не удалять.

Стек: WPF/.NET 10 x64 + WebView2, SQLite, Windows DPAPI.

## Запуск

Запустить SkyInsight-0.2.8-Setup.exe: установка для текущего пользователя, .NET и полный установщик WebView2 включены. После установки запустить ярлык Sky Insight.
Альтернатива: распаковать ZIP целиком и запустить SkyInsight.exe; папка Web должна находиться рядом, WebView2 Runtime должен быть установлен отдельно.
Закрытие окна сворачивает приложение в трей; завершение — «Выход» в трее.

## Подключение и тест

1. «Сервера» → «Добавить подключение».
2. Выбрать провайдера и назначение, модель, адрес и авторизацию.
3. Сохранить и проверить. Текст проверяется на синтетическом диалоге; аудио — на выбранном учебном файле.
4. Разрешить выбранный адрес/провайдера для нужных данных.
5. Выбрать активные STT и LLM подключения.
6. В «Данные» добавить колл-центр и оператора, затем импортировать регламент TXT/DOCX/PDF. В импорте звонков указать оператора, основание и выбрать версию регламента, затем файлы.
7. Результат открыть в звонках. PDF — из карточки; XLSX/JSON — из отчётов.

## Хранение

LocalAppData/SkyInsight: connections.dat и credentials.dat (DPAPI), skyinsight.db (SQLite), Audio, Backups.
Ключи не входят в резервный ZIP. Снимки конфигураций в истории не содержат секретов.

## Сборка

dotnet publish src/SkyInsight/SkyInsight.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist/SkyInsight-0.2.8

Установщик для текущего пользователя собирается отдельно. Внутри .NET, а WebView2 ставится только если его ещё нет. Нужен Inno Setup 6.

dotnet publish src/SkyInsight/SkyInsight.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -o release/publish
ISCC installer/SkyInsight.iss

Готовый файл: release/SkyInsight-0.2.8-Setup.exe

## Проверки

dotnet run --project tests/Adapters.Check -c Release
dotnet run --project tests/Analysis.Check -c Release
dotnet run --project tests/Pipeline.Check -c Release
dotnet run --project tests/CredentialStore.Check -c Release
dotnet run --project tests/Reports.Check -c Release
dotnet run --project tests/Regulations.Check -c Release
dotnet run --project tests/Directory.Check -c Release
dotnet run --project tests/Deployment.Check -c Release
dotnet run --project tests/Instance.Check -c Release

Действующие ключи провайдеров в репозиторий не включены. Синтетические проверки не заменяют интеграционные тесты и проверку качества русских звонков. FFmpeg в приложение не входит.


Начиная с 0.2.3 повторный запуск активирует уже открытое окно. Старые версии нужно закрыть через «Выход» в трее перед запуском новой.
Остановка задачи прекращает локальный запрос/ожидание; удалённая задача может продолжить выполняться и тарифицироваться. Повторная отправка не выполняется автоматически.


В Excel экспортируются выбранные записи, текущие фильтры или все звонки. Последняя завершённая версия выбирается по умолчанию; историческая — из истории карточки. Полный текст сверх лимита ячейки сохраняется частями на отдельном листе. Во время генерации доступна отмена.


При неизвестном авторстве откройте «Разметить участников» в карточке звонка, прослушайте фрагменты и назначьте роли. После сохранения новой версии запустите повторный анализ. Исходная расшифровка и прежний результат остаются в истории.

В карточке каждого требования можно сохранить ручную полноту и корректность с основанием. Оценка модели сохраняется отдельно, история и XLSX содержат обе оценки. Счётчики сводного отчёта относятся к оценке модели.

Установка и удаление требуют завершения приложения через трей. Обновление сохраняет данные и ключи. Перед изменением БД при запуске новой версии создаётся согласованный снимок в Backups; он содержит только БД, оригиналы сохраняйте полным резервным ZIP. Удаление программы не удаляет LocalAppData/SkyInsight и общий WebView2.
