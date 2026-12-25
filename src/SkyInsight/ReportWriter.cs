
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
    public static void Write(string file,IReadOnlyList<ReportVersion> versions,CancellationToken token=default, HashSet<string>? sections=null)
    {
        using var book=new XLWorkbook();
        var overview=book.AddWorksheet("Обзор");int overviewRow=2;
        var flagSheet=book.AddWorksheet("Флаги оператора");int flagRow=2;
        var calls=book.AddWorksheet("Звонки");var checks=book.AddWorksheet("Проверки");var evidence=book.AddWorksheet("Доказательства");var info=book.AddWorksheet("Сведения");
        bool Include(string section) => sections?.Contains(section) ?? section != "transcript";
        var transcripts = Include("transcript") ? book.AddWorksheet("Расшифровки") : null;
        var transcriptRow = 2;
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
        void Row(IXLWorksheet sheet, int row, params object?[] values)
        {
            if (sheet == flagSheet && !Include("tags") || sheet == checks && !Include("checks") ||
                sheet == evidence && !Include("evidence")) return;
            int column = 0;
            for (int i = 0; i < values.Length; i++)
            {
                if (!Include("status") && (sheet == overview && i is 6 or 10 || sheet == calls && i is 42 or 43 or 44)) continue;
                if (!Include("tags") && (sheet == overview && i is 7 or 8 || sheet == calls && i == 45)) continue;
                Cell(sheet, row, ++column, values[i]);
            }
        }
        void Headers(IXLWorksheet sheet, string[] titles) => Row(sheet, 1, titles);
        if (transcripts != null) Headers(transcripts, ["ID звонка", "Версия анализа", "Оператор", "Запись", "Расшифровка"]);
        string Str(JsonNode? node)=>node is JsonValue v&&v.TryGetValue<string>(out var value)?value:"";
        string Flag(JsonNode? node)=>node?.ToString() switch{"true"=>"да","false"=>"нет",null=>"",var text=>text};
        string FinalConflict(JsonObject source,JsonObject manual)=>manual.ContainsKey("conflict")?Flag(manual["conflict"]):Flag(source["conflict"]);
        JsonObject Parse(string text){try{return JsonNode.Parse(text) as JsonObject??new();}catch{return new();}}
        string Offset(string value)=>DateTimeOffset.TryParse(value,out var stamp)?stamp.Offset.ToString():"";
        DateTime? Date(string value)=>DateTimeOffset.TryParse(value,out var parsed)?parsed.DateTime:null;
        Headers(calls,new[]{"ID звонка","ID версии анализа","Дата добавления","Оператор","Колл-центр","Длительность","Тема","Краткое содержание","Регламент","Версия регламента","Выполнено","Частично","Не выполнено","Неисправленные несоответствия","Исправлено оператором","Недостаточно данных","Требует проверки","Неприменимые","Исход модели","Причина исхода","Конфликт модели","Итоговый конфликт","Проверка руководителем","Исход руководителя","Дата анализа","Провайдер STT","Модель STT","Провайдер LLM","Модель LLM","Состояние","Ошибка","SHA-256 регламента","Дата звонка (если известна)","Смещение даты добавления","Комментарий руководителя","Проверяющий","Дата проверки","Версия расшифровки","Оценено обязательных","Непроверяемые обязательные","Регламент действует с","Регламент действует по","Статус клиента","Статус подтверждён","Основание статуса","Флаги оператора","Внешний номер"});
        Headers(checks,new[]{"ID звонка","ID версии","Дата добавления","Оператор","Регламент","Версия регламента","ID проверки","Требование","Фрагмент регламента","Тип","Применимость","Полнота","Корректность","Требует человека","Объяснение","Недостающие сведения","Правильное значение","Источник правильного значения","Комментарий руководителя","Исходная оценка","Исправленная оценка","Проверяющий","Дата проверки","Исправленная корректность","Проверенный интервал: начало, с","Проверенный интервал: конец, с","Полнота записи подтверждена","Полнота расшифровки подтверждена","Проверяющий полноту","Основание полноты","Дата проверки полноты","Ссылки на фрагменты регламента","ID справочного значения","Версия справочного значения"});
        Headers(evidence,new[]{"ID звонка","ID версии","ID проверки","Участник","Цитата","Начало, секунды","Конец, секунды","Назначение","ID реплики","Версия расшифровки","ID сегмента STT"});
        Headers(info,new[]{"Параметр","Значение"});
        Headers(overview,new[]{"Дата проверки","Оператор","Колл-центр","Запись","Длительность","Статус проверки","Статус клиента","Флаги оператора","Теги требуют проверки","Краткое содержание","Основание статуса","ID звонка"});
        Headers(flagSheet,new[]{"ID звонка","ID версии анализа","Код","Флаг","Статус","Основание","Ограничения","Пункт регламента","Эталон","В разговоре","ID справочного значения"});
        int callRow=2,checkRow=2,evidenceRow=2,referenceRow=2;IXLWorksheet? referenceSheet=null;
        void Evidence(Job job,string version,string checkId,JsonNode? items,string purpose){
            if(items is not JsonArray array){var quote=Str(items);if(quote.Length>0)Row(evidence,evidenceRow++,job.id,version,checkId,"не определён",quote,null,null,purpose);return;}
            foreach(var item in array){
                var quote=item is JsonValue?Str(item):Str(item?["quote"]);if(quote.Length==0)continue;
                double? Number(string name)=>item is JsonObject obj&&obj[name] is JsonValue number&&number.TryGetValue<double>(out var n)?n:null;
                Row(evidence,evidenceRow++,job.id,version,checkId,item is JsonObject?Str(item["speaker"]):"не определён",quote,Number("startSeconds"),Number("endSeconds"),purpose,item is JsonObject?Str(item["utteranceId"]):"",job.transcriptVersion,item is JsonObject?Str(item["segmentId"]):"");
            }
        }
        foreach(var version in versions){
            token.ThrowIfCancellationRequested();var job=version.job;var analysis=Parse(job.analysis);var review=Parse(job.review);
            var classification=analysis["operatorFlags"] as JsonArray??new JsonArray();
            string Tags(string status)=>string.Join("; ",classification.Where(f=>Str(f?["status"])==status).Select(f=>Str(f?["label"])));
            var state=job.state switch{"ready"=>"Готово к проверке","queued"=>"В очереди","transcribing"=>"Распознавание","analyzing"=>"Анализ","needs-analysis"=>"Ожидает анализа","error"=>"Ошибка","cancelled"=>"Отменено","interrupted"=>"Прервано",_=>job.state};
            var finalStatus=Str(review["outcome"]);if(finalStatus.Length==0)finalStatus=Str(analysis["clientStatus"]);if(finalStatus.Length==0)finalStatus=Str(analysis["outcome"]);
            Row(overview,overviewRow++,Date(version.analyzed.Length>0?version.analyzed:job.created),job.person,job.centerName,job.title,job.duration>0?TimeSpan.FromSeconds(job.duration):null,state,finalStatus,Tags("FLAGGED"),Tags("REVIEW_REQUIRED"),Str(analysis["summary"]) is var brief && brief.Length>1000?brief[..1000]+"…":brief,Str(analysis["clientStatusReason"]),job.id);
            if (transcripts != null) Row(transcripts, transcriptRow++, job.id, version.versionId, job.person, job.title, job.transcript);
            if (Include("references")) foreach(var fact in (JsonNode.Parse(job.references) as JsonArray??new()).OfType<JsonObject>()){
                if(referenceSheet==null){referenceSheet=book.Worksheets.Add("Справочники");Headers(referenceSheet,new[]{"ID звонка","ID версии анализа","ID значения","Ключ","Версия","Правильное значение","Единица","Источник","Действует с","Действует по","Автор","Дата создания"});}
                Row(referenceSheet,referenceRow++,job.id,version.versionId,Str(fact["id"]),Str(fact["key"]),fact["version"]?.GetValue<int>(),Str(fact["value"]),Str(fact["unit"]),Str(fact["source"]),Str(fact["effectiveFrom"]),Str(fact["effectiveUntil"]),Str(fact["actor"]),Date(Str(fact["created"])));
            }
            var all=analysis["checks"] as JsonArray??new();var mandatory=all.OfType<JsonObject>().Where(c=>Str(c["requirementType"])=="обязательное").ToArray();
            string Full(JsonObject c)=>Str(c["completeness"]).Length>0?Str(c["completeness"]):Str(c["status"]);
            int Count(string value)=>mandatory.Count(c=>Full(c)==value);
            var completed=job.analysis.Length>0;
            int? Coverage(string name){if(!completed||analysis["coverage"]?[name] is not JsonValue number)return null;if(number.TryGetValue<int>(out var value))return value;return number.TryGetValue<long>(out var wide)?(int)wide:null;}
            int? assessed=Coverage("assessed");int? unverifiable=Coverage("unverifiable");
            if(completed&&assessed==null){assessed=0;unverifiable=0;foreach(var check in mandatory){var completeness=Full(check);if(completeness=="недостаточно данных")unverifiable++;else if(completeness is not ("не применимо" or "требует проверки")&&completeness.Length>0)assessed++;}}
            Row(calls,callRow++,job.id,version.versionId,Date(job.created),job.person,job.centerName,job.duration>0?TimeSpan.FromSeconds(job.duration):null,Str(analysis["topic"]),Str(analysis["summary"]),job.regulationName,job.regulationVersion,
                completed?Count("выполнено полностью"):null,completed?Count("выполнено частично"):null,completed?Count("не выполнено"):null,completed?mandatory.Count(c=>Str(c["correctness"])=="обнаружено несоответствие"):null,completed?mandatory.Count(c=>Str(c["correctness"])=="несоответствие исправлено"):null,
                completed?Count("недостаточно данных"):null,completed?Count("требует проверки"):null,completed?Count("не применимо"):null,Str(analysis["outcome"]),Str(analysis["reason"]),Flag(analysis["conflict"]),FinalConflict(analysis,review),job.review.Length>0?"Ручная правка":"Не проверено",Str(review["outcome"]),Date(version.analyzed),job.audio.provider,job.audio.model,job.dialog.provider,job.dialog.model,job.state,job.error,job.regulationHash,Date(job.callDate),Offset(job.created),Str(review["reason"]),Str(review["reviewer"]),Date(Str(review["created"])),job.transcriptVersion,assessed,unverifiable,job.regulationFrom,job.regulationUntil,Str(analysis["clientStatus"]),Flag(analysis["clientStatusConfirmed"]),Str(analysis["clientStatusReason"]),analysis["operatorFlags"] is JsonArray fs?string.Join("; ",fs.Select(f=>Str(f?["label"])+" ("+Str(f?["status"])+")")):"",job.externalId);
            foreach(var check in all.OfType<JsonObject>()){
                var checkId=Str(check["id"]);var completeness=Full(check);var manual=review["checks"]?[checkId];
                Row(checks,checkRow++,job.id,version.versionId,Date(job.created),job.person,job.regulationName,job.regulationVersion,checkId,Str(check["requirement"]),Str(check["regulationQuote"]),Str(check["requirementType"]),completeness=="не применимо"?"Не применимо":"Применимо / уточнить",completeness,Str(check["correctness"]),completeness is "недостаточно данных" or "требует проверки",Str(check["explanation"]),Str(check["missingInformation"]),Str(check["correctValue"]),Str(check["referenceQuote"]),Str(manual?["reason"]),completeness,Str(manual?["completeness"]),Str(manual?["reviewer"]),Date(Str(manual?["created"])),Str(manual?["correctness"]),check["checkedInterval"]?["startSeconds"]?.GetValue<double>(),check["checkedInterval"]?["endSeconds"]?.GetValue<double>(),job.recordingCoverage?.recordingComplete,job.recordingCoverage?.transcriptComplete,job.recordingCoverage?.reviewer,job.recordingCoverage?.reason,Date(job.recordingCoverage?.created??""),check["regulationSources"]?.ToJsonString(),Str(check["referenceId"]),check["referenceVersion"]?.GetValue<int>());
                Evidence(job,version.versionId,checkId,check["evidence"],"Пункт регламента");
            }
            if (Include("status")) Evidence(job,version.versionId,"",analysis["clientStatusEvidence"],"Статус клиента");
            if(Include("tags") && analysis["operatorFlags"] is JsonArray operatorFlags)foreach(var flag in operatorFlags){
                Row(flagSheet,flagRow++,job.id,version.versionId,Str(flag?["code"]),Str(flag?["label"]),Str(flag?["status"]),Str(flag?["explanation"]),flag?["limitations"]?.ToJsonString(),Str(flag?["regulationQuote"]),Str(flag?["expectedValue"]),Str(flag?["observedValue"]),Str(flag?["referenceId"]));
                Evidence(job,version.versionId,"flag-"+Str(flag?["code"]),flag?["evidence"],"Флаг оператора");
            }
            Evidence(job,version.versionId,"",analysis["outcomeEvidence"],"Исход разговора");
            Evidence(job,version.versionId,"",analysis["conflictEvidence"],"Уход к конкуренту");
        }
        var settings=new (string,string)[]{
            ("Версия формата","Sky Insight XLSX 2.1"),("Дата экспорта",DateTimeOffset.Now.ToString("O")),("Звонков",versions.Count.ToString()),("Версии анализа","Выбранная историческая либо последняя завершённая. Незавершённые записи не считаются проверенными."),
            ("Обязательные и рекомендации","В счётчики входят только пункты с типом «обязательное». Рекомендации сохраняются отдельно в проверках."),
            ("Полнота и корректность","Считаются раздельно; число доказательств не умножает число нарушений. Счётчики звонков отражают исходную оценку модели. Правки требований показаны отдельно на листе «Проверки»."),
            ("Охват","Столбцы «Оценено обязательных» и «Непроверяемые обязательные» показывают охват проверки. Непроверяемые, неприменимые и требующие проверки не превращаются в штраф и не смешиваются с нарушениями. Общий балл не рассчитывается."),
            ("Конфликт","Исход и уход к конкуренту не входят в счётчики требований регламента. Модель и ручное решение сохраняются раздельно."),
            ("Правка исхода","Исход и конфликт не входят в счётчики пунктов регламента. Правка руководителя не переписывает JSON модели."),
            ("Даты","Дата добавления не подменяет неизвестную дату самого разговора. В книге сохранено местное время из исходной ISO-метки; исходное смещение указано отдельным столбцом."),
            ("Длинные тексты","Значения свыше лимита ячейки разбиваются на части на листе «Полные тексты», без потери содержимого."),
            ("Безопасность","Пользовательские значения записаны как текст, без формул, макросов, внешних ссылок и ключей API."),
            ("Ограничения","Результаты ИИ требуют проверки. Технические дефекты и неизвестное авторство не являются доказательством нарушения.")
        };
        int infoRow=2;foreach(var item in settings)Row(info,infoRow++,item.Item1,item.Item2);
        overview.Position=1;calls.Position=2;flagSheet.Position=3;
        if (!Include("checks")) checks.Delete();
        if (!Include("evidence")) evidence.Delete();
        if (!Include("tags")) flagSheet.Delete();
        book.Style.Font.FontName="Calibri";book.Style.Font.FontSize=11;book.Style.Font.FontColor=XLColor.FromHtml("#1F2428");
        foreach(var sheet in book.Worksheets)Present(sheet);
        void Present(IXLWorksheet sheet){
            token.ThrowIfCancellationRequested();var used=sheet.RangeUsed();if(used==null)return;
            int columns=used.ColumnCount(),rows=used.RowCount();var narrative=new bool[columns+1];
            for(int column=1;column<=columns;column++){var shape=ColumnShape(sheet.Cell(1,column).GetString());sheet.Column(column).Width=shape.width;narrative[column]=shape.wrap;}
            var header=sheet.Range(1,1,1,columns);
            header.Style.Font.Bold=true;header.Style.Font.FontSize=10;header.Style.Font.FontColor=XLColor.FromHtml("#F4F5F6");header.Style.Fill.BackgroundColor=XLColor.FromHtml("#32363C");
            header.Style.Alignment.WrapText=true;header.Style.Alignment.Vertical=XLAlignmentVerticalValues.Center;header.Style.Alignment.Horizontal=XLAlignmentHorizontalValues.Left;
            sheet.Row(1).Height=34;sheet.SheetView.FreezeRows(1);if(sheet.Name!="Сведения")sheet.SheetView.FreezeColumns(1);
            sheet.ShowGridLines=false;sheet.PageSetup.PageOrientation=XLPageOrientation.Landscape;sheet.PageSetup.PaperSize=XLPaperSize.A4Paper;sheet.PageSetup.SetRowsToRepeatAtTop(1,1);
            used.SetAutoFilter();used.Style.Border.InsideBorder=XLBorderStyleValues.Hair;used.Style.Border.InsideBorderColor=XLColor.FromHtml("#E4E6EA");
            var paper=XLColor.FromHtml("#F5F6F7");
            for(int row=2;row<=rows;row++){
                token.ThrowIfCancellationRequested();if(row%2==0)sheet.Range(row,1,row,columns).Style.Fill.BackgroundColor=paper;
                sheet.Row(row).Height=20;sheet.Row(row).Style.Alignment.Vertical=XLAlignmentVerticalValues.Center;sheet.Row(row).Style.Alignment.WrapText=false;
                var lines=1;
                for(int column=1;column<=columns;column++)if(narrative[column]){var cell=sheet.Cell(row,column);cell.Style.Alignment.WrapText=true;cell.Style.Alignment.Vertical=XLAlignmentVerticalValues.Top;lines=Math.Max(lines,WrappedLines(cell.GetString(),sheet.Column(column).Width));}
                if(lines>1)sheet.Row(row).Height=Math.Min(8+lines*15,96);
            }
            foreach(var title in sheet.Name=="Звонки"?new[]{"Исход модели","Конфликт модели","Итоговый конфликт","Исход руководителя","Состояние"}:sheet.Name=="Проверки"?new[]{"Полнота","Корректность","Применимость","Исходная оценка","Исправленная оценка","Исправленная корректность"}:Array.Empty<string>()){
                int column=0;for(int i=1;i<=columns;i++)if(sheet.Cell(1,i).GetString()==title){column=i;break;}
                if(column==0)continue;
                for(int row=2;row<=rows;row++)PaintStatus(sheet.Cell(row,column));
            }
        }
        static (double width,bool wrap) ColumnShape(string title)=>title switch{
            "ID звонка" or "SHA-256 регламента" or "Внешний номер"=> (30,false),
            "Флаги оператора" or "Теги требуют проверки" or "Основание" or "Ограничения" or "Основание статуса" or "Пункт регламента" or "Краткое содержание" or "Расшифровка" or "Цитата" or "Фрагмент регламента" or "Объяснение" or "Требование"=> (44,true),
            "Причина исхода" or "Комментарий руководителя" or "Недостающие сведения" or "Правильное значение" or "Источник правильного значения" or "Ошибка" or "Значение"=> (38,true),
            "Дата добавления" or "Дата анализа" or "Дата проверки" or "Дата звонка (если известна)"=> (22,false),
            "Длительность" or "Версия регламента" or "Версия расшифровки" or "Смещение даты добавления" or "Начало, секунды" or "Конец, секунды"=> (16,false),
            "Выполнено" or "Частично" or "Не выполнено" or "Исправлено оператором" or "Недостаточно данных" or "Требует проверки" or "Неприменимые" or "Оценено обязательных" or "Непроверяемые обязательные"=> (16,false),
            "Неисправленные несоответствия"=> (18,false),
            "Оператор" or "Колл-центр" or "Запись"=> (28,true),
            "Статус клиента" or "Статус проверки"=> (22,true),
            "Параметр"=> (28,false),
            _=> (22,false)
        };
        static int WrappedLines(string text,double width){
            if(string.IsNullOrEmpty(text))return 1;
            var perLine=Math.Max(8,width*1.15);
            var count=0;
            foreach(var part in text.Replace("\r\n","\n").Split('\n'))count+=Math.Max(1,(int)Math.Ceiling(part.Length/perLine));
            return count;
        }
        static void PaintStatus(IXLCell cell){
            var (fill,font)=cell.GetString() switch{
                "выполнено полностью" or "соответствует справочнику" or "Клиент согласился" or "ready"=>("#E6F0EA","#244237"),
                "выполнено частично" or "несоответствие исправлено" or "Клиент ушёл" or "interrupted" or "да"=>("#F3EEE4","#5A4932"),
                "не выполнено" or "обнаружено несоответствие" or "error" or "cancelled"=>("#F3E7E4","#6A3C38"),
                "недостаточно данных" or "Недостаточно данных" or "требует проверки" or "Требует проверки" or "не проверено" or "queued" or "transcribing" or "analyzing"=>("#EEEFF1","#3E4651"),
                "не применимо" or "Не применимо"=>("#F4F5F6","#5E656E"),
                _=>("", "")
            };
            if(fill.Length==0)return;
            cell.Style.Fill.BackgroundColor=XLColor.FromHtml(fill);
            cell.Style.Font.FontColor=XLColor.FromHtml(font);
        }
        var temporary=file+"."+Guid.NewGuid()+".tmp.xlsx";
        try{token.ThrowIfCancellationRequested();book.SaveAs(temporary);token.ThrowIfCancellationRequested();File.Move(temporary,file,true);}
        finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
}
