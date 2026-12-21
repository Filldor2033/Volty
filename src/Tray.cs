using System;
using Microsoft.Win32;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Reflection;

[assembly: AssemblyTitle(Tray.AppName)]
[assembly: AssemblyProduct(Tray.AppName)]
[assembly: AssemblyDescription("Заряд беспроводных устройств в трее Windows")]
[assembly: AssemblyVersion("1.5.4.0")]

internal sealed class Tray : ApplicationContext
{
    internal const string AppName="Volty";
    internal static readonly string[] Kinds={"Мышь","Клавиатура"};
    internal string DeviceName(int index)
    {
        var r=Last[index];
        return r==null || string.IsNullOrWhiteSpace(r.Name) ? Kinds[index] : r.Name;
    }
    internal readonly Reading[] Last=new Reading[2];
    internal readonly bool[] Stale=new bool[2];
    internal int Mask { get; private set; }
    internal string ThemePath {get {return Path.ChangeExtension(file,"theme");}}
    internal bool Inline { get; private set; }
    internal string PositionPath {get {return Path.ChangeExtension(file,"position");}}
    internal bool Busy { get; private set; }
    internal DateTime CheckedAt { get; private set; }
    readonly string file;
    readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer();
    internal readonly Popup Menu;
    internal readonly Indicator Strip;
    internal Settings Window;
    bool closed,deviceChangePending;

    internal Tray(string path)
    {
        file=path;
        Mask=3;
        Inline=true;
        try { if(File.Exists(PositionPath)) Inline=File.ReadAllText(PositionPath).Trim()!="edge"; }
        catch(IOException) {}
        catch(UnauthorizedAccessException) {}
        try
        {
            int value;
            if (File.Exists(file) && int.TryParse(File.ReadAllText(file),out value) && value>=0 && value<=3)
                Mask=value;
        }
        catch (IOException) {}
        catch (UnauthorizedAccessException) {}

        Menu=new Popup(ShowSettings,ExitThread);
        try { Menu.Light=File.Exists(ThemePath) && File.ReadAllText(ThemePath)=="light"; }
        catch(IOException) {}
        catch(UnauthorizedAccessException) {}
        Strip=new Indicator(this);
        Strip.UpdateValues();
        timer.Interval=100;
        timer.Tick+=delegate { Poll(); };
        timer.Start();
    }

    void ShowSettings()
    {
        if (Window==null || Window.IsDisposed) Window=new Settings(this);
        if (!Window.Visible) Window.Show();
        if(Window.WindowState==FormWindowState.Minimized) Window.WindowState=FormWindowState.Normal;
        Window.Activate();
        Poll();
    }

