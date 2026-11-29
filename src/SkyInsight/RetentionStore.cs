using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.Sqlite;
namespace SkyInsight;
public sealed record RetentionPolicy(int? callDays,string reason,string actor,string created,int? backupDays=null,int? auditDays=null);
public sealed record RetentionCandidate(string id,string title,string created,string state);
public sealed record RetentionPreview(RetentionPolicy policy,string cutoff,IReadOnlyList<RetentionCandidate> calls,StorageRetentionPreview? storage=null);
public sealed record ExpiredBackup(string file,string modified);
public sealed record ExpiredAudit(string table,long id);
public sealed record StorageRetentionPreview(string asOf,IReadOnlyList<ExpiredBackup> backups,IReadOnlyList<ExpiredAudit> audit);
public sealed class RetentionStore
{
    private SqliteConnection Open(){
        Directory.CreateDirectory(JobStore.DataDirectory);
        var db=new SqliteConnection("Data Source="+Path.Combine(JobStore.DataDirectory,"skyinsight.db"));db.Open();
        using var cmd=db.CreateCommand();cmd.CommandText="CREATE TABLE IF NOT EXISTS retention_policy(id INTEGER PRIMARY KEY CHECK(id=1),payload TEXT NOT NULL); CREATE TABLE IF NOT EXISTS retention_policy_history(id INTEGER PRIMARY KEY,payload TEXT NOT NULL)";cmd.ExecuteNonQuery();return db;
    }
    public RetentionPolicy Read(){using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT payload FROM retention_policy WHERE id=1";return cmd.ExecuteScalar() is string json?JsonSerializer.Deserialize<RetentionPolicy>(json)!:new(null,"","","");}
    public RetentionPolicy Save(int? days,string reason,int? backupDays=null,int? auditDays=null){
        if(new[]{days,backupDays,auditDays}.Any(value=>value is <1 or >36500))throw new InvalidOperationException("Срок хранения должен быть от 1 до 36500 дней либо не задан.");
        if(string.IsNullOrWhiteSpace(reason)||reason.Length>10000)throw new InvalidOperationException("Укажите основание политики хранения.");
        var policy=new RetentionPolicy(days,reason.Trim(),Environment.UserName,DateTimeOffset.Now.ToString("O"),backupDays,auditDays);
        using var db=Open();using var transaction=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=transaction;
        cmd.CommandText="INSERT INTO retention_policy(id,payload) VALUES(1,$payload) ON CONFLICT(id) DO UPDATE SET payload=$payload; INSERT INTO retention_policy_history(payload) VALUES($payload)";cmd.Parameters.AddWithValue("$payload",JsonSerializer.Serialize(policy));cmd.ExecuteNonQuery();
        cmd.Parameters.Clear();cmd.CommandText="CREATE TABLE IF NOT EXISTS activity_log(id INTEGER PRIMARY KEY,created TEXT NOT NULL,actor TEXT NOT NULL,action TEXT NOT NULL,jobId TEXT,detail TEXT)";cmd.ExecuteNonQuery();
        cmd.CommandText="INSERT INTO activity_log(created,actor,action,detail) VALUES($created,$actor,'Изменение политики хранения',$detail)";cmd.Parameters.AddWithValue("$created",policy.created);cmd.Parameters.AddWithValue("$actor",policy.actor);cmd.Parameters.AddWithValue("$detail",JsonSerializer.Serialize(new{policy.callDays,policy.backupDays,policy.auditDays}));cmd.ExecuteNonQuery();
        transaction.Commit();return policy;
    }
    public RetentionPreview Preview(DateTimeOffset now)=>PreviewCalls(now) with{storage=PreviewStorage(now)};
    private RetentionPreview PreviewCalls(DateTimeOffset now){
        var policy=Read();var calls=new List<RetentionCandidate>();if(policy.callDays==null)return new(policy,"",calls);
        var cutoff=now.AddDays(-policy.callDays.Value);
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT name FROM sqlite_master WHERE type='table' AND name='jobs'";if(cmd.ExecuteScalar()==null)return new(policy,cutoff.ToString("O"),calls);
        cmd.CommandText="SELECT id,json_extract(payload,'$.title'),json_extract(payload,'$.created'),json_extract(payload,'$.state') FROM jobs WHERE coalesce(json_extract(payload,'$.state'),'') NOT IN ('queued','transcribing','analyzing') ORDER BY rowid";
        using var reader=cmd.ExecuteReader();while(reader.Read()){
            var created=reader.IsDBNull(2)?"":reader.GetString(2);
            if(DateTimeOffset.TryParse(created,out var stamp)&&stamp<cutoff)calls.Add(new(reader.GetString(0),reader.IsDBNull(1)?"":reader.GetString(1),created,reader.IsDBNull(3)?"":reader.GetString(3)));
        }
        return new(policy,cutoff.ToString("O"),calls);
    }
    private StorageRetentionPreview PreviewStorage(DateTimeOffset now){
        var policy=Read();var backups=new List<ExpiredBackup>();var audit=new List<ExpiredAudit>();var folder=Path.Combine(JobStore.DataDirectory,"Backups");
        if(policy.backupDays.HasValue&&Directory.Exists(folder))foreach(var file in new DirectoryInfo(folder).EnumerateFiles().OrderBy(file=>file.Name))if((file.Extension==".zip"||file.Extension==".db")&&file.LastWriteTimeUtc<now.UtcDateTime.AddDays(-policy.backupDays.Value))backups.Add(new(file.Name,file.LastWriteTimeUtc.ToString("O")));
        if(policy.auditDays.HasValue){using var db=Open();using var cmd=db.CreateCommand();foreach(var table in new[]{"activity_log","export_log"}){
            cmd.CommandText="SELECT count(*) FROM sqlite_master WHERE type='table' AND name=$table";cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$table",table);if(Convert.ToInt32(cmd.ExecuteScalar())==0)continue;
            cmd.CommandText="SELECT id,created FROM "+table+" ORDER BY id";cmd.Parameters.Clear();using var reader=cmd.ExecuteReader();while(reader.Read())if(DateTimeOffset.TryParse(reader.GetString(1),out var created)&&created<now.AddDays(-policy.auditDays.Value))audit.Add(new(table,reader.GetInt64(0)));
        }}
        return new(now.ToString("O"),backups,audit);
    }
    public void DeleteCall(string id){
        var job=new JobStore().Get(id);if(job.state is "queued" or "transcribing" or "analyzing")throw new InvalidOperationException("Сначала остановите обработку записи.");
        using var db=Open();using var transaction=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=transaction;
        cmd.CommandText="CREATE TABLE IF NOT EXISTS retention_files(file TEXT PRIMARY KEY); CREATE TABLE IF NOT EXISTS retention_deleted(id TEXT PRIMARY KEY,created TEXT NOT NULL); CREATE TABLE IF NOT EXISTS activity_log(id INTEGER PRIMARY KEY,created TEXT NOT NULL,actor TEXT NOT NULL,action TEXT NOT NULL,jobId TEXT,detail TEXT)";cmd.ExecuteNonQuery();
        RememberDeleted(new[]{new RetentionCandidate(job.id,job.title,job.created,job.state)});
        if(!string.IsNullOrWhiteSpace(job.file)){
            if(job.file!=Path.GetFileName(job.file)||job.file.Contains('/')||job.file.Contains('\\'))throw new InvalidOperationException("Недопустимый путь аудио.");
            foreach(var file in new[]{job.file,Path.GetFileNameWithoutExtension(job.file)+".prepared.wav",Path.GetFileNameWithoutExtension(job.file)+".prepared.ogg"}){cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$file",file);cmd.CommandText="INSERT OR IGNORE INTO retention_files(file) VALUES($file)";cmd.ExecuteNonQuery();}
        }
        foreach(var table in new[]{"versions","transcript_versions","job_list","job_list_dirty"}){
            cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$table",table);cmd.CommandText="SELECT count(*) FROM sqlite_master WHERE type='table' AND name=$table";if(Convert.ToInt32(cmd.ExecuteScalar())==0)continue;
            cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$id",id);cmd.CommandText="DELETE FROM "+table+" WHERE "+(table.StartsWith("job_list")?"id":"jobId")+"=$id";cmd.ExecuteNonQuery();
        }
        cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$created",DateTimeOffset.Now.ToString("O"));cmd.Parameters.AddWithValue("$actor",Environment.UserName);cmd.CommandText="DELETE FROM jobs WHERE id=$id; INSERT OR REPLACE INTO retention_deleted(id,created) VALUES($id,$created); INSERT INTO activity_log(created,actor,action,jobId) VALUES($created,$actor,'Удаление проверки',$id)";cmd.ExecuteNonQuery();transaction.Commit();CleanFiles();
    }
    public int Delete(RetentionPreview confirmed){
        if(confirmed.storage==null)throw new InvalidOperationException("Повторите предварительный просмотр хранения.");
        using var db=Open();using var transaction=db.BeginTransaction();
        var current=Preview(DateTimeOffset.Parse(confirmed.storage.asOf));
        if(JsonSerializer.Serialize(current)!=JsonSerializer.Serialize(confirmed))throw new InvalidOperationException("Список или политика изменились. Повторите предварительный просмотр.");
        using var cmd=db.CreateCommand();cmd.Transaction=transaction;
        cmd.CommandText="CREATE TABLE IF NOT EXISTS retention_backup_files(file TEXT PRIMARY KEY); CREATE TABLE IF NOT EXISTS retention_files(file TEXT PRIMARY KEY); CREATE TABLE IF NOT EXISTS retention_deleted(id TEXT PRIMARY KEY,created TEXT NOT NULL); CREATE TABLE IF NOT EXISTS activity_log(id INTEGER PRIMARY KEY,created TEXT NOT NULL,actor TEXT NOT NULL,action TEXT NOT NULL,jobId TEXT,detail TEXT)";cmd.ExecuteNonQuery();
        RememberDeleted(confirmed.calls);
        foreach(var call in confirmed.calls){
            cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$id",call.id);
            cmd.CommandText="SELECT json_extract(payload,'$.file') FROM jobs WHERE id=$id";
            var file=cmd.ExecuteScalar() as string;
            if(!string.IsNullOrWhiteSpace(file)){
                if(file!=Path.GetFileName(file)||file.Contains('/')||file.Contains('\\'))throw new InvalidOperationException("Недопустимый путь аудио.");
                foreach(var name in new[]{file,Path.GetFileNameWithoutExtension(file)+".prepared.wav",Path.GetFileNameWithoutExtension(file)+".prepared.ogg"}){
                    cmd.CommandText="INSERT OR IGNORE INTO retention_files(file) VALUES($file)";cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$file",name);cmd.ExecuteNonQuery();
                }
            }
            foreach(var table in new[]{"versions","transcript_versions"}){
                cmd.Parameters.Clear();cmd.CommandText="SELECT count(*) FROM sqlite_master WHERE type='table' AND name=$table";cmd.Parameters.AddWithValue("$table",table);
                if(Convert.ToInt32(cmd.ExecuteScalar())==0)continue;
                cmd.CommandText="DELETE FROM "+table+" WHERE jobId=$id";cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$id",call.id);cmd.ExecuteNonQuery();
            }
            cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$id",call.id);cmd.Parameters.AddWithValue("$created",DateTimeOffset.Now.ToString("O"));
            cmd.Parameters.AddWithValue("$actor",Environment.UserName);
            cmd.CommandText="INSERT INTO activity_log(created,actor,action,jobId,detail) VALUES($created,$actor,'Удаление по сроку',$id,NULL); INSERT OR REPLACE INTO retention_deleted(id,created) VALUES($id,$created); DELETE FROM jobs WHERE id=$id";cmd.ExecuteNonQuery();
        }
        foreach(var file in confirmed.storage.backups){cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$file",file.file);cmd.CommandText="INSERT OR IGNORE INTO retention_backup_files(file) VALUES($file)";cmd.ExecuteNonQuery();}
        foreach(var table in new[]{"activity_log","export_log"}){
            var ids=confirmed.storage.audit.Where(row=>row.table==table).Select(row=>row.id).ToArray();if(ids.Length==0)continue;
            cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$ids",JsonSerializer.Serialize(ids));cmd.CommandText="DELETE FROM "+table+" WHERE id IN (SELECT value FROM json_each($ids))";cmd.ExecuteNonQuery();
        }
        cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$created",DateTimeOffset.Now.ToString("O"));cmd.Parameters.AddWithValue("$actor",Environment.UserName);cmd.Parameters.AddWithValue("$detail",JsonSerializer.Serialize(new{calls=confirmed.calls.Count,backups=confirmed.storage.backups.Count,audit=confirmed.storage.audit.Count}));
        cmd.CommandText="INSERT INTO activity_log(created,actor,action,detail) VALUES($created,$actor,'Очистка по политике хранения',$detail)";cmd.ExecuteNonQuery();
        transaction.Commit();CleanFiles();return confirmed.calls.Count;
    }
    private static string AudioFamily(string file){var name=Path.GetFileNameWithoutExtension(file);return name.EndsWith(".prepared",StringComparison.OrdinalIgnoreCase)?name[..^9]:name;}
    public int CleanFiles(){
        using var db=Open();using var transaction=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=transaction;cmd.CommandText="CREATE TABLE IF NOT EXISTS retention_files(file TEXT PRIMARY KEY)";cmd.ExecuteNonQuery();
        cmd.CommandText="SELECT file FROM retention_files";var names=new List<string>();using(var reader=cmd.ExecuteReader())while(reader.Read())names.Add(reader.GetString(0));
        var referenced=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var table in new[]{"jobs","versions","transcript_versions"}){
            cmd.CommandText="SELECT count(*) FROM sqlite_master WHERE type='table' AND name=$table";cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$table",table);
            if(Convert.ToInt32(cmd.ExecuteScalar())==0)continue;
            cmd.CommandText="SELECT CASE WHEN json_valid(payload) THEN json_extract(payload,'$.file') ELSE NULL END FROM "+table;cmd.Parameters.Clear();
            using var reader=cmd.ExecuteReader();while(reader.Read())if(!reader.IsDBNull(0))referenced.Add(AudioFamily(reader.GetString(0)));
        }
        var remaining=0;
        foreach(var name in names){
            if(name!=Path.GetFileName(name)||name.Contains('/')||name.Contains('\\')){remaining++;continue;}
            if(referenced.Contains(AudioFamily(name))){remaining++;continue;}
            try{File.Delete(Path.Combine(JobStore.AudioDirectory,name));}catch(DirectoryNotFoundException){}catch(IOException){remaining++;continue;}catch(UnauthorizedAccessException){remaining++;continue;}
            cmd.CommandText="DELETE FROM retention_files WHERE file=$file";cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$file",name);cmd.ExecuteNonQuery();
        }
        cmd.Parameters.Clear();cmd.CommandText="CREATE TABLE IF NOT EXISTS retention_backup_files(file TEXT PRIMARY KEY)";cmd.ExecuteNonQuery();cmd.CommandText="SELECT file FROM retention_backup_files";var backupNames=new List<string>();using(var reader=cmd.ExecuteReader())while(reader.Read())backupNames.Add(reader.GetString(0));
        foreach(var name in backupNames){
            if(name!=Path.GetFileName(name)||name.Contains('/')||name.Contains('\\')||!(name.EndsWith(".zip")||name.EndsWith(".db"))){remaining++;continue;}
            try{File.Delete(Path.Combine(JobStore.DataDirectory,"Backups",name));}catch(DirectoryNotFoundException){}catch(IOException){remaining++;continue;}catch(UnauthorizedAccessException){remaining++;continue;}
            cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$file",name);cmd.CommandText="DELETE FROM retention_backup_files WHERE file=$file";cmd.ExecuteNonQuery();
        }
        transaction.Commit();return remaining;
    }

    internal static string DeletionLedger=>Path.Combine(JobStore.DataDirectory,"retention-deletions.jsonl");
    private static void RememberDeleted(IEnumerable<RetentionCandidate> calls){
        using var file=new FileStream(DeletionLedger,FileMode.Append,FileAccess.Write,FileShare.Read);
        foreach(var call in calls){var bytes=System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(call.id)+"\n");file.Write(bytes);}
        file.Flush(true);
    }
    public static void MergeDeletionLedger(string source){
        if(!File.Exists(source))return;
        if(new FileInfo(source).Length>10*1024*1024)throw new InvalidOperationException("Журнал удалений в архиве слишком большой.");
        var calls=new List<RetentionCandidate>();
        foreach(var line in File.ReadLines(source)){
            if(string.IsNullOrWhiteSpace(line))continue;
            var id=JsonSerializer.Deserialize<string>(line);
            if(string.IsNullOrWhiteSpace(id)||id.Length>80)throw new InvalidOperationException("Повреждён журнал удалений в архиве.");
            calls.Add(new(id,"","",""));
        }
        RememberDeleted(calls);
    }
    public static void MergePendingCleanup(string currentDatabase,string restoredDatabase){
        if(!File.Exists(currentDatabase))return;
        var pending=new List<(string table,string file)>();
        using(var current=new SqliteConnection("Data Source="+currentDatabase+";Mode=ReadOnly;Pooling=False")){
            current.Open();using var read=current.CreateCommand();
            foreach(var table in new[]{"retention_files","retention_backup_files"}){
                read.Parameters.Clear();read.CommandText="SELECT count(*) FROM sqlite_master WHERE type='table' AND name=$table";read.Parameters.AddWithValue("$table",table);
                if(Convert.ToInt32(read.ExecuteScalar())==0)continue;
                read.Parameters.Clear();read.CommandText="SELECT file FROM "+table;
                using var rows=read.ExecuteReader();while(rows.Read()){
                    var name=rows.GetString(0);
                    if(string.IsNullOrWhiteSpace(name)||name!=Path.GetFileName(name)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.Contains('/')||name.Contains('\\')||table=="retention_backup_files"&&!(name.EndsWith(".zip")||name.EndsWith(".db")))throw new InvalidOperationException("Недопустимый путь в очереди удаления. Восстановление остановлено.");
                    pending.Add((table,name));
                }
            }
        }
        using var restored=new SqliteConnection("Data Source="+restoredDatabase+";Pooling=False");restored.Open();using var transaction=restored.BeginTransaction();using var write=restored.CreateCommand();write.Transaction=transaction;
        write.CommandText="CREATE TABLE IF NOT EXISTS retention_files(file TEXT PRIMARY KEY); CREATE TABLE IF NOT EXISTS retention_backup_files(file TEXT PRIMARY KEY)";write.ExecuteNonQuery();
        foreach(var item in pending){write.Parameters.Clear();write.CommandText="INSERT OR IGNORE INTO "+item.table+"(file) VALUES($file)";write.Parameters.AddWithValue("$file",item.file);write.ExecuteNonQuery();}
        transaction.Commit();
    }
    public static HashSet<string> SanitizeRestored(string database){
        var excluded=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(!File.Exists(DeletionLedger))return excluded;
        using var db=new SqliteConnection("Data Source="+database+";Pooling=False");db.Open();using var transaction=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=transaction;
        foreach(var line in File.ReadLines(DeletionLedger)){
            if(string.IsNullOrWhiteSpace(line))continue;
            var id=JsonSerializer.Deserialize<string>(line)??throw new InvalidOperationException("Повреждён журнал удалений. Восстановление остановлено.");
            cmd.CommandText="SELECT json_extract(payload,'$.file') FROM jobs WHERE id=$id";cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$id",id);
            if(cmd.ExecuteScalar() is string name&&!string.IsNullOrWhiteSpace(name)){
                if(name!=Path.GetFileName(name)||name.Contains('/')||name.Contains('\\'))throw new InvalidOperationException("Недопустимый путь восстановленного аудио.");
                excluded.Add(name);excluded.Add(Path.GetFileNameWithoutExtension(name)+".prepared.wav");excluded.Add(Path.GetFileNameWithoutExtension(name)+".prepared.ogg");
            }
            foreach(var table in new[]{"versions","transcript_versions","job_list","job_list_dirty"}){
                cmd.CommandText="SELECT count(*) FROM sqlite_master WHERE type='table' AND name=$table";cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$table",table);
                if(Convert.ToInt32(cmd.ExecuteScalar())==0)continue;
                cmd.CommandText="DELETE FROM "+table+" WHERE "+(table.StartsWith("job_list")?"id":"jobId")+"=$id";cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$id",id);cmd.ExecuteNonQuery();
            }
            cmd.CommandText="DELETE FROM jobs WHERE id=$id";cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$id",id);cmd.ExecuteNonQuery();
        }
        cmd.Parameters.Clear();cmd.CommandText="CREATE TABLE IF NOT EXISTS retention_files(file TEXT PRIMARY KEY)";cmd.ExecuteNonQuery();
        foreach(var name in excluded){
            cmd.CommandText="INSERT OR IGNORE INTO retention_files(file) VALUES($file)";cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$file",name);cmd.ExecuteNonQuery();
        }
        transaction.Commit();return excluded;
    }

}









