using System;
using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace SkyInsight;
public static class DataUpgrade
{
    // Runs before any store creates or changes tables. BackupDatabase includes WAL.
    // Credentials and originals stay in their existing locations.
    public static void Prepare(string directory,string version){
        if(!Version.TryParse(version,out _))throw new ArgumentException("Некорректная версия сборки.");
        Directory.CreateDirectory(directory);
        var marker=Path.Combine(directory,"deployment-version.json");
        if(File.Exists(marker)){
            try{using var json=JsonDocument.Parse(File.ReadAllText(marker));if(json.RootElement.GetProperty("version").GetString()==version)return;}
            catch(JsonException){}catch(InvalidOperationException){}catch(System.Collections.Generic.KeyNotFoundException){}
        }
        var database=Path.Combine(directory,"skyinsight.db");
        if(File.Exists(database)){
            var backups=Path.Combine(directory,"Backups");Directory.CreateDirectory(backups);
            var target=Path.Combine(backups,"before-"+version+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")+".db");
            var temporary=target+".tmp";
            try{
                using(var source=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=database,Mode=SqliteOpenMode.ReadOnly,Pooling=false}.ToString()))
                using(var snapshot=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=temporary,Pooling=false}.ToString())){
                    source.Open();snapshot.Open();source.BackupDatabase(snapshot);
                    using var check=snapshot.CreateCommand();check.CommandText="PRAGMA integrity_check";
                    if(check.ExecuteScalar()?.ToString()!="ok")throw new InvalidOperationException("Не удалось проверить резервный снимок базы.");
                }
                File.Move(temporary,target);
            }finally{if(File.Exists(temporary))File.Delete(temporary);}
        }
        var markerTemp=marker+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(markerTemp,JsonSerializer.Serialize(new{version,created=DateTimeOffset.Now.ToString("O")}));File.Move(markerTemp,marker,true);}
        finally{if(File.Exists(markerTemp))File.Delete(markerTemp);}
    }
}
