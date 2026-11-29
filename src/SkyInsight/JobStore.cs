using System.IO.Compression;
using System.Xml.Linq;
using System.Text;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;

namespace SkyInsight;
public record Job(string id,string title,string person,string created,string file,string state,string transcript,string analysis,string error,Connection audio,Connection dialog,string regulation,string basis,string remoteId="",string review="",double duration=0,string regulationId="",string regulationName="",int regulationVersion=0,string regulationHash="",string operatorId="",string centerId="",string centerName="",string centerAddress="",string callDate="",string originalTranscript="",int transcriptVersion=1,string transcriptReview="",string segments="[]",string transfer="local",string phase="full");
public sealed record ActivityRow(long id,string created,string actor,string action,string? jobId);
public sealed class JobStore
{
    public static string DataDirectory=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkyInsight");
    public static string AudioDirectory=Path.Combine(DataDirectory,"Audio");
    private readonly SemaphoreSlim worker=new(1,1);
    private readonly object cancellationGate=new();
    private CancellationTokenSource? activeCancellation;
    private string? activeJobId;
    private bool stopping;
    public bool IsBusy=>worker.CurrentCount==0;
    public void Cancel(string id){
        lock(cancellationGate){
            var job=List().Find(j=>j.id==id)??throw new InvalidOperationException("Задача не найдена.");
            if(job.state!="queued"&&job.state!="transcribing"&&job.state!="analyzing")throw new InvalidOperationException("Задача уже завершена.");
            if(activeJobId==id)activeCancellation?.Cancel();
            else Save(job with{state="cancelled",error="Отменено пользователем до отправки."});
        }
    }
    public async Task ShutdownAsync(){
        stopping=true;lock(cancellationGate)activeCancellation?.Cancel();
        await worker.WaitAsync();worker.Release();
    }
    public event Action? Changed;
    private SqliteConnection Open(){
        Directory.CreateDirectory(AudioDirectory);
        var db=new SqliteConnection("Data Source="+Path.Combine(DataDirectory,"skyinsight.db"));db.Open();
        using var command=db.CreateCommand();command.CommandText="PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON; CREATE TABLE IF NOT EXISTS jobs(id TEXT PRIMARY KEY, payload TEXT NOT NULL); CREATE TABLE IF NOT EXISTS versions(id INTEGER PRIMARY KEY,jobId TEXT NOT NULL,payload TEXT NOT NULL,created TEXT NOT NULL)";command.ExecuteNonQuery();
        return db;
    }
    public List<Job> List(){
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT payload FROM jobs ORDER BY rowid DESC";
        using var reader=cmd.ExecuteReader();var result=new List<Job>();while(reader.Read())result.Add(JsonSerializer.Deserialize<Job>(reader.GetString(0))!);return result;
    }
    internal void Save(Job job){
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO jobs(id,payload) VALUES($id,$payload) ON CONFLICT(id) DO UPDATE SET payload=$payload";
        cmd.Parameters.AddWithValue("$id",job.id);cmd.Parameters.AddWithValue("$payload",JsonSerializer.Serialize(job));cmd.ExecuteNonQuery();
        if(job.state=="ready"){
            using var version=db.CreateCommand();version.CommandText="INSERT INTO versions(jobId,payload,created) VALUES($id,$payload,$created)";
            version.Parameters.AddWithValue("$id",job.id);version.Parameters.AddWithValue("$payload",JsonSerializer.Serialize(job));version.Parameters.AddWithValue("$created",DateTimeOffset.Now.ToString("O"));version.ExecuteNonQuery();
        }
        Changed?.Invoke();
    }
    public void Recover(){
        foreach(var j in List().Where(j=>j.state=="queued"||j.state=="transcribing"||j.state=="analyzing")){
            if(j.transfer=="sent")Save(j with{state="error",error="Тело запроса могло уйти, идентификатор шага не записан. Нужно решение: повтор может создать вторую платную операцию. Новый запрос не отправлен."});
            else Save(j with{state="interrupted",error=string.IsNullOrEmpty(j.remoteId)?"Обработка прервана. Повторите вручную: повторный запрос может тарифицироваться.":"Обработка прервана. Идентификатор сохранён; повтор не создаёт новую платную операцию, пока этот идентификатор жив. Удалённая задача не отменена."});
        }
    }
    internal (Connection audio,Connection dialog,string basis,Operator member,Center center,Regulation document) PrepareImport(JsonElement input,Connections connections){
        var pool=connections.Read();
        var audio=pool.Find(c=>c.id==input.GetProperty("audio").GetString());
        var dialog=pool.Find(c=>c.id==input.GetProperty("dialog").GetString());
        if(audio==null||dialog==null||audio.kind!="audio"||dialog.kind!="dialog")throw new InvalidOperationException("Выберите подключения распознавания и анализа.");
        if(!audio.enabled||!dialog.enabled||!audio.verified||!dialog.verified||!audio.approved||!dialog.approved)throw new InvalidOperationException("Оба подключения должны быть включены, проверены и разрешены для этих данных.");
        var basis=input.GetProperty("basis").GetString()?.Trim()??"";
        var operatorId=input.GetProperty("operatorId").GetString();
        var directory=new DirectoryStore();
        var member=directory.Operators().Find(o=>o.id==operatorId&&!o.archived)??throw new InvalidOperationException("Выберите действующего оператора.");
        var center=directory.Centers().Find(c=>c.id==member.centerId&&!c.archived)??throw new InvalidOperationException("Колл-центр архивирован.");
        var person=member.name;
        var regulationId=input.GetProperty("regulationId").GetString();
        var document=new RegulationStore().List().Find(r=>r.id==regulationId&&!r.archived)??throw new InvalidOperationException("Выберите доступную версию регламента.");
        var regulation=document.text;
        if(basis.Length==0||person.Length==0||regulation.Length==0)throw new InvalidOperationException("Укажите оператора, основание обработки и текст регламента.");
        return (audio,dialog,basis,member,center,document);
    }
    public string RememberCheck(Connection connection,string title,string transcript,string analysis,string? sourceFile){
        var id=Guid.NewGuid().ToString();
        var stored="";
        if(!string.IsNullOrEmpty(sourceFile)){
            var info=new FileInfo(sourceFile);
            if(info.Length>24*1024*1024)throw new InvalidOperationException("Файлы должны быть до 24 МБ.");
            var root=Path.GetPathRoot(Path.GetFullPath(AudioDirectory));
            if(!string.IsNullOrEmpty(root)&&new DriveInfo(root).AvailableFreeSpace<info.Length+16*1024*1024)throw new InvalidOperationException("Недостаточно свободного места для копии записи в Audio/.");
            Directory.CreateDirectory(AudioDirectory);
            stored=id+info.Extension;
            File.Copy(sourceFile,Path.Combine(AudioDirectory,stored));
        }
        var blank=new Connection("trial","—","local",connection.kind=="audio"?"dialog":"audio","https://127.0.0.1/v1","—","","",false,false);
        var safe=connection with{secret=""};
        var job=new Job(id,title,"Пробная проверка",DateTimeOffset.Now.ToString("O"),stored,"ready",transcript,analysis,"",connection.kind=="audio"?safe:blank,connection.kind=="dialog"?safe:blank,connection.kind=="dialog"?"Оператор должен представиться.":"","Пробная проверка подключения. Это не звонок из очереди.",regulationName:connection.kind=="dialog"?"Синтетический тест":"",segments:connection.kind=="audio"?Connections.CurrentSegments:"[]");
        Save(job);
        return id;
    }
    public object Submit(JsonElement input,Connections connections){
        var (audio,dialog,basis,member,center,document)=PrepareImport(input,connections);
        var person=member.name;var regulation=document.text;
        var callDate=input.TryGetProperty("callDate",out var dateValue)?dateValue.GetString()??"":"";
        if(callDate.Length>0){if(!DateTimeOffset.TryParse(callDate,out var parsedDate))throw new InvalidOperationException("Некорректная дата звонка.");callDate=parsedDate.ToString("O");}
        var picker=new Microsoft.Win32.OpenFileDialog{Filter="Аудиозаписи|*.mp3;*.wav;*.m4a;*.ogg;*.flac",Multiselect=true};
        if(picker.ShowDialog()!=true)return new{cancelled=true};
        var root=Path.GetPathRoot(Path.GetFullPath(AudioDirectory));
        foreach(var file in picker.FileNames){
            var length=new FileInfo(file).Length;
            if(length>24*1024*1024)throw new InvalidOperationException("Файлы должны быть до 24 МБ.");
            if(!string.IsNullOrEmpty(root)&&new DriveInfo(root).AvailableFreeSpace<length+16*1024*1024)throw new InvalidOperationException("Недостаточно свободного места для копии записи в Audio/.");
        }
        var lastId="";
        foreach(var file in picker.FileNames){
            var id=Guid.NewGuid().ToString();var target=Path.Combine(AudioDirectory,id+Path.GetExtension(file));
            File.Copy(file,target);
            var job=new Job(id,Path.GetFileName(file),person,DateTimeOffset.Now.ToString("O"),Path.GetFileName(target),"queued","","","",audio with {secret=""},dialog with {secret=""},regulation,basis,regulationId:document.id,regulationName:document.name,regulationVersion:document.version,regulationHash:document.hash,operatorId:member.id,centerId:center.id,centerName:center.name,centerAddress:center.address,callDate:callDate,phase:"transcript");
            Save(job);lastId=id;
        }
        _=Run(connections);return new{message="Запись сохранена. Расшифровка появится в этом окне.",jobId=lastId};
    }
    public void Retry(string id,Connections connections){
        var j=List().Find(j=>j.id==id)??throw new InvalidOperationException("Запись не найдена.");
        if(j.state=="queued"||j.state=="transcribing"||j.state=="analyzing")throw new InvalidOperationException("Запись уже обрабатывается.");
        Save(j with {state="queued",error=""});_=Run(connections);
    }
    internal async Task Run(Connections connections){
        await worker.WaitAsync();
        try{
            Job? job;
            while(!stopping&&(job=List().LastOrDefault(j=>j.state=="queued"))!=null){
                using var cancellation=new CancellationTokenSource();
                lock(cancellationGate){if(List().Find(j=>j.id==job.id)?.state!="queued")continue;activeJobId=job.id;activeCancellation=cancellation;}
                try{
                    if(job.transfer=="sent")throw new InvalidOperationException("Тело запроса могло уйти, идентификатор шага не записан. Нужно решение: повтор может создать вторую платную операцию. Новый запрос не отправлен.");
                    var pool=connections.Read();var a=pool.Find(c=>c.id==job.audio.id);var d=pool.Find(c=>c.id==job.dialog.id);
                    if(a==null||d==null||!a.enabled||!d.enabled)throw new InvalidOperationException("Подключение отключено или удалено.");
                    if(job.transcript.Length==0){
                        job=job with {state="transcribing"};Save(job);
                        var source=Path.Combine(AudioDirectory,job.file);
                        var media=await AudioConvert.EnsureContainer(job.audio with {secret=a.secret},source,cancellation.Token);
                        var transcript=await Connections.Transcribe(job.audio with {secret=a.secret},media,remote=>{job=job with{remoteId=remote,transfer="waiting"};Save(job);},job.remoteId,cancellation.Token,stage=>{job=job with{transfer=stage};Save(job);});
                        if(string.IsNullOrWhiteSpace(transcript))throw new InvalidOperationException("Речь не распознана.");
                        job=job with {transcript=transcript,segments=Connections.CurrentSegments,transfer="downloaded"};Save(job);
                    }
                    if(job.phase=="transcript"){job=job with{state="needs-analysis",error=""};Save(job);continue;}
                    job=job with {state="analyzing"};Save(job);
                    var analysis=await Connections.Analyze(job.dialog with {secret=d.secret},job.transcript,job.regulation,cancellation.Token,job.segments);
                    if(Connections.MarkedTranscript.Length>0)job=job with{originalTranscript=job.originalTranscript.Length>0?job.originalTranscript:job.transcript,transcript=Connections.MarkedTranscript,segments=Connections.MarkedSegments.Length>0?Connections.MarkedSegments:job.segments};
                    job=job with {state="ready",analysis=analysis,error=""};Save(job);
                }catch(OperationCanceledException) when(cancellation.IsCancellationRequested){
                    Save(job with{state=stopping?"interrupted":"cancelled",error="Локальное ожидание остановлено. Удалённая задача не отменена и могла продолжиться; ID сохранён, если был получен. Повтор платного запроса — только вручную."});
                }catch(Exception e){Save(job with {state="error",error=e is InvalidOperationException?e.Message:"Ошибка соединения или формата ответа. Данные сохранены; повтор доступен вручную."});}
                finally{lock(cancellationGate){activeJobId=null;activeCancellation=null;}}
            }
        }finally{worker.Release();}
    }


