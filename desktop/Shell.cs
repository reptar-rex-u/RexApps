using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace RexApps;

internal sealed partial class Shell : Window
{
    readonly Preferences prefs;
    readonly Entry[] entries=Product.All.Select(p=>new Entry(p)).ToArray();
    readonly Vault keys=new(Path.Combine(Locations.Data,"Keys"));
    readonly StackPanel nav=Stack(), content=Stack(), bottom=Stack(), job=Stack();
    readonly TextBlock heading=Label("",29,"Text",true), sub=Label("",13,"Muted"), placeholder=Label("Search apps",14,"Muted");
    readonly ScrollViewer scroll=new() { VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
    readonly TextBox search=new() { Height=38,Padding=new Thickness(36,7,30,7) };
    readonly Grid searchBox=new() { Width=217,Height=38,VerticalAlignment=VerticalAlignment.Center };
    readonly Button refresh;
    readonly Dictionary<string,Button> tabs=[];
    readonly Dictionary<string,TextBlock> counts=[];
    readonly CancellationTokenSource lifetime=new();
    readonly SemaphoreSlim slots=new(4);
    bool loading,busy;
    string page;
    int columns;
    readonly string[] library=["All apps","Installed","Updates","Needs key","RexApps","Recommended","Gaming"];
    public Shell(Preferences preferences, bool initialize=true, InstallHistory? history=null)
    {
        reports=history??new InstallHistory(Locations.Data);
        prefs=preferences;
        page=library.Contains(prefs.Filter)?prefs.Filter:"All apps";
        Title="RexApps";
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Chrome(this,true);
        MinWidth=745;
        MinHeight=470;
        Width=Math.Min(prefs.Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(prefs.Height,SystemParameters.WorkArea.Height-12);
        var pane=new DockPanel { Background=Ink("Rail"),Width=195 };
        void Tab(string text,string symbol,bool withCount=false,bool footer=false)
        {
            var button=Btn(text,()=>Go(text),"Clear");
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Padding=new Thickness(12,10,10,10);
            var label=Label(text,14,"Text",true);
            label.ClearValue(TextBlock.ForegroundProperty);
            var icon=Glyph(symbol,16);
            icon.ClearValue(TextBlock.ForegroundProperty);
            var n=Label("",12,"Muted",true);
            if(withCount) counts[text]=n;
            button.Content=Split(Row(icon.Pad(right:12),label),n);
            tabs[text]=button;
            (footer?bottom:nav).Children.Add(button.Pad(bottom:3));
        }
        nav.Children.Add(Label("LIBRARY",11,"Muted",true).Pad(12,3,0,10));
        Tab("All apps","\uECA5",true);
        Tab("Installed","\uE73E",true);
        Tab("Updates","\uE895",true);
        Tab("Needs key","\uE72E",true);
        nav.Children.Add(Label("COLLECTIONS",11,"Muted",true).Pad(12,24,0,10));
        Tab("RexApps","\uE8A9");
        Tab("Recommended","\uE734");
        Tab("Gaming","\uE7FC");
        Tab("Keys","\uE8D7",footer:true);
        Tab("Requirements","\uE9D5",footer:true);
        Tab("Activity","\uE81C",footer:true);
        Tab("Settings","\uE713",footer:true);
        bottom.Children.Add(Label("v"+App.Version,12,"Muted").Pad(12,12,0,17));
        var footer=bottom.Pad(12,0,12,0);
        DockPanel.SetDock(footer,Dock.Bottom);
        pane.Children.Add(footer);
        pane.Children.Add(new ScrollViewer {Content=nav.Pad(12,22,12,0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        Edited(search,"Search apps");
        searchBox.Children.Add(search);
        var glass=Glyph("\uE721",14).Pad(13);
        glass.IsHitTestVisible=false;
        glass.HorizontalAlignment=HorizontalAlignment.Left;
        searchBox.Children.Add(glass);
        placeholder.IsHitTestVisible=false;
        searchBox.Children.Add(placeholder.Pad(36));
        var clear=IconBtn("Clear search","\uE711",()=>search.Clear());
        clear.HorizontalAlignment=HorizontalAlignment.Right;
        clear.Visibility=Visibility.Collapsed;
        searchBox.Children.Add(clear);
        search.TextChanged+=(_,_)=>{
            placeholder.Visibility=search.Text==""?Visibility.Visible:Visibility.Collapsed;
            clear.Visibility=search.Text==""?Visibility.Collapsed:Visibility.Visible;
            scroll.ScrollToTop();
            Render();
        };
        refresh=IconBtn("Refresh app versions","\uE72C",async ()=>await Refresh(true),"Tile");
        var header=Split(Stack(heading,sub.Pad(top:3)),Row(searchBox,refresh.Pad(left:9))).Pad(26,20,26,12);
        scroll.Content=content.Pad(26,0,16,18);
        var main=Split(Split(scroll,job,Dock.Bottom),header,Dock.Top);
        Content=Frame(Split(Split(main,pane,Dock.Left),Bar(this,true),Dock.Top),"Base",0,0);
        SizeChanged+=(_,_)=>{
            var n=ActualWidth>=1110 ? 3 : ActualWidth>=810 ? 2 : 1;
            if (columns!=n) { columns=n; Render(); }
        };
        StateChanged+=(_,_)=>((Border)Content).Padding=new Thickness(WindowState==WindowState.Maximized?7:0);
        PreviewKeyDown+=(_,e)=>{
            if (e.Key==Key.F5) refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control)
            {
                if (!library.Contains(page)) Go("All apps");
                search.Focus();
                search.SelectAll();
            }
            if (e.Key==Key.Escape && search.IsFocused) search.Clear();
        };
        if (!initialize) return;
        Closing+=(_,e)=>{
            if (busy) { e.Cancel=true; Prompt.Notice(this,"Operation in progress","Cancel the download or wait for installation to finish before closing RexApps."); return; }
            lifetime.Cancel();
            prefs.Width=RestoreBounds.Width;
            prefs.Height=RestoreBounds.Height;
            Save();
        };
        Loaded+=async (_,_)=>await Refresh(prefs.CheckOnLaunch);
    }

    void Save()
    {
        try { prefs.Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { sub.Text="Settings couldn’t be saved. Check folder permissions."; }
    }
    void Record(string text)
    {
        prefs.History.Insert(0,DateTime.Now.ToString("MMM d  ·  HH:mm")+"     "+text);
        if (prefs.History.Count>40) prefs.History.RemoveRange(40,prefs.History.Count-40);
        Save();
    }
    void Go(string target)
    {
        page=target;
        if (library.Contains(page)) prefs.Filter=page;
        search.Clear();
        scroll.ScrollToTop();
        Render();
        tabs[target].Focus();
    }
    bool In(Entry item,string filter)=>filter switch {
        "All apps"=>true,"Installed"=>item.Local!=null,"Updates"=>item.Newer || item.LegacyYts || item.Switch && item.Remote!=null,
        "Needs key"=>item.Missing || item.KeyStatus is "Rejected" or "Reimport key", _=>item.App.Group==filter };

    void Render()
    {
        if (columns==0) return;
        var libraryPage=library.Contains(page);
        foreach (var pair in tabs)
        {
            pair.Value.Background=Ink(page==pair.Key?"Selected":"Clear");
            pair.Value.Foreground=Ink(page==pair.Key?"Action":"Muted");
        }
        foreach (var pair in counts) pair.Value.Text=entries.Count(x=>In(x,pair.Key)).ToString();
        heading.Text=page;
        searchBox.Visibility=libraryPage?Visibility.Visible:Visibility.Collapsed;
        refresh.Visibility=libraryPage || page is "Keys" or "Requirements" ? Visibility.Visible:Visibility.Collapsed;
        refresh.IsEnabled=!loading && !busy;
        content.Children.Clear();
        if (page=="Keys") { KeysView(); return; }
        if (page=="Requirements") { RequirementsView(); return; }
        if (page=="Activity") { ActivityView(); return; }
        if (page=="Settings") { SettingsView(); return; }
        var shown=entries.Where(x=>In(x,page) &&
            (x.App.Name+" "+x.App.Description+" "+x.App.Group).Contains(search.Text.Trim(),StringComparison.CurrentCultureIgnoreCase)).ToArray();
        var errors=entries.Count(x=>x.Error!="");
        sub.Text=loading ? "Checking versions…" : $"{shown.Length} {(shown.Length==1?"app":"apps")}   ·   {entries.Count(x=>x.Local!=null)} installed"+
            (errors>0?$"   ·   {errors} to review":"");
        if (shown.Length==0)
        {
            string text=loading ? "Checking your library…" : search.Text!="" ? "No matching apps" :
                page=="Updates" ? errors>0 ? "No updates found on reachable feeds" : "No available updates found" :
                page=="Needs key" ? "No missing keys" : "No apps found";
            content.Children.Add(Frame(Stack(Label(text,19,"Text",true),
                Label("Browse the full catalog or refresh to check again.",14,"Muted").Pad(top:5),
                Btn("All apps",()=>Go("All apps"),"Selected","Action").Pad(top:18)),"Tile",22).Pad(top:20,right:10));
            return;
        }
        foreach (var group in shown.GroupBy(x=>x.App.Group))
        {
            if (page!=group.Key)
                content.Children.Add(Row(Label(group.Key,17,"Text",true),Label(group.Count().ToString(),13,"Muted").Pad(left:9,top:2)).Pad(top:13,bottom:11));
            var grid=new UniformGrid {Columns=Math.Min(columns,group.Count())};
            foreach (var entry in group) grid.Children.Add(Card(entry).Pad(right:11,bottom:11));
            content.Children.Add(grid);
        }
    }
    FrameworkElement Card(Entry e)
    {
        var p=e.App;
        var l=e.Local;
        var r=e.Remote;
        var title=Split(Stack(Label(p.Name,16,"Text",true),Label(p.Description,13,"Muted").Pad(top:2)),Art(p.Id,43,p).Pad(right:12),Dock.Left);
        string version=l==null?"Not installed":(l.Edition is "" or "Unknown"?"Installed":l.Edition)+" "+l.Version;
        string remote=e.Checking?"Checking…":e.Missing?"Key needed":e.Error!=""?"Check failed":e.Unknown?"Check edition":
            r==null?"Not checked":l==null?r.Version==""?"Ready":"v"+r.Version:
            p.SelfManaged?e.Newer?"New version":"Self-updating":e.Switch?"Private available":
            e.Newer || e.LegacyYts?"v"+r.Version:l.Version==""?"Version unknown":"Up to date";
        var status=Label(remote,12,e.Checking?"Muted":e.Error!="" || e.Missing || e.Unknown?"Amber":l!=null && !e.Newer && r!=null?"Green":"Action",true);
        var versionLine=Split(Label(version.Trim(),12,"Muted"),status.Pad(left:6)).Pad(top:16,bottom:14);
        var more=IconBtn("Options for "+p.Name,"\uE712",()=>{},"Clear");
        var menu=new ContextMenu();
        void Item(string name,Action click)=>menu.Items.Add(new MenuItem { Header=name, Command=null }.OnClick(click));
        Item("Details",()=>Details(e));
        if (Requirement.For(p)!=null) Item("Requirements",()=>Go("Requirements"));
        if (p.Key!="") Item("Manage key",()=>EditKey(e));
        if (p.Id=="dolphin") Item("Locate Dolphin.exe",PickDolphin);
        if (l?.Path.Length>0) Item("Open folder",()=>Open(Path.GetDirectoryName(l.Path)!));
        Item("Refresh",async ()=>await Refresh(true,e));
        more.Click+=(_,_)=>{menu.PlacementTarget=more;menu.Placement=PlacementMode.Bottom;menu.IsOpen=true;};
        var actions=Row();
        void Act(string label,Action action,bool primary=false)
        {
            var b=Btn(label,action,primary?"Selected":"Line",primary?"Action":"Text");
            b.Padding=new Thickness(12,6,12,6);
            b.IsEnabled=!busy;
            actions.Children.Add(b.Pad(right:6));
        }
        if (l?.Path.Length>0) Act("Open",()=>Open(l.Path),e.Action==null);
        if (e.Missing || e.KeyStatus=="Rejected") Act("Add key",()=>EditKey(e),true);
        else if (e.Action is string action) Act(action,()=>Confirm(e),true);
        else if (l?.Path.Length is not >0) Act(e.Error!=""?"Review":e.Checking || r!=null?"Details":"Check",()=>{if(e.Error!="" || e.Checking || r!=null) Details(e); else _=Refresh(true,e);});
        var layout=Stack(title,versionLine,Split(actions,more));
        if (e.RequirementReady==false && Requirement.For(p) is Requirement dep)
        {
            var fix=Btn(dep.Optional?"Surfshark for online use":"Install "+(dep==Requirement.VC?"Visual C++":"WebView2"),
                ()=>InstallRequirement(e,dep),"Clear","Amber");
            fix.Padding=new Thickness(0,4,0,4);
            fix.HorizontalAlignment=HorizontalAlignment.Left;
            fix.IsEnabled=!busy && !e.Checking;
            layout.Children.Add(fix.Pad(top:6));
        }
        var card=Frame(layout,"Tile",16);
        card.ContextMenu=menu;
        if(e.Error!="") status.ToolTip=e.Error;
        return card;
    }
}
internal static class MenuCommands
{
    public static MenuItem OnClick(this MenuItem item,Action callback)
    {
        item.Click+=(_,_)=>callback();
        return item;
    }
}
