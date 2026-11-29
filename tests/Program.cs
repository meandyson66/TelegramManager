using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TelegramManager;

class Program {
    static void Check(bool condition,string label) {
        if(!condition) throw new Exception(label);
        Console.WriteLine("PASS "+label);
    }
    [STAThread] static void Main(string[] args) {
        if(args.Length==2 && args[0]=="--probe"){
            using var reopened=new Manager(args[1]);
            foreach(var group in reopened.Config.Groups){using var p=reopened.Find(group);Check(p!=null,"new manager process verified PID and command line "+group.Name);}
            return;
        }
        var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        app.Startup+=async (_,_)=>{
            int code=0;
            try{await Test(args[0],args[1]);}catch(Exception ex){Console.Error.WriteLine(ex);code=1;}
            app.Shutdown(code);
        };
        Environment.ExitCode=app.Run();
    }
    static async Task Test(string exe,string screenshot){
        string root=Path.Combine(Path.GetTempPath(),"TelegramManager-P1-"+Guid.NewGuid().ToString("N"));
        Console.WriteLine("Test profile root: "+root);
        Manager m=new(root);
        var a=new Group{Name="工作客户端",Note="P1 独立工作目录"};
        var b=new Group{Name="个人客户端",Note="P1 窗口管理验证"};
        var ids=new List<Instance>();
        try{
            m.Config.Client=exe;
            var vm=new MainViewModel(m);vm.Add(a);vm.Add(b);
            a.Note="独立目录 A";m.Save();
            var temporary=new Group{Name="移除测试"};
            vm.Add(temporary);Directory.CreateDirectory(m.DirectoryFor(temporary));vm.Remove(temporary);
            Check(Directory.Exists(m.DirectoryFor(temporary)),"removed group keeps directory");
            foreach(var g in new[]{a,b}){
                m.Launch(g);ids.Add(g.Instance!);
                bool window=false;
                for(int i=0;i<100;i++){using var p=m.Find(g);if(p?.MainWindowHandle!=IntPtr.Zero && p!=null){window=true;break;}await Task.Delay(200);}
                Check(window,"real window "+g.Name+" PID "+g.Instance!.Pid);
            }
            Check(a.Instance!.Pid!=b.Instance!.Pid && m.DirectoryFor(a)!=m.DirectoryFor(b),"distinct processes and work directories");
            m.Dispose();
            var child=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false};
            child.ArgumentList.Add("--probe");child.ArgumentList.Add(root);
            using(var probe=Process.Start(child)!){await probe.WaitForExitAsync();Check(probe.ExitCode==0,"independent manager restart");}
            m=new(root);
            a=m.Config.Groups.Single(g=>g.Id==a.Id);b=m.Config.Groups.Single(g=>g.Id==b.Id);
            using(var pa=m.Find(a))using(var pb=m.Find(b))Check(pa!=null&&pb!=null&&a.Note=="独立目录 A","reopened manager recognizes both live identities and edited config");
            var wrongGroup=new Group{Name="错误目录保护测试",Instance=a.Instance};
            bool rejected=false;
            try{await m.Close(wrongGroup);}catch(IOException){rejected=true;}
            Check(rejected,"wrong directory cannot close a live process");
            var win=new MainWindow(m);win.Show();win.UpdateLayout();
            await Task.Delay(500);
            var bmp=new RenderTargetBitmap((int)win.ActualWidth,(int)win.ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(win);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using(var file=File.Create(screenshot))png.Save(file);
            Check(File.Exists(screenshot),"live WPF screenshot");
            try{m.Focus(a);Console.WriteLine("PASS foreground request");}catch(Exception ex){Console.WriteLine("LIMIT foreground: "+ex.Message);}
            await m.Close(a);
            using(var pb=m.Find(b))using(var pa=m.Find(a))Check(pa==null&&pb!=null,"closing A preserves B");
            await m.Close(b);win.Close();
        }finally{
            // Test-only cleanup: target only PIDs and creation times returned by our launches.
            foreach(var id in ids){try{using var p=Process.GetProcessById(id.Pid);if(p.StartTime.ToUniversalTime().Ticks==id.Started&&p.MainModule?.FileName==id.Exe&&!p.HasExited){p.Kill();p.WaitForExit(5000);Console.WriteLine("Test cleanup of own process "+id.Pid);}}catch(ArgumentException){}}
            m.Dispose();
        }
    }
}


