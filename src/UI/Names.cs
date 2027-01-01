using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

sealed partial class Catalog {
    Dictionary<string,string> names=new Dictionary<string,string>();

    // Keep unavailable sensors too, e.g. when running without the board driver.
    static Dictionary<string,string> ReadNames(string path) {
        var entries=new Dictionary<string,string>();
        if(!File.Exists(path))return entries;
        foreach(string line in File.ReadLines(path,Encoding.UTF8)){
            int pos=line.IndexOf('\t');
            if(pos<=0 || pos>200)continue;
            string name=line.Substring(pos+1).Trim();
            if(name.Length>0 && name.Length<=64 && !name.Any(Char.IsControl))
                entries[line.Substring(0,pos)]=name;
        }
        return entries;
    }
    void ApplyNames(Dictionary<string,string> entries) {
        names=entries;
        foreach(var m in Items)names.TryGetValue(m.Id,out m.CustomName);
    }
    public void LoadNames(string path){ApplyNames(ReadNames(path));}
    public void SaveName(string path,Metric metric,string text) {
        string name=text.Trim();
        if(name.Length>64 || name.Any(Char.IsControl))
            throw new ArgumentException("请使用不超过 64 个字符的单行名称。");
        var entries=ReadNames(path);
        if(name.Length==0 || name==metric.DefaultName)entries.Remove(metric.Id);
        else entries[metric.Id]=name;
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllLines(temp,entries.OrderBy(p=>p.Key,StringComparer.Ordinal)
                .Select(p=>p.Key+"\t"+p.Value),new UTF8Encoding(false,true));
            if(File.Exists(path))File.Replace(temp,path,null);
            else File.Move(temp,path);
        } finally {if(File.Exists(temp))File.Delete(temp);}
        ApplyNames(entries);
    }
}

partial class Dashboard {
    string namesPath;
    StackPanel nameEditor;
    TextBox nameInput;
    void InitNames() {
#if VALIDATE
        namesPath=Output("test-names.txt");
#else
        namesPath=Path.Combine(Path.GetDirectoryName(settings),"names.txt");
        try {catalog.LoadNames(namesPath);}
        catch(Exception ex){problem="无法读取自定义名称 · "+ex.Message;}
#endif
        nameEditor=Find<StackPanel>("NameEditor");
        nameInput=Find<TextBox>("NameInput");
        Btn("Rename").Click+=(s,e)=>EditName(detail);
        Btn("SaveName").Click+=(s,e)=>CommitName(nameInput.Text);
        Btn("DefaultNameButton").Click+=(s,e)=>CommitName("");
        Btn("CancelName").Click+=(s,e)=>CancelName();
    }
    void EditName(Metric m) {
        if(m==null)return;
        if(detail!=m)Inspect(m);
        Find<DockPanel>("DetailHeader").Visibility=Visibility.Collapsed;
        nameEditor.Visibility=Visibility.Visible;
        Label("DefaultName").Text="默认名称  ·  "+m.DefaultName;
        Label("DefaultName").ToolTip=m.DefaultName;
        Btn("DefaultNameButton").IsEnabled=m.CustomName!=null;
        nameInput.Text=m.Name;
        nameInput.Focus();
        nameInput.SelectAll();
    }
    void CloseNameEditor() {
        nameEditor.Visibility=Visibility.Collapsed;
        Find<DockPanel>("DetailHeader").Visibility=Visibility.Visible;
        Label("NameError").Visibility=Visibility.Collapsed;
    }
    void CancelName(){
        CloseNameEditor();
        Btn("Rename").Focus();
    }
    void CommitName(string text) {
        if(detail==null || nameEditor.Visibility!=Visibility.Visible)return;
        try {catalog.SaveName(namesPath,detail,text);}
        catch(Exception ex){
            Label("NameError").Text="未保存  ·  "+ex.Message;
            Label("NameError").Visibility=Visibility.Visible;
            nameInput.Focus();
            return;
        }
        if(layout.Find(detail.Id)!=null || detail.Kind==Catalog.Fan)widget.SetLayout(layout,catalog);
        Rebuild(false);
        Inspect(detail);
    }
}
