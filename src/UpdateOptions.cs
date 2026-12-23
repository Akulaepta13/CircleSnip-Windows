using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path=System.IO.Path;

sealed partial class Motion {
    bool automaticUpdates=true;
    bool applyingUpdate;
    Ellipse updateBadge;
    string skippedVersion;

    bool BusyForUpdate(){
        return Recording || Shots.Busy || Application.Current.Windows.Cast<Window>().Any(w=>w.IsVisible && w.FindName("stage")!=null);
    }
    void ShowUpdateBadge(){
        Version available=automaticUpdates && File.Exists(updateCache)?Updates.Pending(updateCache):null;
        bool show=available!=null && available.ToString()!=skippedVersion && DefaultCapture.Installed();
        if(!show && updateBadge==null)return;
        var button=Btn("settings");
        if(updateBadge==null){
            var icon=(Canvas)((Viewbox)button.Content).Child;
            updateBadge=new Ellipse{Width=9,Height=9,StrokeThickness=1.5,IsHitTestVisible=false};
            updateBadge.SetResourceReference(Shape.StrokeProperty,"Panel");
            updateBadge.SetResourceReference(Shape.FillProperty,"Selected");
            Canvas.SetLeft(updateBadge,16);Canvas.SetTop(updateBadge,-2);
            icon.Children.Add(updateBadge);
        }
        updateBadge.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        string title=show?"Обновить ScreenPick до "+available:"Настройки";
        button.ToolTip=title;
        AutomationProperties.SetName(button,title);
    }

    void UpdateOptions(StackPanel rows){
        bool installed=DefaultCapture.Installed();
        Version offer=installed?Updates.Pending(updateCache):null;
        var group=Group(rows,"Krusofiya ScreenPick  "+Updates.Current);
        var block=Caption("ScreenPick","Проверка версии");
        var headline=(TextBlock)block.Children[0];
        headline.FontSize=17;headline.FontWeight=FontWeights.SemiBold;
        var detail=(TextBlock)block.Children[1];
        var primary=new Button{MinWidth=122,VerticalAlignment=VerticalAlignment.Center};
        primary.SetResourceReference(Control.BackgroundProperty,"Accent");
        primary.SetResourceReference(Control.ForegroundProperty,"OnAccent");
        var row=new DockPanel{Margin=new Thickness(6,19,6,19)};
        primary.Margin=new Thickness(12,0,0,0);
        DockPanel.SetDock(primary,Dock.Right);
        row.Children.Add(primary);row.Children.Add(block);Row(group,row);
        var link=new Button{Content="Что нового",Background=Brushes.Transparent};
        var skip=new Button{Content="Пропустить эту версию",Background=Brushes.Transparent};
        var links=new WrapPanel{Margin=new Thickness(0,5,0,5),Children={link,skip}};
        Row(group,links);
        if(installed){
            var options=Group(rows,"Фоновая проверка");
            Switch(options,"Проверять обновления автоматически",automaticUpdates,value=>{
                automaticUpdates=value;
                ShowUpdateBadge();
            },"Раз в сутки ScreenPick проверит версию на GitHub. Если выйдет обновление, на значке настроек появится точка.");
            var info=Detail("Скачивание и перезапуск — только по вашему нажатию. Во время записи, сохранения и редактирования установка недоступна.");
            info.Margin=new Thickness(5,0,8,0);
            rows.Children.Add(info);
        }else{
            var note=Detail("Переносная версия не меняет установленную копию. Откройте релиз на GitHub и распакуйте новый ZIP в отдельную папку.");
            note.Margin=new Thickness(5,0,8,0);
            rows.Children.Add(note);
        }
        Action refresh=delegate{
            primary.Content=offer==null?"Проверить":installed?"Обновить и перезапустить":"Открыть релиз";
            skip.Visibility=installed && offer!=null && skippedVersion!=offer.ToString()?Visibility.Visible:Visibility.Collapsed;
            headline.Text=offer!=null?"Доступна версия "+offer:"Проверить обновления";
            detail.Text=offer==null?"Стабильные выпуски на GitHub.":installed?"Настройки и сочетания клавиш сохранятся.":"Доступен новый ZIP.";
            if(offer==null && File.Exists(updateCache) && installed){
                var time=File.GetLastWriteTime(updateCache);
                detail.Text="Последняя проверка  ·  "+time.ToString("dd.MM.yyyy, HH:mm");
                if(time>DateTime.Now.AddDays(-1))headline.Text="Установлена актуальная версия";
            }
            ShowUpdateBadge();
        };
        refresh();
        Action open=delegate{
            try{
                string page=Updates.Repository+"/releases/tag/v"+(offer??Updates.Current);
                Process.Start(new ProcessStartInfo(page){UseShellExecute=true});
            }catch(System.ComponentModel.Win32Exception){detail.Text="Не удалось открыть страницу GitHub.";}
        };
        link.Click+=delegate{open();};
        skip.Click+=delegate{
            if(offer==null)return;
            skippedVersion=offer.ToString();Persist();refresh();
            detail.Text="Об этой версии больше не напомним.";
        };
        primary.Click+=async delegate{
            if(applyingUpdate){detail.Text="Дождитесь завершения предыдущей проверки.";return;}
            var selected=offer;
            if(selected!=null && !installed){open();return;}
            const string busy="Завершите запись, сохранение или редактирование и повторите попытку.";
            if(selected!=null && BusyForUpdate()){detail.Text=busy;return;}
            applyingUpdate=true;
            primary.IsEnabled=links.IsEnabled=false;
            try{
                headline.Text="Проверяем GitHub…";
                detail.Text="Сверяем номер выпуска.";
                var file=await Task.Run(()=>Updates.LatestPackage());
                if(!primary.IsVisible)return;
                if(installed)Updates.Remember(updateCache,file.Version);
                offer=file.Version>Updates.Current?file.Version:null;
                refresh();
                if(offer==null)headline.Text="Установлена актуальная версия";
                if(selected==null || selected!=offer)return;
                headline.Text="Скачиваем "+selected+"…";
                detail.Text="Проверим размер файла, SHA-256 и версию.";
                string dir=Path.Combine(Path.GetDirectoryName(settingsFile),"Updates");
                var path=await Task.Run(()=>Updates.Download(file,dir));
                if(!primary.IsVisible)return;
                if(BusyForUpdate()){refresh();detail.Text=busy;return;}
                if(!DefaultCapture.Installed())throw new InvalidOperationException();
                headline.Text="Готовим перезапуск…";
                detail.Text="Дождитесь запуска установщика.";
                string token=Guid.NewGuid().ToString("N");
                using(var setup=Updates.Launch(path,file,token)){
                    if(setup==null)throw new InvalidOperationException();
                    for(int i=0;i<300 && !setup.HasExited;i++){
                        if(!primary.IsVisible)return;
                        if(Updates.Ready(token)){
                            if(BusyForUpdate()){refresh();detail.Text=busy;return;}
                            ClosePrefs();Quit();
                            return;
                        }
                        await Task.Delay(100);
                    }
                    throw new InvalidOperationException();
                }
            }catch(Exception error){
                if(!primary.IsVisible)return;
                refresh();
                headline.Text="Обновление не выполнено";
                detail.Text=error is InvalidDataException?"Не удалось проверить файл выпуска. Установка отменена.":
                    error is System.Net.WebException?"GitHub недоступен. Повторите проверку позже.":
                    "ScreenPick продолжает работать. Попробуйте снова или откройте релиз на GitHub.";
            }finally{
                applyingUpdate=false;
                primary.IsEnabled=links.IsEnabled=true;
            }
        };
    }
}
