
using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Linq;
using ClosedXML.Excel;
using SkyInsight;
var folder=Path.Combine(Path.GetTempPath(),"sky-report-"+Guid.NewGuid());Directory.CreateDirectory(folder);
var connection=new Connection("synthetic","Test","local","dialog","http://localhost:8080/v1","test","","",true,true,true);
var analysis=JsonSerializer.Serialize(new{summary=new string('я',40000),outcome="Клиент ушёл",reason="Причина",conflict=true,outcomeEvidence=new[]{new{quote="Цитата клиента",speaker="клиент",startSeconds=80}},checks=new object[]{
 new{id="c1",requirement="Требование",requirementType="обязательное",regulationQuote="Оператор представляется",completeness="выполнено полностью",correctness="не проверено",explanation="Подтверждено",evidence=new[]{new{quote="Первая цитата",speaker="оператор",startSeconds=12},new{quote="Вторая цитата",speaker="оператор",startSeconds=18}}},
 new{id="c2",requirement="Рекомендация",requirementType="рекомендация",regulationQuote="Желательно",completeness="выполнено полностью",correctness="не проверено",explanation="Не обязательно",evidence=Array.Empty<object>()}
 }});
var job=new Job("synthetic","test.wav","=HYPERLINK(опасно)","2026-11-28T10:00:00+03:00","test.wav","ready","Текст",analysis,"",connection,connection,"Правила","Тест",duration:72,regulationName:"Вводные фразы",regulationVersion:2);
job=job with{review=JsonSerializer.Serialize(new{checks=new{c1=new{completeness="выполнено частично",correctness="соответствует справочнику",reason="Прослушано",reviewer="Fixture",created="2026-11-28T11:00:00+03:00"}}})};
var file=Path.Combine(folder,"report.xlsx");
ReportWriter.Write(file,new[]{new ReportVersion(job,"42","2026-11-28T10:10:00+03:00")});
using(var book=new XLWorkbook(file)){
 if(!new[]{"Звонки","Проверки","Доказательства","Сведения","Полные тексты"}.All(n=>book.Worksheets.Any(s=>s.Name==n)))throw new Exception("Missing sheets");
 if(book.Worksheet("Звонки").Cell(2,11).GetValue<int>()!=1)throw new Exception("Recommendation counted as mandatory");
 if(book.Worksheet("Проверки").LastRowUsed()!.RowNumber()!=3)throw new Exception("Checks lost");
 if(book.Worksheet("Доказательства").LastRowUsed()!.RowNumber()!=4)throw new Exception("Multiple evidence lost");
 if(book.Worksheet("Звонки").Cell(2,4).HasFormula||book.Worksheet("Звонки").Cell(2,4).GetString()!=job.person)throw new Exception("Formula injection");
 if(book.Worksheet("Звонки").Cell(2,3).DataType!=XLDataType.DateTime||book.Worksheet("Звонки").Cell(2,6).DataType!=XLDataType.TimeSpan)throw new Exception("Wrong date/duration types");
 if(book.Worksheet("Проверки").Cell(2,12).GetString()!="выполнено полностью"||book.Worksheet("Проверки").Cell(2,21).GetString()!="выполнено частично"||book.Worksheet("Проверки").Cell(2,24).GetString()!="соответствует справочнику")throw new Exception("Original/manual check export mixed");
 var chunks=book.Worksheet("Полные тексты").RowsUsed().Skip(1).Select(r=>r.Cell(6).GetString());
 if(string.Concat(chunks)!=new string('я',40000))throw new Exception("Long text lost");
 if(book.Worksheet("Звонки").AutoFilter.IsEnabled!=true||book.Worksheet("Звонки").SheetView.SplitRow!=1)throw new Exception("Missing filters/frozen header");
}
var cancelled=Path.Combine(folder,"cancelled.xlsx");using var cts=new CancellationTokenSource();cts.Cancel();
try{ReportWriter.Write(cancelled,new[]{new ReportVersion(job,"42","")},cts.Token);throw new Exception("Cancelled export completed");}catch(OperationCanceledException){}
if(File.Exists(cancelled)||Directory.GetFiles(folder,"*.tmp.xlsx").Length>0)throw new Exception("Partial file published");
Console.WriteLine("Report: four sheets, mandatory counts, multiple evidence, typed dates/duration, formula protection, long texts and cancellation OK");
Console.WriteLine("Report fixture: "+file);

