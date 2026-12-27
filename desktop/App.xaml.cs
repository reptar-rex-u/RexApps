using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Reflection;

namespace RexApps;

public partial class App : Application
{
    readonly bool resourcesOnly;
    public App() { }
    internal App(bool resourcesOnly) => this.resourcesOnly=resourcesOnly;
    internal static readonly string Version=typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
    Mutex? single;
    EventWaitHandle? focus;
    RegisteredWaitHandle? worker;

    protected override void OnStartup(StartupEventArgs args)
    {
        base.OnStartup(args);
        if (resourcesOnly) return;
        single=new Mutex(true,@"Local\RexApps.Desktop",out var started);
        focus=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\RexApps.Desktop.Activate");
        if (!started) { focus.Set(); Shutdown(); return; }
        Directory.CreateDirectory(Locations.Data);
        if (SystemParameters.HighContrast)
        {
            foreach (string k in new[]{"Base","Tile","Rail"}) Resources[k]=SystemColors.WindowBrush;
            foreach (string k in new[]{"Text","Action","Muted","Green","Amber","Danger"}) Resources[k]=SystemColors.WindowTextBrush;
            foreach (string k in new[]{"Line","Hover","Selected"}) Resources[k]=SystemColors.ControlDarkBrush;
        }
        MainWindow=new Shell(Preferences.Read());
        worker=ThreadPool.RegisterWaitForSingleObject(focus,(_,_)=>Dispatcher.BeginInvoke(()=>
        {
            if (MainWindow.WindowState==WindowState.Minimized) MainWindow.WindowState=WindowState.Normal;
            (Windows.OfType<Window>().LastOrDefault(w=>w.IsVisible)??MainWindow).Activate();
        }),null,Timeout.Infinite,false);
        MainWindow.Show();
    }
    protected override void OnExit(ExitEventArgs e)
    {
        worker?.Unregister(null);
        focus?.Dispose();
        single?.Dispose();
        base.OnExit(e);
    }
}