    public void SetDuration(string id,double duration){
        if(!double.IsFinite(duration)||duration<=0||duration>86400)throw new InvalidOperationException("Некорректная длительность.");
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="UPDATE jobs SET payload=json_set(payload,'$.duration',$duration) WHERE id=$id";
        cmd.Parameters.AddWithValue("$duration",duration);cmd.Parameters.AddWithValue("$id",id);cmd.ExecuteNonQuery();Changed?.Invoke();
    }
    public object Versions(string id){
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT id,payload,created FROM versions WHERE jobId=$id ORDER BY id DESC";cmd.Parameters.AddWithValue("$id",id);
        using var reader=cmd.ExecuteReader();var result=new List<object>();while(reader.Read())result.Add(new{versionId=reader.GetInt64(0).ToString(),job=JsonSerializer.Deserialize<Job>(reader.GetString(1)),created=reader.GetString(2)});return result;
    }
    public void Correct(string id,string outcome,string reason)=>Correct(id,outcome,reason,null);
    public void Correct(string id,string outcome,string reason,bool? conflict){
        var job=List().Find(j=>j.id==id)??throw new InvalidOperationException("Запись не найдена.");
        if(job.state!="ready")throw new InvalidOperationException("Дождитесь завершения анализа.");
        if(string.IsNullOrWhiteSpace(reason))throw new InvalidOperationException("Укажите основание ручной правки.");
        if(!new[]{"Клиент согласился","Клиент ушёл","Требует проверки","Недостаточно данных"}.Contains(outcome))throw new InvalidOperationException("Неизвестный исход.");
        if(conflict==true&&outcome!="Клиент ушёл")throw new InvalidOperationException("Признак конфликта сохраняется только вместе с исходом «Клиент ушёл».");
        var review=System.Text.Json.Nodes.JsonNode.Parse(job.review.Length>0?job.review:"{}")!.AsObject();
        review["outcome"]=outcome;review["reason"]=reason.Trim();review["reviewer"]=Environment.UserName;review["created"]=DateTimeOffset.Now.ToString("O");
        if(conflict.HasValue)review["conflict"]=conflict.Value;
        Save(job with{review=review.ToJsonString()});
    }

