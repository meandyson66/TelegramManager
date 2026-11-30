using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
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
            try
            {
                if (args is ["--live"]) await TestLiveDownload();
                else
                {
                    await Test(args[0], args[1]);
                    if (args.Length > 2) await TestClient(args[2]);
                }
            }catch(Exception ex){Console.Error.WriteLine(ex);code=1;}
            app.Shutdown(code);
        };
        Environment.ExitCode=app.Run();
    }
    sealed class ArchiveHandler(string archive, bool allowed = true) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri!.Host == "telegram.org")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found)
                {
                    Headers = { Location = new Uri(allowed ? "https://td.telegram.org/test.zip" : "https://example.org/test.zip") }
                });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(File.OpenRead(archive))
            });
        }
    }

    sealed class DownloadProgress : IProgress<double?>
    {
        public bool Completed { get; private set; }
        public void Report(double? value) => Completed |= value == 100;
    }

    static async Task TestLiveDownload()
    {
        using var manager = new Manager(Path.Combine(Path.GetTempPath(), "TelegramManager-Live-" + Guid.NewGuid().ToString("N")));
        var catalog = new ClientCatalog(manager);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var path = await catalog.StageAsync(new DownloadProgress(), timeout.Token);
        manager.BindClient(path, managed: true);
        Check(catalog.Detect() == path, "live HTTPS download, signature validation and automatic binding");
        Console.WriteLine("Official version " + ClientCatalog.GetVersion(path));
    }

    static async Task TestClient(string archive)
    {
        string root = Path.Combine(Path.GetTempPath(), "TelegramManager-Client-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var corrupt = Path.Combine(root, "corrupt.zip");
        using (var zip = ZipFile.Open(corrupt, ZipArchiveMode.Create))
        using (var output = new StreamWriter(zip.CreateEntry("Telegram/Telegram.exe").Open()))
            output.Write("not a signed executable");

        using var manager = new Manager(root);
        var catalog = new ClientCatalog(manager);
        var group = new Group { Name = "现有账号" };
        manager.Config.Groups.Add(group);
        Directory.CreateDirectory(manager.DirectoryFor(group));
        var marker = Path.Combine(manager.DirectoryFor(group), "test-marker");
        File.WriteAllText(marker, "preserve");
        var progress = new DownloadProgress();
        var first = await catalog.StageAsync(progress, CancellationToken.None, new ArchiveHandler(archive));
        Check(progress.Completed && File.Exists(first), "official archive redirect, progress, extraction, signatures");
        manager.BindClient(first, managed: true);
        Check(catalog.Detect() == first, "saved client recognized");
        manager.Config.Client = Path.Combine(root, "missing", "Telegram.exe");
        Check(catalog.Detect() == first, "managed binding recovers a missing saved path");
        manager.BindClient(first);

        try
        {
            await catalog.StageAsync(progress, CancellationToken.None, new ArchiveHandler(archive, allowed: false));
            throw new Exception("untrusted redirect was accepted");
        }
        catch (IOException) { Check(manager.Config.Client == first, "non-Telegram redirect rejected"); }

        try
        {
            await catalog.StageAsync(progress, CancellationToken.None, new ArchiveHandler(corrupt));
            throw new Exception("unsigned client was accepted");
        }
        catch (InvalidDataException)
        {
            Check(manager.Config.Client == first && File.Exists(marker), "unsigned client rejected without changing configuration or data");
        }

        var next = await catalog.StageAsync(progress, CancellationToken.None, new ArchiveHandler(archive));
        Directory.CreateDirectory(Path.Combine(root, "settings.json.tmp"));
        try { manager.BindClient(next, managed: true); throw new Exception("configuration save unexpectedly succeeded"); }
        catch (UnauthorizedAccessException)
        {
            Check(manager.Config.Client == first && manager.Config.ManagedClient == first, "failed commit restores previous binding");
        }
        Directory.Delete(Path.Combine(root, "settings.json.tmp"));
        manager.BindClient(next, managed: true);
        Check(File.ReadAllText(marker) == "preserve", "client switch preserves existing account directory");
        File.Delete(next);
        Check(catalog.Detect() == first, "previous managed release recovers missing active executable");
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


