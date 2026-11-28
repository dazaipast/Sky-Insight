using System;
using System.IO;
using System.Linq;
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
    private readonly CredentialStore vault;
    public Connections(string? storagePath=null) => vault=new(storagePath??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SkyInsight", "connections.dat"));
    private readonly SemaphoreSlim mutex = new(1,1);
    public List<Connection> Read() => vault.Read().Values.Select(v => JsonSerializer.Deserialize<Connection>(v.Key)!).ToList();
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
                var reply=await Analyze(old,"Это синтетический тест. Оператор: Добрый день, компания Север, меня зовут Анна. Клиент: Спасибо, я согласен.","Оператор должен представиться.");
                if(string.IsNullOrWhiteSpace(reply))throw new InvalidOperationException("Модель вернула пустой результат.");
                items.Remove(old);items.Add(old with {verified=true});Write(items);return new {message="Пробный анализ выполнен. Подключение проверено."};
            }
            if(action=="connections.testAudio"){
                if(!old.enabled)throw new InvalidOperationException("Подключение отключено.");
                var picker=new Microsoft.Win32.OpenFileDialog{Filter="Учебное аудио|*.mp3;*.wav;*.m4a;*.ogg;*.flac"};
                if(picker.ShowDialog()!=true)return new {cancelled=true};
                var text=await Transcribe(old,picker.FileName);
                if(string.IsNullOrWhiteSpace(text))throw new InvalidOperationException("Речь не распознана.");
                items.Remove(old);items.Add(old with {verified=true});Write(items);
                return new {message="Распознавание учебного файла выполнено.",transcript=text};
            }
            throw new InvalidOperationException("Неизвестная операция.");
        } finally {mutex.Release();}
    }
    public static void ValidateEndpoint(Connection c)
    {
        if(!Uri.TryCreate(c.endpoint,UriKind.Absolute,out var uri)||!string.IsNullOrEmpty(uri.UserInfo)||!string.IsNullOrEmpty(uri.Query)||!string.IsNullOrEmpty(uri.Fragment))throw new InvalidOperationException("Укажите базовый адрес без параметров и паролей.");
        if(uri.Scheme!="https" && !(c.provider=="local"&&uri.IsLoopback&&uri.Scheme=="http"))throw new InvalidOperationException("Нужен HTTPS. HTTP разрешён только локальному серверу на этом компьютере.");
        if(c.provider!="local"&&c.provider!="compatible"&&!uri.IsDefaultPort)throw new InvalidOperationException("Для облачного провайдера разрешён стандартный порт HTTPS.");
        var hosts=new Dictionary<string,string[]>{{"openai",new[]{"api.openai.com"}},{"yandex",new[]{"ai.api.cloud.yandex.net","stt.api.cloud.yandex.net"}},{"anthropic",new[]{"api.anthropic.com"}},{"gemini",new[]{"generativelanguage.googleapis.com"}},{"mistral",new[]{"api.mistral.ai"}},{"deepseek",new[]{"api.deepseek.com"}},{"qwen",new[]{"dashscope-intl.aliyuncs.com","dashscope.aliyuncs.com"}},{"gigachat",new[]{"gigachat.devices.sberbank.ru","api.giga.chat"}},{"salute",new[]{"smartspeech.sber.ru"}},{"deepgram",new[]{"api.deepgram.com"}},{"assembly",new[]{"api.assemblyai.com"}},{"google",new[]{"speech.googleapis.com"}}};
        if(c.provider=="local"||c.provider=="compatible"){if(!c.approved)throw new InvalidOperationException("Подтвердите разрешённый адрес сервера.");}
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
        for(var attempt=0;;attempt++){
            RequestToken.Value.ThrowIfCancellationRequested();
            using var request=new HttpRequestMessage(verb,c.endpoint.TrimEnd('/')+"/"+path.TrimStart('/')){Content=content};
            Auth(request,c);
            HttpResponseMessage response;
            try{response=await client.SendAsync(request,RequestToken.Value);}
            catch(HttpRequestException) when(verb==HttpMethod.Get&&attempt<2){
                await Task.Delay(TimeSpan.FromMilliseconds(500*Math.Pow(2,attempt)),RequestToken.Value);continue;
            }
            using(response){
                if(!response.IsSuccessStatusCode){
                    var code=(int)response.StatusCode;
                    if(verb==HttpMethod.Get&&attempt<2&&(code==429||code==502||code==503||code==504)){
                        var delay=response.Headers.RetryAfter?.Delta??(response.Headers.RetryAfter?.Date-DateTimeOffset.UtcNow)??TimeSpan.FromMilliseconds(500*Math.Pow(2,attempt));
                        await Task.Delay(TimeSpan.FromMilliseconds(Math.Clamp(delay.TotalMilliseconds,0,30000)),RequestToken.Value);continue;
                    }
                    throw new InvalidOperationException("Ошибка API "+code+". Проверьте ключ, права, модель, лимит и формат файла. Платный запрос автоматически не повторялся.");
                }
                return JsonDocument.Parse(await response.Content.ReadAsStringAsync(RequestToken.Value));
            }
        }
    }
    public static async Task<string> Analyze(Connection c,string transcript,string regulation,CancellationToken cancellationToken=default)
    {
        RequestToken.Value=cancellationToken;cancellationToken.ThrowIfCancellationRequested();ValidateEndpoint(c);c=await ResolveOAuth(c);using var client=Client(c);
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
            return AnalysisContract.Validate(text,transcript,regulation);
        }
    }
    public static async Task<string> Transcribe(Connection c,string file,Action<string>? remoteCreated=null,string remoteId="",CancellationToken cancellationToken=default)
    {
        RequestToken.Value=cancellationToken;cancellationToken.ThrowIfCancellationRequested();ValidateEndpoint(c);c=await ResolveOAuth(c);if(c.kind!="audio")throw new InvalidOperationException("Нужно подключение распознавания.");
        var size=new FileInfo(file).Length;if(size>24*1024*1024)throw new InvalidOperationException("Для этого этапа поддерживаются файлы до 24 МБ.");
        using var client=Client(c);JsonDocument result;
        if(c.provider=="deepgram"){
            result=await Send(client,c,"listen?model="+Uri.EscapeDataString(c.model)+"&language=ru&smart_format=true&diarize=true&utterances=true",new StreamContent(File.OpenRead(file)));
            using(result){if(result.RootElement.GetProperty("results").TryGetProperty("utterances",out var utterances)&&utterances.GetArrayLength()>0)return FormatSegments(utterances,1,"transcript");return result.RootElement.GetProperty("results").GetProperty("channels")[0].GetProperty("alternatives")[0].GetProperty("transcript").GetString()??"";}
        }
        if(c.provider=="yandex"&&c.endpoint.TrimEnd('/').EndsWith("/stt/v3")){
            return await YandexAsync(c,file,client,remoteCreated,remoteId);
        }
        if(c.provider=="yandex"){
            if(Path.GetExtension(file).ToLowerInvariant()!=".ogg"||size>1024*1024)throw new InvalidOperationException("Синхронный SpeechKit: OGG/Opus до 1 МБ и 30 секунд. Для длинных звонков нужен асинхронный адаптер.");
            result=await Send(client,c,"stt:recognize?lang=ru-RU&format=oggopus",new StreamContent(File.OpenRead(file)));
            using(result)return result.RootElement.GetProperty("result").GetString()??"";
        }
        if(c.provider=="salute"){
            if(size>2000000)throw new InvalidOperationException("SaluteSpeech синхронно: до 2 МБ и одной минуты.");
            var content=new StreamContent(File.OpenRead(file));content.Headers.ContentType=new MediaTypeHeaderValue(Path.GetExtension(file)==".wav"?"audio/x-wav":"audio/ogg");
            result=await Send(client,c,"speech:recognize",content);using(result)return string.Join(" ",result.RootElement.GetProperty("result").EnumerateArray().Select(x=>x.GetString()));
        }
        if(c.provider=="google"){
            if(size>10*1024*1024)throw new InvalidOperationException("Google синхронно: до 10 МБ и одной минуты.");
            result=await Send(client,c,"speech:recognize",JsonContent.Create(new{config=new{languageCode="ru-RU",enableAutomaticPunctuation=true,model=c.model},audio=new{content=Convert.ToBase64String(await File.ReadAllBytesAsync(file,RequestToken.Value))}}));
            using(result)return string.Join(" ",result.RootElement.GetProperty("results").EnumerateArray().Select(x=>x.GetProperty("alternatives")[0].GetProperty("transcript").GetString()));
        }
        if(c.provider=="assembly"){
            var id=remoteId;
            if(string.IsNullOrEmpty(id)){
                using var upload=await Send(client,c,"upload",new StreamContent(File.OpenRead(file)));
                using var created=await Send(client,c,"transcript",JsonContent.Create(new{audio_url=upload.RootElement.GetProperty("upload_url").GetString(),language_code="ru",speaker_labels=true,speech_models=new[]{c.model}}));
                id=created.RootElement.GetProperty("id").GetString()!;
                remoteCreated?.Invoke(id);
            }
            for(var i=0;i<100;i++){await Task.Delay(3000,RequestToken.Value);using var state=await Send(client,c,"transcript/"+id,null,HttpMethod.Get);var status=state.RootElement.GetProperty("status").GetString();if(status=="completed"){if(state.RootElement.TryGetProperty("utterances",out var utterances)&&utterances.ValueKind==JsonValueKind.Array&&utterances.GetArrayLength()>0)return FormatSegments(utterances,0.001);return state.RootElement.GetProperty("text").GetString()??"";}if(status=="error")throw new InvalidOperationException("AssemblyAI не смог распознать файл.");}
            throw new InvalidOperationException("Распознавание ещё выполняется. Повторите получение результата позже.");
        }
        var multipart=new MultipartFormDataContent();
        multipart.Add(new StringContent(c.model),"model");
        if(c.model.Contains("diarize"))multipart.Add(new StringContent("diarized_json"),"response_format");
        else if(c.model=="whisper-1")multipart.Add(new StringContent("verbose_json"),"response_format");
        multipart.Add(new StreamContent(File.OpenRead(file)),"file",Path.GetFileName(file));
        if(c.provider=="azure"){
            multipart.Dispose();multipart=new MultipartFormDataContent();
            multipart.Add(new StreamContent(File.OpenRead(file)),"audio",Path.GetFileName(file));
            multipart.Add(JsonContent.Create(new{locales=new[]{"ru-RU"}}),"definition");
            result=await Send(client,c,"speechtotext/transcriptions:transcribe?api-version=2024-11-15",multipart);
            using(result)return string.Join(" ",result.RootElement.GetProperty("combinedPhrases").EnumerateArray().Select(x=>x.GetProperty("text").GetString()));
        }
        result=await Send(client,c,"audio/transcriptions",multipart);
        using(result){if(result.RootElement.TryGetProperty("segments",out var segments)&&segments.ValueKind==JsonValueKind.Array&&segments.GetArrayLength()>0)return FormatSegments(segments,1);return result.RootElement.GetProperty("text").GetString()??"";}
    }

    private static string FormatSegments(JsonElement segments,double secondsPerUnit,string textProperty="text")
    {
        return string.Join(Environment.NewLine,segments.EnumerateArray().Select(segment=>{
            var start=segment.TryGetProperty("start",out var at)&&at.ValueKind==JsonValueKind.Number?at.GetDouble()*secondsPerUnit:0;
            var speaker=segment.TryGetProperty("speaker",out var sp)?sp.ToString():"не определён";
            var text=segment.TryGetProperty(textProperty,out var t)?t.GetString():"";
            return "["+TimeSpan.FromSeconds(start).ToString(@"mm\:ss")+"] Участник "+speaker+": "+text;
        }));
    }
    private static async Task<string> YandexAsync(Connection c,string file,HttpClient client,Action<string>? remoteCreated,string id)
    {
        if(string.IsNullOrEmpty(id)){
            var format=Path.GetExtension(file).ToLowerInvariant() switch{".wav"=>"WAV",".ogg"=>"OGG_OPUS",".mp3"=>"MP3",_=>throw new InvalidOperationException("SpeechKit v3 принимает WAV PCM16, OGG/Opus или MP3. Преобразуйте M4A/FLAC перед отправкой.")};
            using var created=await Send(client,c,"recognizeFileAsync",JsonContent.Create(new{
                content=Convert.ToBase64String(await File.ReadAllBytesAsync(file,RequestToken.Value)),
                recognitionModel=new{model=c.model,audioFormat=new{containerAudio=new{containerAudioType=format}},languageRestriction=new{restrictionType="WHITELIST",languageCode=new[]{"ru-RU"}}}
            }));
            id=created.RootElement.GetProperty("id").GetString()??throw new InvalidOperationException("Не получен ID удалённой операции.");
            remoteCreated?.Invoke(id);
        }
        var operation=c with{endpoint="https://operation.api.cloud.yandex.net"};
        bool done=false;
        for(var i=0;i<80;i++){
            using var state=await Send(client,operation,"operations/"+Uri.EscapeDataString(id),null,HttpMethod.Get);
            if(state.RootElement.TryGetProperty("error",out var error)&&error.ValueKind!=JsonValueKind.Null)throw new InvalidOperationException("Удалённая операция SpeechKit завершилась ошибкой.");
            if(state.RootElement.TryGetProperty("done",out var flag)&&flag.GetBoolean()){done=true;break;}
            await Task.Delay(Math.Min(15000,2000+i*500),RequestToken.Value);
        }
        if(!done)throw new InvalidOperationException("SpeechKit ещё обрабатывает запись. ID сохранён; повтор продолжит ожидание без новой отправки.");
        using var request=new HttpRequestMessage(HttpMethod.Get,c.endpoint.TrimEnd('/')+"/getRecognition?operationId="+Uri.EscapeDataString(id));
        Auth(request,c);using var response=await client.SendAsync(request,RequestToken.Value);
        if(!response.IsSuccessStatusCode)throw new InvalidOperationException("Не удалось получить расшифровку SpeechKit. Повторите получение результата.");
        var lines=(await response.Content.ReadAsStringAsync(RequestToken.Value)).Split((char)10,StringSplitOptions.RemoveEmptyEntries);
        var segments=new Dictionary<string,string>();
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
            segments[channel+":"+start]="["+TimeSpan.FromMilliseconds(milliseconds).ToString(@"mm\:ss")+"] Канал "+channel+": "+text;
        }
        return string.Join(Environment.NewLine,segments.Values);
    }

}