    public void CorrectCheck(string id,string checkId,string completeness,string correctness,string reason){
        var job=List().Find(j=>j.id==id)??throw new InvalidOperationException("Запись не найдена.");
        if(job.state!="ready")throw new InvalidOperationException("Дождитесь завершения анализа.");
        if(string.IsNullOrWhiteSpace(reason)||reason.Length>10000)throw new InvalidOperationException("Укажите основание правки (до 10 000 символов).");
        if(!new[]{"выполнено полностью","выполнено частично","не выполнено","не применимо","недостаточно данных","требует проверки"}.Contains(completeness)||!new[]{"соответствует справочнику","обнаружено несоответствие","несоответствие исправлено","не проверено","не применимо"}.Contains(correctness))throw new InvalidOperationException("Неизвестная оценка требования.");
        using var analysis=JsonDocument.Parse(job.analysis);
        if(!analysis.RootElement.GetProperty("checks").EnumerateArray().Any(c=>c.TryGetProperty("id",out var key)&&key.GetString()==checkId))throw new InvalidOperationException("Пункт проверки не найден в этой версии анализа.");
        var review=System.Text.Json.Nodes.JsonNode.Parse(job.review.Length>0?job.review:"{}")!.AsObject();
        var checks=review["checks"] as System.Text.Json.Nodes.JsonObject;
        if(checks==null){checks=new();review["checks"]=checks;}
        checks[checkId]=JsonSerializer.SerializeToNode(new{completeness,correctness,reason=reason.Trim(),reviewer=Environment.UserName,created=DateTimeOffset.Now.ToString("O")});
        Save(job with{review=review.ToJsonString()});
    }

