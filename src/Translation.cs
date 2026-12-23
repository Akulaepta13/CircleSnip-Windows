using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

sealed partial class Motion {
    List<Rect> translatedBounds;
    string[] translatedLines;
    string translatedSource,translatedLanguage;
    double translationX,translationY;
    bool showOriginal;
    void ForgetTranslation(){
        ink.IsHitTestVisible=false;ink.RenderTransform=Transform.Identity;
        translatedBounds=null;translatedLines=null;translatedSource=null;showOriginal=false;
    }
    string translationAddress;
    void CancelTranslation(){
        if(translationAddress==null)return;
        translationAddress=null;++serial;
        if(web!=null && web.CoreWebView2!=null && !showing){
            web.Visibility=Visibility.Hidden;
            web.Stop();ClearPage(serial);
        }
    }
    static bool NeedsTranslation(string text,string language){
        if(text.Contains("://") || text.Contains("@") || text.Contains("\\") || text.Contains("www."))return false;
        int latin=0,cyrillic=0,other=0;
        foreach(char c in text){
            if(c>='а'&&c<='я'||c>='А'&&c<='Я'||c=='ё'||c=='Ё')cyrillic++;
            else if(c>='a'&&c<='z'||c>='A'&&c<='Z')latin++;
            else if(char.IsLetter(c))other++;
        }
        if(language=="ru" && cyrillic>0)return false;
        if(language=="en" && cyrillic==0 && other<2)return false;
        return latin+cyrillic+other>=2;
    }
    static string TranslationUrl(string phrase,string language){
        return "https://translate.google.com/?sl=auto&tl="+language+"&text="+Uri.EscapeDataString(phrase)+"&op=translate";
    }
    async void TranslatePage(string language){
        if(privateMode){Notice("Перевод отключён в локальном режиме");return;}
        if(showing || frozen==null || words.Count==0)return;
        CancelTranslation();ForgetTranslation();ink.Children.Clear();
        var lines=words.GroupBy(w=>w.Line).Select(row=>row.ToList()).Where(row=>NeedsTranslation(OcrSelection.Join(row),language)).ToList();
        if(lines.Count==0){
            Strip(new Point(host.Width*.5,154),Label("Нет строк для перевода"),
                ActionButton(language=="ru"?"На английский":"На русский",delegate{TranslatePage(language=="ru"?"en":"ru");}));
            return;
        }
        string phrase=string.Join("\n",lines.Select(line=>OcrSelection.Join(line)));
        if(phrase.Length>4500){Notice("Слишком много текста. Выдели часть экрана.");return;}
        var positions=lines.Select(line=>line.Aggregate(Rect.Empty,(r,w)=>Rect.Union(r,w.Bounds))).ToList();
        int id=++serial;
        priming=homeReady=false;primeNav=0;
        translationAddress=TranslationUrl(phrase,language);
        Strip(new Point(host.Width*.5,154),Label("Перевожу…"),ActionButton("Отменить",ClearSelection));
        string script=@"(()=>{if(location.origin!=='https://translate.google.com')return '';
            const q=new URL(location.href).searchParams;
            if(q.get('text')!==decodeURIComponent('"+Uri.EscapeDataString(phrase).Replace("'","%27")+@"')||q.get('tl')!=='"+language+@"')return '';
            const output=document.querySelector('span[lang="+language+@"][jsname=jqKxS]');
            return output?encodeURIComponent(output.innerText):''})()";
        try{
            var core=await Engine();
            if(closed || id!=serial || privateMode)return;
            var view=web;
            StageWeb();
            core.IsMuted=true;
            core.Navigate(translationAddress);
            for(int i=0;i<60;i++){
                await Task.Delay(155);
                if(id!=serial || privateMode || view!=web || closed)return;
                if(!core.Source.StartsWith("https://translate.google.com/",StringComparison.Ordinal))continue;
                string current=core.Source;
                string result=await core.ExecuteScriptAsync(script);
                if(id!=serial || closed || privateMode || view!=web || core.Source!=current)return;
                if(result.Length<=2 || result.Length>100000 || result[0]!='"')continue;
                string value=Uri.UnescapeDataString(result.Substring(1,result.Length-2));
                var translated=value.Replace("\r","").Trim().Split('\n');
                if(translated.Length!=positions.Count || translated.Any(string.IsNullOrWhiteSpace))continue;
                translatedBounds=positions;translatedLines=translated;translatedSource=phrase;
                PaintTranslation(language);return;
            }
        }catch(Exception){if(id==serial && boot!=null && boot.IsFaulted)Reset();}
        finally{
            if(id==serial && !closed){
                CancelTranslation();
                if(translatedLines==null)Strip(new Point(host.Width*.5,154),Label("Google не вернул перевод строк"),
                    ActionButton("Повторить",delegate{TranslatePage(language);}));
            }
        }
    }
    void PaintTranslation(string language){
        translationX=panX;translationY=panY;ink.RenderTransform=Transform.Identity;
        translatedLanguage=language;
        ink.IsHitTestVisible=!showOriginal;
        ink.Children.Clear();
        if(!showOriginal)for(int i=0;i<translatedLines.Length;i++){
            Rect r=View(translatedBounds[i]);
            if(r.Right<0 || r.Left>=host.Width || r.Bottom<0 || r.Top>=host.Height)continue;
            double pad=Math.Max(2,r.Height*.32);
            double h=Math.Max(12,r.Height+pad+1.5);
            double max=Math.Min(host.Width-Math.Max(0,r.Left),r.Width*1.45+12);
            foreach(var other in translatedBounds){
                var near=View(other);
                if(near.Top>=r.Bottom && near.Left<r.Right && near.Right>r.Left)h=Math.Max(1,Math.Min(h,near.Top-r.Top+pad-Math.Max(2,near.Height*.32)));
                if(near.Left>=r.Right && near.Top<r.Bottom && near.Bottom>r.Top)max=Math.Min(max,near.Left-r.Left-1);
            }
            max=Math.Max(18,max);
            var line=new TextBlock{Text=translatedLines[i],FontSize=Math.Min(52,h*.59),Foreground=Brushes.White,
                VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
            line.Measure(new Size(double.PositiveInfinity,h));
            double width=Math.Min(max,Math.Max(r.Width+10,line.DesiredSize.Width+12));
            if(line.DesiredSize.Width>width-10)line.FontSize=Math.Max(11,line.FontSize*Math.Max(.72,(width-10)/line.DesiredSize.Width));
            var box=new Border{ToolTip=translatedLines[i],ClipToBounds=true,Background=new SolidColorBrush(Color.FromRgb(20,30,48)),Child=line,Padding=new Thickness(5,0,5,0),
                Width=width,Height=h,CornerRadius=new CornerRadius(4)};
            ink.Children.Add(box);Canvas.SetTop(box,r.Top-pad);Canvas.SetLeft(box,Clamp(r.Left-5,host.Width-width));
        }
        Strip(new Point(host.Width*.5,host.Height-20),
            ActionButton(showOriginal?"Перевод":"Оригинал",delegate{showOriginal=!showOriginal;PaintTranslation(language);}),
            ActionButton(language=="ru"?"На английский":"На русский",delegate{TranslatePage(language=="ru"?"en":"ru");}),
            ActionButton("Копировать",delegate{picked=showOriginal?translatedSource:string.Join(Environment.NewLine,translatedLines);CopyText();}),
            ActionButton("Закрыть",ClearSelection));
    }
}
