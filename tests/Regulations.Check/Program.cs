
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using SkyInsight;
var root=Path.Combine(Path.GetTempPath(),"sky-regulations-"+Guid.NewGuid());
Directory.CreateDirectory(root);JobStore.DataDirectory=root;
var store=new RegulationStore();
var text=Path.Combine(root,"rules.txt");
File.WriteAllText(text,"Оператор должен представиться.",new UTF8Encoding(false));
var first=store.Import(text,"Вводные фразы");
var second=store.Import(text,"Вводные фразы");
if(first.version!=1||second.version!=2||first.id==second.id||first.hash!=second.hash)throw new Exception("Immutable versioning failed");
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
var emptyPdf=new UglyToad.PdfPig.Writer.PdfDocumentBuilder();emptyPdf.AddPage(UglyToad.PdfPig.Content.PageSize.A4);File.WriteAllBytes(pdfFile,emptyPdf.Build());
try{store.Import(pdfFile,"Без текста");throw new Exception("Empty PDF activated");}catch(InvalidOperationException){}
Console.WriteLine("PDF text layer and textless PDF rejection OK");
Console.WriteLine("Regulations: immutable versions, checksum, archive, UTF8/CP1251, DOCX paragraphs and tables, empty rejection OK");
public static class JobStore{public static string DataDirectory="";}