    public void MarkTranscript(string id,Dictionary<int,string> roles,string reason){
        var job=List().Find(j=>j.id==id)??throw new InvalidOperationException("Запись не найдена.");
        if(job.transcript.Length==0||job.state=="queued"||job.state=="transcribing"||job.state=="analyzing")throw new InvalidOperationException("Сначала завершите текущую обработку.");
        if(string.IsNullOrWhiteSpace(reason))throw new InvalidOperationException("Укажите основание разметки участников.");
        var original=job.originalTranscript.Length>0?job.originalTranscript:job.transcript;
        var marked=TranscriptMarkup.Apply(original,roles);
        if(marked==job.transcript)throw new InvalidOperationException("Разметка не изменилась.");
        var review=JsonSerializer.Serialize(new{roles,reason,reviewer=Environment.UserName,created=DateTimeOffset.Now.ToString("O")});
        var updated=job with{originalTranscript=original,transcript=marked,segments=TranscriptMarkup.ApplyRoles(job.segments,roles),transcriptVersion=job.transcriptVersion+1,transcriptReview=review,analysis="",review="",state="needs-analysis",error=""};
        using(var db=Open()){
            using var transaction=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=transaction;
            cmd.CommandText="CREATE TABLE IF NOT EXISTS transcript_versions(jobId TEXT NOT NULL,version INTEGER NOT NULL,payload TEXT NOT NULL,PRIMARY KEY(jobId,version)); INSERT OR IGNORE INTO transcript_versions(jobId,version,payload) VALUES($id,$version,$payload)";
            cmd.Parameters.AddWithValue("$id",job.id);cmd.Parameters.AddWithValue("$version",job.transcriptVersion);cmd.Parameters.AddWithValue("$payload",JsonSerializer.Serialize(job));cmd.ExecuteNonQuery();
            cmd.Parameters["$version"].Value=updated.transcriptVersion;cmd.Parameters["$payload"].Value=JsonSerializer.Serialize(updated);cmd.ExecuteNonQuery();
            cmd.CommandText="UPDATE jobs SET payload=$payload WHERE id=$id";cmd.ExecuteNonQuery();transaction.Commit();
        }
        Changed?.Invoke();
    }
    public void Reanalyze(string id,string dialogId,Connections connections){
        var job=List().Find(j=>j.id==id)??throw new InvalidOperationException("Запись не найдена.");
        var dialog=connections.Read().Find(c=>c.id==dialogId&&c.kind=="dialog"&&c.enabled&&c.verified&&c.approved)??throw new InvalidOperationException("Выберите проверенное и разрешённое подключение анализа.");
        if(job.transcript.Length==0||job.state=="transcribing"||job.state=="analyzing"||job.state=="queued")throw new InvalidOperationException("Сначала завершите текущую обработку.");
        Save(job with{state="queued",analysis="",review="",error="",dialog=dialog with{secret=""},phase="full"});_=Run(connections);
    }
    public object Export(){
        var picker=new Microsoft.Win32.SaveFileDialog{Filter="JSON с результатами|*.json",FileName="SkyInsight-results.json"};
        if(picker.ShowDialog()!=true)return new{cancelled=true};
        File.WriteAllText(picker.FileName,JsonSerializer.Serialize(List(),new JsonSerializerOptions{WriteIndented=true}));
        return new{message="Результаты экспортированы."};
    }

