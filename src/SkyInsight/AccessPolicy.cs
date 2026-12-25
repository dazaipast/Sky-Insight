using System;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text.Json;
namespace SkyInsight;
public sealed record ProcessingPermission(string endpoint,string recipient,string region,string basis,string expires,bool foreignException=false);
public sealed record AccessConfiguration(string[] administrators,string[] reviewers,ProcessingPermission[]? processing=null);
public sealed record AccessRights(bool managed,bool administrator,bool reviewer,string sid);
public static class AccessPolicy
{
    public static string PolicyFile=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"SkyInsight","access-policy.json");
    public static AccessRights Evaluate(AccessConfiguration? policy,string sid,Func<string,bool> member){
        if(policy==null)return new(false,true,true,sid);
        if(policy.administrators==null||policy.reviewers==null||policy.administrators.Length==0)throw new InvalidOperationException("Политика доступа должна назначать администраторов и проверяющих по Windows SID.");
        bool Matches(string[] entries)=>entries.Any(value=>value==sid||member(value));
        var admin=Matches(policy.administrators);return new(true,admin,admin||Matches(policy.reviewers),sid);
    }
    internal static Func<AccessConfiguration?>? TestConfiguration {get;set;}
    private static AccessConfiguration? Load(){
        if(TestConfiguration!=null)return TestConfiguration();
        if(!File.Exists(PolicyFile))return null;
        try{return JsonSerializer.Deserialize<AccessConfiguration>(File.ReadAllText(PolicyFile))??throw new JsonException();}
        catch(JsonException){throw new InvalidOperationException("Повреждена политика организации.");}
    }
    public static bool ProcessingAllowed(AccessConfiguration? policy,string provider,string endpoint,DateTimeOffset now){
        if(!Uri.TryCreate(endpoint,UriKind.Absolute,out var uri))return false;
        if(policy==null)return uri.Scheme=="https"&&uri.UserInfo.Length==0&&uri.Query.Length==0&&uri.Fragment.Length==0||provider=="local"&&uri.IsLoopback&&uri.Scheme=="http";
        if(provider=="local"&&uri.IsLoopback)return true;
        if(uri.Scheme!="https"||uri.UserInfo.Length>0||uri.Query.Length>0||uri.Fragment.Length>0)return false;
        return policy.processing?.Any(permission=>permission!=null&&Uri.TryCreate(permission.endpoint,UriKind.Absolute,out var allowed)&&allowed.AbsoluteUri.TrimEnd('/')==uri.AbsoluteUri.TrimEnd('/')&&!string.IsNullOrWhiteSpace(permission.recipient)&&!string.IsNullOrWhiteSpace(permission.basis)&&(permission.region=="RU"||permission.foreignException)&&DateTimeOffset.TryParse(permission.expires,out var expires)&&expires>now)==true;
    }
    public static void DemandProcessing(string provider,string endpoint){
        var policy=Load();
        if(ProcessingAllowed(policy,provider,endpoint,DateTimeOffset.Now))return;
        throw new InvalidOperationException(policy==null?"Обычный HTTP допускается только для локального сервера на этом компьютере. Для внешнего сервера нужен HTTPS.":"Внешний получатель не допущен действующей политикой организации. Нужны адрес, получатель, регион, основание и срок разрешения; обратитесь к администратору.");
    }
    public static AccessRights Current(){
        using var identity=WindowsIdentity.GetCurrent();var principal=new WindowsPrincipal(identity);var sid=identity.User?.Value??throw new InvalidOperationException("Не определён Windows SID пользователя.");
        AccessConfiguration? policy=null;
        if(File.Exists(PolicyFile)){
            try{policy=JsonSerializer.Deserialize<AccessConfiguration>(File.ReadAllText(PolicyFile))??throw new JsonException();foreach(var item in policy.administrators.Concat(policy.reviewers))_ = new SecurityIdentifier(item);}
            catch(Exception error)when(error is JsonException or ArgumentException or NullReferenceException){throw new InvalidOperationException("Повреждена политика доступа организации. Обратитесь к администратору.");}
        }
        return Evaluate(policy,sid,value=>principal.IsInRole(new SecurityIdentifier(value)));
    }
    public static bool IsAppDocument(string address)=>Uri.TryCreate(address,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&uri.Host=="skyinsight.example"&&uri.IsDefaultPort&&uri.UserInfo.Length==0&&uri.AbsolutePath=="/index.html";
    public static bool RequiresAdministrator(string action)=>action is "books.read" or "books.publish" or "books.link" or "jobs.delete" or "references.delete" or "directory.deleteCenter" or "references.add" or "references.archive" or "retention.save" or "retention.delete" or "jobs.restore" or "save" or "import" or "delete" or "directory.center" or "directory.operator" or "directory.archive" or "directory.importLegacy" or "regulations.import" or "regulations.archive" || action.StartsWith("connections.",StringComparison.Ordinal)&&action is not ("connections.list" or "connections.audit");
    public static void Demand(string action){
        var rights=Current();if(!rights.reviewer)throw new InvalidOperationException("У пользователя Windows нет доступа к Sky Insight по политике организации.");
        if(RequiresAdministrator(action)&&!rights.administrator)throw new InvalidOperationException("Для этого действия нужны полномочия администратора Sky Insight.");
    }
}




