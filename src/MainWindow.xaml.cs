using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
namespace TelegramManager;
public partial class MainWindow : Window {
    readonly MainViewModel vm;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(2)};
    bool busy;
    public MainWindow(Manager service){InitializeComponent();DataContext=vm=new(service);timer.Tick+=(_,_)=>{if(!busy)vm.Refresh();};timer.Start();Closed+=(_,_)=>timer.Stop();}
    async Task Run(Func<Task> action){
        if(busy)return;busy=true;IsEnabled=false;
        try{await action();}catch(Exception ex){vm.Report(ex.Message);}
        finally{busy=false;IsEnabled=true;vm.Refresh();}
    }
    static Group Row(object sender)=>(Group)((FrameworkElement)sender).DataContext;
    async void SelectClient(object sender,RoutedEventArgs e){
        var dialog=new OpenFileDialog{Filter="Telegram Desktop|Telegram.exe"};
        if(dialog.ShowDialog(this)!=true)return;
        await Run(async()=>{await Task.Run(()=>Manager.VerifyClient(dialog.FileName));
            var old=vm.Service.Config.Client;vm.Service.Config.Client=dialog.FileName;
            try{vm.Service.Save();}catch{vm.Service.Config.Client=old;throw;}vm.Report("已保存客户端路径");});
    }
    async void StartOne(object sender,RoutedEventArgs e)=>await Batch(new[]{Row(sender)},true);
    async void CloseOne(object sender,RoutedEventArgs e)=>await Batch(new[]{Row(sender)},false);
    async void StartAll(object sender,RoutedEventArgs e)=>await Batch(vm.Groups.ToArray(),true);
    async void CloseAll(object sender,RoutedEventArgs e)=>await Batch(vm.Groups.ToArray(),false);
    async Task Batch(Group[] groups,bool launch)=>await Run(async()=>{
        List<string> errors=new();foreach(var g in groups){try{if(launch)await Task.Run(()=>vm.Service.Launch(g));else await vm.Service.Close(g);}catch(Exception ex){errors.Add(g.Name+"："+ex.Message);}}
        vm.Report(errors.Count==0?"操作已处理，请查看实时状态":string.Join(" / ",errors));
    });
    async void OpenOne(object sender,RoutedEventArgs e)=>await Run(()=>{vm.Service.Focus(Row(sender));return Task.CompletedTask;});
    void AddGroup(object sender,RoutedEventArgs e)=>Edit(null);
    void Edit(Group? group){
        var name=new TextBox{Text=group?.Name??"",MaxLength=128};
        var note=new TextBox{Text=group?.Note??"",MaxLength=1000};
        var stack=new StackPanel{Margin=new Thickness(20)};
        var d=new Window{Title=group==null?"新增分组":"编辑分组",Owner=this,Width=400,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=stack};
        foreach(var pair in new[]{("分组名称",name),("备注",note)}){stack.Children.Add(new TextBlock{Text=pair.Item1});pair.Item2.Margin=new Thickness(0,5,0,12);stack.Children.Add(pair.Item2);}
        var save=new Button{Content="保存",IsDefault=true};stack.Children.Add(save);save.Click+=(_,_)=>{if(name.Text.Trim().Length>0)d.DialogResult=true;else name.Focus();};
        if(d.ShowDialog()!=true)return;
        try{if(group==null)vm.Add(new(){Name=name.Text.Trim(),Note=note.Text.Trim()});
            else{var old=(group.Name,group.Note);group.Name=name.Text.Trim();group.Note=note.Text.Trim();try{vm.Service.Save();}catch{(group.Name,group.Note)=old;throw;}vm.Refresh();}vm.Report("分组已保存");}
        catch(Exception ex){vm.Report(ex.Message);}
    }
    void More(object sender,RoutedEventArgs e){
        var group=Row(sender);var menu=new ContextMenu();
        var edit=new MenuItem{Header="编辑名称和备注"};edit.Click+=(_,_)=>Edit(group);menu.Items.Add(edit);
        var remove=new MenuItem{Header="移除分组（保留数据目录）"};remove.Click+=async(_,_)=>{
            if(MessageBox.Show(this,"移除 "+group.Name+"？数据目录将保留。","移除分组",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            await Run(()=>{vm.Remove(group);vm.Report("已移除分组并保留数据目录");return Task.CompletedTask;});};menu.Items.Add(remove);menu.PlacementTarget=(Button)sender;menu.IsOpen=true;
    }
}
