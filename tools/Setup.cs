using Microsoft.Win32;
using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyVersion("1.5.0.0")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Xunlan")]
[assembly: AssemblyProduct("TodoFly")]
class Setup
{
    static string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static string Root=Path.Combine(Local,"Programs","TodoFly");
    static string App=Path.Combine(Root,"TodoFly.exe"), Uninstall=Path.Combine(Root,"Uninstall.exe");
    static string Link=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"TodoFly.lnk");
    const string Apps=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\TodoFly";
    const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Protocol=@"Software\Classes\todofly";
    static void Stop()
    {
        foreach(var p in Process.GetProcessesByName("TodoFly"))
        {
            if(p.SessionId!=Process.GetCurrentProcess().SessionId || p.HasExited)continue;
            var path=p.MainModule.FileName;
            if(!String.Equals(path,App,StringComparison.OrdinalIgnoreCase))continue;
            Process.Start(new ProcessStartInfo(path,"--exit"){UseShellExecute=false,CreateNoWindow=true}).WaitForExit(7000);
            if(!p.WaitForExit(12000))throw new Exception("请退出 TodoFly 后再试。");
        }
    }
    static void Extract(string id,string dest)
    {
        using(var resource=Assembly.GetExecutingAssembly().GetManifestResourceStream(id))
        using(var output=File.Create(dest+".new")){
            if(id=="app")using(var gzip=new GZipStream(resource,CompressionMode.Decompress))gzip.CopyTo(output);
            else resource.CopyTo(output);
        }
        if(File.Exists(dest))File.Replace(dest+".new",dest,null);
        else File.Move(dest+".new",dest);
    }
    [STAThread]
    static int Main(string[] args)
    {
        bool silent=Array.IndexOf(args,"--silent")>=0;
        try{
#if REMOVE
            if(String.Equals(Application.ExecutablePath,Uninstall,StringComparison.OrdinalIgnoreCase)){
                if(MessageBox.Show("卸载 TodoFly 并清除本机授权、缓存和设置？云端任务将保留。","TodoFly",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return 0;
                string copy=Path.Combine(Path.GetTempPath(),"TodoFly-Remove-"+Guid.NewGuid().ToString("N")+".exe");
                File.Copy(Uninstall,copy);
                Process.Start(copy,"--finish "+Process.GetCurrentProcess().Id);
                return 0;
            }
            if(args.Length!=2||args[0]!="--finish")return 1;
            try{Process.GetProcessById(int.Parse(args[1])).WaitForExit(5000);}catch(ArgumentException){}
            Stop();
            using(var run=Registry.CurrentUser.CreateSubKey(Run))run.DeleteValue("TodoFly",false);
            File.Delete(Link);File.Delete(App);File.Delete(Uninstall);
            File.Delete(Path.Combine(Root,"ThirdPartyNotices.txt"));
            File.Delete(Path.Combine(Root,"LICENSE.txt"));
            string sdkDir=Path.Combine(Root,"sdk");
            File.Delete(Path.Combine(sdkDir,"TodoFly.Plugins.dll"));
            if(Directory.Exists(sdkDir)&&Directory.GetFileSystemEntries(sdkDir).Length==0)Directory.Delete(sdkDir);
            string data=Path.Combine(Local,"TodoFly");
            foreach(string file in new[]{"account.dat","cache.dat","prefs.dat","undo.dat"})File.Delete(Path.Combine(data,file));
            foreach(string dir in new[]{data,Root})if(Directory.Exists(dir)&&Directory.GetFileSystemEntries(dir).Length==0)Directory.Delete(dir);
            Registry.CurrentUser.DeleteSubKey(Apps,false);
            Registry.CurrentUser.DeleteSubKeyTree(Protocol,false);
            MessageBox.Show("TodoFly 已卸载。","TodoFly");
#else
            bool first=!File.Exists(App);
            if(!silent && MessageBox.Show(first?"为当前用户安装 TodoFly，并在登录时启动？可在设置中关闭自启动。":"更新 TodoFly 并保留账户和设置？","TodoFly",MessageBoxButtons.OKCancel)!=DialogResult.OK)return 0;
            Directory.CreateDirectory(Root);
            Stop();
            Extract("remove",Uninstall);
            Extract("license",Path.Combine(Root,"LICENSE.txt"));
            Extract("notices",Path.Combine(Root,"ThirdPartyNotices.txt"));
            string sdkDir=Path.Combine(Root,"sdk");
            Directory.CreateDirectory(sdkDir);
            Extract("sdk",Path.Combine(sdkDir,"TodoFly.Plugins.dll"));
            Extract("app",App);
            dynamic sh=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic shortcut=sh.CreateShortcut(Link);
            shortcut.TargetPath=App;shortcut.WorkingDirectory=Root;shortcut.IconLocation=App+",0";shortcut.Save();
            using(var key=Registry.CurrentUser.CreateSubKey(Apps)){
                key.SetValue("DisplayName","TodoFly");key.SetValue("DisplayVersion",Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
                key.SetValue("DisplayIcon",App);key.SetValue("InstallLocation",Root);
                key.SetValue("UninstallString","\""+Uninstall+"\"");
                key.SetValue("EstimatedSize",(int)(new FileInfo(App).Length/1024));
                key.SetValue("NoModify",1);key.SetValue("NoRepair",1);
            }
            if(first)using(var run=Registry.CurrentUser.CreateSubKey(Run))run.SetValue("TodoFly","\""+App+"\" --silent");
            using(var proto=Registry.CurrentUser.CreateSubKey(Protocol)){
                proto.SetValue("","URL:TodoFly Protocol");
                proto.SetValue("URL Protocol","");
                using(var cmd=proto.CreateSubKey(@"shell\open\command"))cmd.SetValue("","\""+App+"\" \"%1\"");
            }
            Process.Start(App,silent?"--silent":"");
#endif
            return 0;
        }catch(Exception ex){if(!silent)MessageBox.Show(ex.Message,"TodoFly");return 1;}
    }
}
