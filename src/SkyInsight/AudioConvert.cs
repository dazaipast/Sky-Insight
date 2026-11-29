using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace SkyInsight;

public static class AudioConvert
{
    public static int Busy;
    private static Process? child;
    private static readonly SemaphoreSlim Gate=new(1,1);
    internal static Func<string,CancellationToken,Task<string>>? TestConvert { get; set; }
    internal static Func<string,CancellationToken,Task<double?>>? TestProbe { get; set; }

    public static async Task<double?> Probe(string source,CancellationToken token){
        if(TestProbe!=null)return await TestProbe(source,token);
        var executable=ResolveExecutable();
        await Gate.WaitAsync(token);
        Interlocked.Increment(ref Busy);
        try{
            var start=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
            foreach(var arg in new[]{"-nostdin","-hide_banner","-i",source,"-f","null","-"})start.ArgumentList.Add(arg);
            using var process=Process.Start(start)??throw new InvalidOperationException("Не удалось запустить FFmpeg.");
            child=process;
            using var registration=token.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}});
            var log=await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();

            if(token.IsCancellationRequested)throw new OperationCanceledException(token);
            if(process.ExitCode!=0)throw new InvalidOperationException("Файл повреждён или это не аудио.");
            return ParseDuration(log);
        }finally{child=null;Interlocked.Decrement(ref Busy);Gate.Release();}
    }

    internal static double ParseDuration(string log){
            var match=System.Text.RegularExpressions.Regex.Match(log,@"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)");
            if(!match.Success)throw new InvalidOperationException("Не удалось определить длительность записи.");
            return int.Parse(match.Groups[1].Value)*3600+int.Parse(match.Groups[2].Value)*60+double.Parse(match.Groups[3].Value,System.Globalization.CultureInfo.InvariantCulture);
    }

    public static bool NeedsConversion(Connection connection,string file)
    {
        var extension=Path.GetExtension(file).ToLowerInvariant();
        if(connection.provider=="yandex"&&connection.endpoint.TrimEnd('/').EndsWith("/stt/v3"))return extension is not ".wav" and not ".ogg" and not ".mp3";
        if(connection.provider=="yandex")return extension!=".ogg";
        if(connection.provider=="salute")return extension is not ".wav" and not ".ogg";
        if(connection.provider is "local" or "compatible" or "gigaam")return extension!=".wav"&&HasExecutable();
        return false;
    }

    public static async Task<string> EnsureContainer(Connection connection,string source,CancellationToken token)
    {
        var containerMismatch=NeedsConversion(connection,source);
        if(!containerMismatch&&connection.provider is not ("yandex" or "salute"))return source;
        token.ThrowIfCancellationRequested();
        if(TestConvert!=null&&containerMismatch)return await TestConvert(source,token);
        await Gate.WaitAsync(token);
        Interlocked.Increment(ref Busy);
        try
        {
            if(!containerMismatch||connection.speakerLabeling){
                var inspect=new ProcessStartInfo(ResolveExecutable()){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
                foreach(var arg in new[]{"-nostdin","-hide_banner","-i",source})inspect.ArgumentList.Add(arg);
                using var probe=Process.Start(inspect)??throw new InvalidOperationException("Не удалось проверить кодек аудио.");child=probe;
                using var cancel=token.Register(()=>{try{if(!probe.HasExited)probe.Kill(true);}catch(InvalidOperationException){}});
                var metadata=await probe.StandardError.ReadToEndAsync();await probe.WaitForExitAsync();token.ThrowIfCancellationRequested();
                var codec=System.Text.RegularExpressions.Regex.Match(metadata,@"Audio:\s*([^,\s]+)").Groups[1].Value;
                if(connection.speakerLabeling&&!metadata.Contains("mono",StringComparison.Ordinal))throw new InvalidOperationException("Разделение голосов SpeechKit требует моно запись. Для раздельных каналов отключите этот переключатель; каналы не смешиваются автоматически.");
                if(codec.Length==0)throw new InvalidOperationException("Не удалось определить аудиокодек.");
                var extension=Path.GetExtension(source).ToLowerInvariant();
                var accepted=extension==".wav"&&codec=="pcm_s16le"||extension==".ogg"&&codec=="opus"||extension==".mp3"&&codec.StartsWith("mp3",StringComparison.Ordinal);
                if(connection.provider=="yandex"&&!connection.endpoint.TrimEnd('/').EndsWith("/stt/v3"))accepted=accepted&&metadata.Contains("mono",StringComparison.Ordinal);
                if(accepted&&!containerMismatch)return source;
            }
            var opus=connection.provider=="yandex"&&!connection.endpoint.TrimEnd('/').EndsWith("/stt/v3");
            var output=Path.Combine(Path.GetDirectoryName(source)??".",Path.GetFileNameWithoutExtension(source)+(opus?".prepared.ogg":".prepared.wav"));
            var executable=ResolveExecutable();
            var start=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
            foreach(var arg in new[]{"-nostdin","-hide_banner","-loglevel","error","-y","-i",source,"-vn","-acodec",opus?"libopus":"pcm_s16le","-ar","16000"})start.ArgumentList.Add(arg);
            if(opus){start.ArgumentList.Add("-ac");start.ArgumentList.Add("1");}
            start.ArgumentList.Add(output);
            using var process=Process.Start(start)??throw new InvalidOperationException("Не удалось запустить FFmpeg.");
            child=process;
            using var registration=token.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}});
            var drain=process.StandardError.BaseStream.CopyToAsync(Stream.Null);
            await process.WaitForExitAsync();
            await drain;
            if(token.IsCancellationRequested)throw new OperationCanceledException(token);
            if(process.ExitCode!=0||!File.Exists(output))throw new InvalidOperationException("FFmpeg не преобразовал запись. Исходный файл в Audio/ не изменён.");
            return output;
        }
        finally
        {
            child=null;
            Interlocked.Decrement(ref Busy);
            Gate.Release();
        }
    }

    private static bool HasExecutable()
    {
        try{ResolveExecutable();return true;}
        catch(InvalidOperationException){return false;}
    }
    private static string ResolveExecutable()
    {
        var beside=Path.Combine(AppContext.BaseDirectory,"ffmpeg.exe");
        if(File.Exists(beside))return beside;
        var path=Environment.GetEnvironmentVariable("PATH")??"";
        foreach(var directory in path.Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate=Path.Combine(directory,"ffmpeg.exe");
            if(File.Exists(candidate))return candidate;
        }
        throw new InvalidOperationException("FFmpeg не найден рядом с программой или в PATH. Установите комплектную поставку с FFmpeg для проверки и подготовки аудио.");
    }
}
