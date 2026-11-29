
using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Linq;
using ClosedXML.Excel;
using SkyInsight;
var folder=Path.Combine(Path.GetTempPath(),"sky-report-"+Guid.NewGuid());Directory.CreateDirectory(folder);
var connection=new Connection("synthetic","Test","local","dialog","http://localhost:8080/v1","test","","",true,true,true);
var analysis=JsonSerializer.Serialize(new{summary=new string('я',40000),outcome="Клиент ушёл",reason="Причина",conflict=true,coverage=new{assessed=1,unverifiable=2,notApplicable=0,requiresReview=0},outcomeEvidence=new[]{new{quote="Цитата клиента",speaker="клиент",startSeconds=80}},checks=new object[]{
 new{id="c1",requirement="Требование",requirementType="обязательное",regulationQuote="Оператор представляется",completeness="выполнено полностью",correctness="не проверено",explanation="Подтверждено",evidence=new[]{new{quote="Первая цитата",speaker="оператор",startSeconds=12,endSeconds=15,utteranceId="line-1",segmentId="seg-1"},new{quote="Вторая цитата",speaker="оператор",startSeconds=18,endSeconds=20,utteranceId="line-2",segmentId="seg-2"}}},
 new{id="c2",requirement="Рекомендация",requirementType="рекомендация",regulationQuote="Желательно",completeness="выполнено полностью",correctness="не проверено",explanation="Не обязательно",evidence=Array.Empty<object>()}
 }});
