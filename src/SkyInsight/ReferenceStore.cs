using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.Data.Sqlite;
namespace SkyInsight;
public sealed record ReferenceFact(string id,string key,int version,string value,string unit,string source,string effectiveFrom,string effectiveUntil,string created,string actor,bool archived=false);
public sealed partial class ReferenceStore
{
    private SqliteConnection Open(){Directory.CreateDirectory(JobStore.DataDirectory);var db=new SqliteConnection("Data Source="+Path.Combine(JobStore.DataDirectory,"skyinsight.db"));db.Open();using var cmd=db.CreateCommand();cmd.CommandText="CREATE TABLE IF NOT EXISTS reference_facts(id TEXT PRIMARY KEY,keyName TEXT NOT NULL,version INTEGER NOT NULL,payload TEXT NOT NULL,UNIQUE(keyName,version))";cmd.ExecuteNonQuery();return db;}
    public List<ReferenceFact> List(){using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT payload FROM reference_facts ORDER BY keyName,version DESC";using var reader=cmd.ExecuteReader();var items=new List<ReferenceFact>();while(reader.Read())items.Add(JsonSerializer.Deserialize<ReferenceFact>(reader.GetString(0))!);return items;}
    public ReferenceFact Add(string key,string value,string unit,string source,string from,string until){
        key=key.Trim();value=value.Trim();unit=unit.Trim();source=source.Trim();
        if(key.Length is 0 or >240||value.Length is 0 or >2000||unit.Length>120||source.Length>10000)throw new InvalidOperationException("Укажите ключ до 240, значение до 2000, единицу до 120 и необязательный источник до 10000 символов.");
        foreach(var date in new[]{from,until})if(date.Length>0&&!DateOnly.TryParseExact(date,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _))throw new InvalidOperationException("Нужна дата YYYY-MM-DD.");
        if(from.Length==0||until.Length>0&&string.CompareOrdinal(from,until)>0)throw new InvalidOperationException("Укажите начало и корректный период действия.");
        using var db=Open();using var transaction=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=transaction;cmd.CommandText="SELECT coalesce(max(version),0)+1 FROM reference_facts WHERE keyName=$key";cmd.Parameters.AddWithValue("$key",key);var version=Convert.ToInt32(cmd.ExecuteScalar());
        var fact=new ReferenceFact(Guid.NewGuid().ToString(),key,version,value,unit,source,from,until,DateTimeOffset.Now.ToString("O"),Environment.UserName);
        cmd.CommandText="INSERT INTO reference_facts VALUES($id,$key,$version,$payload)";cmd.Parameters.AddWithValue("$id",fact.id);cmd.Parameters.AddWithValue("$version",version);cmd.Parameters.AddWithValue("$payload",JsonSerializer.Serialize(fact));cmd.ExecuteNonQuery();AppendAudit(db,transaction,"Новая версия справочного значения",fact.id);transaction.Commit();return fact;
    }
    public void Delete(string id){using var db=Open();using var tx=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="DELETE FROM reference_facts WHERE id=$id";cmd.Parameters.AddWithValue("$id",id);if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException("Значение не найдено.");AppendAudit(db,tx,"Удаление справочного значения",id);tx.Commit();}
    public void Archive(string id){using var db=Open();using var transaction=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=transaction;cmd.CommandText="UPDATE reference_facts SET payload=json_set(payload,'$.archived',json('true')) WHERE id=$id";cmd.Parameters.AddWithValue("$id",id);if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException("Справочное значение не найдено.");AppendAudit(db,transaction,"Архивирование справочного значения",id);transaction.Commit();}
    private static void AppendAudit(SqliteConnection db,SqliteTransaction transaction,string action,string id){
        using var cmd=db.CreateCommand();cmd.Transaction=transaction;cmd.CommandText="CREATE TABLE IF NOT EXISTS activity_log(id INTEGER PRIMARY KEY,created TEXT NOT NULL,actor TEXT NOT NULL,action TEXT NOT NULL,jobId TEXT,detail TEXT)";cmd.ExecuteNonQuery();
        cmd.CommandText="INSERT INTO activity_log(created,actor,action,detail) VALUES($created,$actor,$action,$detail)";cmd.Parameters.AddWithValue("$created",DateTimeOffset.Now.ToString("O"));cmd.Parameters.AddWithValue("$actor",Environment.UserName);cmd.Parameters.AddWithValue("$action",action);cmd.Parameters.AddWithValue("$detail",id);cmd.ExecuteNonQuery();
    }
    public IReadOnlyList<ReferenceFact> ForDate(string callDate){
        if(callDate.Length<10||!DateOnly.TryParseExact(callDate[..10],"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _))return Array.Empty<ReferenceFact>();
        var date=callDate[..10];var facts=List().Where(f=>!f.archived&&string.CompareOrdinal(f.effectiveFrom,date)<=0&&(f.effectiveUntil.Length==0||string.CompareOrdinal(date,f.effectiveUntil)<=0)).ToArray();
        if(facts.GroupBy(f=>f.key).Any(group=>group.Count()>1))throw new InvalidOperationException("Для даты звонка есть пересекающиеся версии справочного значения. Уточните справочник перед анализом.");return facts;
    }
}

