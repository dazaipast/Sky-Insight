
using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Linq;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace SkyInsight;
public record Regulation(string id,string name,int version,string created,string file,string hash,string text,bool archived,string blocks="[]",string effectiveFrom="",string effectiveUntil="");
public sealed class RegulationStore
{
    public static string DirectoryPath=>Path.Combine(JobStore.DataDirectory,"Regulations");
    private SqliteConnection Open(){
        Directory.CreateDirectory(DirectoryPath);
        var db=new SqliteConnection("Data Source="+Path.Combine(JobStore.DataDirectory,"skyinsight.db"));db.Open();
        using var cmd=db.CreateCommand();cmd.CommandText="CREATE TABLE IF NOT EXISTS regulations(id TEXT PRIMARY KEY,name TEXT NOT NULL,version INTEGER NOT NULL,created TEXT NOT NULL,file TEXT NOT NULL,hash TEXT NOT NULL,text TEXT NOT NULL,archived INTEGER NOT NULL DEFAULT 0,blocks TEXT NOT NULL DEFAULT '[]')";cmd.ExecuteNonQuery();
        cmd.CommandText="SELECT COUNT(*) FROM pragma_table_info('regulations') WHERE name='blocks'";
        if(Convert.ToInt32(cmd.ExecuteScalar())==0){cmd.CommandText="ALTER TABLE regulations ADD COLUMN blocks TEXT NOT NULL DEFAULT '[]'";cmd.ExecuteNonQuery();}
        foreach(var field in new[]{"effectiveFrom","effectiveUntil"}){cmd.CommandText="SELECT COUNT(*) FROM pragma_table_info('regulations') WHERE name=$field";cmd.Parameters.Clear();cmd.Parameters.AddWithValue("$field",field);if(Convert.ToInt32(cmd.ExecuteScalar())==0){cmd.Parameters.Clear();cmd.CommandText="ALTER TABLE regulations ADD COLUMN "+field+" TEXT NOT NULL DEFAULT ''";cmd.ExecuteNonQuery();}}
        return db;
    }
    public List<Regulation> List(){
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT id,name,version,created,file,hash,text,archived,blocks,effectiveFrom,effectiveUntil FROM regulations ORDER BY created DESC";
        using var reader=cmd.ExecuteReader();var items=new List<Regulation>();while(reader.Read())items.Add(new(reader.GetString(0),reader.GetString(1),reader.GetInt32(2),reader.GetString(3),reader.GetString(4),reader.GetString(5),reader.GetString(6),reader.GetBoolean(7),reader.IsDBNull(8)?"[]":reader.GetString(8),reader.GetString(9),reader.GetString(10)));return items;
    }
    public void Archive(string id){
        using var db=Open();using var tx=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="UPDATE regulations SET archived=1 WHERE id=$id";cmd.Parameters.AddWithValue("$id",id);if(cmd.ExecuteNonQuery()!=1)throw new InvalidOperationException("Регламент не найден.");AppendAudit(db,tx,"Архивирование регламента",id);tx.Commit();
    }
    private static readonly object ImportGate=new();
    public Regulation Import(string file,string name,string encoding="utf-8",string effectiveFrom="",string effectiveUntil=""){lock(ImportGate)return ImportCore(file,name,encoding,effectiveFrom,effectiveUntil);}
    private Regulation ImportCore(string file,string name,string encoding,string effectiveFrom,string effectiveUntil){
        ValidatePeriod(effectiveFrom,effectiveUntil);
        if(new FileInfo(file).Length>10*1024*1024)throw new InvalidOperationException("Регламент должен быть не больше 10 МБ.");
        var extracted=Extract(file,encoding);var text=extracted.Text;if(string.IsNullOrWhiteSpace(text))throw new InvalidOperationException("Текст не найден. Скан без текстового слоя не поддерживается; OCR не выполняется.");
        if(text.Length>200000)throw new InvalidOperationException("Извлечённый текст превышает 200 000 символов. Разделите документ.");
        name=string.IsNullOrWhiteSpace(name)?Path.GetFileNameWithoutExtension(file):name.Trim();
        var version=List().Where(r=>r.name.Equals(name,StringComparison.OrdinalIgnoreCase)).Select(r=>r.version).DefaultIfEmpty(0).Max()+1;
        var id=Guid.NewGuid().ToString();var relative=id+Path.GetExtension(file).ToLowerInvariant();
        var hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
        var value=new Regulation(id,name,version,DateTimeOffset.Now.ToString("O"),relative,hash,text,false,extracted.Blocks,effectiveFrom,effectiveUntil);
        File.Copy(file,Path.Combine(DirectoryPath,relative));
        try{
            using var db=Open();using var tx=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO regulations(id,name,version,created,file,hash,text,blocks,effectiveFrom,effectiveUntil) VALUES($id,$name,$version,$created,$file,$hash,$text,$blocks,$from,$until)";
            cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$name",name);cmd.Parameters.AddWithValue("$version",version);cmd.Parameters.AddWithValue("$created",value.created);cmd.Parameters.AddWithValue("$file",relative);cmd.Parameters.AddWithValue("$hash",hash);cmd.Parameters.AddWithValue("$text",text);cmd.Parameters.AddWithValue("$from",effectiveFrom);cmd.Parameters.AddWithValue("$until",effectiveUntil);cmd.Parameters.AddWithValue("$blocks",extracted.Blocks);cmd.ExecuteNonQuery();
            AppendAudit(db,tx,"Импорт версии регламента",id);tx.Commit();
        }catch{File.Delete(Path.Combine(DirectoryPath,relative));throw;}
        return value;
    }
    private static void AppendAudit(SqliteConnection db,SqliteTransaction tx,string action,string id){
        using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="CREATE TABLE IF NOT EXISTS activity_log(id INTEGER PRIMARY KEY,created TEXT NOT NULL,actor TEXT NOT NULL,action TEXT NOT NULL,jobId TEXT,detail TEXT)";cmd.ExecuteNonQuery();
        cmd.CommandText="INSERT INTO activity_log(created,actor,action,detail) VALUES($created,$actor,$action,$id)";cmd.Parameters.AddWithValue("$created",DateTimeOffset.Now.ToString("O"));cmd.Parameters.AddWithValue("$actor",Environment.UserName);cmd.Parameters.AddWithValue("$action",action);cmd.Parameters.AddWithValue("$id",id);cmd.ExecuteNonQuery();
    }
    private static void ValidatePeriod(string from,string until){
        foreach(var date in new[]{from,until})if(date.Length>0&&!DateOnly.TryParseExact(date,"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _))throw new InvalidOperationException("Период действия задаётся датами YYYY-MM-DD.");
        if(from.Length>0&&until.Length>0&&string.CompareOrdinal(from,until)>0)throw new InvalidOperationException("Начало периода позже окончания.");
    }
    public static void ValidateCallDate(Regulation regulation,string callDate)=>ValidateCallDate(regulation.effectiveFrom,regulation.effectiveUntil,callDate);
    public static void ValidateCallDate(string effectiveFrom,string effectiveUntil,string callDate){
        if(effectiveFrom.Length==0&&effectiveUntil.Length==0)return;
        if(callDate.Length<10||!DateOnly.TryParseExact(callDate[..10],"yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _))throw new InvalidOperationException("Укажите дату звонка для проверки периода действия регламента.");
        var date=callDate[..10];if(effectiveFrom.Length>0&&string.CompareOrdinal(date,effectiveFrom)<0||effectiveUntil.Length>0&&string.CompareOrdinal(date,effectiveUntil)>0)throw new InvalidOperationException("Выбранная версия регламента не действовала на дату звонка.");
    }
    private readonly record struct Extracted(string Text,string Blocks);
    private static Extracted Extract(string file,string encoding){
        switch(Path.GetExtension(file).ToLowerInvariant()){
            case ".txt":
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                var codec=encoding=="windows-1251"?Encoding.GetEncoding(1251):new UTF8Encoding(false,true);
                                try{
                    var content=codec.GetString(File.ReadAllBytes(file)).TrimStart((char)0xfeff);
                    var lines=content.Replace("\r\n","\n").Replace('\r','\n').Split('\n').Where(line=>!string.IsNullOrWhiteSpace(line)).Select((line,i)=>new{id="p-"+(i+1),kind="paragraph",number=i+1,text=line}).ToArray();
                    return new Extracted(string.Join(Environment.NewLine,lines.Select(line=>"[абзац "+line.number+"] "+line.text)),JsonSerializer.Serialize(lines));
                }
                catch(DecoderFallbackException){throw new InvalidOperationException("TXT не является корректным UTF-8. Повторите импорт с кодировкой Windows-1251.");}
            case ".docx":
                using(var zip=ZipFile.OpenRead(file)){
                    var entry=zip.GetEntry("word/document.xml")??throw new InvalidOperationException("Повреждённый DOCX: отсутствует document.xml.");
                    if(entry.Length>20*1024*1024)throw new InvalidOperationException("DOCX слишком сложный: XML превышает 20 МБ.");
                    using var stream=entry.Open();using var reader=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=20*1024*1024});
                    var xml=XDocument.Load(reader);XNamespace w="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
                    var paragraphs=xml.Descendants(w+"p").Select((p,i)=>new{number=i+1,text=string.Concat(p.Descendants(w+"t").Select(t=>t.Value))}).ToList();
                    return new Extracted(string.Join(Environment.NewLine,paragraphs.Select(p=>"[абзац "+p.number+"] "+p.text)),JsonSerializer.Serialize(paragraphs.Select(p=>new{id="p-"+p.number,kind="paragraph",number=p.number,text=p.text})));
                }
            case ".pdf":
                using(var pdf=PdfDocument.Open(file)){
                    if(pdf.NumberOfPages>200)throw new InvalidOperationException("PDF должен содержать не больше 200 страниц.");
                    var pages=new List<(int number,string text)>();
                    foreach(var page in pdf.GetPages()){
                        var content=ContentOrderTextExtractor.GetText(page);
                        if(!string.IsNullOrWhiteSpace(content))pages.Add((page.Number,content));
                        if(pages.Sum(p=>("[страница "+p.number+"]"+Environment.NewLine+p.text).Length)>200000)throw new InvalidOperationException("Текст PDF превышает 200 000 символов.");
                    }
                    return new Extracted(string.Join(Environment.NewLine+Environment.NewLine,pages.Select(p=>"[страница "+p.number+"]"+Environment.NewLine+p.text)),JsonSerializer.Serialize(pages.Select(p=>new{id="page-"+p.number,kind="page",number=p.number,text=p.text})));
                }
            default:throw new InvalidOperationException("Поддерживаются TXT, DOCX и PDF с текстовым слоем.");
        }
    }
}
