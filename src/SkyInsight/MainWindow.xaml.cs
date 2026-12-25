using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Linq;
using System;
using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace SkyInsight;

public partial class MainWindow : Window
{
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr handle,int attribute,ref int value,int size);
    private void ApplyTitleTheme(bool dark){
        var fill=(System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(dark?"#27282B":"#F4F5F6")!;
        var ink=(System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(dark?"#FFFFFF":"#142033")!;
        if(TitleBar!=null){TitleBar.Background=fill;TitleLabel.Foreground=ink;MinimizeWindowButton.Foreground=ink;MaximizeWindowButton.Foreground=ink;CloseWindowButton.Foreground=ink;Background=fill;}
var handle=new System.Windows.Interop.WindowInteropHelper(this).Handle;if(handle==IntPtr.Zero)return;int enabled=dark?1:0;DwmSetWindowAttribute(handle,20,ref enabled,4);int background=dark?0x002B2827:0x00F6F5F4;int foreground=dark?0x00FFFFFF:0x00332014;DwmSetWindowAttribute(handle,35,ref background,4);DwmSetWindowAttribute(handle,36,ref foreground,4);}
    private void UpdateWindowInsets(){
        // WindowChrome extends the maximized frame beyond the monitor work area.
        var border=SystemParameters.WindowResizeBorderThickness;
        WindowContent.Margin=WindowState==WindowState.Maximized?new Thickness(border.Left,border.Top,border.Right,border.Bottom):new Thickness(0);
    }
    private System.Windows.Forms.NotifyIcon? trayIcon;
    private TrayFlyout? trayFlyout;
    private bool exitRequested;
    private bool trayExplained;
    private CancellationTokenSource? exportCancellation;
    private System.Threading.Tasks.Task<object>? exportTask;

    public MainWindow()
    {
        SourceInitialized+=(_,_)=>ApplyTitleTheme(true);
        connections.RememberCheck=jobs.RememberCheck;
        InitializeComponent();
        StateChanged+=(_,_)=>UpdateWindowInsets();
        Loaded+=(_,_)=>UpdateWindowInsets();
        MinimizeWindowButton.Click+=(_,_)=>SystemCommands.MinimizeWindow(this);
        MaximizeWindowButton.Click+=(_,_)=>{if(WindowState==WindowState.Maximized)SystemCommands.RestoreWindow(this);else SystemCommands.MaximizeWindow(this);};
        CloseWindowButton.Click+=(_,_)=>Close();
        using var iconStream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/SkyInsight.ico")).Stream;
        trayIcon = new System.Windows.Forms.NotifyIcon { Icon = new System.Drawing.Icon(iconStream), Text = "Sky Insight", Visible = true };
        trayFlyout = new TrayFlyout(ShowMain, ExitFromTray, () => jobs.ActiveCount());
        jobs.Changed += () => Dispatcher.BeginInvoke(() => { if (trayFlyout.IsVisible) trayFlyout.Refresh(); });
        trayIcon.MouseUp += (_, args) => { if (args.Button != System.Windows.Forms.MouseButtons.Right) return; var explain = !trayExplained; trayExplained = true; trayFlyout.Present(System.Windows.Forms.Cursor.Position, explain); };
        trayIcon.DoubleClick += (_, _) => ShowMain();
        Closing += (_, args) => { if(!exitRequested){ args.Cancel=true;Hide();
            if(!trayExplained){trayExplained=true;var area=System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea??System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;trayFlyout.Present(new System.Drawing.Point(area.Right-12,area.Bottom-12),true);}
        } };
        Closed += (_, _) => { trayIcon?.Dispose(); trayFlyout?.Close(); };

        Loaded += InitializeBrowser;
    }

    private void ShowMain()
    {
        trayFlyout?.Hide();
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private async Task ExitFromTray()
    {
        try
        {
            if (maintenanceTask != null) { try { await maintenanceTask; } catch { } }
            exportCancellation?.Cancel();
            if (exportTask != null) { try { await exportTask; } catch (OperationCanceledException) { } }
            await jobs.ShutdownAsync();
            exitRequested = true;
            Close();
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "Sky Insight", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void InitializeBrowser(object sender, RoutedEventArgs e)
    {
        try
        {
            var profile = Path.Combine(JobStore.DataDirectory,"WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: profile);
            await Browser.EnsureCoreWebView2Async(environment);
            Browser.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "skyinsight.example", Path.Combine(AppContext.BaseDirectory, "Web"),
                CoreWebView2HostResourceAccessKind.DenyCors);
            Browser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            Browser.CoreWebView2.NavigationStarting += (_,args)=>{args.Cancel=!AccessPolicy.IsAppDocument(args.Uri);};
            Browser.CoreWebView2.FrameNavigationStarting += (_,args)=>{args.Cancel=true;};
            Browser.CoreWebView2.PermissionRequested += (_,args)=>{args.State=CoreWebView2PermissionState.Deny;};
            Browser.CoreWebView2.WebMessageReceived += HandleMessage;
            Directory.CreateDirectory(JobStore.AudioDirectory);
            Browser.CoreWebView2.SetVirtualHostNameToFolderMapping("audio.skyinsight.example", JobStore.AudioDirectory, CoreWebView2HostResourceAccessKind.Allow);
            jobs.Recover();
            await System.Threading.Tasks.Task.Run(()=>retention.CleanFiles());
            jobs.Changed += () => Dispatcher.InvokeAsync(() => Browser.CoreWebView2.PostWebMessageAsJson("{\"event\":\"jobs.changed\"}"));
            Browser.CoreWebView2.NewWindowRequested += (_, args) => { args.Handled = true; };
            Browser.Source = new Uri("https://skyinsight.example/index.html");
        }
        catch (Exception error)
        {
            MessageBox.Show("Не удалось открыть интерфейс. Нужен Microsoft Edge WebView2 Runtime.\n" + error.Message,
                "Sky Insight", MessageBoxButton.OK, MessageBoxImage.Error);
            exitRequested=true;Close();
        }
    }
    private readonly CredentialStore credentials = new(Path.Combine(JobStore.DataDirectory,"credentials.dat"));
    private readonly Connections connections = new(Path.Combine(JobStore.DataDirectory,"connections.dat"));
    private readonly JobStore jobs = new();
    private List<JobStore.ExportItem>? exportItems;
    private string? exportSession;
    private readonly RetentionStore retention=new();
    private RetentionPreview? retentionPreview;
    private string retentionToken="";
    private bool maintenance;
    private System.Threading.Tasks.Task<int>? maintenanceTask;
    private readonly RegulationStore regulations = new();
    private readonly DirectoryStore directory = new();
    private static readonly HttpClient api = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(20) };
    private async void HandleMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!AccessPolicy.IsAppDocument(e.Source)) return;
        string? id = null;
        try
        {
            using var message = JsonDocument.Parse(e.WebMessageAsJson);
            var root = message.RootElement;
            id = root.GetProperty("id").GetString();
            var action = root.GetProperty("action").GetString();
            if(action=="app.testExit"&&App.TestProfile){if(maintenanceTask!=null)await maintenanceTask;await jobs.ShutdownAsync();exitRequested=true;Reply(id,new{ok=true});Close();return;}
            if(action=="app.theme"){ApplyTitleTheme(root.GetProperty("theme").GetString()!="light");Reply(id,new{ok=true});return;}
            AccessPolicy.Demand(action??"");
            if(action=="access.current"){Reply(id,AccessPolicy.Current());return;}
            if(maintenance)throw new InvalidOperationException("Выполняется очистка данных. Дождитесь завершения.");
            if(action=="retention.read"){Reply(id,retention.Read());return;}
            if(action=="retention.save"){
                int? days=root.GetProperty("days").ValueKind==JsonValueKind.Null?null:root.GetProperty("days").GetInt32();
                int? backupDays=root.TryGetProperty("backupDays",out var backupValue)&&backupValue.ValueKind!=JsonValueKind.Null?backupValue.GetInt32():null;int? auditDays=root.TryGetProperty("auditDays",out var auditValue)&&auditValue.ValueKind!=JsonValueKind.Null?auditValue.GetInt32():null;
                retentionPreview=null;var policy=retention.Save(days,root.GetProperty("reason").GetString()??"",backupDays,auditDays);Reply(id,new{message="Политика сохранена. Удаление выполняется отдельно после просмотра.",policy});return;
            }
            if(action=="retention.preview"){
                retentionPreview=await System.Threading.Tasks.Task.Run(()=>retention.Preview(DateTimeOffset.Now));retentionToken=Guid.NewGuid().ToString();Reply(id,new{preview=retentionPreview,token=retentionToken});return;
            }
            if(action=="retention.delete"){
                if(jobs.IsBusy||exportCancellation!=null)throw new InvalidOperationException("Завершите обработку и экспорт перед очисткой.");
                if(retentionPreview==null||retentionToken!=root.GetProperty("token").GetString())throw new InvalidOperationException("Повторите предварительный просмотр.");
                var plan=retentionPreview;
                if(MessageBox.Show($"Удалить звонков: {plan.calls.Count} (включая расшифровки, результаты, историю и аудио), резервных копий: {plan.storage?.backups.Count??0}, строк журналов: {plan.storage?.audit.Count??0}? Внешние выгрузки вне папки данных приложения не удаляются.","Очистка по сроку хранения",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes){Reply(id,new{cancelled=true});return;}
                maintenance=true;
                try{maintenanceTask=System.Threading.Tasks.Task.Run(()=>retention.Delete(plan));var count=await maintenanceTask;var pending=retention.CleanFiles();retentionPreview=null;Reply(id,new{message=$"Удалено звонков: {count}, строк журналов: {plan.storage?.audit.Count??0}. Копий направлено на удаление: {plan.storage?.backups.Count??0}. Файлов ожидают очистки: {pending}."});}
                finally{maintenance=false;maintenanceTask=null;}
                return;
            }

            if(action=="directory.importLegacy"){var count=directory.ImportLegacy(root.GetProperty("centers"));Reply(id,new{message="Перенесено колл-центров: "+count});return;}
            if(action=="directory.list"){Reply(id,directory.List());return;}
            if(action=="directory.center"){
                var saved=directory.SaveCenter(root.GetProperty("centerId").GetString()??"",root.GetProperty("name").GetString()??"",root.GetProperty("address").GetString()??"");
                Reply(id,new{message="Колл-центр сохранён.",centerId=saved});return;
            }
            if(action=="directory.operator"){
                var saved=directory.SaveOperator(root.GetProperty("operatorId").GetString()??"",root.GetProperty("centerId").GetString()??"",root.GetProperty("name").GetString()??"",root.TryGetProperty("accountingId",out var operatorAccountingId)?operatorAccountingId.GetString():null);
                Reply(id,new{message="Оператор сохранён.",operatorId=saved});return;
            }
            if(action=="directory.deleteCenter"){directory.DeleteCenter(root.GetProperty("centerId").GetString()??"",root.GetProperty("confirmation").GetString()??"");Reply(id,new{message="Колл-центр и его операторы удалены из справочника. История звонков сохранена."});return;}
            if(action=="directory.archive"){directory.Archive(root.GetProperty("entityId").GetString()!,root.GetProperty("center").GetBoolean(),!root.TryGetProperty("archived",out var archived)||archived.GetBoolean());Reply(id,new{message="Состояние справочника обновлено; история звонков сохранена."});return;}
            if (action == "books.read")
            {
                var file = e.AdditionalObjects?.OfType<CoreWebView2File>().SingleOrDefault()
                    ?? throw new InvalidOperationException("Выберите один файл.");
                var path = file.Path;
                Reply(id, await Task.Run(() => BookFile.Read(path)));
                return;
            }
            if (action == "books.list") { Reply(id, new ReferenceStore().Books()); return; }
            if (action == "books.version")
            {
                var bookId = root.GetProperty("bookId").GetString()!;
                var version = root.GetProperty("version").GetInt32();
                Reply(id, await Task.Run(() => new ReferenceStore().Version(bookId, version)));
                return;
            }
            if (action == "books.publish")
            {
                var input = root.GetProperty("book").Deserialize<BookVersion>()!;
                var published = await Task.Run(() => new ReferenceStore().Publish(input));
                Reply(id, new { published.id, published.version });
                return;
            }
            if (action == "books.link")
            {
                new ReferenceStore().Link(root.GetProperty("regulationId").GetString()!,
                    root.GetProperty("ids").Deserialize<string[]>()!);
                Reply(id, new { message = "Справочники подключены" });
                return;
            }
            if(action=="references.list"){Reply(id,new ReferenceStore().List());return;}
            if(action=="references.add"){var fact=new ReferenceStore().Add(root.GetProperty("key").GetString()??"",root.GetProperty("value").GetString()??"",root.GetProperty("unit").GetString()??"",root.GetProperty("source").GetString()??"",root.TryGetProperty("effectiveFrom",out var factFrom)?factFrom.GetString()??"":DateTime.Today.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture),root.TryGetProperty("effectiveUntil",out var factUntil)?factUntil.GetString()??"":"");Reply(id,new{message="Новая версия справочного значения сохранена.",fact});return;}
            if(action=="references.delete"){new ReferenceStore().Delete(root.GetProperty("factId").GetString()!);Reply(id,new{message="Значение удалено из справочника."});return;}
            if(action=="references.archive"){new ReferenceStore().Archive(root.GetProperty("factId").GetString()!);Reply(id,new{message="Версия архивирована; снимки в истории сохранены."});return;}
            if(action=="regulations.list"){Reply(id,regulations.List());return;}
            if(action=="regulations.archive"){regulations.Archive(root.GetProperty("regulationId").GetString()!);Reply(id,new{message="Регламент архивирован. Старые результаты сохранены."});return;}
            if(action=="regulations.import"){
                var files=e.AdditionalObjects?.OfType<CoreWebView2File>().Select(f=>f.Path).ToArray();
                if(files==null||files.Length==0){var picker=new Microsoft.Win32.OpenFileDialog{Filter="Регламенты|*.txt;*.docx;*.pdf",Multiselect=true};if(picker.ShowDialog()!=true){Reply(id,new{cancelled=true});return;}files=picker.FileNames;}
                var name=root.GetProperty("name").GetString()??"";var encoding=root.GetProperty("encoding").GetString()??"utf-8";
                var from=root.TryGetProperty("effectiveFrom",out var start)?start.GetString()??"":"";var until=root.TryGetProperty("effectiveUntil",out var end)?end.GetString()??"":"";
                var imported=new List<Regulation>();foreach(var file in files){var title=files.Length>1?"":name;imported.Add(await Task.Run(()=>regulations.Import(file,title,encoding,from,until)));}
                Reply(id,new{message="Импортировано регламентов: "+imported.Count,regulations=imported});return;
            }
            if(action=="jobs.coverage"){jobs.ConfirmCoverage(root.GetProperty("jobId").GetString()!,root.GetProperty("complete").GetBoolean(),root.GetProperty("transcriptComplete").GetBoolean(),root.GetProperty("reason").GetString()!);Reply(id,new{message="Проверка сохранена. Запустите повторный анализ."});return;}
            if(action=="jobs.duration"){jobs.SetDuration(root.GetProperty("jobId").GetString()!,root.GetProperty("duration").GetDouble());Reply(id,new{ok=true});return;}
            if(action=="jobs.cancel"){jobs.Cancel(root.GetProperty("jobId").GetString()!);Reply(id,new{message="Остановка запрошена. Удалённая операция может продолжиться."});return;}
            if(action=="jobs.versions"){Reply(id,jobs.Versions(root.GetProperty("jobId").GetString()!));return;}
            if(action=="jobs.correct"){
                if(!root.TryGetProperty("conflict",out var conflictValue)||conflictValue.ValueKind is not JsonValueKind.True and not JsonValueKind.False)throw new InvalidOperationException("Неизвестный признак конфликта.");
                jobs.Correct(root.GetProperty("jobId").GetString()!,root.GetProperty("outcome").GetString()!,root.GetProperty("reason").GetString()!,conflictValue.GetBoolean());
                Reply(id,new{message="Правка записана отдельно от оценки модели."});return;
            }
            if(action=="jobs.opened"){jobs.RecordOpen(root.GetProperty("jobId").GetString());Reply(id,new{ok=true});return;}
            if(action=="jobs.delete"){if(!root.TryGetProperty("confirmedTwice",out var twice)||twice.ValueKind!=JsonValueKind.True)throw new InvalidOperationException("Требуется двойное подтверждение удаления.");new RetentionStore().DeleteCall(root.GetProperty("jobId").GetString()!);Reply(id,new{message="Проверка удалена."});return;}
            if(action=="jobs.activity"){Reply(id,jobs.Activity());return;}
            if(action=="jobs.correctCheck"){jobs.CorrectCheck(root.GetProperty("jobId").GetString()!,root.GetProperty("checkId").GetString()!,root.GetProperty("completeness").GetString()!,root.GetProperty("correctness").GetString()!,root.GetProperty("reason").GetString()!);Reply(id,new{message="Ручная оценка требования сохранена."});return;}
            if(action=="jobs.markTranscript"){jobs.MarkTranscript(root.GetProperty("jobId").GetString()!,JsonSerializer.Deserialize<Dictionary<int,string>>(root.GetProperty("roles").GetRawText())!,root.GetProperty("reason").GetString()!);Reply(id,new{message="Новая версия разметки сохранена. Запустите повторный анализ."});return;}
            if(action=="jobs.reanalyze"){jobs.Reanalyze(root.GetProperty("jobId").GetString()!,root.GetProperty("dialogId").GetString()!,connections,root.TryGetProperty("regulationId",out var ruleId)?ruleId.GetString()??"":"");Reply(id,new{message="Новый анализ поставлен в очередь. Расшифровка будет использована повторно."});return;}
            if(action=="jobs.list"){ Reply(id,jobs.List());return;}
            if(action=="jobs.page"){var raw=root.GetRawText();Reply(id,await System.Threading.Tasks.Task.Run(()=>{using var copy=JsonDocument.Parse(raw);return jobs.Page(copy.RootElement);}));return;}
            if(action=="jobs.get"){var jobId=root.GetProperty("jobId").GetString();Reply(id,await System.Threading.Tasks.Task.Run(()=>jobs.Get(jobId)));return;}
            if(action=="jobs.submit"){
                var supplied=e.AdditionalObjects?.OfType<CoreWebView2File>().Select(file=>file.Path).ToArray();

                Reply(id,await jobs.SubmitAsync(root,connections,message=>Dispatcher.Invoke(()=>Browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new Dictionary<string,string>{{"event","jobs.import"},{"id",id??""},{"message",message}}))),prompt=>Dispatcher.Invoke(()=>System.Windows.MessageBox.Show(prompt,"Sky Insight",MessageBoxButton.YesNo,MessageBoxImage.Warning)==MessageBoxResult.Yes),supplied is {Length:>0}?supplied:null));
                return;
            }
            if(action=="jobs.retry"){jobs.Retry(root.GetProperty("jobId").GetString()!,connections);Reply(id,new{message="Повтор поставлен в очередь."});return;}
            if (action == "jobs.exportPage" || action == "jobs.exportClose")
            {
                var session = root.GetProperty("session").GetString()!;
                if (action == "jobs.exportClose")
                {
                    if (session == exportSession) { exportItems = null; exportSession = null; }
                    Reply(id, new { });
                    return;
                }
                if (root.GetProperty("start").GetBoolean())
                {
                    exportSession = session;
                    exportItems = null;
                    var history = root.GetProperty("versions").Deserialize<Dictionary<string,string>>();
                    var candidates = await Task.Run(() => jobs.ExportItems(history));
                    if (session == exportSession) exportItems = candidates;
                }
                if (exportSession != session || exportItems == null)
                    throw new InvalidOperationException("Откройте экспорт заново.");
                Reply(id, JobStore.ExportPage(exportItems, root));
                return;
            }
            if (action == "jobs.openWorkbook" || action == "jobs.showWorkbook")
            {
                var file = jobs.LastWorkbook;
                if (!File.Exists(file) || !Path.GetExtension(file).Equals(".xlsx", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Файл отчёта недоступен.");
                var launch = new System.Diagnostics.ProcessStartInfo { UseShellExecute = true };
                if (action == "jobs.openWorkbook") launch.FileName = file;
                else
                {
                    launch.FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                    launch.Arguments = "/select,\"" + file + "\"";
                }
                System.Diagnostics.Process.Start(launch);
                Reply(id, new { });
                return;
            }
            if(action=="jobs.exportCancel"){exportCancellation?.Cancel();Reply(id,new{message="Отмена экспорта запрошена."});return;}
            if(action=="jobs.xlsx"){
                if(exportCancellation!=null)throw new InvalidOperationException("Дождитесь текущего экспорта.");
                using var cancellation=new CancellationTokenSource();exportCancellation=cancellation;
                try{
                    var ids=root.TryGetProperty("jobIds",out var values)?JsonSerializer.Deserialize<string[]>(values.GetRawText()):null;
                    var versions=root.TryGetProperty("versions",out var choices)?JsonSerializer.Deserialize<Dictionary<string,string>>(choices.GetRawText()):null;
                    if (root.TryGetProperty("session", out var sessionId))
                    {
                        if (exportItems == null || sessionId.GetString() != exportSession || ids == null)
                            throw new InvalidOperationException("Обновите список записей.");
                        var selected = ids.ToHashSet();
                        var rows = exportItems.Where(r => selected.Contains(r.id)).ToList();
                        if (rows.Count != selected.Count) throw new InvalidOperationException("Выбор устарел.");
                        versions = rows.Where(r => r.version != "").ToDictionary(r => r.id, r => r.version);
                    }
                    var sections = root.TryGetProperty("sections", out var parts) ? parts.Deserialize<HashSet<string>>() : null;
                    exportTask = jobs.ExportXlsx(ids, versions, cancellation.Token, sections);
                    Reply(id, await exportTask);
                }finally{exportCancellation=null;exportTask=null;}
                return;
            }
            if(action=="jobs.pdf"){
                var jobId=root.TryGetProperty("jobId",out var jobNode)&&jobNode.ValueKind==JsonValueKind.String?jobNode.GetString():null;
                var printed=string.IsNullOrWhiteSpace(jobId)?null:jobs.List().Find(j=>j.id==jobId);
                if(printed==null)throw new InvalidOperationException("Запись не найдена.");
                if(printed.trial)throw new InvalidOperationException("Пробная проверка не выгружается в PDF.");
                var picker=new Microsoft.Win32.SaveFileDialog{Filter="PDF|*.pdf",FileName="SkyInsight-call.pdf"};
                if(picker.ShowDialog()!=true){Reply(id,new{cancelled=true});return;}
                var success=await Browser.CoreWebView2.PrintToPdfAsync(picker.FileName);
                if(success)jobs.RecordActivity("PDF",jobId,null);
                Reply(id,new{message=success?"PDF сохранён.":"Не удалось создать PDF."});return;
            }
            if(action=="jobs.export"){Reply(id,jobs.Export());return;}
            if(action=="jobs.restore"){if(exportCancellation!=null)throw new InvalidOperationException("Дождитесь завершения экспорта перед восстановлением.");Reply(id,jobs.Restore());return;}
            if(action=="jobs.backups"){Reply(id,jobs.Backups());return;}
            if(action=="jobs.backup"){Reply(id,jobs.Backup());return;}
            if(action=="connections.delete" && jobs.List().Any(j=>j.audio.id==root.GetProperty("connectionId").GetString()||j.dialog.id==root.GetProperty("connectionId").GetString()))throw new InvalidOperationException("Подключение используется в истории. Отключите его вместо удаления.");
            if (action?.StartsWith("connections.") == true) { Reply(id, await connections.Handle(action, root)); return; }
            var items = credentials.Read();
            if (action == "status") { Reply(id, new { services = items.Select(pair => new { service = pair.Key, folder = pair.Value.Folder, configured = true }) }); return; }
            var service = root.GetProperty("service").GetString()!;
            if (service != "speechkit" && service != "studio") throw new InvalidOperationException("Неизвестный сервис.");
            if (action == "delete") { items.Remove(service); credentials.Write(items); Reply(id, new { message = "Ключ удалён с этого компьютера." }); return; }
            if (action == "save" || action == "import")
            {
                var folder = root.GetProperty("folder").GetString()?.Trim() ?? "";
                string key;
                if (action == "import")
                {
                    var picker = new Microsoft.Win32.OpenFileDialog { Filter = "Ключ API|*.txt;*.json", CheckFileExists = true };
                    if (picker.ShowDialog() != true) { Reply(id, new { cancelled = true }); return; }
                    if (new FileInfo(picker.FileName).Length > 65536) throw new InvalidOperationException("Файл ключа должен быть меньше 64 КБ.");
                    key = File.ReadAllText(picker.FileName).Trim();
                    if (Path.GetExtension(picker.FileName).Equals(".json", StringComparison.OrdinalIgnoreCase))
                    {
                        using var data = JsonDocument.Parse(key);
                        if (data.RootElement.TryGetProperty("private_key", out _)) throw new InvalidOperationException("Это авторизованный ключ. Нужен API-ключ, а не private_key.");
                        key = data.RootElement.GetProperty("api_key").GetString() ?? "";
                        if (data.RootElement.TryGetProperty("folder_id", out var importedFolder)) folder = importedFolder.GetString()?.Trim() ?? folder;
                    }
                }
                else key = root.GetProperty("key").GetString()?.Trim() ?? "";
                if (key.Length < 10 || key.Length > 4096 || key.Any(char.IsWhiteSpace)) throw new InvalidOperationException("Укажите секретную часть API-ключа без пробелов.");
                if (string.IsNullOrWhiteSpace(folder)) throw new InvalidOperationException("Укажите ID каталога Yandex Cloud.");
                items[service] = new Credential(key, folder);
                credentials.Write(items);
                Reply(id, new { message = "Ключ сохранён и защищён Windows.", folder });
                return;
            }
            if (action == "check")
            {
                if (!items.TryGetValue(service, out var credential)) throw new InvalidOperationException("Сначала добавьте API-ключ.");
                if (service == "speechkit") { Reply(id, new { message = "Ключ сохранён. Доступ к распознаванию проверяется при реальном запросе SpeechKit; аудио сейчас не отправлялось.", verified = false }); return; }
                using var request = new HttpRequestMessage(HttpMethod.Get, "https://ai.api.cloud.yandex.net/v1/models");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential.Key);
                request.Headers.Add("OpenAI-Project", credential.Folder);
                using var response = await api.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                    throw new InvalidOperationException((int)response.StatusCode switch { 401 => "Ключ отклонён. Проверьте секретную часть и срок действия.", 403 => "Недостаточно прав для просмотра моделей каталога.", 429 => "Лимит запросов. Повторите позже.", _ => "Сервис вернул ошибку " + (int)response.StatusCode + "." });
                using var models = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                var names = models.RootElement.GetProperty("data").EnumerateArray().Select(m => m.GetProperty("id").GetString()).ToArray();
                Reply(id, new { message = "Доступ к каталогу моделей подтверждён. Моделей: " + names.Length, verified = true, models = names });
                return;
            }
            throw new InvalidOperationException("Неизвестная операция.");
        }
        catch (Exception error)
        {
            var safe = error is OperationCanceledException ? "Операция отменена. Итоговый файл не опубликован." : error is InvalidOperationException ? error.Message : error is HttpRequestException ? "Не удалось соединиться с сервисом. Проверьте адрес, сертификат и интернет." : error is System.Threading.Tasks.TaskCanceledException ? "Время ожидания истекло." : "Не удалось выполнить операцию. Проверьте формат файла или доступ к защищённому хранилищу.";
            Browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { id, error = safe }));
        }
    }
    private void Reply(string? id, object result) => Browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { id, result }));

}