    internal bool SetPosition(bool inline)
    {
        if(Inline==inline) return true;
        try { File.WriteAllText(PositionPath,inline?"inline":"edge"); }
        catch(Exception ex)
        {
            if(!(ex is IOException || ex is UnauthorizedAccessException)) throw;
            MessageBox.Show(Window,"Не удалось сохранить положение индикатора.\n"+ex.Message,
                AppName,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return false;
        }
        Inline=inline;
        Strip.UpdateValues();
        return true;
    }

    internal bool Save(int value)
    {
        try
        {
            File.WriteAllText(file,value.ToString());
            Mask=value;
            Strip.UpdateValues();
            return true;
        }
        catch (Exception ex)
        {
            if (!(ex is UnauthorizedAccessException || ex is IOException)) throw;
            MessageBox.Show(Window,"Не удалось сохранить выбор в папке программы.\n"+ex.Message,
                AppName,MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return false;
        }
    }

    internal bool IsCharging(int index)
    {
        return !Stale[index] && Last[index]!=null && Last[index].Charging;
    }

    // NOTIFYICONDATA.szTip holds 127 UTF-16 characters plus the terminator.
    // Reserve room for both readings before shortening a long model name.
    internal static string FitTip(string name,string status,string otherName,string otherStatus)
    {
        int lines=(name.Length>0?1:0)+(otherName.Length>0?1:0);
        int room=127-AppName.Length-lines-status.Length-otherStatus.Length;
        if(name.Length+otherName.Length>room)
        {
            int first=Math.Max(room/2,room-otherName.Length);
            name=Shorten(name,first);
            otherName=Shorten(otherName,room-name.Length);
        }
        return AppName+(name.Length==0?"":"\n"+name+status)+(otherName.Length==0?"":"\n"+otherName+otherStatus);
    }

    static string Shorten(string text,int limit)
    {
        if(text.Length<=limit) return text;
        int end=limit-1;
        if(end>0 && char.IsHighSurrogate(text[end-1])) end--;
        return text.Substring(0,end)+"…";
    }

    internal string Summary(bool compact=false)
    {
        if (Mask==0) return AppName+" • Настройки";
        var names=new[]{"",""};
        var states=new[]{"",""};
        for(int i=1;i>=0;i--)
        {
            if ((Mask&(1<<i))==0) continue;
            Reading r=Last[i];
            names[i]=compact?Kinds[i]:DeviceName(i);
            string text=" • ";
            if(r==null) text+=compact?"—":CheckedAt==DateTime.MinValue?"Проверяем…":"Нет данных";
            else if(compact) text+=r.Percent+(Stale[i]?" на "+r.At.ToString("HH:mm"):r.Charging?" ⚡":"");
            else
            {
                text+=r.Level.HasValue?r.Percent:"процент недоступен";
                if(Stale[i]) text+=" • на "+r.At.ToString("HH:mm");
                else
                {
                    if(r.Wired) text+=" • USB";
                    if(r.Charging) text+=" • заряжается";
                    else if(r.ChargeState.HasValue) text+=r.Wired?" • без зарядки":" • от батареи";
                }
            }
            states[i]=text;
        }
        return FitTip(names[1],states[1],names[0],states[0]);
    }

    internal void Apply(Reading[] sample, DateTime now)
    {
        CheckedAt=now;
        for(int i=0;i<2;i++)
        {
            if (sample[i]!=null) Last[i]=sample[i];
            else if (Last[i]!=null && (Last[i].Wired || (now-Last[i].At).TotalMinutes>=5)) Last[i]=null;
            Stale[i]=sample[i]==null;
        }
        Strip.UpdateValues();
    }

    // Let Windows finish creating the HID collections before rescanning.
    internal void DevicesChanged()
    {
        if(closed) return;
        if(Busy) { deviceChangePending=true; return; }
        timer.Stop();
        timer.Interval=600;
        timer.Start();
    }

    internal async void Poll()
    {
        if(Busy || closed) return;
        timer.Stop();
        Busy=true;
        if(Window!=null && !Window.IsDisposed) Window.UpdateState();
        var sample=await Task.Run(() => Batteries.Scan());
        if(closed) return;
        Apply(sample,DateTime.Now);
        Busy=false;
        if(Window!=null && !Window.IsDisposed) Window.UpdateState();
        timer.Interval=deviceChangePending ? 600 : Stale[0] || Stale[1] ? 10000 : 30000;
        deviceChangePending=false;
        timer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !closed)
        {
            closed=true;
            timer.Dispose();
            if(Window!=null && !Window.IsDisposed) Window.Dispose();
            Strip.Dispose();
            Menu.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
    [STAThread]
    static void Main()
    {
        bool first;
        using (var guard=new Mutex(true,@"Local\"+AppName,out first))
        {
            if(!first) return;
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Startup.Initialize();
            using(var tray=new Tray(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"devices.ini")))
                Application.Run(tray);
        }
    }
}

internal static class Startup
{
    const string Name=Tray.AppName;
    const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string State=@"Software\"+Name;
    static string Command { get {return "\""+Application.ExecutablePath+"\"";} }
    internal static bool Enabled
    {
        get
        {
            using(var key=Registry.CurrentUser.OpenSubKey(Run))
                return key!=null && string.Equals(key.GetValue(Name) as string,Command,StringComparison.OrdinalIgnoreCase);
        }
    }
    internal static void Initialize()
    {
        try
        {
            using(var key=Registry.CurrentUser.OpenSubKey(State))
                if(key!=null && key.GetValue("Initialized")!=null) return;
            Set(true);
        }
        catch(UnauthorizedAccessException) {}
        catch(System.Security.SecurityException) {}
        catch(IOException) {}
    }
    internal static bool Set(bool enable)
    {
        try
        {
            using(var run=Registry.CurrentUser.CreateSubKey(Run))
            {
                if(enable) run.SetValue(Name,Command,RegistryValueKind.String);
                else run.DeleteValue(Name,false);
            }
            using(var state=Registry.CurrentUser.CreateSubKey(State))
                state.SetValue("Initialized",1,RegistryValueKind.DWord);
            return Enabled==enable;
        }
        catch(UnauthorizedAccessException) { return false; }
        catch(System.Security.SecurityException) { return false; }
        catch(IOException) { return false; }
    }
}