    public List<ReportVersion> ReportRows(string[]? ids=null,Dictionary<string,string>? selectedVersions=null,CancellationToken token=default){
        var result=new List<ReportVersion>();
        using var db=Open();using var transaction=db.BeginTransaction(deferred:true);
        var jobs=new List<Job>();
        using(var query=db.CreateCommand()){query.Transaction=transaction;query.CommandText="SELECT payload FROM jobs ORDER BY rowid DESC";using var reader=query.ExecuteReader();while(reader.Read()){token.ThrowIfCancellationRequested();var job=JsonSerializer.Deserialize<Job>(reader.GetString(0))!;if(ids==null||ids.Contains(job.id))jobs.Add(job);}}
        if(ids!=null&&ids.Distinct().Count()!=jobs.Count)throw new InvalidOperationException("Часть выбранных звонков уже отсутствует. Обновите список перед экспортом.");
        foreach(var job in jobs){
            token.ThrowIfCancellationRequested();using var cmd=db.CreateCommand();cmd.Transaction=transaction;
            var historical=selectedVersions!=null&&selectedVersions.TryGetValue(job.id,out var selected)?selected:null;
            cmd.CommandText=historical==null?"SELECT id,payload,created FROM versions WHERE jobId=$job ORDER BY id DESC LIMIT 1":"SELECT id,payload,created FROM versions WHERE jobId=$job AND id=$version";
            cmd.Parameters.AddWithValue("$job",job.id);if(historical!=null)cmd.Parameters.AddWithValue("$version",historical);
            using var reader=cmd.ExecuteReader();
            if(reader.Read()){var snapshot=JsonSerializer.Deserialize<Job>(reader.GetString(1))!;result.Add(new(snapshot with{duration=job.duration>0?job.duration:snapshot.duration},reader.GetInt64(0).ToString(),reader.GetString(2)));}
            else if(historical!=null)throw new InvalidOperationException("Выбранная версия анализа не найдена.");
            else result.Add(new(job,"",""));
        }
        transaction.Commit();return result;
    }
    public async Task<object> ExportXlsx(string[]? ids=null,Dictionary<string,string>? versions=null,CancellationToken token=default){
        if(ids!=null&&ids.Length==0)throw new InvalidOperationException("Нет выбранных звонков.");
        var picker=new Microsoft.Win32.SaveFileDialog{Filter="Excel|*.xlsx",FileName="SkyInsight-results.xlsx"};
        if(picker.ShowDialog()!=true)return new{cancelled=true};
        var file=picker.FileName;
        var count=await Task.Run(()=>{var rows=ReportRows(ids,versions,token);ReportWriter.Write(file,rows,token);return rows.Count;},token);
        RecordActivity("Excel",ids is {Length:1}?ids[0]:null,null);
        return new{message=RecordExport("XLSX",count)?"Отчёт XLSX сохранён.":"Отчёт XLSX сохранён, но журнал экспорта недоступен."};
    }
    internal void WriteXlsx(string fileName,string[]? ids=null,Dictionary<string,string>? versions=null,CancellationToken token=default)=>ReportWriter.Write(fileName,ReportRows(ids,versions,token),token);


