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
        string executable;try{executable=ResolveExecutable();}catch(InvalidOperationException){return null;}
        await Gate.WaitAsync(token);
        Interlocked.Increment(ref Busy);
        try{
            var start=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
            foreach(var arg in new[]{"-nostdin","-hide_banner","-i",source,"-f","null","-"})start.ArgumentList.Add(arg);
            var process=Process.Start(start)??throw new InvalidOperationException("Не удалось запустить FFmpeg.");
            child=process;
            using var registration=token.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}});
            var log=await process.StandardError.ReadToEndAsync(token);
            await process.WaitForExitAsync(token);
            if(token.IsCancellationRequested)throw new OperationCanceledException(token);
            if(process.ExitCode!=0)throw new InvalidOperationException("Файл повреждён или это не аудио.");
            var match=System.Text.RegularExpressions.Regex.Match(log,@"Duration:\s*(\d+):(\d+):(\d+(?:\.\d+)?)");
            if(!match.Success)return 0;
            return int.Parse(match.Groups[1].Value)*3600+int.Parse(match.Groups[2].Value)+double.Parse(match.Groups[3].Value,System.Globalization.CultureInfo.InvariantCulture);
        }finally{child=null;Interlocked.Decrement(ref Busy);Gate.Release();}
    }

    public static bool NeedsConversion(Connection connection,string file)
    {
        var extension=Path.GetExtension(file).ToLowerInvariant();
        if(connection.provider=="yandex"&&connection.endpoint.TrimEnd('/').EndsWith("/stt/v3"))return extension is not ".wav" and not ".ogg" and not ".mp3";
        if(connection.provider=="yandex")return extension!=".ogg";
        if(connection.provider=="salute")return extension is not ".wav" and not ".ogg";
        if(connection.provider is "local" or "compatible")return extension!=".wav"&&HasExecutable();
        return false;
    }

    public static async Task<string> EnsureContainer(Connection connection,string source,CancellationToken token)
    {
        if(!NeedsConversion(connection,source))return source;
        token.ThrowIfCancellationRequested();
        if(TestConvert!=null)return await TestConvert(source,token);
        await Gate.WaitAsync(token);
        Interlocked.Increment(ref Busy);
        try
        {
            var output=Path.Combine(Path.GetDirectoryName(source)??".",Path.GetFileNameWithoutExtension(source)+".prepared.wav");
            var executable=ResolveExecutable();
            var start=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
            foreach(var arg in new[]{"-y","-i",source,"-acodec","pcm_s16le","-ar","16000","-ac","1",output})start.ArgumentList.Add(arg);
            var process=Process.Start(start)??throw new InvalidOperationException("Не удалось запустить FFmpeg.");
            child=process;
            using var registration=token.Register(()=>{try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}});
            await process.WaitForExitAsync(token);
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
        throw new InvalidOperationException("FFmpeg не найден рядом с программой или в PATH. В установщик бинарник не вложен: сначала нужна сборка, лицензию которой прочитали.");
    }
}
