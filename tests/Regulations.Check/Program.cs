
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SkyInsight;
var root=Path.Combine(Path.GetTempPath(),"sky-regulations-"+Guid.NewGuid());
Directory.CreateDirectory(root);JobStore.DataDirectory=root;
var store=new RegulationStore();
var text=Path.Combine(root,"rules.txt");
File.WriteAllText(text,"Оператор должен представиться.",new UTF8Encoding(false));
var first=store.Import(text,"Вводные фразы");
RequireBlocks(first.text,first.blocks,"paragraph",1);
var second=store.Import(text,"Вводные фразы");
if(first.version!=1||second.version!=2||first.id==second.id||first.hash!=second.hash)throw new Exception("Immutable versioning failed");
var originalFiles=Directory.GetFiles(RegulationStore.DirectoryPath).Length;
using(var db=new SqliteConnection("Data Source="+Path.Combine(root,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="SELECT count(*) FROM activity_log WHERE action='Импорт версии регламента' AND actor=$actor";cmd.Parameters.AddWithValue("$actor",Environment.UserName);if(Convert.ToInt32(cmd.ExecuteScalar())!=2)throw new Exception("Import audit missing");cmd.Parameters.Clear();cmd.CommandText="CREATE TRIGGER fail_regulation_audit BEFORE INSERT ON activity_log BEGIN SELECT RAISE(ABORT,'synthetic audit failure'); END";cmd.ExecuteNonQuery();}
try{
 try{store.Import(text,"Rejected version");throw new Exception("Import audit failure ignored");}catch(SqliteException){}
 try{store.Archive(first.id);throw new Exception("Archive audit failure ignored");}catch(SqliteException){}
 if(store.List().Count!=2||store.List().Single(r=>r.id==first.id).archived||Directory.GetFiles(RegulationStore.DirectoryPath).Length!=originalFiles)throw new Exception("Audit failure retained regulation mutation or copied file");
}finally{using var db=new SqliteConnection("Data Source="+Path.Combine(root,"skyinsight.db"));db.Open();using var cmd=db.CreateCommand();cmd.CommandText="DROP TRIGGER fail_regulation_audit";cmd.ExecuteNonQuery();}
Console.WriteLine("Regulation audit: import/archive transactional; failed audit rolls back rows and copied file OK");
store.Archive(first.id);
if(!store.List().Single(r=>r.id==first.id).archived||store.List().Single(r=>r.id==second.id).archived)throw new Exception("Archive affected wrong version");
Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
File.WriteAllBytes(text,Encoding.GetEncoding(1251).GetBytes("Текст Windows-1251"));
try{store.Import(text,"Ошибка UTF8");throw new Exception("Invalid UTF8 accepted");}catch(InvalidOperationException){}
if(!store.Import(text,"Кодировка","windows-1251").text.Contains("Текст"))throw new Exception("CP1251 failed");
var docx=Path.Combine(root,"rules.docx");
using(var zip=ZipFile.Open(docx,ZipArchiveMode.Create)){
 var entry=zip.CreateEntry("word/document.xml");using var writer=new StreamWriter(entry.Open());
 writer.Write("""<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>Абзац</w:t></w:r></w:p><w:tbl><w:tr><w:tc><w:p><w:r><w:t>Текст таблицы</w:t></w:r></w:p></w:tc></w:tr></w:tbl></w:body></w:document>""");
}
var word=store.Import(docx,"DOCX");
if(!word.text.Contains("Абзац")||!word.text.Contains("Текст таблицы"))throw new Exception("DOCX paragraphs/table failed");
File.WriteAllText(text,"   ");
try{store.Import(text,"Пустой");throw new Exception("Empty file activated");}catch(InvalidOperationException){}

var pdfFile=Path.Combine(root,"rules.pdf");
var builder=new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
var font=builder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
var page=builder.AddPage(UglyToad.PdfPig.Content.PageSize.A4);
page.AddText("Operator must introduce themselves.",12,new UglyToad.PdfPig.Core.PdfPoint(30,750),font);
File.WriteAllBytes(pdfFile,builder.Build());
if(!store.Import(pdfFile,"PDF").text.Contains("Operator"))throw new Exception("PDF text not extracted");
var twoDocx=Path.Combine(root,"two.docx");
using(var zip=ZipFile.Open(twoDocx,ZipArchiveMode.Create)){
 var entry=zip.CreateEntry("word/document.xml");using var writer=new StreamWriter(entry.Open());
 writer.Write("""<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>Первый абзац</w:t></w:r></w:p><w:p><w:r><w:t>Второй абзац</w:t></w:r></w:p></w:body></w:document>""");
}
var paragraphs=store.Import(twoDocx,"Два абзаца");
RequireBlocks(paragraphs.text,paragraphs.blocks,"paragraph",2);
if(store.List().Single(r=>r.id==paragraphs.id).blocks!=paragraphs.blocks)throw new Exception("Paragraph block ids changed on reread");
var paragraphsAgain=store.Import(twoDocx,"Два абзаца");
if(paragraphsAgain.id==paragraphs.id||store.List().Single(r=>r.id==paragraphs.id).blocks!=paragraphs.blocks)throw new Exception("New import rewrote the previous version blocks");
var twoPdf=Path.Combine(root,"two.pdf");
var twoBuilder=new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
var twoFont=twoBuilder.AddStandard14Font(UglyToad.PdfPig.Fonts.Standard14Fonts.Standard14Font.Helvetica);
twoBuilder.AddPage(UglyToad.PdfPig.Content.PageSize.A4).AddText("First page sentence.",12,new UglyToad.PdfPig.Core.PdfPoint(30,750),twoFont);
twoBuilder.AddPage(UglyToad.PdfPig.Content.PageSize.A4).AddText("Second page sentence.",12,new UglyToad.PdfPig.Core.PdfPoint(30,750),twoFont);
File.WriteAllBytes(twoPdf,twoBuilder.Build());
var pages=store.Import(twoPdf,"Две страницы");
RequireBlocks(pages.text,pages.blocks,"page",2);
if(!pages.text.Contains("[страница 1]")||!pages.text.Contains("[страница 2]"))throw new Exception("PDF page markers missing");
if(store.List().Single(r=>r.id==pages.id).blocks!=pages.blocks)throw new Exception("Page block ids changed on reread");
var legacyRoot=Path.Combine(root,"legacy");Directory.CreateDirectory(legacyRoot);JobStore.DataDirectory=legacyRoot;
using(var db=new SqliteConnection("Data Source="+Path.Combine(legacyRoot,"skyinsight.db"))){db.Open();using var cmd=db.CreateCommand();cmd.CommandText="CREATE TABLE regulations(id TEXT PRIMARY KEY,name TEXT NOT NULL,version INTEGER NOT NULL,created TEXT NOT NULL,file TEXT NOT NULL,hash TEXT NOT NULL,text TEXT NOT NULL,archived INTEGER NOT NULL DEFAULT 0)";cmd.ExecuteNonQuery();}
var legacyFile=Path.Combine(legacyRoot,"rules.txt");File.WriteAllText(legacyFile,"Текст после миграции.",new UTF8Encoding(false));
var legacy=new RegulationStore().Import(legacyFile,"После старой таблицы");
RequireBlocks(legacy.text,legacy.blocks,"paragraph",1);
var datedFile=Path.Combine(legacyRoot,"dated.txt");File.WriteAllText(datedFile,"Дата действия.");var dated=new RegulationStore().Import(datedFile,"Датированный","utf-8","2026-01-01","2026-11-28");
RegulationStore.ValidateCallDate(dated,"2026-11-28T23:59:00+03:00");
foreach(var date in new[]{"","2025-12-31","2026-11-29"}){try{RegulationStore.ValidateCallDate(dated,date);throw new Exception("Out-of-period or unknown call date accepted");}catch(InvalidOperationException){}}
if(new RegulationStore().List().Single(r=>r.id==dated.id).effectiveUntil!="2026-11-28")throw new Exception("Effective date not persisted");
try{new RegulationStore().Import(datedFile,"Invalid dates","utf-8","2026-12-01","2026-01-01");throw new Exception("Inverted effective dates accepted");}catch(InvalidOperationException){}
Console.WriteLine("Regulation effective dates: persistence, inclusive boundary, unknown/outside and inverted period guards OK");
var emptyPdf=new UglyToad.PdfPig.Writer.PdfDocumentBuilder();emptyPdf.AddPage(UglyToad.PdfPig.Content.PageSize.A4);File.WriteAllBytes(pdfFile,emptyPdf.Build());
try{store.Import(pdfFile,"Без текста");throw new Exception("Empty PDF activated");}catch(InvalidOperationException){}
Console.WriteLine("PDF text layer and textless PDF rejection OK");
Console.WriteLine("Regulations: immutable versions, checksum, archive, UTF8/CP1251, DOCX paragraphs and tables, empty rejection OK");
static void RequireBlocks(string text,string json,string kind,int count){
 using var doc=JsonDocument.Parse(json);var items=doc.RootElement.EnumerateArray().ToArray();
 if(items.Length!=count)throw new Exception(kind+" block count "+items.Length);
 foreach(var item in items){
  var number=item.GetProperty("number").GetInt32();var id=item.GetProperty("id").GetString();var blockText=item.GetProperty("text").GetString()??"";
  var marker=kind=="page"?"[страница "+number+"]":"[абзац "+number+"]";
  if(item.GetProperty("kind").GetString()!=kind||id!=(kind=="page"?"page-":"p-")+number)throw new Exception("Block id mismatch "+id);
  if(!text.Contains(marker)||blockText.Length==0||!text.Contains(blockText)||blockText.Contains('['))throw new Exception("Block not aligned with "+marker);
 }
}
public static class JobStore{public static string DataDirectory="";}
