
using System;
using System.Security.Principal;
using System.Threading;
using System.Windows;
namespace SkyInsight;
public partial class App : Application
{
    private InstanceLease? lease;
    private RegisteredWaitHandle? activation;
    private DeploymentGuard? deployment;
    protected override void OnStartup(StartupEventArgs e){
        deployment=new DeploymentGuard();
        if(deployment.InstallationInProgress){MessageBox.Show("Идёт установка или удаление Sky Insight. Дождитесь её завершения и запустите приложение снова.","Sky Insight",MessageBoxButton.OK,MessageBoxImage.Information);Shutdown();return;}
        var user=WindowsIdentity.GetCurrent().User?.Value??Environment.UserName;
        lease=new InstanceLease(@"LocalSkyInsight."+user);
        if(!lease.IsPrimary){lease.ActivatePrimary();Shutdown();return;}
        base.OnStartup(e);
        MainWindow window;
        try{
            var version=typeof(App).Assembly.GetName().Version?.ToString(3)??"0.0.0";
            DataUpgrade.Prepare(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SkyInsight"),version);
            window=new MainWindow();MainWindow=window;
        }catch(Exception){MessageBox.Show("Не удалось подготовить локальные данные. Проверьте свободное место и доступ к папке SkyInsight в LocalAppData. Перед обновлением база сохраняется в Backups; запуск остановлен, чтобы не изменять данные без снимка.","Sky Insight",MessageBoxButton.OK,MessageBoxImage.Error);Shutdown();return;}
        activation=ThreadPool.RegisterWaitForSingleObject(lease.Activation,(_,_)=>Dispatcher.BeginInvoke(()=>{
            if(MainWindow!=null){MainWindow.Show();MainWindow.WindowState=WindowState.Normal;MainWindow.Activate();}
        }),null,Timeout.Infinite,false);
        window.Show();
    }
    protected override void OnExit(ExitEventArgs e){activation?.Unregister(null);lease?.Dispose();deployment?.Dispose();base.OnExit(e);}
}
