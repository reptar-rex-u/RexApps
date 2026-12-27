global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Input;
global using System.Windows.Media;
global using System.Windows.Automation;
global using static RexApps.Views;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace RexApps;

internal static class Views
{
    public static Brush Ink(string key) => key=="Clear" ? Brushes.Transparent :
        key.StartsWith('#') ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(key)) :
        (Brush)Application.Current.FindResource(key);
    public static TextBlock Label(string text,double size=14,string color="Text",bool bold=false) =>
        new() { Text=text, FontSize=size, Foreground=Ink(color), FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            TextWrapping=TextWrapping.Wrap, VerticalAlignment=VerticalAlignment.Center };
    public static TextBlock Glyph(string code,double size=16,string color="Muted")
    {
        var t=Label(code,size,color);
        t.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        return t;
    }
    public static StackPanel Stack(params UIElement[] elements)
    {
        var stack=new StackPanel();
        foreach (var child in elements) stack.Children.Add(child);
        return stack;
    }
    public static StackPanel Row(params UIElement[] elements)
    {
        var row=Stack(elements);
        row.Orientation=Orientation.Horizontal;
        return row;
    }
    public static T Pad<T>(this T item,double left=0,double top=0,double right=0,double bottom=0) where T:FrameworkElement
    {
        item.Margin=new Thickness(left,top,right,bottom);
        return item;
    }
    public static DockPanel Split(UIElement main,UIElement end,Dock side=Dock.Right)
    {
        var panel=new DockPanel();
        DockPanel.SetDock(end,side);
        panel.Children.Add(end);
        panel.Children.Add(main);
        return panel;
    }
    public static Border Frame(UIElement child,string bg="Tile",double pad=16,double radius=12,string stroke="Line") =>
        new(){Child=child,Padding=new Thickness(pad),Background=Ink(bg),CornerRadius=new CornerRadius(radius),
            BorderBrush=Ink(stroke),BorderThickness=new Thickness(stroke=="Clear"?0:1)};
    public static Button Btn(string name,Action click,string bg="Line",string fg="Text",string icon="")
    {
        var b=new Button { Content=name, Background=Ink(bg), Foreground=Ink(fg),VerticalAlignment=VerticalAlignment.Center };
        if (icon!="")
        {
            var g=Glyph(icon,15,fg);
            g.ClearValue(TextBlock.ForegroundProperty);
            b.Content=Row(g.Pad(right:8),new TextBlock{Text=name});
        }
        AutomationProperties.SetName(b,name);
        b.Click+=(_,_)=>click();
        return b;
    }
    public static Button IconBtn(string title,string icon,Action click,string bg="Clear")
    {
        var b=Btn(title,click,bg);
        b.Content=Glyph(icon,15,"Text");
        b.Padding=new Thickness(10);
        b.ToolTip=title;
        return b;
    }
    public static Border Art(string id,double side,Product? p=null)
    {
        UIElement content;
        bool logo=p==null || p.Badge=="";
        if (logo)
        {
            var img=new BitmapImage();
            img.BeginInit();
            img.UriSource=new Uri("pack://application:,,,/RexApps;component/Art/"+id+".png");
            img.DecodePixelWidth=(int)side*2;
            img.EndInit();
            content=new Image { Source=img,Stretch=Stretch.Uniform };
        }
        else
        {
            var glyph=Glyph(p!.Badge,side*.55,p.Color);
            glyph.HorizontalAlignment=HorizontalAlignment.Center;
            content=glyph;
        }
        var result=Frame(content,logo?"Clear":"Line",0,side/4,"Clear");
        result.Width=result.Height=side;
        result.Clip=new RectangleGeometry(new Rect(0,0,side,side),side/4,side/4);
        result.VerticalAlignment=VerticalAlignment.Center;
        return result;
    }
    public static void Edited(Control field,string title)
    {
        AutomationProperties.SetName(field,title);
        var context=new ContextMenu();
        if (field is TextBox)
        {
            context.Items.Add(new MenuItem { Header="Cut", Command=ApplicationCommands.Cut,CommandTarget=field });
            context.Items.Add(new MenuItem { Header="Copy", Command=ApplicationCommands.Copy,CommandTarget=field });
        }
        context.Items.Add(new MenuItem { Header="Paste",Command=ApplicationCommands.Paste,CommandTarget=field });
        context.Items.Add(new MenuItem { Header="Select all",Command=ApplicationCommands.SelectAll,CommandTarget=field });
        field.ContextMenu=context;
    }
    public static void Chrome(Window window,bool resize)
    {
        window.Icon=new BitmapImage(new Uri("pack://application:,,,/RexApps;component/Art/rex.png"));
        window.Style=(Style)Application.Current.FindResource("Surface");
        window.WindowStyle=WindowStyle.None;
        WindowChrome.SetWindowChrome(window,new WindowChrome { CaptionHeight=42,CornerRadius=new CornerRadius(10),
            ResizeBorderThickness=new Thickness(resize ? 6 : 0), GlassFrameThickness=new Thickness(0), UseAeroCaptionButtons=false });
    }

    public static FrameworkElement Bar(Window window,bool full)
    {
        var buttons=Row();
        void Add(string label,string icon,Action click)
        {
            var b=IconBtn(label,icon,click);
            b.Width=46;
            b.Height=36;
            WindowChrome.SetIsHitTestVisibleInChrome(b,true);
            buttons.Children.Add(b);
        }
        if (full)
        {
            Add("Minimize","\uE921",()=>window.WindowState=WindowState.Minimized);
            Add("Maximize or restore","\uE922",()=>window.WindowState=window.WindowState==WindowState.Normal?WindowState.Maximized:WindowState.Normal);
        }
        Add("Close","\uE8BB",window.Close);
        var title=Row(Art("rex",29).Pad(right:9),Label("RexApps",15,"Text",true),
            Frame(Label("PREVIEW",10,"Action",true),"Selected",4,5,"Clear").Pad(10));
        var bar=Split(title.Pad(16,6,0,6),buttons.Pad(right:5));
        bar.Height=43;
        return Frame(bar,"Rail",0,0,"Clear");
    }
}

