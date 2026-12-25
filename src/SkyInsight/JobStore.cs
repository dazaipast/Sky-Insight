using System.Security.Cryptography;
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
public record Job(string id,string title,string person,string created,string file,string state,string transcript,string analysis,string error,Connection audio,Connection dialog,string regulation,string basis,string remoteId="",string review="",double duration=0,string regulationId="",string regulationName="",int regulationVersion=0,string regulationHash="",string operatorId="",string centerId="",string centerName="",string centerAddress="",string callDate="",string originalTranscript="",int transcriptVersion=1,string transcriptReview="",string segments="[]",string transfer="local",string contentHash="",string externalId="",RecordingCoverage? recordingCoverage=null,string regulationFrom="",string regulationUntil="",string references="[]",string textRoleMarkup="",string phase="full",bool trial=false);
public sealed record ImportResult(string message,int queued,bool cancelled=false);
public sealed record ActivityRow(long id,string created,string actor,string action,string? jobId);
public sealed record JobOperatorTag(string code,string label,string status);
public sealed record JobListItem(string id,string person,string title,double duration,string callDate,string created,string state,string file,string outcome,bool conflict,string topic,IReadOnlyList<JobOperatorTag> operatorTags);
public sealed record CallStat(string id,string name,string date,bool pending,string outcome,string reason,bool conflict,int done,int partial,int missing,int wrong,[property: System.Text.Json.Serialization.JsonPropertyName("fixed")] int fixedCount,int unknown,string title,string state,string created,string error);
public sealed record JobPage(IReadOnlyList<JobListItem> items,int total,int page,int pageSize,IReadOnlyList<string> operators,IReadOnlyList<string> topics,IReadOnlyList<string> ids,IReadOnlyList<string> allIds,int ready,int listen,int errors,int conflict,bool inverted,IReadOnlyList<CallStat> stats);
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
            var job=Get(id);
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
        using var reader=cmd.ExecuteReader();var result=new List<Job>();while(reader.Read())result.Add(WithoutSecrets(JsonSerializer.Deserialize<Job>(reader.GetString(0))!));return result;
    }
    public Job Get(string? id){
        if(string.IsNullOrWhiteSpace(id))throw new InvalidOperationException("Запись не найдена.");
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT payload FROM jobs WHERE id=$id";cmd.Parameters.AddWithValue("$id",id);
        var payload=cmd.ExecuteScalar() as string;if(string.IsNullOrEmpty(payload))throw new InvalidOperationException("Запись не найдена.");
        return WithoutSecrets(JsonSerializer.Deserialize<Job>(payload)!);
    }
    private Job? NextQueued(){
        using var db=Open();using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT payload FROM jobs WHERE json_extract(payload,'$.state')='queued' ORDER BY rowid LIMIT 1";
        var payload=cmd.ExecuteScalar() as string;return payload==null?null:WithoutSecrets(JsonSerializer.Deserialize<Job>(payload)!);
    }
    private static void RefreshListProjection(SqliteConnection db,SqliteTransaction transaction){
        using var cmd=db.CreateCommand();cmd.Transaction=transaction;
        cmd.CommandText="""
CREATE TABLE IF NOT EXISTS job_list(id TEXT PRIMARY KEY,position INTEGER NOT NULL,payload TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS job_list_dirty(id TEXT PRIMARY KEY);
CREATE TRIGGER IF NOT EXISTS job_list_insert AFTER INSERT ON jobs BEGIN INSERT INTO job_list_dirty VALUES(new.id) ON CONFLICT(id) DO NOTHING; END;
CREATE TRIGGER IF NOT EXISTS job_list_update AFTER UPDATE ON jobs BEGIN INSERT INTO job_list_dirty VALUES(new.id) ON CONFLICT(id) DO NOTHING; END;
CREATE TRIGGER IF NOT EXISTS job_list_delete AFTER DELETE ON jobs BEGIN DELETE FROM job_list WHERE id=old.id; DELETE FROM job_list_dirty WHERE id=old.id; END;
INSERT OR IGNORE INTO job_list_dirty SELECT id FROM jobs WHERE NOT EXISTS(SELECT 1 FROM job_list WHERE job_list.id=jobs.id);
""";cmd.ExecuteNonQuery();
        while(true){
            cmd.CommandText="SELECT jobs.id,jobs.rowid,json_remove(jobs.payload,'$.transcript','$.originalTranscript','$.segments','$.regulation','$.audio','$.dialog','$.transcriptReview','$.recordingCoverage','$.textRoleMarkup') FROM jobs JOIN job_list_dirty ON jobs.id=job_list_dirty.id LIMIT 1";
            string id,payload;long position;
            using(var reader=cmd.ExecuteReader()){if(!reader.Read())break;id=reader.GetString(0);position=reader.GetInt64(1);payload=reader.GetString(2);}
            var root=System.Text.Json.Nodes.JsonNode.Parse(payload)!.AsObject();
            var kept=new[]{"id","person","title","duration","callDate","created","state","file","analysis","review","operatorId","error"};
            foreach(var key in root.Select(pair=>pair.Key).ToArray())if(!kept.Contains(key))root.Remove(key);
            foreach(var key in new[]{"analysis","review"}){
                using var original=ParseJson(root[key]?.GetValue<string>()??"");var source=original.RootElement;
                var compact=new System.Text.Json.Nodes.JsonObject();
                foreach(var name in new[]{"topic","outcome","reason","summary","conflict","checks","clientStatus","clientStatusCode","clientStatusConfirmed","clientStatusReason"}){
                    if(!source.TryGetProperty(name,out var value))continue;
                    if(name=="reason"||name=="summary"||name=="clientStatusReason")compact[name]=Brief(value.ValueKind==JsonValueKind.String?value.GetString():"");
                    else compact[name]=System.Text.Json.Nodes.JsonNode.Parse(value.GetRawText());
                }
                if(source.TryGetProperty("operatorFlags",out var flags)&&flags.ValueKind==JsonValueKind.Array){
                    var list=new System.Text.Json.Nodes.JsonArray();foreach(var flag in flags.EnumerateArray())list.Add(new System.Text.Json.Nodes.JsonObject{["code"]=StringOf(flag,"code"),["label"]=StringOf(flag,"label"),["status"]=StringOf(flag,"status")});compact["operatorFlags"]=list;
                }
                if(compact["checks"] is System.Text.Json.Nodes.JsonArray checks)foreach(var check in checks.OfType<System.Text.Json.Nodes.JsonObject>())foreach(var field in check.Select(p=>p.Key).ToArray())if(!new[]{"id","requirementType","completeness","correctness","status"}.Contains(field))check.Remove(field);
                if(compact["checks"] is System.Text.Json.Nodes.JsonObject manualChecks)foreach(var check in manualChecks.Select(p=>p.Value).OfType<System.Text.Json.Nodes.JsonObject>())foreach(var field in check.Select(p=>p.Key).ToArray())if(field!="completeness"&&field!="correctness")check.Remove(field);
                root[key]=compact.ToJsonString();
            }
            cmd.CommandText="INSERT INTO job_list(id,position,payload) VALUES($id,$position,$payload) ON CONFLICT(id) DO UPDATE SET position=$position,payload=$payload; DELETE FROM job_list_dirty WHERE id=$id";
            cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$position",position);cmd.Parameters.AddWithValue("$payload",root.ToJsonString());cmd.ExecuteNonQuery();cmd.Parameters.Clear();
        }
    }

    private sealed record JobSlice(string id,string person,string title,double duration,string callDate,string created,string state,string file,string analysis,string review,string operatorId,string error,bool trial);
    IEnumerable<JobSlice> Slices(SqliteConnection db,SqliteTransaction transaction,string[]? ids=null,int limit=50,int offset=0){
        using var cmd=db.CreateCommand();cmd.Transaction=transaction;
        cmd.CommandText="SELECT json_extract(payload,'$.id'),json_extract(payload,'$.person'),json_extract(payload,'$.title'),json_extract(payload,'$.duration'),json_extract(payload,'$.callDate'),json_extract(payload,'$.created'),json_extract(payload,'$.state'),json_extract(payload,'$.file'),json_extract(payload,'$.analysis'),json_extract(payload,'$.review'),json_extract(payload,'$.operatorId'),json_extract(payload,'$.error'),json_extract(payload,'$.trial') FROM job_list ORDER BY position DESC";
        if(ids!=null){
            cmd.CommandText=cmd.CommandText.Replace("FROM job_list ORDER BY position DESC","FROM job_list WHERE id IN (SELECT value FROM json_each($ids)) ORDER BY position DESC LIMIT $limit OFFSET $offset");
            cmd.Parameters.AddWithValue("$ids",JsonSerializer.Serialize(ids));cmd.Parameters.AddWithValue("$limit",limit);cmd.Parameters.AddWithValue("$offset",offset);
        }
        using var reader=cmd.ExecuteReader();
        while(reader.Read())yield return new JobSlice(ReadText(reader,0),ReadText(reader,1),ReadText(reader,2),ReadNumber(reader,3),ReadText(reader,4),ReadText(reader,5),ReadText(reader,6),ReadText(reader,7),ReadText(reader,8),ReadText(reader,9),ReadText(reader,10),ReadText(reader,11),ReadFlag(reader,12));
    }
    public int ActiveCount(){
        using var db=Open();using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT COUNT(*) FROM jobs WHERE json_extract(payload,'$.state') IN ('queued','transcribing','analyzing','needs-analysis') AND coalesce(json_extract(payload,'$.trial'),0)=0";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }
    static Job WithoutSecrets(Job job)=>job with{audio=job.audio with{secret=""},dialog=job.dialog with{secret=""}};
    static string ReadText(SqliteDataReader reader,int index)=>reader.IsDBNull(index)?"":reader.GetString(index);
    static bool ReadFlag(SqliteDataReader reader,int index){if(reader.IsDBNull(index))return false;var value=reader.GetValue(index);return value is bool flag?flag:value is long number?number!=0:value.ToString() is "1" or "true";}
    static double ReadNumber(SqliteDataReader reader,int index){
        if(reader.IsDBNull(index))return 0;
        var value=reader.GetValue(index);
        return value switch{double number=>number,float number=>number,long number=>number,int number=>number,string text when double.TryParse(text,System.Globalization.CultureInfo.InvariantCulture,out var number)=>number,_=>0};
    }
    public JobPage Page(JsonElement query){
        var page=query.TryGetProperty("page",out var pageNode)&&pageNode.TryGetInt32(out var pageValue)?pageValue:1;
        var size=query.TryGetProperty("pageSize",out var sizeNode)&&sizeNode.TryGetInt32(out var sizeValue)?sizeValue:50;
        if(page<1)page=1;if(size<1)size=50;if(size>50)size=50;
        var from=Text(query,"from");var to=Text(query,"to");var person=Text(query,"person");var topic=Text(query,"topic");var bucket=Text(query,"bucket");var search=Text(query,"query").ToLowerInvariant();
        var clientStatus=Text(query,"clientStatus");var operatorTag=Text(query,"operatorTag");
        var violation=query.TryGetProperty("violation",out var violationNode)&&violationNode.ValueKind==JsonValueKind.True;
        var inverted=from.Length>0&&to.Length>0&&string.CompareOrdinal(from,to)>0;
        using var db=Open();using var transaction=db.BeginTransaction();
        RefreshListProjection(db,transaction);
        var all=Slices(db,transaction);var allIds=new List<string>();
        var operators=new List<string>();var topics=new List<string>();var matched=new List<string>();var stats=new List<CallStat>();
        var ready=0;var listen=0;var errors=0;var conflicts=0;
        foreach(var job in all){
            allIds.Add(job.id);
            using var analysis=ParseJson(job.analysis);using var review=ParseJson(job.review);
            var analysisRoot=analysis.RootElement;var reviewRoot=review.RootElement;
            var jobTopic=StringOf(analysisRoot,"topic");var jobPerson=job.person??"";
            if(!job.trial&&jobPerson.Length>0&&!operators.Contains(jobPerson))operators.Add(jobPerson);
            if(!job.trial&&jobTopic.Length>0&&!topics.Contains(jobTopic))topics.Add(jobTopic);
            if(!job.trial){if(job.state=="ready")ready++;else if(job.state is "queued" or "transcribing" or "analyzing" or "needs-analysis")listen++;else if(job.state is "error" or "cancelled" or "interrupted")errors++;}
            var conflict=ConflictOf(reviewRoot,analysisRoot);if(!job.trial&&conflict)conflicts++;
            if(!job.trial){var outcome=FirstText(reviewRoot,"outcome")??FirstText(analysisRoot,"clientStatus")??FirstText(analysisRoot,"outcome")??(job.state=="ready"?"Недостаточно данных":"");stats.Add(new CallStat("native-"+(job.operatorId.Length>0?job.operatorId:jobPerson),jobPerson,StatDate(job.callDate,job.created),job.state!="ready",outcome,Brief(FirstText(reviewRoot,"reason")??FirstText(analysisRoot,"clientStatusReason")??FirstText(analysisRoot,"reason")??FirstText(analysisRoot,"summary")),conflict,Tally(analysisRoot,reviewRoot,"completeness","status","выполнено полностью","выполнено","done"),Tally(analysisRoot,reviewRoot,"completeness","status","выполнено частично","частично","partial"),Tally(analysisRoot,reviewRoot,"completeness","status","не выполнено","missing"),Tally(analysisRoot,reviewRoot,"correctness",null,"обнаружено несоответствие"),Tally(analysisRoot,reviewRoot,"correctness",null,"несоответствие исправлено"),Tally(analysisRoot,reviewRoot,"completeness","status","недостаточно данных","unknown"),job.title,job.state,job.created,job.error));}
            if(inverted)continue;
            var day=Day(job.callDate,job.created);
            if(from.Length>0&&string.CompareOrdinal(day,from)<0)continue;
            if(to.Length>0&&string.CompareOrdinal(day,to)>0)continue;
            if(person.Length>0&&jobPerson!=person)continue;
            if(topic.Length>0&&jobTopic!=topic)continue;
            if(clientStatus.Length>0&&(FirstText(reviewRoot,"outcome")??FirstText(analysisRoot,"clientStatus")??FirstText(analysisRoot,"outcome")??"Не определён")!=clientStatus)continue;
            if(operatorTag.Length>0&&!OperatorTags(analysisRoot).Any(t=>t.code==operatorTag))continue;
            if(violation&&!Violation(analysisRoot,reviewRoot))continue;
            if(bucket is "queued" or "transcribing" or "analyzing" or "needs-analysis"){if(job.state!=bucket)continue;}
            if(bucket=="ready"&&job.state!="ready")continue;
            if(bucket=="listen"&&job.state is not ("queued" or "transcribing" or "analyzing" or "needs-analysis"))continue;
            if(bucket=="errors"&&job.state is not ("error" or "cancelled" or "interrupted"))continue;
            if(bucket=="conflict"&&!conflict)continue;
            if(search.Length>0&&!(jobPerson+" "+job.title+" "+jobTopic).ToLowerInvariant().Contains(search))continue;
            matched.Add(job.id);
        }
        var pages=Math.Max(1,(int)Math.Ceiling(matched.Count/(double)size));if(page>pages)page=pages;
        var items=Slices(db,transaction,matched.ToArray(),size,(page-1)*size).Select(job=>{
            using var analysis=ParseJson(job.analysis);using var review=ParseJson(job.review);
            return new JobListItem(job.id,job.person,job.title,job.duration,job.callDate,job.created,job.state,job.file,FirstText(review.RootElement,"outcome")??FirstText(analysis.RootElement,"clientStatus")??FirstText(analysis.RootElement,"outcome")??(job.state=="ready"?"Не определён":""),ConflictOf(review.RootElement,analysis.RootElement),StringOf(analysis.RootElement,"topic"),OperatorTags(analysis.RootElement));
        }).ToList();
        transaction.Commit();
        return new JobPage(items,matched.Count,matched.Count==0?1:page,size,operators,topics,matched,allIds,ready,listen,errors,conflicts,inverted,stats);
    }
    static string Text(JsonElement query,string name)=>query.ValueKind==JsonValueKind.Object&&query.TryGetProperty(name,out var node)&&node.ValueKind==JsonValueKind.String?node.GetString()??"":"";
    static JsonDocument ParseJson(string json){try{return JsonDocument.Parse(string.IsNullOrWhiteSpace(json)?"{}":json);}catch{return JsonDocument.Parse("{}");}}
    static string StringOf(JsonElement root,string name)=>root.ValueKind==JsonValueKind.Object&&root.TryGetProperty(name,out var node)&&node.ValueKind==JsonValueKind.String?node.GetString()??"":"";
    static string? FirstText(JsonElement root,string name){var value=StringOf(root,name);return value.Length>0?value:null;}
    static string Brief(string? value){if(string.IsNullOrEmpty(value))return "";return value.Length<=400?value:value[..400]+"…";}
    static string Day(string callDate,string created){var source=callDate.Length>0?callDate:created;var match=System.Text.RegularExpressions.Regex.Match(source??"",@"^(\d{4}-\d{2}-\d{2})");return match.Success?match.Groups[1].Value:"";}
    static IReadOnlyList<JobOperatorTag> OperatorTags(JsonElement analysis){
        if(analysis.ValueKind!=JsonValueKind.Object||!analysis.TryGetProperty("operatorFlags",out var flags)||flags.ValueKind!=JsonValueKind.Array)return Array.Empty<JobOperatorTag>();
        return flags.EnumerateArray().Where(f=>f.ValueKind==JsonValueKind.Object&&CallClassification.OperatorFlags.ContainsKey(StringOf(f,"code"))).Select(f=>new JobOperatorTag(StringOf(f,"code"),CallClassification.OperatorFlags[StringOf(f,"code")],StringOf(f,"status"))).ToArray();
    }
    static string StatDate(string callDate,string created){var source=callDate.Length>0?callDate:created??"";return source.Length>10?source[..10]:source;}
    static bool ConflictOf(JsonElement review,JsonElement analysis){if(review.ValueKind==JsonValueKind.Object&&review.TryGetProperty("conflict",out _))return review.TryGetProperty("conflict",out var manual)&&manual.ValueKind==JsonValueKind.True;return analysis.ValueKind==JsonValueKind.Object&&analysis.TryGetProperty("conflict",out var model)&&model.ValueKind==JsonValueKind.True;}
    static bool Violation(JsonElement analysis,JsonElement review){
        if(analysis.ValueKind==JsonValueKind.Object&&analysis.TryGetProperty("operatorFlags",out var flags)&&flags.ValueKind==JsonValueKind.Array&&flags.EnumerateArray().Any(f=>StringOf(f,"status")=="FLAGGED"))return true;
        if(analysis.ValueKind!=JsonValueKind.Object||!analysis.TryGetProperty("checks",out var checks)||checks.ValueKind!=JsonValueKind.Array)return false;
        foreach(var check in checks.EnumerateArray()){
            if(check.ValueKind!=JsonValueKind.Object||StringOf(check,"requirementType")!="обязательное")continue;
            var correctness=StringOf(check,"correctness");
            if(review.ValueKind==JsonValueKind.Object&&review.TryGetProperty("checks",out var manual)&&manual.ValueKind==JsonValueKind.Object&&manual.TryGetProperty(StringOf(check,"id"),out var row)&&row.ValueKind==JsonValueKind.Object&&row.TryGetProperty("correctness",out var corrected)&&corrected.ValueKind==JsonValueKind.String)correctness=corrected.GetString()??"";
            if(correctness=="обнаружено несоответствие")return true;
        }
        return false;
    }
    static int Tally(JsonElement analysis,JsonElement review,string field,string? fallback,params string[] values){
        if(analysis.ValueKind!=JsonValueKind.Object||!analysis.TryGetProperty("checks",out var checks)||checks.ValueKind!=JsonValueKind.Array)return 0;
        var total=0;
        foreach(var check in checks.EnumerateArray()){
            if(check.ValueKind!=JsonValueKind.Object)continue;
            var type=StringOf(check,"requirementType");if(type.Length>0&&type!="обязательное")continue;
            var value=fallback==null?"":StringOf(check,fallback);
            if(StringOf(check,field).Length>0)value=StringOf(check,field);
            if(review.ValueKind==JsonValueKind.Object&&review.TryGetProperty("checks",out var manual)&&manual.ValueKind==JsonValueKind.Object&&manual.TryGetProperty(StringOf(check,"id"),out var row)&&row.ValueKind==JsonValueKind.Object&&row.TryGetProperty(field,out var corrected)&&corrected.ValueKind==JsonValueKind.String&&!string.IsNullOrEmpty(corrected.GetString()))value=corrected.GetString()??"";
            if(values.Contains(value))total++;
        }
        return total;
    }
    internal void Save(Job job)=>SaveBatch(new[]{job});
    private void SaveBatch(IEnumerable<Job> jobs,bool notify=true,string? auditAction=null){
        using var db=Open();if(auditAction!=null)EnsureActivity(db);using var transaction=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=transaction;cmd.CommandText="INSERT INTO jobs(id,payload) VALUES($id,$payload) ON CONFLICT(id) DO UPDATE SET payload=$payload";
        foreach(var job in jobs){
        cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$id",job.id);cmd.Parameters.AddWithValue("$payload",JsonSerializer.Serialize(job));cmd.ExecuteNonQuery();
        if(auditAction!=null)AppendActivity(db,transaction,auditAction,job.id);
        if(job.state=="ready"){
            using var version=db.CreateCommand();version.Transaction=transaction;version.CommandText="INSERT INTO versions(jobId,payload,created) VALUES($id,$payload,$created)";
            version.Parameters.AddWithValue("$id",job.id);version.Parameters.AddWithValue("$payload",JsonSerializer.Serialize(job));version.Parameters.AddWithValue("$created",DateTimeOffset.Now.ToString("O"));version.ExecuteNonQuery();
        }
        }
        transaction.Commit();
        if(notify)Changed?.Invoke();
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
        AccessPolicy.DemandProcessing(audio.provider,audio.endpoint);
        var basis=input.GetProperty("basis").GetString()?.Trim()??"";
        var operatorId=input.GetProperty("operatorId").GetString();
        var directory=new DirectoryStore();
        var member=directory.Operators().Find(o=>o.id==operatorId&&!o.archived)??throw new InvalidOperationException("Выберите действующего оператора.");
        var center=directory.Centers().Find(c=>c.id==member.centerId&&!c.archived)??throw new InvalidOperationException("Колл-центр архивирован.");
        var person=member.name;
        var regulationId=input.GetProperty("regulationId").GetString();
        var document=new RegulationStore().List().Find(r=>r.id==regulationId&&!r.archived)??throw new InvalidOperationException("Выберите доступную версию регламента.");
        RegulationStore.ValidateCallDate(document,Text(input,"callDate"));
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
        var job=new Job(id,title,"Пробная проверка",DateTimeOffset.Now.ToString("O"),stored,"ready",transcript,analysis,"",connection.kind=="audio"?safe:blank,connection.kind=="dialog"?safe:blank,connection.kind=="dialog"?"Оператор должен представиться.":"","Пробная проверка подключения. Это не звонок из очереди.",regulationName:connection.kind=="dialog"?"Синтетический тест":"",segments:connection.kind=="audio"?Connections.CurrentSegments:"[]",trial:true);
        Save(job);
        return id;
    }
    public async Task<ImportResult> SubmitAsync(JsonElement input,Connections connections,Action<string>? progress,Func<string,bool> confirmDuplicate,IReadOnlyList<string>? suppliedFiles=null){
        PrepareImport(input,connections);
        if(suppliedFiles!=null){var accepted=await AcceptFiles(input,connections,suppliedFiles,confirmDuplicate,progress);if(accepted.queued>0)_=Run(connections);return accepted;}
        var picker=new Microsoft.Win32.OpenFileDialog{Filter="Аудиозаписи|*.mp3;*.wav;*.m4a;*.ogg;*.flac",Multiselect=true};
        if(picker.ShowDialog()!=true)return new ImportResult("Выбор файлов отменён.",0,true);
        var result=await AcceptFiles(input,connections,picker.FileNames,confirmDuplicate,progress);
        if(result.queued>0)_=Run(connections);
        return result;
    }
    public async Task<ImportResult> AcceptFiles(JsonElement input,Connections connections,IReadOnlyList<string> files,Func<string,bool> confirmDuplicate,Action<string>? progress){
        var (audio,dialog,basis,member,center,document)=PrepareImport(input,connections);
        var externalId=ExternalId(input);
        var callDate=input.TryGetProperty("callDate",out var dateValue)?dateValue.GetString()??"":"";
        if(callDate.Length>0){if(!DateTimeOffset.TryParse(callDate,out var parsedDate))throw new InvalidOperationException("Некорректная дата звонка.");callDate=parsedDate.ToString("O");}
        if(files.Count==0)throw new InvalidOperationException("Выберите файл записи.");
        if(files.Count>1&&externalId.Length>0)throw new InvalidOperationException("Внешний номер указывается для одного файла.");
        var person=member.name;var regulation=document.text;
        var root=Path.GetPathRoot(Path.GetFullPath(AudioDirectory));
        return await Task.Run(async()=>{
            var referenceSnapshot=JsonSerializer.Serialize(new ReferenceStore().Snapshot(callDate,document.id));
            RememberHashes();
            var known=KnownHashes();
            var planned=new List<(string source,string hash,double duration)>();
            for(var i=0;i<files.Count;i++){
                var file=files[i];var name=Path.GetFileName(file);
                progress?.Invoke($"Проверка {i+1} из {files.Count}: {name}");
                var extension=Path.GetExtension(file).ToLowerInvariant();
                if(extension is not ".mp3" and not ".wav" and not ".m4a" and not ".ogg" and not ".flac")throw new InvalidOperationException($"Формат «{name}» не поддерживается. Нужны MP3, WAV, M4A, OGG или FLAC.");
                var info=new FileInfo(file);
                if(!info.Exists||info.Length==0)throw new InvalidOperationException($"Файл «{name}» пуст.");
                if(info.Length>24*1024*1024)throw new InvalidOperationException("Файлы должны быть до 24 МБ.");
                if(!string.IsNullOrEmpty(root)&&new DriveInfo(root).AvailableFreeSpace<info.Length+16*1024*1024)throw new InvalidOperationException("Недостаточно свободного места для копии записи в Audio/.");
                string hash;using(var stream=File.OpenRead(file))hash=Convert.ToHexString(SHA256.HashData(stream));
                if(known.TryGetValue(hash,out var existing)){
                    var when=DateTimeOffset.TryParse(existing.created,out var parsed)?parsed.ToLocalTime().ToString("dd.MM.yyyy HH:mm"):existing.created;
                    if(!confirmDuplicate($"Файл «{existing.title}» уже добавлялся {when}. Добавить «{name}» ещё раз?"))continue;
                }
                double duration;try{duration=await AudioConvert.Probe(file,CancellationToken.None)??throw new InvalidOperationException("Проверка декодирования недоступна.");if(!double.IsFinite(duration)||duration<=0)throw new InvalidOperationException("Не определена положительная длительность записи.");}catch(InvalidOperationException error){throw new InvalidOperationException($"Не удалось декодировать «{name}». {error.Message}");}
                planned.Add((file,hash,duration));
                known[hash]=(name,DateTimeOffset.Now.ToString("O"));
            }
            var copied=new List<(string hash,double duration,string id,string storedName,string title)>();
            try{
                for(var i=0;i<planned.Count;i++){
                    var item=planned[i];var title=Path.GetFileName(item.source);
                    progress?.Invoke($"Сохранение {i+1} из {planned.Count}: {title}");
                    var id=Guid.NewGuid().ToString();var storedName=id+Path.GetExtension(item.source);
                    try{File.Copy(item.source,Path.Combine(AudioDirectory,storedName));}
                    catch{foreach(var made in copied)File.Delete(Path.Combine(AudioDirectory,made.storedName));if(File.Exists(Path.Combine(AudioDirectory,storedName)))File.Delete(Path.Combine(AudioDirectory,storedName));throw new InvalidOperationException($"Не удалось сохранить «{title}». Записи этой пачки не поставлены в очередь.");}
                    copied.Add((item.hash,item.duration,id,storedName,title));
                }
            }catch{foreach(var made in copied){var path=Path.Combine(AudioDirectory,made.storedName);if(File.Exists(path))File.Delete(path);}throw;}
            try{SaveBatch(copied.Select(item=>new Job(item.id,item.title,person,DateTimeOffset.Now.ToString("O"),item.storedName,"queued","","","",audio with{secret=""},dialog with{secret=""},regulation,basis,duration:item.duration,regulationId:document.id,regulationName:document.name,regulationVersion:document.version,regulationHash:document.hash,operatorId:member.id,centerId:center.id,centerName:center.name,centerAddress:center.address,callDate:callDate,contentHash:item.hash,externalId:externalId,regulationFrom:document.effectiveFrom,regulationUntil:document.effectiveUntil,references:referenceSnapshot,phase:"full")),false);}
            catch{foreach(var item in copied){var path=Path.Combine(AudioDirectory,item.storedName);if(File.Exists(path))File.Delete(path);}throw;}
            Changed?.Invoke();
            if(copied.Count==0)return new ImportResult("Новых файлов нет: повтор уже есть в списке.",0);
            var skipped=files.Count-copied.Count;
            return new ImportResult(skipped>0?$"Файлы сохранены и поставлены в очередь. Повторные пропущены: {skipped}.":"Файлы сохранены и поставлены в очередь.",copied.Count);
        });
    }
    private Dictionary<string,(string title,string created)> KnownHashes(){
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT hash,title,created FROM (SELECT json_extract(payload,'$.contentHash') hash,json_extract(payload,'$.title') title,json_extract(payload,'$.created') created,rowid pos FROM jobs WHERE coalesce(json_extract(payload,'$.contentHash'),'')<>'' UNION ALL SELECT json_extract(payload,'$.contentHash'),json_extract(payload,'$.title'),json_extract(payload,'$.created'),rowid FROM versions WHERE coalesce(json_extract(payload,'$.contentHash'),'')<>'') ORDER BY pos DESC";
        using var reader=cmd.ExecuteReader();var result=new Dictionary<string,(string,string)>();while(reader.Read())result.TryAdd(ReadText(reader,0),(ReadText(reader,1),ReadText(reader,2)));return result;
    }
    void RememberHashes(){
        var missing=new List<(string id,string file)>();
        using(var db=Open()){using var cmd=db.CreateCommand();cmd.CommandText="SELECT id,json_extract(payload,'$.file') FROM jobs WHERE coalesce(json_extract(payload,'$.contentHash'),'')=''";using var reader=cmd.ExecuteReader();while(reader.Read())missing.Add((reader.GetString(0),ReadText(reader,1)));}
        foreach(var job in missing){
            var stored=Path.GetFileName(job.file??"");
            if(stored.Length==0||stored!=job.file)continue;
            var path=Path.Combine(AudioDirectory,stored);
            string hash;
            if(!File.Exists(path)){
                using var lookup=Open();using var read=lookup.CreateCommand();read.CommandText="SELECT json_extract(payload,'$.contentHash') FROM versions WHERE jobId=$id AND length(coalesce(json_extract(payload,'$.contentHash'),''))=64 ORDER BY id DESC LIMIT 1";read.Parameters.AddWithValue("$id",job.id);
                hash=read.ExecuteScalar() as string??"";if(hash.Length!=64)continue;
            }else{try{using var stream=File.OpenRead(path);hash=Convert.ToHexString(SHA256.HashData(stream));}catch(IOException){continue;}catch(UnauthorizedAccessException){continue;}}
            using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="UPDATE jobs SET payload=json_set(payload,'$.contentHash',$hash) WHERE id=$id";
            cmd.Parameters.AddWithValue("$hash",hash);cmd.Parameters.AddWithValue("$id",job.id);cmd.ExecuteNonQuery();
        }
    }
    static string ExternalId(JsonElement input){
        var value=input.TryGetProperty("externalId",out var node)?node.GetString()?.Trim()??"":"";
        if(value.Length>80)throw new InvalidOperationException("Внешний номер длиннее 80 символов.");
        if(value.Any(char.IsControl))throw new InvalidOperationException("Внешний номер содержит недопустимые символы.");
        return value;
    }
    public void Retry(string id,Connections connections){
        var j=Get(id);
        if(j.state=="queued"||j.state=="transcribing"||j.state=="analyzing")throw new InvalidOperationException("Запись уже обрабатывается.");
        var nextPhase=j.phase=="transcript"&&j.transcript.Length>0?"full":j.phase;
        Save(j with {state="queued",error="",phase=nextPhase});_=Run(connections);
    }
    private static bool CredentialCompatible(Connection snapshot,Connection current)=>snapshot.provider==current.provider&&snapshot.kind==current.kind&&snapshot.auth==current.auth&&Uri.TryCreate(snapshot.endpoint.TrimEnd('/'),UriKind.Absolute,out var oldAddress)&&Uri.TryCreate(current.endpoint.TrimEnd('/'),UriKind.Absolute,out var newAddress)&&oldAddress.Equals(newAddress);
    internal async Task Run(Connections connections){
        await worker.WaitAsync();
        try{
            Job? job;
            while(!stopping&&(job=NextQueued())!=null){
                using var cancellation=new CancellationTokenSource();
                lock(cancellationGate){if(Get(job.id).state!="queued")continue;activeJobId=job.id;activeCancellation=cancellation;}
                try{
                    if(job.transfer=="sent")throw new InvalidOperationException("Тело запроса могло уйти, идентификатор шага не записан. Нужно решение: повтор может создать вторую платную операцию. Новый запрос не отправлен.");
                    RegulationStore.ValidateCallDate(job.regulationFrom,job.regulationUntil,job.callDate);
                    var pool=connections.Read();
                    if(job.transcript.Length==0){
                        var a=pool.Find(c=>c.id==job.audio.id);
                        if(a==null||!a.enabled||!a.approved||!a.verified)throw new InvalidOperationException("Подключение распознавания отключено, не проверено или разрешение отозвано.");
                        if(!CredentialCompatible(job.audio,a))throw new InvalidOperationException("Конфигурация распознавания изменилась. Старый снимок не совместим с новыми реквизитами; запрос не отправлен.");
                        AccessPolicy.DemandProcessing(job.audio.provider,job.audio.endpoint);
                        job=job with {state="transcribing"};Save(job);
                        var source=Path.Combine(AudioDirectory,job.file);
                        var media=await AudioConvert.EnsureContainer(job.audio with {secret=a.secret},source,cancellation.Token);
                        var recognition=await Connections.TranscribeDetailed(job.audio with {secret=a.secret},media,remote=>{job=job with{remoteId=remote,transfer="waiting"};Save(job);},job.remoteId,cancellation.Token,stage=>{job=job with{transfer=stage};Save(job);},job.duration);
                        if(string.IsNullOrWhiteSpace(recognition.text))throw new InvalidOperationException("Речь не распознана.");
                        job=job with {transcript=recognition.text,segments=recognition.segments,transfer="downloaded"};Save(job);
                    }
                    if(job.phase=="transcript"){job=job with{state="needs-analysis",error=""};Save(job);continue;}
                    var d=connections.Read().Find(c=>c.id==job.dialog.id);
                    if(d==null||!d.enabled||!d.approved||!d.verified)throw new InvalidOperationException("Разрешение на анализ отозвано или подключение больше не проверено.");
                    if(!CredentialCompatible(job.dialog,d))throw new InvalidOperationException("Конфигурация анализа изменилась во время распознавания. Новый ключ не отправлен по старому адресу.");
                    AccessPolicy.DemandProcessing(job.dialog.provider,job.dialog.endpoint);
                    job=job with {state="analyzing"};Save(job);
                    var promptReferences = ReferenceStore.ForPrompt(job.references, job.transcript, job.regulation);
                    var analysis=await Connections.Analyze(job.dialog with {secret=d.secret,textRoles=job.dialog.textRoles&&string.IsNullOrEmpty(job.transcriptReview)},job.transcript,job.regulation,cancellation.Token,job.segments,job.recordingCoverage,promptReferences,job.textRoleMarkup,markup=>{job=job with{textRoleMarkup=markup};Save(job);},roleReview:job.transcriptReview);
                    if (promptReferences != job.references)
                    {
                        var report = System.Text.Json.Nodes.JsonNode.Parse(analysis)!.AsObject();
                        report["warnings"]!.AsArray().Add("Большой справочник. Для анализа отобраны строки по совпадениям с текстом разговора и регламента. Часть значений могла не попасть в проверку.");
                        analysis = report.ToJsonString();
                    }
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
        var job=Get(id);
        if(Math.Abs(job.duration-duration)<0.01)return;
        var changed=job with{duration=duration,recordingCoverage=null};
        if(job.recordingCoverage!=null)changed=changed with{analysis="",review="",state="needs-analysis"};
        Save(changed);
    }
    public void ConfirmCoverage(string id,bool complete,bool transcriptComplete,string reason){
        var job=Get(id);
        if(job.state is "queued" or "transcribing" or "analyzing")throw new InvalidOperationException("Дождитесь остановки обработки.");
        if(string.IsNullOrWhiteSpace(job.transcript)||job.duration<=0||!double.IsFinite(job.duration))throw new InvalidOperationException("Нужны расшифровка и длительность записи.");
        if(string.IsNullOrWhiteSpace(reason)||reason.Length>10000)throw new InvalidOperationException("Укажите основание проверки записи и расшифровки.");
        SaveBatch(new[]{job with{recordingCoverage=new RecordingCoverage(complete,transcriptComplete,job.duration,Environment.UserName,reason.Trim(),DateTimeOffset.Now.ToString("O")),analysis="",review="",state="needs-analysis"}},auditAction:"Проверка полноты записи");
    }
    public object Versions(string id){
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT id,payload,created FROM versions WHERE jobId=$id ORDER BY id DESC";cmd.Parameters.AddWithValue("$id",id);
        using var reader=cmd.ExecuteReader();var result=new List<object>();while(reader.Read())result.Add(new{versionId=reader.GetInt64(0).ToString(),job=WithoutSecrets(JsonSerializer.Deserialize<Job>(reader.GetString(1))!),created=reader.GetString(2)});return result;
    }
    public void Correct(string id,string outcome,string reason)=>Correct(id,outcome,reason,null);
    public void Correct(string id,string outcome,string reason,bool? conflict){
        var job=Get(id);
        if(job.state!="ready")throw new InvalidOperationException("Дождитесь завершения анализа.");
        if(string.IsNullOrWhiteSpace(reason))throw new InvalidOperationException("Укажите основание ручной правки.");
        if(!CallClassification.ClientStatuses.Values.Concat(new[]{"Клиент согласился","Клиент ушёл","Требует проверки","Недостаточно данных"}).Contains(outcome))throw new InvalidOperationException("Неизвестный исход.");
        if(conflict==true&&outcome is not ("Клиент ушёл" or "Ушёл к конкуренту"))throw new InvalidOperationException("Признак конфликта сохраняется только вместе с исходом «Клиент ушёл».");
        if(conflict==true&&!TranscriptQuote(reason,job.transcript))throw new InvalidOperationException("Признак конфликта требует цитату клиента из расшифровки в кавычках «».");
        var review=System.Text.Json.Nodes.JsonNode.Parse(job.review.Length>0?job.review:"{}")!.AsObject();
        review["outcome"]=outcome;review["reason"]=reason.Trim();review["reviewer"]=Environment.UserName;review["created"]=DateTimeOffset.Now.ToString("O");
        if(conflict.HasValue)review["conflict"]=conflict.Value;
        SaveBatch(new[]{job with{review=review.ToJsonString()}},auditAction:"Правка исхода");
    }
    static bool TranscriptQuote(string reason,string transcript){
        var client=string.Join("\n",transcript.Replace("\r\n","\n").Split('\n').Where(ClientLine));
        if(client.Length==0)return false;
        for(var start=0;(start=reason.IndexOf('«',start))>=0;start++){
            var end=reason.IndexOf('»',start+1);if(end<0)break;
            var quote=reason.Substring(start+1,end-start-1).Trim();
            if(quote.Length>0&&client.Contains(quote,StringComparison.Ordinal))return true;
            start=end;
        }
        return false;
    }
    static bool ClientLine(string line){
        var text=line.Trim();
        var bracket=text.StartsWith('[')?text.IndexOf(']'):-1;
        if(bracket>=0&&bracket<text.Length-1)text=text[(bracket+1)..].TrimStart();
        return text.StartsWith("Клиент:",StringComparison.OrdinalIgnoreCase);
    }

    public void CorrectCheck(string id,string checkId,string completeness,string correctness,string reason){
        var job=Get(id);
        if(job.state!="ready")throw new InvalidOperationException("Дождитесь завершения анализа.");
        if(string.IsNullOrWhiteSpace(reason)||reason.Length>10000)throw new InvalidOperationException("Укажите основание правки (до 10 000 символов).");
        if(!new[]{"выполнено полностью","выполнено частично","не выполнено","не применимо","недостаточно данных","требует проверки"}.Contains(completeness)||!new[]{"соответствует справочнику","обнаружено несоответствие","несоответствие исправлено","не проверено","не применимо"}.Contains(correctness))throw new InvalidOperationException("Неизвестная оценка требования.");
        using var analysis=JsonDocument.Parse(job.analysis);
        if(!analysis.RootElement.GetProperty("checks").EnumerateArray().Any(c=>c.TryGetProperty("id",out var key)&&key.GetString()==checkId))throw new InvalidOperationException("Пункт проверки не найден в этой версии анализа.");
        var review=System.Text.Json.Nodes.JsonNode.Parse(job.review.Length>0?job.review:"{}")!.AsObject();
        var checks=review["checks"] as System.Text.Json.Nodes.JsonObject;
        if(checks==null){checks=new();review["checks"]=checks;}
        checks[checkId]=JsonSerializer.SerializeToNode(new{completeness,correctness,reason=reason.Trim(),reviewer=Environment.UserName,created=DateTimeOffset.Now.ToString("O")});
        SaveBatch(new[]{job with{review=review.ToJsonString()}},auditAction:"Правка требования");
    }

    public void MarkTranscript(string id,Dictionary<int,string> roles,string reason){
        var job=Get(id);
        if(job.transcript.Length==0||job.state=="queued"||job.state=="transcribing"||job.state=="analyzing")throw new InvalidOperationException("Сначала завершите текущую обработку.");
        if(string.IsNullOrWhiteSpace(reason))throw new InvalidOperationException("Укажите основание разметки участников.");
        var original=job.originalTranscript.Length>0?job.originalTranscript:job.transcript;
        var marked=TranscriptMarkup.Apply(original,roles);
        if(marked==job.transcript)throw new InvalidOperationException("Разметка не изменилась.");
        var review=JsonSerializer.Serialize(new{roles,reason,reviewer=Environment.UserName,created=DateTimeOffset.Now.ToString("O")});
        var updated=job with{originalTranscript=original,transcript=marked,segments=TranscriptMarkup.ApplyRoles(job.segments,roles),transcriptVersion=job.transcriptVersion+1,transcriptReview=review,textRoleMarkup="",analysis="",review="",recordingCoverage=null,state="needs-analysis",error=""};
        using(var db=Open()){
            EnsureActivity(db);
            using var transaction=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=transaction;
            cmd.CommandText="CREATE TABLE IF NOT EXISTS transcript_versions(jobId TEXT NOT NULL,version INTEGER NOT NULL,payload TEXT NOT NULL,PRIMARY KEY(jobId,version)); INSERT OR IGNORE INTO transcript_versions(jobId,version,payload) VALUES($id,$version,$payload)";
            cmd.Parameters.AddWithValue("$id",job.id);cmd.Parameters.AddWithValue("$version",job.transcriptVersion);cmd.Parameters.AddWithValue("$payload",JsonSerializer.Serialize(job));cmd.ExecuteNonQuery();
            cmd.Parameters["$version"].Value=updated.transcriptVersion;cmd.Parameters["$payload"].Value=JsonSerializer.Serialize(updated);cmd.ExecuteNonQuery();
            cmd.CommandText="UPDATE jobs SET payload=$payload WHERE id=$id";cmd.ExecuteNonQuery();AppendActivity(db,transaction,"Разметка участников",job.id);transaction.Commit();
        }
        Changed?.Invoke();
    }
    public void Reanalyze(string id,string dialogId,Connections connections,string regulationId=""){
        var job=Get(id);
        var dialog=connections.Read().Find(c=>c.id==dialogId&&c.kind=="dialog"&&c.enabled&&c.verified&&c.approved)??throw new InvalidOperationException("Выберите проверенное и разрешённое подключение анализа.");
        if(job.transcript.Length==0||job.state=="transcribing"||job.state=="analyzing"||job.state=="queued")throw new InvalidOperationException("Сначала завершите текущую обработку.");
        if(regulationId.Length>0){
            var rules=new RegulationStore().List().Find(r=>r.id==regulationId&&!r.archived)??throw new InvalidOperationException("Выберите доступную версию регламента.");
            RegulationStore.ValidateCallDate(rules,job.callDate);
            job=job with{regulationId=rules.id,regulation=rules.text,regulationName=rules.name,regulationVersion=rules.version,regulationHash=rules.hash,regulationFrom=rules.effectiveFrom,regulationUntil=rules.effectiveUntil};
        }
        Save(job with{state="queued",analysis="",review="",error="",dialog=dialog with{secret=""},references=JsonSerializer.Serialize(new ReferenceStore().Snapshot(job.callDate.Length>0?job.callDate:job.created,job.regulationId)),phase="full"});_=Run(connections);
    }
    public object Export(){
        var picker=new Microsoft.Win32.SaveFileDialog{Filter="JSON с результатами|*.json",FileName="SkyInsight-results.json"};
        if(picker.ShowDialog()!=true)return new{cancelled=true};
        var all=List();
        var rows=all.Where(job=>!job.trial&&job.state=="ready"&&job.analysis.Length>0).Select(job=>WithoutSecrets(job) with{transcript="",originalTranscript="",segments="[]",regulation="",textRoleMarkup=""}).ToList();
        if(all.Count>0&&rows.Count==0)throw new InvalidOperationException("Нет завершённых звонков для выгрузки. Пробные и незавершённые записи не выгружаются.");
        File.WriteAllText(picker.FileName,JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));
        RecordActivity("JSON",null,null);
        return new{message=all.Count==rows.Count?"Результаты экспортированы.":$"Результаты экспортированы. Незавершённые и пробные не включены: {all.Count-rows.Count}."};
    }

    public record ExportItem(string id, string version, string person, string title, string date,
        double duration, string outcome, IReadOnlyList<JobOperatorTag> tags, bool previous);

    public List<ExportItem> ExportItems(Dictionary<string,string>? history = null)
    {
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE INDEX IF NOT EXISTS versions_job_position ON versions(jobId,id);
            WITH candidates AS (
                SELECT j.id, j.rowid AS position, v.id AS version, coalesce(v.payload,j.payload) AS data,
                       json_extract(j.payload,'$.duration') AS duration, json_extract(j.payload,'$.state') AS state
                FROM jobs j LEFT JOIN versions v ON v.jobId=j.id AND v.id=(
                    SELECT max(id) FROM versions WHERE jobId=j.id AND
                    ($history IS NULL OR id=(SELECT value FROM json_each($history) WHERE key=j.id)))
                WHERE coalesce(json_extract(j.payload,'$.trial'),0)=0
                AND ($history IS NULL OR j.id IN (SELECT key FROM json_each($history)))
            )
            SELECT id,CAST(version AS TEXT),json_extract(data,'$.person'),json_extract(data,'$.title'),
                json_extract(data,'$.callDate'),json_extract(data,'$.created'),duration,
                json_extract(data,'$.analysis'),json_extract(data,'$.review'),state
            FROM candidates
            WHERE version IS NOT NULL OR ($history IS NULL AND state='ready' AND length(json_extract(data,'$.analysis'))>0)
            ORDER BY position DESC
            """;
        cmd.Parameters.AddWithValue("$history", history is { Count: > 0 } ? JsonSerializer.Serialize(history) : DBNull.Value);
        using var reader = cmd.ExecuteReader();
        var rows = new List<ExportItem>();
        while (reader.Read())
        {
            using var analysis = ParseJson(ReadText(reader, 7));
            using var review = ParseJson(ReadText(reader, 8));
            var outcome = FirstText(review.RootElement, "outcome") ?? FirstText(analysis.RootElement, "clientStatus")
                ?? FirstText(analysis.RootElement, "outcome") ?? "Не определён";
            rows.Add(new ExportItem(ReadText(reader, 0), ReadText(reader, 1), ReadText(reader, 2), ReadText(reader, 3),
                Day(ReadText(reader, 4), ReadText(reader, 5)), ReadNumber(reader, 6), outcome,
                OperatorTags(analysis.RootElement), ReadText(reader, 9) != "ready"));
        }
        return rows;
    }

    public static object ExportPage(List<ExportItem> rows, JsonElement query)
    {
        const int size = 50;
        HashSet<string> Values(string key) => query.TryGetProperty(key, out var value)
            ? value.Deserialize<HashSet<string>>() ?? new() : new();
        var people = Values("people");
        var tags = Values("tags");
        var selected = Values("selected");
        var onlySelected = query.TryGetProperty("onlySelected", out var only) && only.GetBoolean();
        var search = Text(query, "search").Trim();
        var from = Text(query, "from");
        var to = Text(query, "to");
        var outcome = Text(query, "outcome");
        var filtered = rows.Where(row => onlySelected ? selected.Contains(row.id) :
            (from == "" || string.CompareOrdinal(row.date, from) >= 0) &&
            (to == "" || string.CompareOrdinal(row.date, to) <= 0) &&
            (outcome == "" || row.outcome == outcome) &&
            (people.Count == 0 || people.Contains(row.person)) &&
            (tags.Count == 0 || row.tags.Any(t => tags.Contains(t.code))) &&
            (row.person.Contains(search, StringComparison.OrdinalIgnoreCase) ||
             row.title.Contains(search, StringComparison.OrdinalIgnoreCase))).ToList();
        var pages = Math.Max(1, (filtered.Count + size - 1) / size);
        var page = Math.Clamp(query.TryGetProperty("page", out var number) ? number.GetInt32() : 1, 1, pages);
        bool all = query.TryGetProperty("all", out var flag) && flag.GetBoolean();
        return new {
            page, pages, total = filtered.Count, matched = filtered.Count(r => selected.Contains(r.id)),
            items = filtered.Skip((page - 1) * size).Take(size),
            ids = all ? filtered.Select(r => r.id) : null,
            choices = query.TryGetProperty("start", out var start) && start.GetBoolean() ? new {
                people = rows.Select(r => r.person).Distinct().Order(),
                outcomes = rows.Select(r => r.outcome).Distinct().Order(),
                tags = rows.SelectMany(r => r.tags).DistinctBy(t => t.code).OrderBy(t => t.label)
            } : null
        };
    }

    int lastReportSkipped;
    public List<ReportVersion> ReportRows(string[]? ids=null,Dictionary<string,string>? selectedVersions=null,CancellationToken token=default){
        var result=new List<ReportVersion>();
        using var db=Open();using var transaction=db.BeginTransaction(deferred:true);
        var jobs=new List<Job>();
        using(var query=db.CreateCommand()){query.Transaction=transaction;query.CommandText=ids==null?"SELECT payload FROM jobs ORDER BY rowid DESC":"SELECT payload FROM jobs WHERE id IN (SELECT value FROM json_each($ids)) ORDER BY rowid DESC";if(ids!=null)query.Parameters.AddWithValue("$ids",JsonSerializer.Serialize(ids));using var reader=query.ExecuteReader();while(reader.Read()){token.ThrowIfCancellationRequested();var job=WithoutSecrets(JsonSerializer.Deserialize<Job>(reader.GetString(0))!);jobs.Add(job);}}
        if(ids!=null&&ids.Distinct().Count()!=jobs.Count)throw new InvalidOperationException("Часть выбранных звонков уже отсутствует. Обновите список перед экспортом.");
        lastReportSkipped=0;
        foreach(var job in jobs){
            token.ThrowIfCancellationRequested();
            if(job.trial){lastReportSkipped++;continue;}
            using var cmd=db.CreateCommand();cmd.Transaction=transaction;
            var historical=selectedVersions!=null&&selectedVersions.TryGetValue(job.id,out var selected)?selected:null;
            cmd.CommandText=historical==null?"SELECT id,payload,created FROM versions WHERE jobId=$job ORDER BY id DESC LIMIT 1":"SELECT id,payload,created FROM versions WHERE jobId=$job AND id=$version";
            cmd.Parameters.AddWithValue("$job",job.id);if(historical!=null)cmd.Parameters.AddWithValue("$version",historical);
            using var reader=cmd.ExecuteReader();
            if(reader.Read()){var snapshot=WithoutSecrets(JsonSerializer.Deserialize<Job>(reader.GetString(1))!);result.Add(new(snapshot with{duration=job.duration>0?job.duration:snapshot.duration},reader.GetInt64(0).ToString(),reader.GetString(2)));}
            else if(historical!=null)throw new InvalidOperationException("Выбранная версия анализа не найдена.");
            else if(job.state!="ready"||job.analysis.Length==0)lastReportSkipped++;
            else result.Add(new(job,"",""));
        }
        if(jobs.Count>0&&result.Count==0)throw new InvalidOperationException("Нет завершённых звонков для отчёта. Пробные и незавершённые записи не выгружаются.");
        transaction.Commit();return result;
    }
    public string? LastWorkbook { get; private set; }

    public async Task<object> ExportXlsx(string[]? ids=null,Dictionary<string,string>? versions=null,CancellationToken token=default, HashSet<string>? sections=null){
        if(ids!=null&&ids.Length==0)throw new InvalidOperationException("Нет выбранных звонков.");
        var picker=new Microsoft.Win32.SaveFileDialog{Filter="Excel|*.xlsx",FileName="SkyInsight-results.xlsx"};
        if(picker.ShowDialog()!=true)return new{cancelled=true};
        var file=picker.FileName;
        var count=await Task.Run(()=>{var rows=ReportRows(ids,versions,token);ReportWriter.Write(file,rows,token,sections);return rows.Count;},token);
        LastWorkbook = file;
        RecordActivity("Excel",ids is {Length:1}?ids[0]:null,null);
        var note=lastReportSkipped>0?$" Незавершённые и пробные не включены: {lastReportSkipped}.":"";
        return new{count, name=Path.GetFileName(file), message=(RecordExport("XLSX",count)?"Отчёт XLSX сохранён.":"Отчёт XLSX сохранён, но журнал экспорта недоступен.")+note};
    }
    internal void WriteXlsx(string fileName,string[]? ids=null,Dictionary<string,string>? versions=null,CancellationToken token=default)=>ReportWriter.Write(fileName,ReportRows(ids,versions,token),token);


    private static void AppendActivity(SqliteConnection db,SqliteTransaction transaction,string action,string jobId){
        using var cmd=db.CreateCommand();cmd.Transaction=transaction;
        cmd.CommandText="INSERT INTO activity_log(created,actor,action,jobId,detail) VALUES($created,$actor,$action,$jobId,NULL)";
        cmd.Parameters.AddWithValue("$created",DateTimeOffset.Now.ToString("O"));cmd.Parameters.AddWithValue("$actor",Environment.UserName);cmd.Parameters.AddWithValue("$action",action);cmd.Parameters.AddWithValue("$jobId",jobId);cmd.ExecuteNonQuery();
    }
    public void RecordActivity(string action,string? jobId,string? detail){
        if(action is not ("Открытие карточки" or "PDF" or "Excel" or "JSON" or "Резервная копия" or "Восстановление" or "Проверка полноты записи"))throw new InvalidOperationException("Неизвестное действие журнала.");
        jobId=string.IsNullOrWhiteSpace(jobId)?null:jobId.Trim();
        detail=string.IsNullOrWhiteSpace(detail)?null:detail.Trim();
        if(jobId is {Length:>80}||detail is {Length:>80})throw new InvalidOperationException("Деталь журнала длиннее короткой подписи.");
        var probe=(action+"\n"+(jobId??"")+"\n"+(detail??"")).ToLowerInvariant();
        if(probe.Contains("credentials.dat")||probe.Contains("api_key")||probe.Contains("access_token")||probe.Contains("bearer "))throw new InvalidOperationException("В журнал нельзя записывать секрет или путь к ключу.");
        using var db=Open();EnsureActivity(db);using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO activity_log(created,actor,action,jobId,detail) VALUES($created,$actor,$action,$jobId,$detail)";
        cmd.Parameters.AddWithValue("$created",DateTimeOffset.Now.ToString("O"));cmd.Parameters.AddWithValue("$actor",Environment.UserName);cmd.Parameters.AddWithValue("$action",action);cmd.Parameters.AddWithValue("$jobId",(object?)jobId??DBNull.Value);cmd.Parameters.AddWithValue("$detail",(object?)detail??DBNull.Value);cmd.ExecuteNonQuery();
    }
    public void RecordOpen(string? jobId){
        jobId=jobId?.Trim()??"";
        Get(jobId);
        RecordActivity("Открытие карточки",jobId,null);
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
            using var db=new SqliteConnection("Data Source="+snapshot+";Mode=ReadOnly;Pooling=False");db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT DISTINCT json_extract(payload,'$.file') FROM jobs";
            using var reader=cmd.ExecuteReader();while(reader.Read()){var file=ReadText(reader,0);if(file!=Path.GetFileName(file)||file.Contains('/')||file.Contains('\\'))throw new InvalidOperationException("Недопустимый путь аудио.");var path=Path.Combine(AudioDirectory,file);if(File.Exists(path))zip.CreateEntryFromFile(path,"Audio/"+file,CompressionLevel.NoCompression);}
            if(Directory.Exists(RegulationStore.DirectoryPath))foreach(var file in Directory.GetFiles(RegulationStore.DirectoryPath))zip.CreateEntryFromFile(file,"Regulations/"+Path.GetFileName(file),CompressionLevel.Optimal);
            if(File.Exists(RetentionStore.DeletionLedger))zip.CreateEntryFromFile(RetentionStore.DeletionLedger,"retention-deletions.jsonl",CompressionLevel.Optimal);
            var entry=zip.CreateEntry("README.txt");using(var writer=new StreamWriter(entry.Open()))writer.Write("Sky Insight: согласованный снимок SQLite и оригиналы аудио. Ключи не включены. После восстановления настройте подключения под своей учётной записью Windows.");
            zip.Dispose();File.Move(target+".tmp",target,true);
            return ("Создана копия базы и оригиналов аудио. Ключи не включены.",name);
        }finally{if(File.Exists(snapshot))File.Delete(snapshot);}
    }
    internal static long ValidateArchive(ZipArchive zip,long freeBytes){
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=0;
        foreach(var entry in zip.Entries){
            if(!names.Add(entry.FullName))throw new InvalidOperationException("Архив содержит повторяющиеся имена файлов.");
            var included=entry.FullName is "skyinsight.db" or "retention-deletions.jsonl"||entry.FullName.StartsWith("Audio/",StringComparison.Ordinal)||entry.FullName.StartsWith("Regulations/",StringComparison.Ordinal);
            if(!included)continue;
            var name=entry.FullName.Contains('/')?entry.FullName[(entry.FullName.IndexOf('/')+1)..]:entry.FullName;
            if(name.Length==0&&entry.Length==0)continue;
            if(name.Length==0||name!=Path.GetFileName(name)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.Contains('/')||name.Contains('\\'))throw new InvalidOperationException("Недопустимый путь в архиве.");
            try{total=checked(total+entry.Length);}catch(OverflowException){throw new InvalidOperationException("Некорректный распакованный размер архива.");}
        }
        if(zip.GetEntry("skyinsight.db")==null)throw new InvalidOperationException("В архиве нет базы Sky Insight.");
        const long margin=64L*1024*1024;if(freeBytes<margin||total>freeBytes-margin)throw new InvalidOperationException("Недостаточно свободного места для распаковки и восстановления.");return total;
    }
    internal static void ValidateRestoredFiles(string source,string destination,ISet<string>? excluded=null){
        if(!Directory.Exists(source))return;
        var files=Directory.GetFiles(source).Where(file=>excluded==null||!excluded.Contains(Path.GetFileName(file))).ToArray();
        foreach(var file in files){
            var target=Path.Combine(destination,Path.GetFileName(file));if(!File.Exists(target))continue;
            using var incoming=File.OpenRead(file);using var current=File.OpenRead(target);
            if(!SHA256.HashData(incoming).AsSpan().SequenceEqual(SHA256.HashData(current)))throw new InvalidOperationException("Содержимое одноимённого файла отличается. Восстановление остановлено до замены базы.");
        }
    }
    internal static void CopyRestoredFiles(string source,string destination,ISet<string>? excluded=null){
        ValidateRestoredFiles(source,destination,excluded);
        if(!Directory.Exists(source))return;
        Directory.CreateDirectory(destination);
        var created=new List<string>();
        try{
            foreach(var file in Directory.GetFiles(source).Where(file=>excluded==null||!excluded.Contains(Path.GetFileName(file)))){
                var target=Path.Combine(destination,Path.GetFileName(file));if(File.Exists(target))continue;
                using var input=File.OpenRead(file);
                using var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                created.Add(target);input.CopyTo(output);output.Flush(true);
            }
        }catch{
            foreach(var target in created){try{File.Delete(target);}catch{/* Preserve original error; files can be retried on the next restore. */}}
            throw;
        }
    }

    public object Restore(){
        if(worker.CurrentCount==0)throw new InvalidOperationException("Дождитесь завершения обработки перед восстановлением.");
        var picker=new Microsoft.Win32.OpenFileDialog{Filter="Резервная копия Sky Insight|*.zip"};
        if(picker.ShowDialog()!=true)return new{cancelled=true};
        if(System.Windows.MessageBox.Show("Восстановить базу и аудио из выбранной копии? Текущие данные будут предварительно сохранены в отдельный архив.","Восстановление Sky Insight",System.Windows.MessageBoxButton.YesNo,System.Windows.MessageBoxImage.Question)!=System.Windows.MessageBoxResult.Yes)return new{cancelled=true};
        var temporary=Path.Combine(DataDirectory,"Restore-"+Guid.NewGuid());Directory.CreateDirectory(temporary);
        try{
            using(var zip=ZipFile.OpenRead(picker.FileName)){
                ValidateArchive(zip,new DriveInfo(Path.GetPathRoot(temporary)!).AvailableFreeSpace);
                var ledger=zip.GetEntry("retention-deletions.jsonl");if(ledger!=null){if(ledger.Length>10*1024*1024)throw new InvalidOperationException("Журнал удалений в архиве слишком большой.");ledger.ExtractToFile(Path.Combine(temporary,"retention-deletions.jsonl"));}
                var database=zip.GetEntry("skyinsight.db")??throw new InvalidOperationException("В архиве нет базы Sky Insight.");
                database.ExtractToFile(Path.Combine(temporary,"skyinsight.db"));
                foreach(var entry in zip.Entries.Where(e=>e.FullName.StartsWith("Audio/",StringComparison.Ordinal)||e.FullName.StartsWith("Regulations/",StringComparison.Ordinal))){
                    var category=entry.FullName.StartsWith("Audio/")?"Audio":"Regulations";var name=entry.FullName.Substring(category.Length+1);if(name.Length==0)continue;
                    if(name!=Path.GetFileName(name)||name.Contains('\\')||name.Contains('/'))throw new InvalidOperationException("Недопустимый путь в архиве.");
                    Directory.CreateDirectory(Path.Combine(temporary,category));entry.ExtractToFile(Path.Combine(temporary,category,name));
                }
            }
            using(var check=new SqliteConnection("Data Source="+Path.Combine(temporary,"skyinsight.db")+";Pooling=False")){check.Open();using var cmd=check.CreateCommand();cmd.CommandText="PRAGMA integrity_check";if((string?)cmd.ExecuteScalar()!="ok")throw new InvalidOperationException("Копия базы повреждена.");cmd.CommandText="SELECT payload FROM jobs";using var reader=cmd.ExecuteReader();while(reader.Read()){var job=JsonSerializer.Deserialize<Job>(reader.GetString(0))??throw new InvalidOperationException("Неверный формат записи.");if(job.file!=Path.GetFileName(job.file))throw new InvalidOperationException("Неверный путь аудио.");}}
            RetentionStore.MergeDeletionLedger(Path.Combine(temporary,"retention-deletions.jsonl"));
            var excludedAudio=RetentionStore.SanitizeRestored(Path.Combine(temporary,"skyinsight.db"));
            RetentionStore.MergePendingCleanup(Path.Combine(DataDirectory,"skyinsight.db"),Path.Combine(temporary,"skyinsight.db"));
            var safety=CreateBackup();
            ValidateRestoredFiles(Path.Combine(temporary,"Audio"),AudioDirectory,excludedAudio);
            ValidateRestoredFiles(Path.Combine(temporary,"Regulations"),RegulationStore.DirectoryPath);
            CopyRestoredFiles(Path.Combine(temporary,"Audio"),AudioDirectory,excludedAudio);
            CopyRestoredFiles(Path.Combine(temporary,"Regulations"),RegulationStore.DirectoryPath);
            using(var source=new SqliteConnection("Data Source="+Path.Combine(temporary,"skyinsight.db")+";Pooling=False")){source.Open();using var destination=Open();source.BackupDatabase(destination);}
            new RetentionStore().CleanFiles();
            Recover();RecordActivity("Резервная копия",null,safety.name);RecordActivity("Восстановление",null,null);Changed?.Invoke();return new{message="База и аудио восстановлены. Проверьте подключения перед повторной обработкой."};
        }finally{if(Directory.Exists(temporary))Directory.Delete(temporary,true);}
    }
}
