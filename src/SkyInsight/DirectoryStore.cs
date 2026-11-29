
using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace SkyInsight;
public record Center(string id,string name,string address,bool archived);
public record Operator(string id,string centerId,string name,bool archived,string accountingId="");
public sealed class DirectoryStore
{
    private SqliteConnection Open(){
        Directory.CreateDirectory(JobStore.DataDirectory);
        var db=new SqliteConnection("Data Source="+Path.Combine(JobStore.DataDirectory,"skyinsight.db"));db.Open();
        using var cmd=db.CreateCommand();cmd.CommandText="PRAGMA foreign_keys=ON; CREATE TABLE IF NOT EXISTS centers(id TEXT PRIMARY KEY,name TEXT NOT NULL,address TEXT NOT NULL,archived INTEGER NOT NULL DEFAULT 0); CREATE TABLE IF NOT EXISTS operators(id TEXT PRIMARY KEY,centerId TEXT NOT NULL REFERENCES centers(id),name TEXT NOT NULL,archived INTEGER NOT NULL DEFAULT 0)";cmd.ExecuteNonQuery();
        cmd.CommandText="PRAGMA table_info(operators)";bool hasAccountingId=false;using(var reader=cmd.ExecuteReader()){while(reader.Read())if(reader.GetString(1)=="accountingId")hasAccountingId=true;}
        if(!hasAccountingId){cmd.CommandText="ALTER TABLE operators ADD COLUMN accountingId TEXT NOT NULL DEFAULT ''";cmd.ExecuteNonQuery();}return db;
    }
    public List<Center> Centers(){
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT id,name,address,archived FROM centers ORDER BY name";
        using var r=cmd.ExecuteReader();var items=new List<Center>();while(r.Read())items.Add(new(r.GetString(0),r.GetString(1),r.GetString(2),r.GetBoolean(3)));return items;
    }
    public List<Operator> Operators(){
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT id,centerId,name,archived,accountingId FROM operators ORDER BY name";
        using var r=cmd.ExecuteReader();var items=new List<Operator>();while(r.Read())items.Add(new(r.GetString(0),r.GetString(1),r.GetString(2),r.GetBoolean(3),r.GetString(4)));return items;
    }
    public object List()=>new{centers=Centers(),operators=Operators()};
    public string SaveCenter(string id,string name,string address){
        if(string.IsNullOrWhiteSpace(name)||string.IsNullOrWhiteSpace(address)||name.Length>120||address.Length>240)throw new InvalidOperationException("Укажите название до 120 символов и адрес до 240 символов.");
        if(string.IsNullOrEmpty(id))id=Guid.NewGuid().ToString();
        using var db=Open();using var tx=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO centers(id,name,address) VALUES($id,$name,$address) ON CONFLICT(id) DO UPDATE SET name=$name,address=$address";
        cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$name",name.Trim());cmd.Parameters.AddWithValue("$address",address.Trim());cmd.ExecuteNonQuery();AppendAudit(db,tx,"Сохранение колл-центра",id);tx.Commit();return id;
    }
    public string SaveOperator(string id,string centerId,string name,string? accountingId=null){
        if(accountingId?.Trim().Length>120)throw new InvalidOperationException("ID оператора — до 120 символов.");
        if(string.IsNullOrWhiteSpace(name)||name.Length>180)throw new InvalidOperationException("Укажите ФИО до 180 символов.");
        if(!Centers().Exists(c=>c.id==centerId&&!c.archived))throw new InvalidOperationException("Выберите действующий колл-центр.");
        if(string.IsNullOrEmpty(id))id=Guid.NewGuid().ToString();
        using var db=Open();using var tx=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO operators(id,centerId,name,accountingId) VALUES($id,$center,$name,coalesce($accountingId,'')) ON CONFLICT(id) DO UPDATE SET centerId=$center,name=$name,accountingId=coalesce($accountingId,operators.accountingId)";
        cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$center",centerId);cmd.Parameters.AddWithValue("$accountingId",(object?)accountingId?.Trim()??DBNull.Value);cmd.Parameters.AddWithValue("$name",name.Trim());cmd.ExecuteNonQuery();AppendAudit(db,tx,"Сохранение оператора",id);tx.Commit();return id;
    }

