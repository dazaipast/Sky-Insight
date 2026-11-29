using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace SkyInsight;

public record Connection(string id, string name, string provider, string kind, string endpoint, string model, string folder, string secret, bool approved, bool enabled, bool verified = false, int timeout = 120,string auth="bearer");
public sealed class Connections
{
    private static readonly AsyncLocal<CancellationToken> RequestToken=new();
    private static readonly AsyncLocal<string?> SegmentBox=new();
    internal static int PollLimit=40;
    internal static int PollPauseMilliseconds=0;
    internal static Connection? OAuthSource;
    public static string CurrentSegments=>string.IsNullOrWhiteSpace(SegmentBox.Value)?"[]":SegmentBox.Value!;
    public static string MarkedTranscript="";
    public static string MarkedSegments="";
    private readonly CredentialStore vault;
    public Func<Connection,string,string,string,string?,string>? RememberCheck;
    public Connections(string? storagePath=null) => vault=new(storagePath??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SkyInsight", "connections.dat"));
    private readonly SemaphoreSlim mutex = new(1,1);
    public List<Connection> Read(){
        var result=new List<Connection>();
        foreach(var item in vault.Read().Values){
            Connection? connection;
            try{connection=JsonSerializer.Deserialize<Connection>(item.Key);}catch(JsonException){continue;}
            if(connection==null||string.IsNullOrWhiteSpace(connection.name)||(connection.kind!="audio"&&connection.kind!="dialog"))continue;
            result.Add(connection);
        }
        return result;
    }
    internal void Write(List<Connection> items) => vault.Write(items.ToDictionary(c => c.id, c => new Credential(JsonSerializer.Serialize(c), "")));
    public object List() => Read().Select(c => new { c.id,c.name,c.provider,c.kind,c.endpoint,c.model,c.folder,c.approved,c.enabled,c.verified,c.timeout, hasSecret = c.secret.Length > 0 }).ToArray();
    public async Task<object> Handle(string action, JsonElement data)
    {
        await mutex.WaitAsync();
        try
        {
            var items=Read();
            if(action=="connections.list")return List();
            var id=data.TryGetProperty("connectionId",out var ident)?ident.GetString():"";
            var old=items.Find(c=>c.id==id);
            if(action=="connections.delete"){if(old==null)throw new InvalidOperationException("Подключение не найдено.");items.Remove(old);Write(items);return new {message="Подключение удалено."};}
            if(action=="connections.save"||action=="connections.import"){
                var input=data.GetProperty("connection");
                var value=JsonSerializer.Deserialize<Connection>(input.GetRawText()) ?? throw new InvalidOperationException("Нет настроек.");
                if(action=="connections.import"){
                    var picker=new Microsoft.Win32.OpenFileDialog{Filter="Ключ или токен|*.txt;*.json"};
                    if(picker.ShowDialog()!=true)return new{cancelled=true};
                    if(new FileInfo(picker.FileName).Length>65536)throw new InvalidOperationException("Файл должен быть меньше 64 КБ.");
                    var secret=File.ReadAllText(picker.FileName).Trim();
                    if(Path.GetExtension(picker.FileName).ToLowerInvariant()==".json"){
                        using var json=JsonDocument.Parse(secret);
                        if(json.RootElement.TryGetProperty("private_key",out _))throw new InvalidOperationException("Нужен API-ключ или access token, а не private_key.");
                        secret=json.RootElement.TryGetProperty("api_key",out var key)?key.GetString()??"":json.RootElement.GetProperty("access_token").GetString()??"";
                    }
                    value=value with{secret=secret};
                }
                if(string.IsNullOrWhiteSpace(value.name)||string.IsNullOrWhiteSpace(value.model))throw new InvalidOperationException("Укажите название и модель.");
                if(value.provider=="yandex"&&value.kind=="dialog"&&string.IsNullOrWhiteSpace(value.folder))throw new InvalidOperationException("Укажите ID каталога Yandex Cloud.");
                if(value.kind!="audio"&&value.kind!="dialog")throw new InvalidOperationException("Выберите назначение.");
                if(value.provider=="gigaam"&&value.kind!="audio")throw new InvalidOperationException("GigaAM API только распознаёт. Отчёт выбирается отдельным подключением.");
                ValidateEndpoint(value);
                old=items.Find(c=>c.id==value.id);
                value=value with {id=old?.id??Guid.NewGuid().ToString(),secret=string.IsNullOrEmpty(value.secret)?old?.provider==value.provider?old.secret:"":value.secret,verified=false,timeout=Math.Clamp(value.timeout,15,600)};
                if(value.provider!="local"&&string.IsNullOrWhiteSpace(value.secret))throw new InvalidOperationException("Добавьте ключ или токен.");
                items.RemoveAll(c=>c.id==value.id);items.Add(value);Write(items);
                return new {message="Подключение сохранено. Выполните проверку.",connectionId=value.id};
            }
            if(old==null)throw new InvalidOperationException("Подключение не найдено.");

            if(action=="connections.models"){
                if(old.kind!="dialog")throw new InvalidOperationException("Для распознавания выберите модель по документации провайдера.");
                var c=await ResolveOAuth(old);using var client=Client(c);using var result=await Send(client,c,"models",null,HttpMethod.Get);
                var root=result.RootElement;
                var array=c.provider=="gemini"?root.GetProperty("models"):root.GetProperty("data");
                var models=array.EnumerateArray().Select(m=>m.TryGetProperty("id",out var id)?id.GetString():m.GetProperty("name").GetString()?.Replace("models/","")).Where(m=>!string.IsNullOrWhiteSpace(m)).Take(500).ToArray();
                return new{models,message="Загружен список моделей аккаунта."};
            }
            if(action=="connections.check"){
                if(!old.enabled)throw new InvalidOperationException("Сначала включите подключение.");
                if(old.kind=="audio")throw new InvalidOperationException("Проверка аудио выполняется на выбранном учебном файле через «Проверить на файле». Файл будет отправлен выбранному сервису.");
                const string sample="Это синтетический тест. Оператор: Добрый день, компания Север, меня зовут Анна. Клиент: Спасибо, я согласен.";
                var reply=await Analyze(old,sample,"Оператор должен представиться.");
                if(string.IsNullOrWhiteSpace(reply))throw new InvalidOperationException("Модель вернула пустой результат.");
                var jobId=RememberCheck?.Invoke(old with{secret=""},"Пробный анализ · "+old.model,sample,reply,null);
                items.Remove(old);items.Add(old with {verified=true});Write(items);return new {message="Пробный анализ выполнен. Результат записан в журнал.",jobId};
            }
            if(action=="connections.testAudio"){
                if(!old.enabled)throw new InvalidOperationException("Подключение отключено.");
                var picker=new Microsoft.Win32.OpenFileDialog{Filter="Учебное аудио|*.mp3;*.wav;*.m4a;*.ogg;*.flac"};
                if(picker.ShowDialog()!=true)return new {cancelled=true};
                var text=await Transcribe(old,picker.FileName);
                if(string.IsNullOrWhiteSpace(text))throw new InvalidOperationException("Речь не распознана.");
                var jobId=RememberCheck?.Invoke(old with{secret=""},Path.GetFileName(picker.FileName),text,"",picker.FileName);
                items.Remove(old);items.Add(old with {verified=true});Write(items);
                return new {message="Распознавание выполнено. Текст записан в журнал.",jobId,transcript=text};
            }
            throw new InvalidOperationException("Неизвестная операция.");
        } finally {mutex.Release();}
    }
    public static void ValidateEndpoint(Connection c)
    {
        if(!Uri.TryCreate(c.endpoint,UriKind.Absolute,out var uri)||!string.IsNullOrEmpty(uri.UserInfo)||!string.IsNullOrEmpty(uri.Query)||!string.IsNullOrEmpty(uri.Fragment))throw new InvalidOperationException("Укажите базовый адрес без параметров и паролей.");
        if(uri.Scheme!="https" && !(c.provider=="local"&&uri.IsLoopback&&uri.Scheme=="http"))throw new InvalidOperationException("Нужен HTTPS. HTTP разрешён только локальному серверу на этом компьютере.");
        if(c.provider!="local"&&c.provider!="compatible"&&c.provider!="gigaam"&&!uri.IsDefaultPort)throw new InvalidOperationException("Для облачного провайдера разрешён стандартный порт HTTPS.");
        var hosts=new Dictionary<string,string[]>{{"openai",new[]{"api.openai.com"}},{"yandex",new[]{"ai.api.cloud.yandex.net","stt.api.cloud.yandex.net"}},{"anthropic",new[]{"api.anthropic.com"}},{"gemini",new[]{"generativelanguage.googleapis.com"}},{"mistral",new[]{"api.mistral.ai"}},{"deepseek",new[]{"api.deepseek.com"}},{"qwen",new[]{"dashscope-intl.aliyuncs.com","dashscope.aliyuncs.com"}},{"gigachat",new[]{"gigachat.devices.sberbank.ru","api.giga.chat"}},{"salute",new[]{"smartspeech.sber.ru"}},{"deepgram",new[]{"api.deepgram.com"}},{"assembly",new[]{"api.assemblyai.com"}},{"google",new[]{"speech.googleapis.com"}}};
        if(c.provider=="gigaam"){if(uri.IsLoopback)throw new InvalidOperationException("GigaAM API запускается на другом компьютере. Укажите его адрес, а не этот ПК.");if(!c.approved)throw new InvalidOperationException("Подтвердите адрес компьютера, где запущен GigaAM.");}
        else if(c.provider=="local"||c.provider=="compatible"){if(!c.approved)throw new InvalidOperationException("Подтвердите разрешённый адрес сервера.");}
        else if(c.provider=="azure"){if(!uri.Host.EndsWith(".cognitiveservices.azure.com")&&!uri.Host.EndsWith(".api.cognitive.microsoft.com"))throw new InvalidOperationException("Укажите адрес ресурса Azure Speech.");}
        else if(!hosts.TryGetValue(c.provider,out var allowed)||!allowed.Contains(uri.Host))throw new InvalidOperationException("Адрес не соответствует выбранному провайдеру.");
    }
    internal static Func<Connection,HttpClient>? TestClientFactory = null;
    private static HttpClient Client(Connection c) => TestClientFactory?.Invoke(c) ?? new(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(c.timeout)};

    private static async Task<Connection> ResolveOAuth(Connection c){
        if(c.auth!="oauth")return c;
        if(c.provider!="gigachat"&&c.provider!="salute")throw new InvalidOperationException("OAuth не поддерживается этим адаптером.");
        using var client=Client(c);using var request=new HttpRequestMessage(HttpMethod.Post,"https://ngw.devices.sberbank.ru:9443/api/v2/oauth");
        request.Headers.Authorization=new AuthenticationHeaderValue("Basic",c.secret);
        request.Headers.Add("RqUID",Guid.NewGuid().ToString());
        var scope=string.IsNullOrWhiteSpace(c.folder)?c.provider=="gigachat"?"GIGACHAT_API_PERS":"SALUTE_SPEECH_PERS":c.folder;
        request.Content=new FormUrlEncodedContent(new Dictionary<string,string>{{"scope",scope}});
        using var response=await client.SendAsync(request,RequestToken.Value);
        if(!response.IsSuccessStatusCode)throw new InvalidOperationException("Не удалось получить OAuth access token. Проверьте Authorization key, scope и доверенные сертификаты Windows.");
        using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(RequestToken.Value));
        return c with{secret=json.RootElement.GetProperty("access_token").GetString()??"",auth="bearer"};
    }
    private static void Auth(HttpRequestMessage request,Connection c)
    {
        if(c.provider=="anthropic"){request.Headers.Add("x-api-key",c.secret);request.Headers.Add("anthropic-version","2023-06-01");}
        else if(c.provider=="gemini"||c.provider=="google")request.Headers.Add("x-goog-api-key",c.secret);
        else if(c.provider=="azure")request.Headers.Add("Ocp-Apim-Subscription-Key",c.secret);
        else if(c.provider=="assembly")request.Headers.TryAddWithoutValidation("Authorization",c.secret);
        else if(c.secret.Length>0)request.Headers.Authorization=new AuthenticationHeaderValue(c.provider=="deepgram"?"Token":c.provider=="yandex"&&c.kind=="audio"?"Api-Key":"Bearer",c.secret);
        if(c.provider=="yandex"&&c.folder.Length>0)request.Headers.Add("OpenAI-Project",c.folder);
    }
    internal static async Task<JsonDocument> Send(HttpClient client,Connection c,string path,HttpContent? content=null,HttpMethod? method=null)
    {
        var verb=method??HttpMethod.Post;
        if(content!=null&&content.Headers.ContentLength==null){
            var type=content.Headers.ContentType?.ToString();
            var bytes=await content.ReadAsByteArrayAsync(RequestToken.Value);
            content.Dispose();
            content=new ByteArrayContent(bytes);
            if(!string.IsNullOrEmpty(type))content.Headers.TryAddWithoutValidation("Content-Type",type);
        }
        for(var attempt=0;;attempt++){
            RequestToken.Value.ThrowIfCancellationRequested();
            using var request=new HttpRequestMessage(verb,c.endpoint.TrimEnd('/')+"/"+path.TrimStart('/')){Content=content};
            Auth(request,c);
            HttpResponseMessage response;
            try{response=await client.SendAsync(request,RequestToken.Value);}
            catch(OperationCanceledException) when(!RequestToken.Value.IsCancellationRequested){
                if(verb!=HttpMethod.Get)throw new InvalidOperationException("Ответ не получен, тело запроса могло дойти. Повтор может создать вторую платную операцию. Новый запрос автоматически не отправлялся.");
                if(attempt<2){await Task.Delay(Pause(500*(int)Math.Pow(2,attempt)),RequestToken.Value);continue;}
                throw new InvalidOperationException("Повторное получение результата не удалось. Платный запрос автоматически не повторялся.");
            }
            catch(HttpRequestException) when(verb==HttpMethod.Get&&attempt<2){
                await Task.Delay(Pause(500*(int)Math.Pow(2,attempt)),RequestToken.Value);continue;
            }
            catch(HttpRequestException){
                throw new InvalidOperationException("Соединение оборвалось без кода ответа. Повтор может создать вторую платную операцию. Новый запрос автоматически не отправлялся.");
            }
            using(response){
                if(!response.IsSuccessStatusCode){
                    var code=(int)response.StatusCode;
                    if(code==401&&attempt==0&&OAuthSource?.auth=="oauth"&&verb==HttpMethod.Get){c=await ResolveOAuth(OAuthSource);continue;}
                    if(verb==HttpMethod.Get&&attempt<2&&(code==429||code==502||code==503||code==504)){
                        var delay=response.Headers.RetryAfter?.Delta??(response.Headers.RetryAfter?.Date-DateTimeOffset.UtcNow)??TimeSpan.FromMilliseconds(500*Math.Pow(2,attempt));
                        await Task.Delay(Pause((int)Math.Clamp(delay.TotalMilliseconds,0,30000)),RequestToken.Value);continue;
                    }
                    var detail="";
                    try{detail=await response.Content.ReadAsStringAsync(RequestToken.Value);}catch(IOException){}
                    detail=detail.Replace("\r"," ").Replace("\n"," ").Trim();
                    if(detail.Length>240)detail=detail.Substring(0,240);
                    throw new InvalidOperationException("Ошибка API "+code+(detail.Length==0?"":": "+detail)+". Проверьте ключ, права, модель, лимит и формат файла. Платный запрос автоматически не повторялся.");
                }
                return JsonDocument.Parse(await response.Content.ReadAsStringAsync(RequestToken.Value));
            }
        }
    }
    public static async Task<string> Analyze(Connection c,string transcript,string regulation,CancellationToken cancellationToken=default,string segments="[]")
    {
        RequestToken.Value=cancellationToken;cancellationToken.ThrowIfCancellationRequested();MarkedTranscript="";MarkedSegments="";OAuthSource=c.auth=="oauth"?c:null;ValidateEndpoint(c);if(c.provider=="gigaam")throw new InvalidOperationException("GigaAM API только распознаёт. Отчёт выбирается отдельным подключением.");c=await ResolveOAuth(c);using var client=Client(c);
        if(transcript.Length+regulation.Length>200000)throw new InvalidOperationException("Вход превышает 200 000 символов. Автоматическое обрезание запрещено; разделите материал или выберите подходящий конвейер.");
        var prompt=JsonSerializer.Serialize(new{transcript,regulation});
        JsonDocument result;
        if(c.provider=="anthropic")result=await Send(client,c,"messages",JsonContent.Create(new{model=c.model,max_tokens=8192,system=AnalysisContract.Instruction,messages=new[]{new{role="user",content=prompt}}}));
        else if(c.provider=="gemini")result=await Send(client,c,"models/"+Uri.EscapeDataString(c.model)+":generateContent",JsonContent.Create(new{systemInstruction=new{parts=new[]{new{text=AnalysisContract.Instruction}}},contents=new[]{new{parts=new[]{new{text=prompt}}}},generationConfig=new{responseMimeType="application/json"}}));
        else result=await Send(client,c,"chat/completions",JsonContent.Create(new{model=c.provider=="yandex"&&!c.model.StartsWith("gpt://")?"gpt://"+c.folder+"/"+c.model:c.model,messages=new[]{new{role="system",content=AnalysisContract.Instruction},new{role="user",content=prompt}}}));
        using(result){
            string text=c.provider=="anthropic"?string.Join("\n",result.RootElement.GetProperty("content").EnumerateArray().Where(x=>x.TryGetProperty("text",out _)).Select(x=>x.GetProperty("text").GetString())):
                c.provider=="gemini"?string.Join("\n",result.RootElement.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts").EnumerateArray().Select(x=>x.GetProperty("text").GetString())):
                result.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()??"";
            text=text.Trim();if(text.StartsWith("```")){var first=text.IndexOf((char)10);var last=text.LastIndexOf("```");if(first>=0&&last>first)text=text.Substring(first+1,last-first-1);}
            if(AnalysisContract.TryMarkSpeakers(text,transcript,segments,out var marked,out var markedSegments)){MarkedTranscript=marked;MarkedSegments=markedSegments;transcript=marked;segments=markedSegments;}
            return AnalysisContract.Validate(text,transcript,regulation,segments,false);
        }
    }
    public static async Task<string> Transcribe(Connection c,string file,Action<string>? remoteCreated=null,string remoteId="",CancellationToken cancellationToken=default,Action<string>? stage=null)
    {
        RequestToken.Value=cancellationToken;cancellationToken.ThrowIfCancellationRequested();OAuthSource=c.auth=="oauth"?c:null;ValidateEndpoint(c);c=await ResolveOAuth(c);if(c.kind!="audio")throw new InvalidOperationException("Нужно подключение распознавания.");
        if(c.provider is "local" or "compatible" or "gigaam")file=await AudioConvert.EnsureContainer(c,file,cancellationToken);
        var size=new FileInfo(file).Length;if(size>24*1024*1024)throw new InvalidOperationException("Для этого этапа поддерживаются файлы до 24 МБ.");
        using var client=Client(c);JsonDocument result;
        if(c.provider=="deepgram"){
            result=await Send(client,c,"listen?model="+Uri.EscapeDataString(c.model)+"&language=ru&smart_format=true&diarize=true&utterances=true",new StreamContent(File.OpenRead(file)));
            using(result){if(result.RootElement.GetProperty("results").TryGetProperty("utterances",out var utterances)&&utterances.GetArrayLength()>0)return FormatSegments(utterances,1,"transcript");return Plain(result.RootElement.GetProperty("results").GetProperty("channels")[0].GetProperty("alternatives")[0].GetProperty("transcript").GetString()??"");}
        }
        if(c.provider=="yandex"&&c.endpoint.TrimEnd('/').EndsWith("/stt/v3")){
            return await YandexAsync(c,file,client,remoteCreated,remoteId,stage);
        }
        if(c.provider=="yandex"){
            if(Path.GetExtension(file).ToLowerInvariant()!=".ogg"||size>1024*1024)throw new InvalidOperationException("Синхронный SpeechKit: OGG/Opus до 1 МБ и 30 секунд. Для длинных звонков нужен асинхронный адаптер.");
            result=await Send(client,c,"stt:recognize?lang=ru-RU&format=oggopus",new StreamContent(File.OpenRead(file)));
            using(result)return Plain(result.RootElement.GetProperty("result").GetString()??"");
        }
        if(c.provider=="salute"){
            if(!string.IsNullOrEmpty(remoteId)||size>2000000)return await SaluteAsync(c,file,client,remoteCreated,stage,remoteId);
            var content=new StreamContent(File.OpenRead(file));content.Headers.ContentType=new MediaTypeHeaderValue(Path.GetExtension(file)==".wav"?"audio/x-wav":"audio/ogg");
            result=await Send(client,c,"speech:recognize",content);using(result)return Plain(string.Join(" ",result.RootElement.GetProperty("result").EnumerateArray().Select(x=>x.GetString())));
        }
        if(c.provider=="google"){
            if(size>10*1024*1024)throw new InvalidOperationException("Google синхронно: до 10 МБ и одной минуты.");
            result=await Send(client,c,"speech:recognize",JsonContent.Create(new{config=new{languageCode="ru-RU",enableAutomaticPunctuation=true,model=c.model},audio=new{content=Convert.ToBase64String(await File.ReadAllBytesAsync(file,RequestToken.Value))}}));
            using(result)return Plain(string.Join(" ",result.RootElement.GetProperty("results").EnumerateArray().Select(x=>x.GetProperty("alternatives")[0].GetProperty("transcript").GetString())));
        }
        if(c.provider=="assembly"){
            var id=remoteId;
            if(string.IsNullOrEmpty(id)){
                stage?.Invoke("sent");
                using var upload=await Send(client,c,"upload",new StreamContent(File.OpenRead(file)));
                using var created=await Send(client,c,"transcript",JsonContent.Create(new{audio_url=upload.RootElement.GetProperty("upload_url").GetString(),language_code="ru",speaker_labels=true,speech_models=new[]{c.model}}));
                id=created.RootElement.GetProperty("id").GetString()!;
                remoteCreated?.Invoke(id);
            }
            for(var i=0;i<PollLimit;i++){await Task.Delay(Pause(3000),RequestToken.Value);using var state=await Send(client,c,"transcript/"+id,null,HttpMethod.Get);var status=state.RootElement.GetProperty("status").GetString();if(status=="completed"){stage?.Invoke("downloaded");if(state.RootElement.TryGetProperty("utterances",out var utterances)&&utterances.ValueKind==JsonValueKind.Array&&utterances.GetArrayLength()>0)return FormatSegments(utterances,0.001);return Plain(state.RootElement.GetProperty("text").GetString()??"");}if(status=="error")throw new InvalidOperationException("AssemblyAI не смог распознать файл. Идентификатор сохранён, файл заново не отправлялся.");}
            throw new InvalidOperationException("Распознавание ещё выполняется. Повторите получение результата позже.");
        }
        var extension=Path.GetExtension(file).ToLowerInvariant();
        var audioType=extension switch{".wav"=>"audio/wav",".mp3"=>"audio/mpeg",".ogg"=>"audio/ogg",".m4a"=>"audio/mp4",".flac"=>"audio/flac",_=>"application/octet-stream"};
        var fields=new List<(string Name,string Value)>{("model",c.model)};
        if(c.model.Contains("diarize"))fields.Add(("response_format","diarized_json"));
        else if(c.model=="whisper-1")fields.Add(("response_format","verbose_json"));
        var bytes=await File.ReadAllBytesAsync(file,RequestToken.Value);
        if(c.provider=="azure"){
            using var azureForm=new MultipartFormDataContent();
            var azureAudio=new ByteArrayContent(bytes);azureAudio.Headers.ContentType=new MediaTypeHeaderValue(audioType);
            azureForm.Add(azureAudio,"audio",Path.GetFileName(file));
            azureForm.Add(JsonContent.Create(new{locales=new[]{"ru-RU"}}),"definition");
            result=await Send(client,c,"speechtotext/transcriptions:transcribe?api-version=2024-11-15",azureForm);
            using(result)return Plain(string.Join(" ",result.RootElement.GetProperty("combinedPhrases").EnumerateArray().Select(x=>x.GetProperty("text").GetString())));
        }
        using var audioBody=FileForm("file","audio"+(extension.Length==0?".bin":extension),audioType,bytes,fields);
        result=await Send(client,c,"audio/transcriptions",audioBody);
        using(result){if(result.RootElement.TryGetProperty("segments",out var segments)&&segments.ValueKind==JsonValueKind.Array&&segments.GetArrayLength()>0)return FormatSegments(segments,1);return Plain(result.RootElement.GetProperty("text").GetString()??"");}
    }

    private static ByteArrayContent FileForm(string fileField,string fileName,string fileType,byte[] bytes,IReadOnlyList<(string Name,string Value)> fields){
        var boundary="sky"+Guid.NewGuid().ToString("N");
        using var body=new MemoryStream();
        void Text(string value){var data=Encoding.UTF8.GetBytes(value);body.Write(data);}
        foreach(var field in fields){
            Text("--"+boundary+"\r\nContent-Disposition: form-data; name=\""+field.Name+"\"\r\n\r\n"+field.Value+"\r\n");
        }
        Text("--"+boundary+"\r\nContent-Disposition: form-data; name=\""+fileField+"\"; filename=\""+fileName+"\"\r\nContent-Type: "+fileType+"\r\n\r\n");
        body.Write(bytes);
        Text("\r\n--"+boundary+"--\r\n");
        var content=new ByteArrayContent(body.ToArray());
        content.Headers.TryAddWithoutValidation("Content-Type","multipart/form-data; boundary="+boundary);
        return content;
    }
    private static int Pause(int milliseconds)=>PollPauseMilliseconds>0?PollPauseMilliseconds:milliseconds;
    private sealed record Piece(string id,double? startSeconds,double? endSeconds,string speaker,string role,double? confidence,string defect);
    private static void Remember(IReadOnlyList<(double? Start,double? End,string Speaker,double? Confidence)> items){
        SegmentBox.Value=JsonSerializer.Serialize(items.Select((item,index)=>new Piece("seg-"+(index+1),item.Start,item.End,item.Speaker,"",item.Confidence,"")).ToArray());
    }
    private static string Plain(string text){Remember(new[]{((double?)null,(double?)null,"",(double?)null)});return text;}
    private static string FormatSegments(JsonElement segments,double secondsPerUnit,string textProperty="text")
    {
        var pieces=new List<(double? Start,double? End,string Speaker,double? Confidence,string Text)>();
        var lines=new List<string>();
        foreach(var segment in segments.EnumerateArray()){
            double? start=segment.TryGetProperty("start",out var at)&&at.ValueKind==JsonValueKind.Number?at.GetDouble()*secondsPerUnit:null;
            double? end=segment.TryGetProperty("end",out var until)&&until.ValueKind==JsonValueKind.Number?until.GetDouble()*secondsPerUnit:null;
            var speaker=segment.TryGetProperty("speaker",out var sp)?sp.ToString():"не определён";
            double? confidence=segment.TryGetProperty("confidence",out var score)&&score.ValueKind==JsonValueKind.Number?score.GetDouble():null;
            var text=segment.TryGetProperty(textProperty,out var t)?t.GetString()??"":"";
            pieces.Add((start,end,speaker,confidence,text));
            lines.Add("["+TimeSpan.FromSeconds(start??0).ToString(@"mm\:ss")+"] Участник "+speaker+": "+text);
        }
        if(pieces.Count==0)return Plain("");
        Remember(pieces.Select(piece=>(piece.Start,piece.End,piece.Speaker,piece.Confidence)).ToArray());
        return string.Join(Environment.NewLine,lines);
    }
    private static async Task<string> YandexAsync(Connection c,string file,HttpClient client,Action<string>? remoteCreated,string id,Action<string>? stage)
    {
        if(string.IsNullOrEmpty(id)){
            var format=Path.GetExtension(file).ToLowerInvariant() switch{".wav"=>"WAV",".ogg"=>"OGG_OPUS",".mp3"=>"MP3",_=>throw new InvalidOperationException("SpeechKit v3 принимает WAV PCM16, OGG/Opus или MP3. Преобразуйте M4A/FLAC перед отправкой.")};
            stage?.Invoke("sent");
            using var created=await Send(client,c,"recognizeFileAsync",JsonContent.Create(new{
                content=Convert.ToBase64String(await File.ReadAllBytesAsync(file,RequestToken.Value)),
                recognitionModel=new{model=c.model,audioFormat=new{containerAudio=new{containerAudioType=format}},languageRestriction=new{restrictionType="WHITELIST",languageCode=new[]{"ru-RU"}}}
            }));
            id=created.RootElement.GetProperty("id").GetString()??throw new InvalidOperationException("Не получен ID удалённой операции. Повтор может создать вторую платную операцию и автоматически не отправлен.");
            remoteCreated?.Invoke(id);
        }
        var operation=c with{endpoint="https://operation.api.cloud.yandex.net"};
        bool done=false;
        for(var i=0;i<PollLimit;i++){
            using var state=await Send(client,operation,"operations/"+Uri.EscapeDataString(id),null,HttpMethod.Get);
            if(state.RootElement.TryGetProperty("error",out var error)&&error.ValueKind!=JsonValueKind.Null)throw new InvalidOperationException("Удалённая операция SpeechKit завершилась ошибкой. ID сохранён, новая отправка не выполнялась.");
            if(state.RootElement.TryGetProperty("done",out var flag)&&flag.GetBoolean()){done=true;break;}
            await Task.Delay(Pause(Math.Min(15000,2000+i*500)),RequestToken.Value);
        }
        if(!done)throw new InvalidOperationException("SpeechKit ещё обрабатывает запись. ID сохранён; повтор продолжит ожидание без новой отправки. Удалённая задача не отменена.");
        using var request=new HttpRequestMessage(HttpMethod.Get,c.endpoint.TrimEnd('/')+"/getRecognition?operationId="+Uri.EscapeDataString(id));
        Auth(request,c);using var response=await client.SendAsync(request,RequestToken.Value);
        if(!response.IsSuccessStatusCode)throw new InvalidOperationException("Не удалось получить расшифровку SpeechKit. Повторите получение результата. Файл заново не отправлялся.");
        stage?.Invoke("downloaded");
        var lines=(await response.Content.ReadAsStringAsync(RequestToken.Value)).Split((char)10,StringSplitOptions.RemoveEmptyEntries);
        var spoken=new List<string>();
        var pieces=new List<(double? Start,double? End,string Speaker,double? Confidence)>();
        foreach(var line in lines){
            using var json=JsonDocument.Parse(line);var root=json.RootElement;
            if(root.TryGetProperty("result",out var inner))root=inner;
            JsonElement update;
            if(root.TryGetProperty("finalRefinement",out var refinement)&&refinement.TryGetProperty("normalizedText",out update)){}
            else if(!root.TryGetProperty("final",out update))continue;
            if(!update.TryGetProperty("alternatives",out var alternatives)||alternatives.GetArrayLength()==0)continue;
            var alt=alternatives[0];var text=alt.GetProperty("text").GetString()??"";
            var start=alt.TryGetProperty("startTimeMs",out var at)?at.ToString():"0";double.TryParse(start,out var milliseconds);
            var channel=update.TryGetProperty("channelTag",out var tag)?tag.ToString():"?";
            double? confidence=alt.TryGetProperty("confidence",out var score)&&score.ValueKind==JsonValueKind.Number?score.GetDouble():null;
            spoken.Add("["+TimeSpan.FromMilliseconds(milliseconds).ToString(@"mm\:ss")+"] Канал "+channel+": "+text);
            pieces.Add((milliseconds/1000d,(double?)null,channel,confidence));
        }
        if(pieces.Count==0)return Plain(string.Join(Environment.NewLine,spoken));
        Remember(pieces);
        return string.Join(Environment.NewLine,spoken);
    }
    private static async Task<string> SaluteAsync(Connection c,string file,HttpClient client,Action<string>? remoteCreated,Action<string>? stage,string remoteId)
    {
        var fileId="";var taskId="";
        if(!string.IsNullOrEmpty(remoteId)){
            var body=remoteId.StartsWith("salute:",StringComparison.Ordinal)?remoteId.Substring("salute:".Length):remoteId;
            var parts=body.Split(':',2);
            fileId=parts[0];taskId=parts.Length>1?parts[1]:"";
        }
        if(string.IsNullOrEmpty(fileId)&&string.IsNullOrEmpty(taskId)){
            stage?.Invoke("sent");
            var upload=new StreamContent(File.OpenRead(file));upload.Headers.ContentType=new MediaTypeHeaderValue(Path.GetExtension(file).ToLowerInvariant()==".wav"?"audio/x-wav":Path.GetExtension(file).ToLowerInvariant()==".mp3"?"audio/mpeg":"audio/ogg");
            using var uploaded=await Send(client,c,"data:upload",upload);
            fileId=uploaded.RootElement.GetProperty("result").GetProperty("request_file_id").GetString()??"";
            if(fileId.Length==0)throw new InvalidOperationException("SaluteSpeech не вернул идентификатор файла. Повторная загрузка автоматически не выполнялась.");
            remoteCreated?.Invoke("salute:"+fileId+":");
        }
        if(string.IsNullOrEmpty(taskId)){
            if(fileId.Length==0)throw new InvalidOperationException("Идентификатор SaluteSpeech неизвестен или истёк. Файл заново не отправлялся.");
            stage?.Invoke("sent");
            var encoding=Path.GetExtension(file).ToLowerInvariant()==".wav"?"PCM_S16LE":Path.GetExtension(file).ToLowerInvariant()==".mp3"?"MP3":"OPUS";
            using var created=await Send(client,c,"speech:async_recognize",JsonContent.Create(new{request_file_id=fileId,options=new{model=string.IsNullOrWhiteSpace(c.model)?"general":c.model,audio_encoding=encoding,sample_rate=16000,channels_count=1,language="ru-RU"}}));
            taskId=created.RootElement.GetProperty("result").GetProperty("id").GetString()??"";
            if(taskId.Length==0)throw new InvalidOperationException("SaluteSpeech не вернул идентификатор задачи. Файл заново не отправлялся.");
            remoteCreated?.Invoke("salute:"+fileId+":"+taskId);
        }
        string responseFile="";
        for(var i=0;i<PollLimit;i++){
            JsonDocument state;
            try{state=await Send(client,c,"task:get?id="+Uri.EscapeDataString(taskId),null,HttpMethod.Get);}
            catch(InvalidOperationException ex){throw new InvalidOperationException("Идентификатор SaluteSpeech неизвестен или истёк. Результат хранится 72 часа. Файл заново не отправлялся. "+ex.Message);}
            using(state){
                var result=state.RootElement.TryGetProperty("result",out var wrapped)?wrapped:state.RootElement;
                var status=result.TryGetProperty("status",out var st)?st.GetString():"";
                if(status is "ERROR" or "CANCELED")throw new InvalidOperationException("Задача SaluteSpeech не выполнена ("+status+"). Файл заново не отправлялся. Удалённая задача не запускалась повторно.");
                if(status=="DONE"){responseFile=result.GetProperty("response_file_id").GetString()??"";break;}
            }
            await Task.Delay(Pause(3000),RequestToken.Value);
        }
        if(responseFile.Length==0)throw new InvalidOperationException("SaluteSpeech ещё обрабатывает запись. ID сохранён; повтор продолжит ожидание без новой отправки. Удалённая задача не отменена.");
        using var downloaded=await Send(client,c,"data:download?response_file_id="+Uri.EscapeDataString(responseFile),null,HttpMethod.Get);
        stage?.Invoke("downloaded");
        return SaluteLines(downloaded.RootElement);
    }
    private static string SaluteLines(JsonElement root)
    {
        var pieces=new List<(double? Start,double? End,string Speaker,double? Confidence,string Text)>();
        void Walk(JsonElement element){
            if(element.ValueKind==JsonValueKind.Array){foreach(var item in element.EnumerateArray())Walk(item);return;}
            if(element.ValueKind!=JsonValueKind.Object)return;
            var hasChildren=element.TryGetProperty("results",out _)||element.TryGetProperty("channels",out _);
            string? text=null;
            if(element.TryGetProperty("normalized_text",out var normalized)&&normalized.ValueKind==JsonValueKind.String)text=normalized.GetString();
            else if(!hasChildren&&element.TryGetProperty("text",out var raw)&&raw.ValueKind==JsonValueKind.String)text=raw.GetString();
            if(!string.IsNullOrWhiteSpace(text)){
                var speaker=element.TryGetProperty("speaker_id",out var speakerId)?speakerId.ToString():element.TryGetProperty("channel",out var channel)?channel.ToString():"";
                pieces.Add((ReadSeconds(element,"start"),ReadSeconds(element,"end"),speaker,null,text!));
            }
            if(element.TryGetProperty("results",out var nested))Walk(nested);
            else if(element.TryGetProperty("channels",out var channels))Walk(channels);
        }
        Walk(root);
        if(pieces.Count==0)return Plain("");
        var lines=pieces.Select(piece=>{
            var mark=piece.Start.HasValue?TimeSpan.FromSeconds(piece.Start.Value).ToString(@"mm\:ss"):"??:??";
            var who=piece.Speaker.Length==0?"не определён":piece.Speaker;
            return "["+mark+"] Участник "+who+": "+piece.Text;
        });
        Remember(pieces.Select(piece=>(piece.Start,piece.End,piece.Speaker,piece.Confidence)).ToArray());
        return string.Join(Environment.NewLine,lines);
    }
    private static double? ReadSeconds(JsonElement element,string name){
        if(!element.TryGetProperty(name,out var value))return null;
        if(value.ValueKind==JsonValueKind.Number)return value.GetDouble();
        if(value.ValueKind!=JsonValueKind.String)return null;
        var text=value.GetString()??"";
        if(text.EndsWith("s",StringComparison.Ordinal)&&double.TryParse(text.Substring(0,text.Length-1),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var seconds))return seconds;
        return double.TryParse(text,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var plain)?plain:null;
    }

}
