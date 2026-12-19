using Markdig;
using M=Markdig.Syntax;
using I=Markdig.Syntax.Inlines;
using T=Markdig.Extensions.Tables;
using D=System.Windows.Documents;
using TaskItem=Markdig.Extensions.TaskLists.TaskList;
namespace QiMo;

// Map the Markdown syntax tree to native WPF elements. Never execute HTML or load URLs.
sealed class ReplyView:ContentControl {
    static readonly MarkdownPipeline grammar=new MarkdownPipelineBuilder().DisableHtml().UsePipeTables()
        .UseTaskLists().UseEmphasisExtras().UseAutoLinks().Build();
    public string Text{get;private set;}="";
    public bool Raw{get;private set;}
    public Button Switch{get;private set;}
    static readonly FontFamily Mono=new("Cascadia Mono, Consolas, Microsoft YaHei UI");
    public ReplyView(bool raw){
        Raw=raw;HorizontalContentAlignment=HorizontalAlignment.Stretch;
        Switch=Btn("",()=>{Raw=!Raw;Set(Text);},"flat",null,12,8,3);
    }
    public static TextBox Plain(string text)=>new(){Text=text,FontSize=15,IsReadOnly=true,Background=Brushes.Transparent,
        BorderThickness=new Thickness(0),Foreground=B(Ink),TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,
        VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    public void Set(string text){
        Text=text;Switch.Content=Txt(Raw?"渲染 MD":"看原文",12,Teal,true);
        if(!Raw && text.Length<128000){
            try{
                var doc=new D.FlowDocument{FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI"),FontSize=15,
                    PagePadding=new Thickness(0),Foreground=B(Ink),LineHeight=25,TextAlignment=TextAlignment.Left};
                AddBlocks(doc.Blocks,Markdown.Parse(text,grammar),0);
                var display=new RichTextBox(doc){IsReadOnly=true,IsDocumentEnabled=true,IsUndoEnabled=false,
                    VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                    Padding=new Thickness(0),BorderThickness=new Thickness(0),Background=Brushes.Transparent,
                    FocusVisualStyle=null,IsReadOnlyCaretVisible=false};
                display.PreviewMouseWheel+=(o,e)=>{
                    for(DependencyObject parent=display;parent!=null;parent=VisualTreeHelper.GetParent(parent))
                        if(parent is ScrollViewer viewer){viewer.ScrollToVerticalOffset(viewer.VerticalOffset-e.Delta*.75);e.Handled=true;break;}
                };
                Content=display;
                return;
            }catch(Exception){ /* A malformed or unfinished block still has a source view. */ }
        }
        var box=Plain(text);TextBlock.SetLineHeight(box,25);Content=box;
    }
    static void Inlines(D.InlineCollection dest,I.ContainerInline root,int depth=0){
        if(root==null||depth>48)return;
        foreach(var part in root){
            switch(part){
                case I.LiteralInline literal:dest.Add(new D.Run(literal.Content.ToString()));break;
                case I.LineBreakInline:dest.Add(new D.LineBreak());break;
                case I.CodeInline inline:dest.Add(new D.Run(" "+inline.Content+" "){FontFamily=Mono,FontSize=14,Background=B(Pale),Foreground=B("#155C4F")});break;
                case I.HtmlEntityInline entity:dest.Add(new D.Run(entity.Transcoded.ToString()));break;
                case TaskItem task:dest.Add(new D.Run(task.Checked?"☑ ":"☐ "){Foreground=B(Teal)});break;
                case I.EmphasisInline em:{
                    var span=new D.Span();
                    if(em.DelimiterChar=='~')span.TextDecorations=TextDecorations.Strikethrough;
                    else if(em.DelimiterChar=='=')span.Background=B("#FFF0BA");
                    else if(em.DelimiterChar=='+')span.TextDecorations=TextDecorations.Underline;
                    else if(em.DelimiterCount>=2)span.FontWeight=FontWeights.Bold;
                    else span.FontStyle=FontStyles.Italic;
                    Inlines(span.Inlines,em,depth+1);dest.Add(span);break;
                }
                case I.LinkInline link:{
                    var span=SafeLink(link.Url);
                    if(link.IsImage)span.Inlines.Add(new D.Run("图片 · "));
                    Inlines(span.Inlines,link,depth+1);dest.Add(span);break;
                }
                case I.AutolinkInline auto:{
                    var span=SafeLink(auto.Url);span.Inlines.Add(new D.Run(auto.Url));dest.Add(span);break;
                }
                case I.ContainerInline group:Inlines(dest,group,depth+1);break;
                default:dest.Add(new D.Run(part.ToString()));break;
            }
        }
    }
    static D.Span SafeLink(string url){
        var span=new D.Span{Foreground=B(Teal),TextDecorations=TextDecorations.Underline};
        if(Uri.TryCreate(url,UriKind.Absolute,out var target) && target.Scheme is "http" or "https"){
            span.ToolTip="点击复制网址，不会联网加载\n"+url;
            span.Cursor=Cursors.Hand;
            span.MouseLeftButtonUp+=(o,e)=>{Clipboard.SetText(url);e.Handled=true;};
        }
        return span;
    }
    static void AddBlocks(D.BlockCollection dest,M.ContainerBlock blocks,int depth){
        if(depth>32)throw new FormatException();
        foreach(var block in blocks){
            if(block is M.CodeBlock code){
                string value=code.Lines.ToString().TrimEnd('\r','\n');
                var lang=(code as M.FencedCodeBlock)?.Info??"";
                var copy=Btn("复制代码",()=>{if(value.Length!=0)Clipboard.SetText(value);},"soft","copy",12,9,4);
                var raw=Plain(value);raw.FontFamily=Mono;raw.Foreground=B("#EFFAF6");raw.FontSize=14;
                raw.TextWrapping=TextWrapping.NoWrap;raw.HorizontalScrollBarVisibility=ScrollBarVisibility.Auto;
                TextBlock.SetLineHeight(raw,22);
                var content=Box(V(Row("* a",Txt(lang==""?"代码":lang,12,"#A2D9C7",true),copy),raw.Gap(0,9)),"#163331",9,14,11);
                dest.Add(new D.BlockUIContainer(content){Margin=new Thickness(0,5,0,11)});
            }else if(block is T.Table table){
                var t=new D.Table{CellSpacing=0,Margin=new Thickness(0,6,0,11),FontSize=14};
                int count=table.OfType<T.TableRow>().Select(x=>x.Count).DefaultIfEmpty(0).Max();
                if(count<1||count>24)throw new FormatException();
                for(int k=0;k<count;k++)t.Columns.Add(new D.TableColumn{Width=new GridLength(1,GridUnitType.Star)});
                var group=new D.TableRowGroup();t.RowGroups.Add(group);
                foreach(var row in table.OfType<T.TableRow>()){
                    var r=new D.TableRow();group.Rows.Add(r);
                    int k=0;
                    foreach(var cell in row.OfType<T.TableCell>()){
                        var c=new D.TableCell{Padding=Mrg(8,5),BorderBrush=B("#D9E8E3"),BorderThickness=new Thickness(.5),
                            Background=B(row.IsHeader?"#E6F4EE":group.Rows.Count%2==0?"#FBFDFC":"White")};
                        if(row.IsHeader)c.FontWeight=FontWeights.SemiBold;
                        AddBlocks(c.Blocks,cell,depth+1);
                        foreach(var cb in c.Blocks){
                            cb.Margin=new Thickness(0);
                            if(k<table.ColumnDefinitions.Count)cb.TextAlignment=table.ColumnDefinitions[k].Alignment?.ToString() switch{"Right"=>TextAlignment.Right,"Center"=>TextAlignment.Center,_=>TextAlignment.Left};
                        }
                        r.Cells.Add(c);k++;
                    }
                }
                dest.Add(t);
            }else if(block is M.QuoteBlock quote){
                var q=new D.Section{BorderBrush=B("#58AA8B"),BorderThickness=new Thickness(3,0,0,0),Padding=Mrg(12,5),
                    Background=B("#F0F8F5"),Foreground=B("#3C5F59"),Margin=new Thickness(0,4,0,9)};
                AddBlocks(q.Blocks,quote,depth+1);dest.Add(q);
            }else if(block is M.ListBlock list){
                var l=new D.List{MarkerStyle=list.IsOrdered?TextMarkerStyle.Decimal:TextMarkerStyle.Disc,MarkerOffset=6,
                    Margin=new Thickness(0,0,0,6),Padding=new Thickness(25,0,0,0)};
                if(list.IsOrdered && int.TryParse(list.OrderedStart?.ToString(),out var start) && start>0)l.StartIndex=start;
                foreach(var li in list.OfType<M.ListItemBlock>()){
                    var item=new D.ListItem{Margin=new Thickness(0)};
                    AddBlocks(item.Blocks,li,depth+1);l.ListItems.Add(item);
                }
                dest.Add(l);
            }else if(block is M.ThematicBreakBlock){
                dest.Add(new D.BlockUIContainer(Line()){Margin=Mrg(0,9)});
            }else if(block is M.LeafBlock leaf && leaf.Inline!=null){
                var p=new D.Paragraph{Margin=new Thickness(0,0,0,depth==0?7:2)};
                if(leaf is M.HeadingBlock h){
                    p.FontSize=h.Level switch{1=>23,2=>20,3=>18,_=>16};
                    p.LineHeight=p.FontSize*1.55;p.FontWeight=FontWeights.Bold;
                    p.Margin=new Thickness(0,dest.Count>0?7:0,0,6);
                }
                Inlines(p.Inlines,leaf.Inline);dest.Add(p);
            }else if(block is M.ContainerBlock more)AddBlocks(dest,more,depth+1);
        }
    }
    static Thickness Mrg(int x,int y)=>new(x,y,x,y);
}