    public int ImportLegacy(JsonElement values){
        if(Centers().Count>0)throw new InvalidOperationException("Перенос доступен только в пустой справочник, чтобы не создавать дубли.");
        if(values.ValueKind!=JsonValueKind.Array||values.GetArrayLength()>1000)throw new InvalidOperationException("Неверный формат справочника.");
        using var db=Open();using var tx=db.BeginTransaction();var count=0;
        foreach(var value in values.EnumerateArray()){
            var name=value.GetProperty("title").GetString()?.Trim()??"";var address=value.GetProperty("address").GetString()?.Trim()??"";
            if(name.Length==0||name.Length>120||address.Length==0||address.Length>240)throw new InvalidOperationException("В старом справочнике некорректное название или адрес.");
            var id=Guid.NewGuid().ToString();using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO centers(id,name,address) VALUES($id,$name,$address)";cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$name",name);cmd.Parameters.AddWithValue("$address",address);cmd.ExecuteNonQuery();
            if(value.TryGetProperty("members",out var members)){
                if(members.ValueKind!=JsonValueKind.Array||members.GetArrayLength()>1000)throw new InvalidOperationException("Некорректный список операторов.");
                foreach(var member in members.EnumerateArray()){
                    var text=member.GetString()?.Trim()??"";if(text.Length==0||text.Length>180)throw new InvalidOperationException("Некорректное ФИО оператора.");
                    using var add=db.CreateCommand();add.Transaction=tx;add.CommandText="INSERT INTO operators(id,centerId,name) VALUES($id,$center,$name)";add.Parameters.AddWithValue("$id",Guid.NewGuid().ToString());add.Parameters.AddWithValue("$center",id);add.Parameters.AddWithValue("$name",text);add.ExecuteNonQuery();
                }
            }
            count++;
        }
        AppendAudit(db,tx,"Перенос справочника",count.ToString());tx.Commit();return count;
    }
    public void Archive(string id,bool center,bool archived=true){
        if(!center&&!archived){var member=Operators().Find(o=>o.id==id)??throw new InvalidOperationException("Оператор не найден.");if(!Centers().Exists(c=>c.id==member.centerId&&!c.archived))throw new InvalidOperationException("Сначала восстановите колл-центр.");}
        using var db=Open();using var tx=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$archived",archived?1:0);
        cmd.CommandText=center?"UPDATE centers SET archived=$archived WHERE id=$id":"UPDATE operators SET archived=$archived WHERE id=$id";if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException("Запись справочника не найдена.");
        if(center&&archived){cmd.CommandText="UPDATE operators SET archived=1 WHERE centerId=$id";cmd.ExecuteNonQuery();}
        AppendAudit(db,tx,(archived?"Архивирование ":"Восстановление ")+(center?"колл-центра":"оператора"),id);tx.Commit();
    }
    public void DeleteCenter(string id,string confirmation){
        using var db=Open();using var tx=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.Parameters.AddWithValue("$id",id);
        cmd.CommandText="SELECT name FROM centers WHERE id=$id";var name=cmd.ExecuteScalar() as string;
        if(name==null||confirmation!=name)throw new InvalidOperationException("Для удаления введите точное название колл-центра.");
        cmd.CommandText="DELETE FROM operators WHERE centerId=$id";cmd.ExecuteNonQuery();cmd.CommandText="DELETE FROM centers WHERE id=$id";cmd.ExecuteNonQuery();
        AppendAudit(db,tx,"Удаление колл-центра и операторов",id);tx.Commit();
    }
    private static void AppendAudit(SqliteConnection db,SqliteTransaction tx,string action,string detail){
        using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="CREATE TABLE IF NOT EXISTS activity_log(id INTEGER PRIMARY KEY,created TEXT NOT NULL,actor TEXT NOT NULL,action TEXT NOT NULL,jobId TEXT,detail TEXT)";cmd.ExecuteNonQuery();
        cmd.CommandText="INSERT INTO activity_log(created,actor,action,detail) VALUES($created,$actor,$action,$detail)";cmd.Parameters.AddWithValue("$created",DateTimeOffset.Now.ToString("O"));cmd.Parameters.AddWithValue("$actor",Environment.UserName);cmd.Parameters.AddWithValue("$action",action);cmd.Parameters.AddWithValue("$detail",detail);cmd.ExecuteNonQuery();
    }
}
