using System.Windows;
using System.IO;
namespace TelegramManager;
public partial class App : Application {
    Manager? manager;
    protected override void OnStartup(StartupEventArgs e){
        base.OnStartup(e);
        try{
            manager=new Manager(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TelegramManager"));
            new MainWindow(manager).Show();
        }catch(Exception ex){MessageBox.Show(ex.Message,"无法打开 TelegramManager");Shutdown(1);}
    }
    protected override void OnExit(ExitEventArgs e){manager?.Dispose();base.OnExit(e);}
}
