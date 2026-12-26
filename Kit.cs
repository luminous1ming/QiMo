global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Media;
global using System.Windows.Input;
global using System.Windows.Threading;
global using System.Windows.Shapes;
global using Path=System.IO.Path;
global using static QiMo.Kit;
using System.Windows.Markup;
namespace QiMo;

static class Kit {
    public const string Ink="#162F30", Dim="#597171", Muted="#687D80", Rule="#DEE7E5", Teal="#0B6856", Pale="#E3F4ED", Paper="#F5F8F7", Gold="#91601F", Red="#AA413A";
    public static SolidColorBrush B(string hex) {
        var x=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);x.Freeze();return x;
    }
    public static Thickness M(double h=0,double v=0)=>new(h,v,h,v);
    public static T Gap<T>(this T n,double left=0,double top=0,double right=0,double bottom=0)where T:FrameworkElement{n.Margin=new Thickness(left,top,right,bottom);return n;}
    public static T Place<T>(this T n,HorizontalAlignment h,VerticalAlignment v=VerticalAlignment.Center)where T:FrameworkElement{n.HorizontalAlignment=h;n.VerticalAlignment=v;return n;}
    public static T Center<T>(this T n)where T:FrameworkElement{n.VerticalAlignment=VerticalAlignment.Center;return n;}
    public static T Help<T>(this T n,string tip)where T:FrameworkElement{n.ToolTip=tip;ToolTipService.SetShowDuration(n,14000);return n;}
    public static TextBlock Txt(string s,double size=14,string color=Ink,bool bold=false,bool wrap=false) {
        var t=new TextBlock{Text=s,Foreground=B(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,FontSize=size,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap};
        if(wrap)t.LineHeight=size*1.62;return t;
    }
    public static StackPanel V(params UIElement[] items){var s=new StackPanel();foreach(var i in items)if(i!=null)s.Children.Add(i);return s;}
    public static StackPanel H(params UIElement[] items){var s=V(items);s.Orientation=Orientation.Horizontal;return s.Center();}
    public static Border Box(UIElement child,string fill="White",int r=12,int x=0,int y=0,string border=null) =>
        new Border{Background=B(fill),CornerRadius=new CornerRadius(r),Padding=M(x,y),Child=child,BorderThickness=new Thickness(border==null?0:1),BorderBrush=B(border??"Transparent")};
    static GridLength Length(string x)=>x=="a"?GridLength.Auto:x.EndsWith('*')?new GridLength(x=="*"?1:double.Parse(x[..^1],System.Globalization.CultureInfo.InvariantCulture),GridUnitType.Star):new GridLength(double.Parse(x));
    public static Grid Row(string widths,params UIElement[] items) {
        var g=new Grid();foreach(var w in widths.Split(' '))g.ColumnDefinitions.Add(new(){Width=Length(w)});
        for(int i=0;i<items.Length;i++){if(items[i]==null)continue;Grid.SetColumn(items[i],i);g.Children.Add(items[i]);}return g;
    }
    public static Grid Col(string heights,params UIElement[] items) {
        var g=new Grid();foreach(var w in heights.Split(' '))g.RowDefinitions.Add(new(){Height=Length(w)});
        for(int i=0;i<items.Length;i++){if(items[i]==null)continue;Grid.SetRow(items[i],i);g.Children.Add(items[i]);}return g;
    }
    public static Border Tag(string s,string fg=Teal,string bg=Pale)=>Box(Txt(s,12,fg,true),bg,6,9,4).Place(HorizontalAlignment.Left);
    public static Border Line()=>new Border{Height=1,Background=B(Rule)};
    public static Ellipse Dot(string color=Teal)=>new Ellipse{Height=7,Width=7,Fill=B(color)}.Center();
    public static ScrollViewer Scroll(UIElement content)=>new(){Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false,PanningMode=PanningMode.VerticalOnly};
    public static readonly ControlTemplate Template=(ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Grid><Border Background="{TemplateBinding Background}" CornerRadius="8" BorderThickness="{TemplateBinding BorderThickness}" BorderBrush="{TemplateBinding BorderBrush}">
            <ContentPresenter Margin="{TemplateBinding Padding}" VerticalAlignment="Center" HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}"/>
          </Border><Border x:Name="veil" CornerRadius="8" Background="Transparent"/></Grid>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="veil" Property="Background" Value="#14006958"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="veil" Property="BorderThickness" Value="2"/><Setter TargetName="veil" Property="BorderBrush" Value="#749F99"/></Trigger>
            <Trigger Property="IsPressed" Value="True"><Setter TargetName="veil" Property="Background" Value="#28003832"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.48"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);
    public static Button Btn(string label,Action action,string style="line",string icon=null,double size=13,int x=14,int y=8) {
        string fg=style switch {"main" or "active"=>"White","soft" or "link"=>Teal,"warn"=>Red,"flat"=>Dim,_=>Ink};
        string bg=style switch {"main"=>Teal,"active"=>"#144F46","soft"=>Pale,"warn"=>"#FBEEEC","link" or "flat"=>"Transparent",_=>"White"};
        var b=new Button{Template=Template,BorderBrush=B("#D8E2DF"),Background=B(bg),BorderThickness=new Thickness(style=="line"?1:0),Padding=M(x,y),Cursor=Cursors.Hand,VerticalAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Center};
        var t=Txt(label,size,fg,style!="flat");
        b.Content=icon==null?t:H(Ico(icon,fg,size+3).Gap(0,0,label==""?0:8),t);
        b.Click+=(sender,e)=>action();return b;
    }
    public static FrameworkElement Ico(string key,string color=Ink,double size=18) {
        string geo=key switch{
            "mic"=>"M9,5 A3,3 0 0 1 15,5 V11 A3,3 0 0 1 9,11 Z M5,10 V11 A7,7 0 0 0 19,11 V10 M12,18 V22 M8,22 H16",
            "history"=>"M3,4 V10 H9 M3,10 A9,9 0 1 1 4,17 M12,7 V12 L16,14",
            "photo"=>"M3,4 H21 V20 H3 Z M3,17 L9,11 L13,15 L16,12 L21,17 M14,8 A1.5,1.5 0 1 0 17,8 A1.5,1.5 0 1 0 14,8",
            "video"=>"M3,5 H15 V19 H3 Z M15,10 L21,6 V18 L15,14",
            "discover"=>"M3,3 H10 V10 H3 Z M14,3 H21 V10 H14 Z M3,14 H10 V21 H3 Z M14,14 H21 V21 H14 Z",
            "store"=>"M3,10 L5,3 H19 L21,10 Q19,14 15,10 Q12,14 9,10 Q6,14 3,10 M4,12 V21 H20 V12 M9,21 V16 H15 V21 M9,10 L10,3 M15,10 L14,3",
            "search"=>"M17,10 A7,7 0 1 0 3,10 A7,7 0 1 0 17,10 M15,15 L21,21",
            "cube"=>"M12,2 L21,7 V17 L12,22 L3,17 V7 Z M3,7 L12,12 L21,7 M12,12 V22 M7.5,4.5 L16.5,9.5",
            "chat"=>"M4,16 A9,9 0 1 1 8,20 L3,21 Z M8,10 H16 M8,14 H13",
            "settings"=>"M3,7 H7 M11,7 H21 M3,17 H13 M17,17 H21 M7,7 A2,2 0 1 0 11,7 A2,2 0 1 0 7,7 M13,17 A2,2 0 1 0 17,17 A2,2 0 1 0 13,17",
            "download"=>"M12,3 V15 M7,10 L12,15 L17,10 M3,15 V20 H21 V15",
            "folder"=>"M2,5 H9 L11,8 H22 V20 H2 Z",
            "add"=>"M12,4 V20 M4,12 H20",
            "refresh"=>"M20,9 A8.5,8.5 0 1 0 20,15 M20,4 V9 H15",
            "cpu"=>"M5,5 H19 V19 H5 Z M9,9 H15 V15 H9 Z M9,2 V5 M15,2 V5 M9,19 V22 M15,19 V22 M2,9 H5 M2,15 H5 M19,9 H22 M19,15 H22",
            "gpu"=>"M2,4 H22 V17 H2 Z M8,21 H16 M12,17 V21 M6,13 L10,9 L13,12 L18,7",
            "ram"=>"M2,6 H22 V16 H2 Z M6,10 V12 M10,10 V12 M14,10 V12 M18,10 V12 M5,16 V19 M9,16 V19 M15,16 V19 M19,16 V19",
            "disk"=>"M2,13 L5,5 H19 L22,13 V20 H2 Z M2,13 H22 M6,16.5 H7 M11,16.5 H12",
            "shield"=>"M12,2 L21,5 V11 Q20,18 12,22 Q4,18 3,11 V5 Z M8,11 L11,14 L16,9",
            "star"=>"M12,2 Q13.5,10.5 22,12 Q13.5,13.5 12,22 Q10.5,13.5 2,12 Q10.5,10.5 12,2 Z",
            "play"=>"M6,3 L21,12 L6,21 Z","stop"=>"M5,5 H19 V19 H5 Z",
            "send"=>"M12,20 V4 M5,11 L12,4 L19,11",
            "copy"=>"M9,9 H21 V21 H9 Z M15,6 V3 H3 V15 H6",
            "check"=>"M4,12 L9,17 L20,6",_=>"M5,12 H19 M13,6 L19,12 L13,18"
        };
        var p=new System.Windows.Shapes.Path{Stroke=B(color),StrokeThickness=1.8,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Data=Geometry.Parse(geo)};
        var c=new Canvas{Width=24,Height=24};c.Children.Add(p);
        return new Viewbox{Child=c,Width=size,Height=size}.Center();
    }
    public static FrameworkElement Logo(){
        var c=new Canvas{Width=256,Height=256};
        void PathShape(string data,string fill)=>c.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse(data),Fill=B(fill)});
        PathShape("M28,184 L98,63 127,113 86,184Z","#A6F0C9");PathShape("M98,184 L165,68 232,184 190,184 165,140 140,184Z","White");
        PathShape("M112,52 A13,13 0 1 0 138,52 A13,13 0 1 0 112,52","White");
        return Box(new Viewbox{Child=c,Width=39,Height=39},"#10574D",11);
    }
}

