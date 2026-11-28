
using System;
using System.Security.Principal;
using System.Threading;
using System.Windows;
namespace SkyInsight;
public partial class App : Application
{
    internal static bool TestProfile {get;private set;}
    private InstanceLease? lease;
    private RegisteredWaitHandle? activation;
    private DeploymentGuard? deployment;
    protected override void OnStartup(StartupEventArgs e){
        if(e.Args.Length==2&&e.Args[0]=="--test-profile"){
            var path=System.IO.Path.GetFullPath(e.Args[1]);var temporary=System.IO.Path.GetFullPath(System.IO.Path.GetTempPath()).TrimEnd(System.IO.Path.DirectorySeparatorChar)+System.IO.Path.DirectorySeparatorChar;
            if(!path.StartsWith(temporary,StringComparison.OrdinalIgnoreCase)||!System.IO.Path.GetFileName(path).StartsWith("SkyInsight-Test-",StringComparison.OrdinalIgnoreCase)){MessageBox.Show("Тестовый профиль должен быть отдельной папкой SkyInsight-Test-* внутри TEMP.");Shutdown();return;}
            TestProfile=true;JobStore.DataDirectory=path;JobStore.AudioDirectory=System.IO.Path.Combine(path,"Audio");
        }
        deployment=new DeploymentGuard();
        if(deployment.InstallationInProgress){MessageBox.Show("Идёт установка или удаление Sky Insight. Дождитесь её завершения и запустите приложение снова.","Sky Insight",MessageBoxButton.OK,MessageBoxImage.Information);Shutdown();return;}
        var user=WindowsIdentity.GetCurrent().User?.Value??Environment.UserName;
        lease=new InstanceLease(@"LocalSkyInsight."+user+(TestProfile?"."+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(JobStore.DataDirectory))):""));
        if(!lease.IsPrimary){lease.ActivatePrimary();Shutdown();return;}
        base.OnStartup(e);
        MainWindow window;
        try{
            var version=typeof(App).Assembly.GetName().Version?.ToString(3)??"0.0.0";
            DataUpgrade.Prepare(JobStore.DataDirectory,version);
            window=new MainWindow();MainWindow=window;
        }catch(Exception){MessageBox.Show("Не удалось подготовить локальные данные. Проверьте свободное место и доступ к папке SkyInsight в LocalAppData. Перед обновлением база сохраняется в Backups; запуск остановлен, чтобы не изменять данные без снимка.","Sky Insight",MessageBoxButton.OK,MessageBoxImage.Error);Shutdown();return;}
        activation=ThreadPool.RegisterWaitForSingleObject(lease.Activation,(_,_)=>Dispatcher.BeginInvoke(()=>{
            if(MainWindow!=null){MainWindow.Show();MainWindow.WindowState=WindowState.Normal;MainWindow.Activate();}
        }),null,Timeout.Infinite,false);
        window.Show();
    }
    protected override void OnExit(ExitEventArgs e){activation?.Unregister(null);lease?.Dispose();deployment?.Dispose();base.OnExit(e);}
}
