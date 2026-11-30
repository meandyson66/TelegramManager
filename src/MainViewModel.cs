using System.Collections.ObjectModel;
using System.ComponentModel;
namespace TelegramManager;
public sealed class MainViewModel : INotifyPropertyChanged {
    public Manager Service {get;}
    public ObservableCollection<Group> Groups {get;}
    public int Count=>Groups.Count;
    public long Capacity=>3L*Count;
    public int Running {get;private set;}
    public string Client {get;private set;} = "正在检测官方 Telegram 客户端…";
    public void ClientStatus(string status){Client=status;Changed();}
    public string Message {get;private set;}="就绪";
    public MainViewModel(Manager service){Service=service;Groups=new(service.Config.Groups);Refresh();}
    public void Report(string message){Message=message;Changed();}
    public void Refresh(){
        Running=0;
        foreach(var group in Groups){
            try{using var p=Service.Find(group);if(p!=null)Running++;group.Update(p==null?"未运行":"运行中 · "+p.Id);}
            catch(System.IO.IOException){group.Update("身份待核验");}
            catch(System.ComponentModel.Win32Exception){group.Update("权限不足");}
        }
        Changed();
    }
    public void Add(Group g){Service.Config.Groups.Add(g);try{Service.Save();}catch{Service.Config.Groups.Remove(g);throw;}Groups.Add(g);Refresh();}
    public void Remove(Group g){
        using var p=Service.Find(g);if(p!=null)throw new InvalidOperationException("请先关闭该实例");
        int index=Service.Config.Groups.IndexOf(g);Service.Config.Groups.RemoveAt(index);
        try{Service.Save();}catch{Service.Config.Groups.Insert(index,g);throw;}
        Groups.Remove(g);Refresh();
    }
    void Changed()=>PropertyChanged?.Invoke(this,new(null));
    public event PropertyChangedEventHandler? PropertyChanged;
}

