using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Draw the original ReX letterforms directly. No system font or external artwork is required.
internal static class Brand
{
    static Color C(string hex)=>(Color)ColorConverter.ConvertFromString(hex);
    static LinearGradientBrush Ramp(string top,string bottom,double angle=90)=>new(C(top),C(bottom),angle);
    static void Mark(DrawingContext dc,bool small)
    {
        var tile=new Rect(3,3,250,250);
        dc.DrawRoundedRectangle(Ramp("#1B3454","#080E1C",70),null,tile,57,57);
        dc.PushClip(new RectangleGeometry(tile,57,57));
        var glow=new RadialGradientBrush(C("#8447D2FF"),C("#00132B53")) { Center=new(.8,.55),GradientOrigin=new(.8,.55),RadiusX=.72,RadiusY=.52 };
        dc.DrawRectangle(glow,null,tile);
        dc.Pop();
        if (!small) dc.DrawRoundedRectangle(null,new Pen(Ramp("#5E99C8","#14294A",65),3),tile,57,57);
        var light=Ramp("#FFFFFF","#C9ECFF");
        var bright=Ramp("#90FCFF","#15BDFB",67);
        dc.PushTransform(new MatrixTransform(1,0,-.145,1,18.56,0));
        void Letter(string path,Brush brush) => dc.DrawGeometry(brush,null,Geometry.Parse(path));
        Letter("M21 176 V80 H58 C80 80 93 91 93 111 Q93 132 73 140 L91 176 H65 L49 144 H44 V176 Z M44 100 V125 H56 Q70 125 70 112 Q70 100 56 100 Z",light);
        Letter("M155 147 H112 Q114 160 128 160 Q138 160 145 153 L155 166 Q144 178 126 178 C103 178 90 164 90 143 C90 122 104 106 124 106 Q158 106 155 147 Z M112 134 H135 Q134 122 124 122 Q114 122 112 134 Z",light);
        Letter("M151 80 H180 L234 176 H204 Z",Ramp("#49E8FF","#3981FF",80));
        Letter("M150 176 L211 74 H240 L179 176 Z",bright);
        dc.Pop();
    }
    static byte[] Render(int width,int height,int size,bool wizard=false)
    {
        var visual=new DrawingVisual();
        using (var dc=visual.RenderOpen())
        {
            if(wizard) dc.DrawRectangle(new SolidColorBrush(C("#10131B")),null,new Rect(0,0,width,height));
            dc.PushTransform(new TranslateTransform((width-size)/2d,(height-size)/2d));
            dc.PushTransform(new ScaleTransform(size/256d,size/256d));
            Mark(dc,size<=24);
            dc.Pop(); dc.Pop();
        }
        var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bmp.Render(visual);
        var png=new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using var stream=new MemoryStream();
        png.Save(stream);
        return stream.ToArray();
    }
    [STAThread]
    static void Main(string[] args)
    {
        var dir=Path.GetFullPath(args.Single());
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir,"rex.png"),Render(512,512,512));
        File.WriteAllBytes(Path.Combine(dir,"wizard-large.png"),Render(164,314,130,true));
        File.WriteAllBytes(Path.Combine(dir,"wizard-small.png"),Render(138,140,112,true));
        int[] sizes=[16,20,24,32,40,48,64,96,128,256];
        var frames=sizes.Select(n=>Render(n,n,n)).ToArray();
        using var ico=new BinaryWriter(File.Create(Path.Combine(dir,"rexapps.ico")));
        ico.Write((ushort)0);ico.Write((ushort)1);ico.Write((ushort)sizes.Length);
        int offset=6+sizes.Length*16;
        for(int i=0;i<sizes.Length;i++)
        {
            ico.Write((byte)sizes[i]);ico.Write((byte)sizes[i]);ico.Write((ushort)0);
            ico.Write((ushort)1);ico.Write((ushort)32);ico.Write(frames[i].Length);ico.Write(offset);
            offset+=frames[i].Length;
        }
        foreach(var frame in frames) ico.Write(frame);
    }
}
