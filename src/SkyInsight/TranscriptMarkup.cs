
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
namespace SkyInsight;
public static class TranscriptMarkup
{
    public static string[] Lines(string text)=>text.Replace("\r\n","\n").Split((char)10);
    public static string Apply(string original,IReadOnlyDictionary<int,string> roles){
        var lines=Lines(original);
        if(lines.Length>10000||original.Length>200000)throw new InvalidOperationException("Расшифровка слишком большая для ручной разметки.");
        foreach(var entry in roles)if(entry.Key<0||entry.Key>=lines.Length||!new[]{"оператор","клиент","не определён"}.Contains(entry.Value))throw new InvalidOperationException("Некорректная роль или номер реплики.");
        return string.Join(Environment.NewLine,lines.Select((line,index)=>{
            if(!roles.TryGetValue(index,out var role)||string.IsNullOrWhiteSpace(line))return line;
            var time=Regex.Match(line,@"^[[][0-9:]+[]] *");
            var prefix=time.Success?time.Value:"";var content=time.Success?line.Substring(time.Length):line;
            content=Regex.Replace(content,@"^(?:Оператор|Клиент|Участник [^:]{1,60}|Канал [^:]{1,60}|Speaker [^:]{1,60}): *","",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            return prefix+(role=="оператор"?"Оператор":role=="клиент"?"Клиент":"Участник ?")+": "+content;
        }));
    }
    public static string ApplyRoles(string segments,IReadOnlyDictionary<int,string> roles){
        if(string.IsNullOrWhiteSpace(segments))return string.IsNullOrWhiteSpace(segments)?"[]":segments;
        JsonNode? root;
        try{root=JsonNode.Parse(segments);}catch(JsonException){return segments;}
        if(root is not JsonArray rows)return segments;
        for(var i=0;i<rows.Count;i++){
            if(rows[i] is not JsonObject item||!roles.TryGetValue(i,out var role))continue;
            item["role"]=role;
        }
        return rows.ToJsonString();
    }
}
