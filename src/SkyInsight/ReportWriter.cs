
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading;
using ClosedXML.Excel;

namespace SkyInsight;
public record ReportVersion(Job job,string versionId,string analyzed);
public static class ReportWriter
{
    public static void Write(string file,IReadOnlyList<ReportVersion> versions,CancellationToken token=default)
    {
        using var book=new XLWorkbook();
        var calls=book.AddWorksheet("Звонки");var checks=book.AddWorksheet("Проверки");var evidence=book.AddWorksheet("Доказательства");var info=book.AddWorksheet("Сведения");
        IXLWorksheet? overflow=null;int overflowRow=2,overflowId=0;
        void Cell(IXLWorksheet sheet,int row,int column,object? value){
            token.ThrowIfCancellationRequested();var cell=sheet.Cell(row,column);
            switch(value){
                case null:break;
                case DateTime date:cell.Value=date;cell.Style.DateFormat.Format="dd.MM.yyyy HH:mm:ss";break;
                case TimeSpan time:cell.Value=time;cell.Style.NumberFormat.Format="[h]:mm:ss";break;
                case int number:cell.Value=number;break;
                case double number:cell.Value=number;break;
                case bool flag:cell.Value=flag;break;
                default:
                    var text=value.ToString()??"";
                    if(text.Length>32767){
                        if(overflow==null){overflow=book.AddWorksheet("Полные тексты");Headers(overflow,new[]{"ID текста","Лист","Строка","Столбец","Часть","Текст"});}
                        var id="text-"+(++overflowId);int part=0;
                        for(int at=0;at<text.Length;at+=30000){Cell(overflow,overflowRow,1,id);Cell(overflow,overflowRow,2,sheet.Name);Cell(overflow,overflowRow,3,row);Cell(overflow,overflowRow,4,column);Cell(overflow,overflowRow,5,++part);Cell(overflow,overflowRow++,6,text.Substring(at,Math.Min(30000,text.Length-at)));}
                        text="Полный текст сохранён на листе «Полные тексты», ID "+id;
                    }
                    cell.Value=text;break;
            }
        }
        void Headers(IXLWorksheet sheet,string[] titles){for(int i=0;i<titles.Length;i++)Cell(sheet,1,i+1,titles[i]);}
        void Row(IXLWorksheet sheet,int row,params object?[] values){for(int i=0;i<values.Length;i++)Cell(sheet,row,i+1,values[i]);}
        string Str(JsonNode? node)=>node is JsonValue v&&v.TryGetValue<string>(out var value)?value:"";
        string Flag(JsonNode? node)=>node?.ToString() switch{"true"=>"да","false"=>"нет",null=>"",var text=>text};
        string FinalConflict(JsonObject source,JsonObject manual)=>manual.ContainsKey("conflict")?Flag(manual["conflict"]):Flag(source["conflict"]);
        JsonObject Parse(string text){try{return JsonNode.Parse(text) as JsonObject??new();}catch{return new();}}
        string Offset(string value)=>DateTimeOffset.TryParse(value,out var stamp)?stamp.Offset.ToString():"";
        DateTime? Date(string value)=>DateTimeOffset.TryParse(value,out var parsed)?parsed.DateTime:null;
        Headers(calls,new[]{"ID звонка","ID версии анализа","Дата добавления","Оператор","Колл-центр","Длительность","Тема","Краткое содержание","Регламент","Версия регламента","Выполнено","Частично","Не выполнено","Неисправленные несоответствия","Исправлено оператором","Недостаточно данных","Требует проверки","Неприменимые","Исход модели","Причина исхода","Конфликт модели","Итоговый конфликт","Проверка руководителем","Исход руководителя","Дата анализа","Провайдер STT","Модель STT","Провайдер LLM","Модель LLM","Состояние","Ошибка","SHA-256 регламента","Дата звонка (если известна)","Смещение даты добавления","Комментарий руководителя","Проверяющий","Дата проверки","Версия расшифровки"});
        Headers(checks,new[]{"ID звонка","ID версии","Дата добавления","Оператор","Регламент","Версия регламента","ID проверки","Требование","Фрагмент регламента","Тип","Применимость","Полнота","Корректность","Требует человека","Объяснение","Недостающие сведения","Правильное значение","Источник правильного значения","Комментарий руководителя","Исходная оценка","Исправленная оценка","Проверяющий","Дата проверки","Исправленная корректность"});
        Headers(evidence,new[]{"ID звонка","ID версии","ID проверки","Участник","Цитата","Начало, секунды","Конец, секунды","Назначение"});
        Headers(info,new[]{"Параметр","Значение"});
        int callRow=2,checkRow=2,evidenceRow=2;
        void Evidence(Job job,string version,string checkId,JsonNode? items,string purpose){
            if(items is not JsonArray array){var quote=Str(items);if(quote.Length>0)Row(evidence,evidenceRow++,job.id,version,checkId,"не определён",quote,null,null,purpose);return;}
            foreach(var item in array){
                var quote=item is JsonValue?Str(item):Str(item?["quote"]);if(quote.Length==0)continue;
                double? Number(string name)=>item is JsonObject obj&&obj[name] is JsonValue number&&number.TryGetValue<double>(out var n)?n:null;
                Row(evidence,evidenceRow++,job.id,version,checkId,item is JsonObject?Str(item["speaker"]):"не определён",quote,Number("startSeconds"),Number("endSeconds"),purpose);
            }
        }
        foreach(var version in versions){
            token.ThrowIfCancellationRequested();var job=version.job;var analysis=Parse(job.analysis);var review=Parse(job.review);
            var all=analysis["checks"] as JsonArray??new();var mandatory=all.OfType<JsonObject>().Where(c=>Str(c["requirementType"])=="обязательное").ToArray();
            string Full(JsonObject c)=>Str(c["completeness"]).Length>0?Str(c["completeness"]):Str(c["status"]);
            int Count(string value)=>mandatory.Count(c=>Full(c)==value);
            var completed=job.analysis.Length>0;
            Row(calls,callRow++,job.id,version.versionId,Date(job.created),job.person,job.centerName,job.duration>0?TimeSpan.FromSeconds(job.duration):null,Str(analysis["topic"]),Str(analysis["summary"]),job.regulationName,job.regulationVersion,
                completed?Count("выполнено полностью"):null,completed?Count("выполнено частично"):null,completed?Count("не выполнено"):null,completed?mandatory.Count(c=>Str(c["correctness"])=="обнаружено несоответствие"):null,completed?mandatory.Count(c=>Str(c["correctness"])=="несоответствие исправлено"):null,
                completed?Count("недостаточно данных"):null,completed?Count("требует проверки"):null,completed?Count("не применимо"):null,Str(analysis["outcome"]),Str(analysis["reason"]),Flag(analysis["conflict"]),FinalConflict(analysis,review),job.review.Length>0?"Ручная правка":"Не проверено",Str(review["outcome"]),Date(version.analyzed),job.audio.provider,job.audio.model,job.dialog.provider,job.dialog.model,job.state,job.error,job.regulationHash,Date(job.callDate),Offset(job.created),Str(review["reason"]),Str(review["reviewer"]),Date(Str(review["created"])),job.transcriptVersion);
            foreach(var check in all.OfType<JsonObject>()){
                var checkId=Str(check["id"]);var completeness=Full(check);var manual=review["checks"]?[checkId];
                Row(checks,checkRow++,job.id,version.versionId,Date(job.created),job.person,job.regulationName,job.regulationVersion,checkId,Str(check["requirement"]),Str(check["regulationQuote"]),Str(check["requirementType"]),completeness=="не применимо"?"Не применимо":"Применимо / уточнить",completeness,Str(check["correctness"]),completeness is "недостаточно данных" or "требует проверки",Str(check["explanation"]),Str(check["missingInformation"]),Str(check["correctValue"]),Str(check["referenceQuote"]),Str(manual?["reason"]),completeness,Str(manual?["completeness"]),Str(manual?["reviewer"]),Date(Str(manual?["created"])),Str(manual?["correctness"]));
                Evidence(job,version.versionId,checkId,check["evidence"],"Пункт регламента");
            }
            Evidence(job,version.versionId,"",analysis["outcomeEvidence"],"Исход разговора");
            Evidence(job,version.versionId,"",analysis["conflictEvidence"],"Уход к конкуренту");
        }
        var settings=new (string,string)[]{
            ("Версия формата","Sky Insight XLSX 2.0"),("Дата экспорта",DateTimeOffset.Now.ToString("O")),("Звонков",versions.Count.ToString()),("Версии анализа","Выбранная историческая либо последняя завершённая. Незавершённые записи не считаются проверенными."),
            ("Обязательные и рекомендации","В счётчики входят только пункты с типом «обязательное». Рекомендации сохраняются отдельно в проверках."),
            ("Полнота и корректность","Считаются раздельно; число доказательств не умножает число нарушений. Счётчики звонков отражают исходную оценку модели. Правки требований показаны отдельно на листе «Проверки»."),
            ("Охват","Непроверяемые, неприменимые и требующие проверки не превращаются в штраф. Общий балл не рассчитывается."),
            ("Конфликт","Исход и уход к конкуренту не входят в счётчики требований регламента. Модель и ручное решение сохраняются раздельно."),
            ("Правка исхода","Исход и конфликт не входят в счётчики пунктов регламента. Правка руководителя не переписывает JSON модели."),
            ("Даты","Дата добавления не подменяет неизвестную дату самого разговора. В книге сохранено местное время из исходной ISO-метки; исходное смещение указано отдельным столбцом."),
            ("Длинные тексты","Значения свыше лимита ячейки разбиваются на части на листе «Полные тексты», без потери содержимого."),
            ("Безопасность","Пользовательские значения записаны как текст, без формул, макросов, внешних ссылок и ключей API."),
            ("Ограничения","Результаты ИИ требуют проверки. Технические дефекты и неизвестное авторство не являются доказательством нарушения.")
        };
        int infoRow=2;foreach(var item in settings)Row(info,infoRow++,item.Item1,item.Item2);
        foreach(var sheet in book.Worksheets){
            token.ThrowIfCancellationRequested();var used=sheet.RangeUsed();if(used==null)continue;
            sheet.SheetView.FreezeRows(1);if(sheet.Name!="Сведения")sheet.SheetView.FreezeColumns(sheet.Name=="Доказательства"?3:4);used.SetAutoFilter();used.Style.Alignment.Vertical=XLAlignmentVerticalValues.Top;used.Style.Alignment.WrapText=true;
            sheet.Row(1).Style.Font.Bold=true;sheet.Row(1).Style.Fill.BackgroundColor=XLColor.FromHtml("#E5E7EB");sheet.Row(1).Height=36;
            sheet.Columns(1,used.ColumnCount()).Width=24;sheet.Column(1).Width=36;
            if(sheet.Name=="Сведения")sheet.Column(2).Width=100;
            for(int row=2;row<=used.RowCount();row++){token.ThrowIfCancellationRequested();sheet.Row(row).AdjustToContents(1,used.ColumnCount(),24,180);}
            if(sheet.Name=="Проверки")for(int row=2;row<=used.RowCount();row++){
                var status=sheet.Cell(row,12).GetString();
                sheet.Cell(row,12).Style.Font.FontColor=XLColor.FromHtml(status=="выполнено полностью"?"#166534":status=="не выполнено"?"#991B1B":"#4B5563");
            }
        }
        var temporary=file+"."+Guid.NewGuid()+".tmp.xlsx";
        try{token.ThrowIfCancellationRequested();book.SaveAs(temporary);token.ThrowIfCancellationRequested();File.Move(temporary,file,true);}
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
}