    public void RecordActivity(string action,string? jobId,string? detail){
        if(action is not ("Открытие карточки" or "PDF" or "Excel" or "Резервная копия" or "Восстановление"))throw new InvalidOperationException("Неизвестное действие журнала.");
        jobId=string.IsNullOrWhiteSpace(jobId)?null:jobId.Trim();
        detail=string.IsNullOrWhiteSpace(detail)?null:detail.Trim();
        if(jobId is {Length:>80}||detail is {Length:>80})throw new InvalidOperationException("Деталь журнала длиннее короткой подписи.");
        var probe=(action+"\n"+(jobId??"")+"\n"+(detail??"")).ToLowerInvariant();
        if(probe.Contains("credentials.dat")||probe.Contains("api_key")||probe.Contains("access_token")||probe.Contains("bearer "))throw new InvalidOperationException("В журнал нельзя записывать секрет или путь к ключу.");
        using var db=Open();EnsureActivity(db);using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO activity_log(created,actor,action,jobId,detail) VALUES($created,$actor,$action,$jobId,$detail)";
        cmd.Parameters.AddWithValue("$created",DateTimeOffset.Now.ToString("O"));cmd.Parameters.AddWithValue("$actor",Environment.UserName);cmd.Parameters.AddWithValue("$action",action);cmd.Parameters.AddWithValue("$jobId",(object?)jobId??DBNull.Value);cmd.Parameters.AddWithValue("$detail",(object?)detail??DBNull.Value);cmd.ExecuteNonQuery();
    }
    public List<ActivityRow> Activity(){
        using var db=Open();EnsureActivity(db);using var cmd=db.CreateCommand();cmd.CommandText="SELECT id,created,actor,action,jobId FROM activity_log ORDER BY id DESC";
        using var reader=cmd.ExecuteReader();var rows=new List<ActivityRow>();while(reader.Read())rows.Add(new(reader.GetInt64(0),reader.GetString(1),reader.GetString(2),reader.GetString(3),reader.IsDBNull(4)?null:reader.GetString(4)));return rows;
    }
    private static void EnsureActivity(SqliteConnection db){
        using var cmd=db.CreateCommand();cmd.CommandText="CREATE TABLE IF NOT EXISTS activity_log(id INTEGER PRIMARY KEY,created TEXT NOT NULL,actor TEXT NOT NULL,action TEXT NOT NULL,jobId TEXT,detail TEXT)";cmd.ExecuteNonQuery();
    }
    public bool RecordExport(string format,int count){
        try{
            using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="CREATE TABLE IF NOT EXISTS export_log(id INTEGER PRIMARY KEY,created TEXT NOT NULL,actor TEXT NOT NULL,format TEXT NOT NULL,count INTEGER NOT NULL); INSERT INTO export_log(created,actor,format,count) VALUES($created,$actor,$format,$count)";
            cmd.Parameters.AddWithValue("$created",DateTimeOffset.Now.ToString("O"));cmd.Parameters.AddWithValue("$actor",Environment.UserName);cmd.Parameters.AddWithValue("$format",format);cmd.Parameters.AddWithValue("$count",count);cmd.ExecuteNonQuery();return true;
        }catch{return false;}
    }
    public object Backups(){
        var folder=Path.Combine(DataDirectory,"Backups");
        return Directory.Exists(folder)?Directory.GetFiles(folder).Where(p=>p.EndsWith(".zip")||p.EndsWith(".db")).OrderByDescending(p=>p).Select(p=>new{name=Path.GetFileName(p),created=File.GetCreationTime(p).ToString("O"),bytes=new FileInfo(p).Length}).ToArray():Array.Empty<object>();
    }
    public object Backup(){
        var created=CreateBackup();
        RecordActivity("Резервная копия",null,created.name);
        return new{created.message,created.name};
    }
    private (string message,string name) CreateBackup(){
        using var source=Open();var folder=Path.Combine(DataDirectory,"Backups");Directory.CreateDirectory(folder);
        var name="SkyInsight-"+DateTime.Now.ToString("yyyyMMdd-HHmmssfff")+".zip";var target=Path.Combine(folder,name);
        var snapshot=Path.Combine(folder,Guid.NewGuid()+".db");
        try{
            using(var destination=new SqliteConnection("Data Source="+snapshot+";Pooling=False")){destination.Open();source.BackupDatabase(destination);}
            using var zip=ZipFile.Open(target+".tmp",ZipArchiveMode.Create);
            zip.CreateEntryFromFile(snapshot,"skyinsight.db",CompressionLevel.Optimal);
            using var db=new SqliteConnection("Data Source="+snapshot+";Mode=ReadOnly;Pooling=False");db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT payload FROM jobs";
            using var reader=cmd.ExecuteReader();while(reader.Read()){var job=JsonSerializer.Deserialize<Job>(reader.GetString(0))!;var path=Path.Combine(AudioDirectory,job.file);if(File.Exists(path))zip.CreateEntryFromFile(path,"Audio/"+job.file,CompressionLevel.NoCompression);}
            if(Directory.Exists(RegulationStore.DirectoryPath))foreach(var file in Directory.GetFiles(RegulationStore.DirectoryPath))zip.CreateEntryFromFile(file,"Regulations/"+Path.GetFileName(file),CompressionLevel.Optimal);
            var entry=zip.CreateEntry("README.txt");using(var writer=new StreamWriter(entry.Open()))writer.Write("Sky Insight: согласованный снимок SQLite и оригиналы аудио. Ключи не включены. После восстановления настройте подключения под своей учётной записью Windows.");
            zip.Dispose();File.Move(target+".tmp",target,true);
            return ("Создана копия базы и оригиналов аудио. Ключи не включены.",name);
        }finally{if(File.Exists(snapshot))File.Delete(snapshot);}
    }
    public object Restore(){
        if(worker.CurrentCount==0)throw new InvalidOperationException("Дождитесь завершения обработки перед восстановлением.");
        var picker=new Microsoft.Win32.OpenFileDialog{Filter="Резервная копия Sky Insight|*.zip"};
        if(picker.ShowDialog()!=true)return new{cancelled=true};
        if(System.Windows.MessageBox.Show("Восстановить базу и аудио из выбранной копии? Текущие данные будут предварительно сохранены в отдельный архив.","Восстановление Sky Insight",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question)!=System.Windows.MessageBoxResult.Yes)return new{cancelled=true};
        var temporary=Path.Combine(DataDirectory,"Restore-"+Guid.NewGuid());Directory.CreateDirectory(temporary);
        try{
            using(var zip=ZipFile.OpenRead(picker.FileName)){
                var database=zip.GetEntry("skyinsight.db")??throw new InvalidOperationException("В архиве нет базы Sky Insight.");
                database.ExtractToFile(Path.Combine(temporary,"skyinsight.db"));
                foreach(var entry in zip.Entries.Where(e=>e.FullName.StartsWith("Audio/",StringComparison.Ordinal)||e.FullName.StartsWith("Regulations/",StringComparison.Ordinal))){
                    var category=entry.FullName.StartsWith("Audio/")?"Audio":"Regulations";var name=entry.FullName.Substring(category.Length+1);if(name.Length==0)continue;
                    if(name!=Path.GetFileName(name)||name.Contains('\\')||name.Contains('/'))throw new InvalidOperationException("Недопустимый путь в архиве.");
                    Directory.CreateDirectory(Path.Combine(temporary,category));entry.ExtractToFile(Path.Combine(temporary,category,name));
                }
            }
            using(var check=new SqliteConnection("Data Source="+Path.Combine(temporary,"skyinsight.db")+";Pooling=False")){check.Open();using var cmd=check.CreateCommand();cmd.CommandText="PRAGMA integrity_check";if((string?)cmd.ExecuteScalar()!="ok")throw new InvalidOperationException("Копия базы повреждена.");cmd.CommandText="SELECT payload FROM jobs";using var reader=cmd.ExecuteReader();while(reader.Read()){var job=JsonSerializer.Deserialize<Job>(reader.GetString(0))??throw new InvalidOperationException("Неверный формат записи.");if(job.file!=Path.GetFileName(job.file))throw new InvalidOperationException("Неверный путь аудио.");}}
            var safety=CreateBackup();
            using(var source=new SqliteConnection("Data Source="+Path.Combine(temporary,"skyinsight.db")+";Pooling=False")){source.Open();using var destination=Open();source.BackupDatabase(destination);}
            if(Directory.Exists(Path.Combine(temporary,"Audio")))foreach(var file in Directory.GetFiles(Path.Combine(temporary,"Audio")))File.Copy(file,Path.Combine(AudioDirectory,Path.GetFileName(file)),true);
            if(Directory.Exists(Path.Combine(temporary,"Regulations"))){Directory.CreateDirectory(RegulationStore.DirectoryPath);foreach(var file in Directory.GetFiles(Path.Combine(temporary,"Regulations")))File.Copy(file,Path.Combine(RegulationStore.DirectoryPath,Path.GetFileName(file)),true);}
            Recover();RecordActivity("Резервная копия",null,safety.name);RecordActivity("Восстановление",null,null);Changed?.Invoke();return new{message="База и аудио восстановлены. Проверьте подключения перед повторной обработкой."};
        }finally{if(Directory.Exists(temporary))Directory.Delete(temporary,true);}
    }
}