internal sealed class Prompt : Window
{
    readonly StackPanel body=Stack();
    readonly StackPanel actions=Row();
    readonly TextBlock error=Label("",13,"Danger");
    public Prompt(Window owner,string title,string description,string icon="\uE946")
    {
        Owner=owner;
        Title=title;
        Chrome(this,false);
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        ResizeMode=ResizeMode.NoResize;
        SizeToContent=SizeToContent.Height;
        Width=Math.Min(472,SystemParameters.WorkArea.Width-12);
        MaxHeight=SystemParameters.WorkArea.Height;
        var head=Split(Label(title,22,"Text",true),Glyph(icon,23,"Action").Pad(right:13),Dock.Left);
        actions.HorizontalAlignment=HorizontalAlignment.Right;
        var content=Stack(head,Label(description,14,"Muted").Pad(top:10,bottom:14),body,error,actions.Pad(top:10)).Pad(25,23,25,22);
        Content=Frame(Stack(Bar(this,false),new ScrollViewer { Content=content, MaxHeight=Math.Max(220,MaxHeight-50),
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto }),"Base",0,0);
        PreviewKeyDown+=(_,e)=>{ if (e.Key==Key.Escape) Close(); };
    }
    public void Add(FrameworkElement item)=>body.Children.Add(item.Pad(bottom:8));
    public void Action(string title,Action click,bool primary=false,bool destructive=false)
    {
        var b=Btn(title,()=>{try {click();} catch (Exception ex){error.Text=Feeds.Explain(ex);}},
            primary?destructive?"Danger":"Action":"Line",primary?"Base":"Text");
        b.IsDefault=primary && !destructive;
        actions.Children.Add(b.Pad(left:8));
    }
    public void Accept()=>DialogResult=true;
    public static bool Ask(Window owner,string title,string text,string action,bool danger=false)
    {
        var popup=new Prompt(owner,title,text,danger?"\uE7BA":"\uE896");
        popup.Action("Cancel",popup.Close);
        popup.Action(action,popup.Accept,true,danger);
        return popup.ShowDialog()==true;
    }
    public static void Notice(Window owner,string title,string text)
    {
        var popup=new Prompt(owner,title,text);
        popup.Action("OK",popup.Accept,true);
        popup.ShowDialog();
    }
}
