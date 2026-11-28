
using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Linq;
using System.Security.Cryptography;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace SkyInsight;
public record Regulation(string id,string name,int version,string created,string file,string hash,string text,bool archived);
public sealed class RegulationStore
{
    public static string DirectoryPath=>Path.Combine(JobStore.DataDirectory,"Regulations");
    private SqliteConnection Open(){
        Directory.CreateDirectory(DirectoryPath);
        var db=new SqliteConnection("Data Source="+Path.Combine(JobStore.DataDirectory,"skyinsight.db"));db.Open();
        using var cmd=db.CreateCommand();cmd.CommandText="CREATE TABLE IF NOT EXISTS regulations(id TEXT PRIMARY KEY,name TEXT NOT NULL,version INTEGER NOT NULL,created TEXT NOT NULL,file TEXT NOT NULL,hash TEXT NOT NULL,text TEXT NOT NULL,archived INTEGER NOT NULL DEFAULT 0)";cmd.ExecuteNonQuery();return db;
    }
    public List<Regulation> List(){
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT id,name,version,created,file,hash,text,archived FROM regulations ORDER BY created DESC";
        using var reader=cmd.ExecuteReader();var items=new List<Regulation>();while(reader.Read())items.Add(new(reader.GetString(0),reader.GetString(1),reader.GetInt32(2),reader.GetString(3),reader.GetString(4),reader.GetString(5),reader.GetString(6),reader.GetBoolean(7)));return items;
    }
    public void Archive(string id){
        using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="UPDATE regulations SET archived=1 WHERE id=$id";cmd.Parameters.AddWithValue("$id",id);cmd.ExecuteNonQuery();
    }
    private static readonly object ImportGate=new();
    public Regulation Import(string file,string name,string encoding="utf-8"){lock(ImportGate)return ImportCore(file,name,encoding);}
    private Regulation ImportCore(string file,string name,string encoding){
        if(new FileInfo(file).Length>10*1024*1024)throw new InvalidOperationException("Регламент должен быть не больше 10 МБ.");
        var text=Extract(file,encoding);if(string.IsNullOrWhiteSpace(text))throw new InvalidOperationException("Текст не найден. Скан без текстового слоя не поддерживается; OCR не выполняется.");
        if(text.Length>200000)throw new InvalidOperationException("Извлечённый текст превышает 200 000 символов. Разделите документ.");
        name=string.IsNullOrWhiteSpace(name)?Path.GetFileNameWithoutExtension(file):name.Trim();
        var version=List().Where(r=>r.name.Equals(name,StringComparison.OrdinalIgnoreCase)).Select(r=>r.version).DefaultIfEmpty(0).Max()+1;
        var id=Guid.NewGuid().ToString();var relative=id+Path.GetExtension(file).ToLowerInvariant();
        var hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
        var value=new Regulation(id,name,version,DateTimeOffset.Now.ToString("O"),relative,hash,text,false);
        File.Copy(file,Path.Combine(DirectoryPath,relative));
        try{
            using var db=Open();using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO regulations(id,name,version,created,file,hash,text) VALUES($id,$name,$version,$created,$file,$hash,$text)";
            cmd.Parameters.AddWithValue("$id",id);cmd.Parameters.AddWithValue("$name",name);cmd.Parameters.AddWithValue("$version",version);cmd.Parameters.AddWithValue("$created",value.created);cmd.Parameters.AddWithValue("$file",relative);cmd.Parameters.AddWithValue("$hash",hash);cmd.Parameters.AddWithValue("$text",text);cmd.ExecuteNonQuery();
        }catch{File.Delete(Path.Combine(DirectoryPath,relative));throw;}
        return value;
    }
    internal static string Extract(string file,string encoding){
        switch(Path.GetExtension(file).ToLowerInvariant()){
            case ".txt":
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                var codec=encoding=="windows-1251"?Encoding.GetEncoding(1251):new UTF8Encoding(false,true);
                try{return codec.GetString(File.ReadAllBytes(file)).TrimStart((char)0xfeff);}
                catch(DecoderFallbackException){throw new InvalidOperationException("TXT не является корректным UTF-8. Повторите импорт с кодировкой Windows-1251.");}
            case ".docx":
                using(var zip=ZipFile.OpenRead(file)){
                    var entry=zip.GetEntry("word/document.xml")??throw new InvalidOperationException("Повреждённый DOCX: отсутствует document.xml.");
                    if(entry.Length>20*1024*1024)throw new InvalidOperationException("DOCX слишком сложный: XML превышает 20 МБ.");
                    using var stream=entry.Open();using var reader=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=20*1024*1024});
                    var xml=XDocument.Load(reader);XNamespace w="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
                    return string.Join(Environment.NewLine,xml.Descendants(w+"p").Select((p,i)=>"[абзац "+(i+1)+"] "+string.Concat(p.Descendants(w+"t").Select(t=>t.Value))));
                }
            case ".pdf":
                using(var pdf=PdfDocument.Open(file)){
                    if(pdf.NumberOfPages>200)throw new InvalidOperationException("PDF должен содержать не больше 200 страниц.");
                    var pages=new List<string>();
                    foreach(var page in pdf.GetPages()){
                        var content=ContentOrderTextExtractor.GetText(page);
                        if(!string.IsNullOrWhiteSpace(content))pages.Add("[страница "+page.Number+"]"+Environment.NewLine+content);
                        if(pages.Sum(p=>p.Length)>200000)throw new InvalidOperationException("Текст PDF превышает 200 000 символов.");
                    }
                    return string.Join(Environment.NewLine+Environment.NewLine,pages);
                }
            default:throw new InvalidOperationException("Поддерживаются TXT, DOCX и PDF с текстовым слоем.");
        }
    }
}
