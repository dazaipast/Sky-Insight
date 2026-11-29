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
    internal static Func<string,CancellationToken,Task<string>>? TestConvert { get; set; }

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
        if(!NeedsConversion(connection,source))return source;
        token.ThrowIfCancellationRequested();
        Interlocked.Increment(ref Busy);
        try
        {
            if(TestConvert!=null)return await TestConvert(source,token);
            var output=Path.Combine(Path.GetDirectoryName(source)??".",Path.GetFileNameWithoutExtension(source)+".prepared.wav");
            var executable=ResolveExecutable();
            var start=new ProcessStartInfo(executable,"-y -i \""+source+"\" -acodec pcm_s16le -ar 16000 -ac 1 \""+output+"\""){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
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