var job=new Job("synthetic","test.wav","=HYPERLINK(опасно)","2026-11-28T10:00:00+03:00","test.wav","ready","Текст",analysis,"",connection,connection,"Правила","Тест",duration:72,regulationName:"Вводные фразы",regulationVersion:2,regulationFrom:"2026-01-01",regulationUntil:"2026-12-31",externalId:"external-fixture");
job=job with{review=JsonSerializer.Serialize(new{checks=new{c1=new{completeness="выполнено частично",correctness="соответствует справочнику",reason="Прослушано",reviewer="Fixture",created="2026-11-28T11:00:00+03:00"}}})};
var file=Path.Combine(folder,"report.xlsx");
ReportWriter.Write(file,new[]{new ReportVersion(job,"42","2026-11-28T10:10:00+03:00")});
using(var book=new XLWorkbook(file)){
 if(!new[]{"Звонки","Проверки","Доказательства","Сведения","Полные тексты"}.All(n=>book.Worksheets.Any(s=>s.Name==n)))throw new Exception("Missing sheets");
 if(book.Worksheet("Звонки").Cell(2,11).GetValue<int>()!=1)throw new Exception("Recommendation counted as mandatory");
 int Named(string title){var sheet=book.Worksheet("Звонки");for(int i=1;i<=sheet.Row(1).LastCellUsed()!.Address.ColumnNumber;i++)if(sheet.Cell(1,i).GetString()==title)return i;throw new Exception("Missing column "+title);}
 if(book.Worksheet("Звонки").Cell(2,Named("Оценено обязательных")).GetValue<int>()!=1||book.Worksheet("Звонки").Cell(2,Named("Непроверяемые обязательные")).GetValue<int>()!=2)throw new Exception("Coverage columns lost the assessed and unverifiable counts");
 if(book.Worksheet("Звонки").Cell(2,Named("Регламент действует с")).GetString()!="2026-01-01"||book.Worksheet("Звонки").Cell(2,Named("Регламент действует по")).GetString()!="2026-12-31")throw new Exception("Regulation effective dates missing from exported snapshot");
 if(book.Worksheet("Звонки").Cell(2,Named("Внешний номер")).GetString()!="external-fixture")throw new Exception("External number lost during classification merge");
 if(book.Worksheet("Проверки").LastRowUsed()!.RowNumber()!=3)throw new Exception("Checks lost");
 if(book.Worksheet("Доказательства").LastRowUsed()!.RowNumber()!=4)throw new Exception("Multiple evidence lost");
 if(book.Worksheet("Доказательства").Cell(2,7).GetDouble()!=15||book.Worksheet("Доказательства").Cell(2,11).GetString()!="seg-1")throw new Exception("Exact STT end or segment ID lost in XLSX");
 if(book.Worksheet("Звонки").Cell(2,4).HasFormula||book.Worksheet("Звонки").Cell(2,4).GetString()!=job.person)throw new Exception("Formula injection");
 if(book.Worksheet("Звонки").Cell(2,3).DataType!=XLDataType.DateTime||book.Worksheet("Звонки").Cell(2,6).DataType!=XLDataType.TimeSpan)throw new Exception("Wrong date/duration types");
 if(book.Worksheet("Проверки").Cell(2,12).GetString()!="выполнено полностью"||book.Worksheet("Проверки").Cell(2,21).GetString()!="выполнено частично"||book.Worksheet("Проверки").Cell(2,24).GetString()!="соответствует справочнику")throw new Exception("Original/manual check export mixed");
 int Argb(IXLCell cell){var color=cell.Style.Fill.BackgroundColor;return color.ColorType==XLColorType.Color?color.Color.ToArgb():0;}
 if(Argb(book.Worksheet("Проверки").Cell(2,12))!=XLColor.FromHtml("#E6F0EA").Color.ToArgb()||Argb(book.Worksheet("Проверки").Cell(2,21))!=XLColor.FromHtml("#F3EEE4").Color.ToArgb()||Argb(book.Worksheet("Проверки").Cell(2,24))!=XLColor.FromHtml("#E6F0EA").Color.ToArgb())throw new Exception("Check statuses have no color");
 var operatorFill=Argb(book.Worksheet("Звонки").Cell(2,4));
 if(operatorFill!=0&&operatorFill!=XLColor.FromHtml("#F5F6F7").Color.ToArgb())throw new Exception("Operator name was colored as a status");
 var chunks=book.Worksheet("Полные тексты").RowsUsed().Skip(1).Select(r=>r.Cell(6).GetString());
 if(string.Concat(chunks)!=new string('я',40000))throw new Exception("Long text lost");
 if(book.Worksheet("Звонки").AutoFilter.IsEnabled!=true||book.Worksheet("Звонки").SheetView.SplitRow!=1)throw new Exception("Missing filters/frozen header");
}
var cancelled=Path.Combine(folder,"cancelled.xlsx");using var cts=new CancellationTokenSource();cts.Cancel();
try{ReportWriter.Write(cancelled,new[]{new ReportVersion(job,"42","")},cts.Token);throw new Exception("Cancelled export completed");}catch(OperationCanceledException){}
if(File.Exists(cancelled)||Directory.GetFiles(folder,"*.tmp.xlsx").Length>0)throw new Exception("Partial file published");
var removed=job with{id="conflict-removed",review=JsonSerializer.Serialize(new{outcome="Клиент ушёл",reason="Снят признак",conflict=false,checks=new{c1=new{completeness="выполнено частично",correctness="соответствует справочнику",reason="Прослушано",reviewer="Fixture",created="2026-11-28T11:00:00+03:00"}}})};
var addedAnalysis=JsonSerializer.Serialize(new{summary="Кратко",outcome="Клиент ушёл",reason="Причина",conflict=false,checks=new object[]{new{id="c1",requirement="Требование",requirementType="обязательное",completeness="выполнено полностью",correctness="не проверено"}}});
var added=job with{id="conflict-added",analysis=addedAnalysis,review=JsonSerializer.Serialize(new{outcome="Клиент ушёл",reason="Клиент назвал другого оператора",conflict=true})};
var conflictFile=Path.Combine(folder,"conflict.xlsx");
ReportWriter.Write(conflictFile,new[]{new ReportVersion(removed,"1","2026-11-28T10:10:00+03:00"),new ReportVersion(added,"2","2026-11-28T10:10:00+03:00")});
using(var book=new XLWorkbook(conflictFile)){
 int Column(IXLWorksheet sheet,string title){for(int i=1;i<=sheet.Row(1).LastCellUsed()!.Address.ColumnNumber;i++)if(sheet.Cell(1,i).GetString()==title)return i;throw new Exception("Missing column "+title);}
 var calls=book.Worksheet("Звонки");var model=Column(calls,"Конфликт модели");var final=Column(calls,"Итоговый конфликт");var done=Column(calls,"Выполнено");var partial=Column(calls,"Частично");
 if(calls.Cell(2,model).GetString()!="да"||calls.Cell(2,final).GetString()!="нет")throw new Exception("Cleared conflict was not separated from the model flag");
 int Argb(IXLCell cell){var color=cell.Style.Fill.BackgroundColor;return color.ColorType==XLColorType.Color?color.Color.ToArgb():0;}
 if(Argb(calls.Cell(2,model))!=XLColor.FromHtml("#F3EEE4").Color.ToArgb()||Argb(calls.Cell(2,final))==XLColor.FromHtml("#F3EEE4").Color.ToArgb())throw new Exception("Conflict flag color is missing or paints «нет»");
 if(calls.Cell(3,model).GetString()!="нет"||calls.Cell(3,final).GetString()!="да")throw new Exception("Manual conflict was not exported");
 if(calls.Cell(2,done).GetValue<int>()!=1||calls.Cell(3,done).GetValue<int>()!=1||calls.Cell(2,partial).GetValue<int>()!=0)throw new Exception("Manual conflict changed checklist counters");
 if(!book.Worksheet("Сведения").CellsUsed().Any(cell=>cell.GetString().Contains("Правка руководителя не переписывает JSON модели.")))throw new Exception("Outcome rule missing from the info sheet");
 if(calls.Cell(2,4).HasFormula)throw new Exception("Formula injection");
}
var dbFolder=Path.Combine(folder,"db");Directory.CreateDirectory(dbFolder);JobStore.DataDirectory=dbFolder;JobStore.AudioDirectory=Path.Combine(dbFolder,"Audio");
var store=new JobStore();
var transcript="Оператор: Добрый день.\nКлиент: РАСШИФРОВКА-НЕ-ДЛЯ-ЖУРНАЛА-7741";
var seeded=new Job("review-job","test.wav","Оператор","2026-11-28T10:00:00+03:00","test.wav","ready",transcript,analysis,"",connection,connection,"Правила","Тест",review:JsonSerializer.Serialize(new{checks=new{c1=new{completeness="выполнено частично",correctness="соответствует справочнику",reason="Прослушано",reviewer="Fixture",created="2026-11-28T11:00:00+03:00"}}}));
typeof(JobStore).GetMethod("Save",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(store,new object[]{seeded});
store.Correct(seeded.id,"Требует проверки","Основание без признака");
using(var review=JsonDocument.Parse(store.List().Single().review)){if(review.RootElement.TryGetProperty("conflict",out _))throw new Exception("Review without a flag invented conflict");if(review.RootElement.GetProperty("checks").GetProperty("c1").GetProperty("completeness").GetString()!="выполнено частично")throw new Exception("Outcome edit erased checks");}
if(store.List().Single().analysis!=analysis)throw new Exception("Correct rewritten model JSON");
try{store.Correct(seeded.id,"Клиент согласился","Нельзя сохранить",true);throw new Exception("Agreement stored with conflict");}catch(InvalidOperationException){}
if(store.List().Single().review.Contains("Клиент согласился"))throw new Exception("Rejected conflict was saved");
try{store.Correct(seeded.id,"Клиент ушёл","Клиент ушёл к конкуренту",true);throw new Exception("Conflict without a transcript quote was saved");}catch(InvalidOperationException){}
try{store.Correct(seeded.id,"Клиент ушёл","Оператор сказал: «Добрый день»",true);throw new Exception("Operator quote stored as a client conflict");}catch(InvalidOperationException){}
store.Correct(seeded.id,"Клиент ушёл","Клиент сказал: «РАСШИФРОВКА-НЕ-ДЛЯ-ЖУРНАЛА-7741»",true);
using(var review=JsonDocument.Parse(store.List().Single().review)){if(!review.RootElement.GetProperty("conflict").GetBoolean())throw new Exception("Manual conflict missing");if(review.RootElement.GetProperty("checks").GetProperty("c1").GetProperty("completeness").GetString()!="выполнено частично")throw new Exception("Conflict edit erased checks");}
if(store.List().Single().analysis!=analysis)throw new Exception("Manual conflict rewritten model JSON");
store.Correct(seeded.id,"Клиент ушёл","Признак снят",false);
using(var review=JsonDocument.Parse(store.List().Single().review)){if(review.RootElement.GetProperty("conflict").GetBoolean())throw new Exception("Manual conflict was not cleared");}
try{store.Correct(seeded.id,"ушёл","Причина",false);throw new Exception("Unknown outcome accepted");}catch(InvalidOperationException){}
store.RecordActivity("Открытие карточки",seeded.id,null);
store.RecordActivity("PDF",seeded.id,null);
store.RecordActivity("Excel",null,null);
store.RecordActivity("Резервная копия",null,"SkyInsight-copy.zip");
store.RecordActivity("Восстановление",null,null);
var journal=store.Activity();
if(journal.Count(row=>row.action=="Правка исхода"&&row.jobId==seeded.id)!=3)throw new Exception("Outcome corrections missing in audit");
if(journal.Count!=8||journal.Any(row=>row.actor!=Environment.UserName))throw new Exception("Activity actor missing");
if(!journal.Any(row=>row.action=="Открытие карточки"&&row.jobId==seeded.id)||!journal.Any(row=>row.action=="PDF"&&row.jobId==seeded.id)||!journal.Any(row=>row.action=="Excel"&&row.jobId==null)||!journal.Any(row=>row.action=="Резервная копия")||!journal.Any(row=>row.action=="Восстановление"))throw new Exception("Activity actions missing");
if(journal.Any(row=>(row.action+" "+row.jobId).Contains(transcript)||(row.action+" "+row.jobId).Contains("credentials.dat")))throw new Exception("Activity row leaked transcript or key");
try{store.RecordActivity("Открытие карточки",seeded.id,new string('я',81));throw new Exception("Long activity detail accepted");}catch(InvalidOperationException){}
try{store.RecordActivity("Открытие карточки",seeded.id,"C:\\credentials.dat");throw new Exception("Credential path accepted");}catch(InvalidOperationException){}
if(store.Activity().Count!=journal.Count)throw new Exception("Rejected detail was stored");
store.RecordActivity("JSON",null,null);
if(!store.Activity().Any(row=>row.action=="JSON"&&row.jobId==null))throw new Exception("JSON export was not journaled");
try{store.RecordOpen("no-such-call");throw new Exception("Unknown card was logged");}catch(InvalidOperationException){}
var opens=store.Activity().Count(row=>row.action=="Открытие карточки");
store.RecordOpen(seeded.id);
if(store.Activity().Count(row=>row.action=="Открытие карточки")!=opens+1)throw new Exception("Known card was not journaled");
Console.WriteLine("Report: four sheets, mandatory counts, multiple evidence, typed dates/duration, formula protection, long texts and cancellation OK");
Console.WriteLine("Report fixture: "+file);

var absenceNode=System.Text.Json.Nodes.JsonNode.Parse(analysis)!.AsObject();
absenceNode["checks"]![0]!["checkedInterval"]=new System.Text.Json.Nodes.JsonObject{["startSeconds"]=0,["endSeconds"]=72};
var certifiedJob=job with{analysis=absenceNode.ToJsonString(),recordingCoverage=new RecordingCoverage(true,true,72,"Inspector","Full audio and transcript reviewed","2026-11-28T12:00:00+03:00")};
var coverageFile=Path.Combine(folder,"coverage.xlsx");
ReportWriter.Write(coverageFile,new[]{new ReportVersion(certifiedJob,"certified","2026-11-28T12:01:00+03:00")});
using(var book=new XLWorkbook(coverageFile)){
 var sheet=book.Worksheet("Проверки");
 int Col(string title)=>sheet.Row(1).CellsUsed().Single(cell=>cell.GetString()==title).Address.ColumnNumber;
 if(sheet.Cell(2,Col("Проверенный интервал: начало, с")).GetDouble()!=0||sheet.Cell(2,Col("Проверенный интервал: конец, с")).GetDouble()!=72)throw new Exception("Checked interval lost in export");
 if(sheet.Cell(2,Col("Проверяющий полноту")).GetString()!="Inspector"||!sheet.Cell(2,Col("Полнота записи подтверждена")).GetBoolean()||sheet.Cell(2,Col("Дата проверки полноты")).DataType!=XLDataType.DateTime)throw new Exception("Recording attestation lost in export");
}
Console.WriteLine("XLSX recording attestation and checked interval OK");




var referenceFile=Path.Combine(folder,"references.xlsx");var factSnapshot=JsonSerializer.Serialize(new[]{new{id="fact-1",key="tariff.price",version=1,value="500",unit="руб/месяц",source="Synthetic price document",effectiveFrom="2026-01-01",effectiveUntil="2026-12-31",actor="Fixture",created="2026-01-01T00:00:00+03:00"}});
ReportWriter.Write(referenceFile,new[]{new ReportVersion(job with{references=factSnapshot},"facts-version","2026-11-28T12:00:00+03:00")});
using(var book=new XLWorkbook(referenceFile)){var sheet=book.Worksheet("Справочники");if(sheet.Cell(2,3).GetString()!="fact-1"||sheet.Cell(2,6).GetString()!="500"||sheet.Cell(2,8).GetString()!="Synthetic price document")throw new Exception("Reference snapshot missing from XLSX");}
Console.WriteLine("XLSX immutable reference fact source/value/version snapshot OK");

var classified=System.Text.Json.Nodes.JsonNode.Parse(analysis)!.AsObject();classified["clientStatus"]="Думает";classified["clientStatusConfirmed"]=true;classified["clientStatusReason"]="Отложил решение";
classified["operatorFlags"]=System.Text.Json.Nodes.JsonNode.Parse("""[{"code":"PRESSURE","label":"Давление на клиента","status":"REVIEW_REQUIRED","explanation":"Synthetic flag","evidence":[{"quote":"Цитата","speaker":"оператор"}]}]""");
var classifiedFile=Path.Combine(folder,"classification.xlsx");ReportWriter.Write(classifiedFile,new[]{new ReportVersion(job with{analysis=classified.ToJsonString()},"classification-version","2026-11-28T12:00:00+03:00")});
using(var book=new XLWorkbook(classifiedFile)){
 var sheet=book.Worksheet("Флаги оператора");if(sheet.Cell(2,3).GetString()!="PRESSURE"||sheet.Cell(2,5).GetString()!="REVIEW_REQUIRED")throw new Exception("Operator flags lost from XLSX");
 var calls=book.Worksheet("Звонки");var status=calls.Row(1).CellsUsed().Single(c=>c.GetString()=="Статус клиента").Address.ColumnNumber;if(calls.Cell(2,status).GetString()!="Думает")throw new Exception("Client status lost from XLSX");
}
Console.WriteLine("XLSX client status and separate operator flags sheet OK");

using(var book=new XLWorkbook(classifiedFile)){
 if(book.Worksheet(1).Name!="Обзор")throw new Exception("Compact overview must be first sheet");
 var overview=book.Worksheet("Обзор");if(overview.Cell(2,7).GetString()!="Думает"||!overview.Cell(2,9).GetString().Contains("Давление на клиента"))throw new Exception("Overview loses client status or preliminary flag");
 if(overview.Cell(2,8).GetString().Contains("Давление"))throw new Exception("Preliminary flag shown as confirmed");
 if(overview.Column(9).Width<30||!overview.Cell(2,9).Style.Alignment.WrapText)throw new Exception("Overview flag wrapping missing");
}
Console.WriteLine("Excel overview: first sheet, client status, confirmed vs preliminary tags and wrapping OK");