sealed class Landscape:FrameworkElement {
    protected override void OnRender(DrawingContext d){
        double w=ActualWidth,h=ActualHeight;
        if(w<=0||h<=0)return;
        d.PushClip(new RectangleGeometry(new Rect(0,0,w,h),15,15));
        d.DrawRectangle(B("#E3F5EC"),null,new Rect(0,0,w,h));
        double width=Math.Min(w*.5,510);
        d.PushTransform(new TranslateTransform(w-width,0));
        d.PushTransform(new ScaleTransform(width/440,h/190));
        d.DrawRectangle(new LinearGradientBrush(B("#E3F5EC").Color,B("#CCEAE1").Color,0),null,new Rect(0,0,440,190));
        d.DrawEllipse(B("#FFEDB6"),null,new Point(301,58),28*440/width*h/190,28);
        for(int i=0;i<4;i++) {
            double dx=i*32;
            for(int j=0;j<17;j++) {
                double start=126+i*18+j*3;
                var g=new StreamGeometry();
                using(var p=g.Open()){
                    p.BeginFigure(new Point(-55,start+28),true,true);
                    p.BezierTo(new Point(45,start+55-j*1.9),new Point(80+dx,23+i*26+j*6),new Point(183+dx,76+i*30+j*4),true,true);
                    p.BezierTo(new Point(278+dx,122+i*10+j*5),new Point(315,8+i*28+j*4),new Point(480,42+i*36+j*3),true,true);
                    p.LineTo(new Point(480,240),false,false);p.LineTo(new Point(-55,240),false,false);
                }
                d.DrawGeometry(j==0?B(new[]{"#B9DECE","#95CFBA","#64B49C","#308E79"}[i]):null,new Pen(B(i==3?"#507DD8B2":"#64F2FFF4"),.85),g);
            }
        }
        d.Pop();d.Pop();
        d.DrawRectangle(new LinearGradientBrush(B("#E3F5EC").Color,B("#00E3F5EC").Color,0),null,new Rect(w-width-60,0,width*.58+60,h));
        d.Pop();
    }
}
