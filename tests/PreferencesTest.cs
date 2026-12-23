#if !PREFERENCES_TEST
#error PreferencesTest must use the isolated settings path. Build with /define:PREFERENCES_TEST.
#endif
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

static class PreferencesTest {
    [STAThread]
    static int Main(){
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        app.Startup+=async delegate{
            try{
                await new Motion(false).CheckPreferences();
                Console.WriteLine("Preferences OK");app.Shutdown(0);
            }catch(Exception ex){Console.Error.WriteLine(ex);app.Shutdown(1);}
        };
        return app.Run();
    }
}

sealed partial class Motion {
    static IEnumerable<T> Descendants<T>(DependencyObject root) where T:DependencyObject {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){
            var child=VisualTreeHelper.GetChild(root,i);
            if(child is T)yield return (T)child;
            foreach(var nested in Descendants<T>(child))yield return nested;
        }
    }
    static void RequirePref(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}

    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string caption);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window,int request);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,int msg,IntPtr w,IntPtr l);

    async Task<bool> AcceptFolder(IntPtr owner,string folder){
        for(int i=0;i<100;i++){
            await Task.Delay(50).ConfigureAwait(false);
            IntPtr dialog=IntPtr.Zero;
            while((dialog=FindWindowEx(IntPtr.Zero,dialog,"#32770",null))!=IntPtr.Zero){
                if(GetWindow(dialog,4)!=owner)continue;
                int intId;GetWindowThreadProcessId(dialog,out intId);
                if(intId!=System.Diagnostics.Process.GetCurrentProcess().Id)continue;
                // BFFM_SETSELECTIONW uses a path in the current process only.
                IntPtr path=Marshal.StringToHGlobalUni(folder);
                try{SetFolder(dialog,0x467,new IntPtr(1),path);}
                finally{Marshal.FreeHGlobal(path);}
                return PostMessage(dialog,0x111,new IntPtr(1),IntPtr.Zero);
            }
        }
        return false;
    }
    [DllImport("user32.dll",EntryPoint="SendMessageW")] static extern IntPtr SetFolder(IntPtr dlg,int msg,IntPtr w,IntPtr l);

    [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
    async Task TypeCombination(){
        RequirePref(GetForegroundWindow()==new System.Windows.Interop.WindowInteropHelper(preferences).Handle &&
            Keyboard.Modifiers==ModifierKeys.None && System.Windows.Forms.Control.MouseButtons==System.Windows.Forms.MouseButtons.None,
            "Test window is not in the foreground");
        var chord=new byte[]{17,18,16,0x84}; // Ctrl+Alt+Shift+F21
        foreach(byte key in chord)keybd_event(key,0,0,UIntPtr.Zero);
        foreach(byte key in chord.Reverse())keybd_event(key,0,2,UIntPtr.Zero);
        await Task.Delay(230);
    }
    async Task CheckShortcut(Window view,StackPanel rows){
        var assign=Descendants<Button>(rows).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Назначить сочетание для снимка");
        var remove=Descendants<Button>(rows).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Удалить сочетание для снимка");
        Action start=()=>{
            assign.Focus();assign.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            RequirePref(keys.Assigning!=null,"listening for a shortcut");
        };
        Action<Key> press=key=>{
            var e=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(view),0,key){RoutedEvent=Keyboard.PreviewKeyDownEvent};
            assign.RaiseEvent(e);RequirePref(e.Handled,"shortcut event consumed "+key);
        };
        int opened=0;
        using(keys=new Hotkeys(host,delegate{opened++;}))
        using(var owner=new Hotkeys(null,delegate{})){
            start();press(Key.Escape);
            RequirePref(PrefsOpen && keys.Assigning==null && shortcut=="Ctrl+Alt+S","cancel shortcut without closing preferences");
            start();keys.Assigning("Win+Shift+T");
            RequirePref(PrefsOpen && keys.Assigning==null && shortcut=="Ctrl+Alt+S","reserved shortcut");
            start();press(Key.F21);
            RequirePref(shortcut=="F21" && keys.Active=="F21" && File.ReadAllLines(settingsFile).Contains("key=F21"),"assigned and saved");
            RequirePref(owner.Bind("F22"),"reserve test shortcut");
            start();press(Key.F22);
            RequirePref(shortcut=="F21" && keys.Active=="F21" && File.ReadAllLines(settingsFile).Contains("key=F21"),"occupied shortcut preserves previous assignment");
            if(Environment.GetCommandLineArgs().Contains("--keys")){
                start();await TypeCombination();
                const string chord="Ctrl+Alt+Shift+F21";
                RequirePref(shortcut==chord && keys.Active==chord && File.ReadAllLines(settingsFile).Contains("key="+chord),"physical assignment");
                start();await TypeCombination();
                RequirePref(opened==0 && keys.Assigning==null && shortcut==chord,"active shortcut does not dismiss the recorder");
                await TypeCombination();
                RequirePref(opened==1,"recorded combination triggers the command");
                Console.WriteLine("PASS Windows input "+chord);
            }
            remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            RequirePref(shortcut=="" && keys.Active=="" && File.ReadAllLines(settingsFile).Contains("key="),"remove shortcut");
        }
        keys=null;
    }

    void CheckGuide(){
        Func<string,string> clip=uri=>DefaultCapture.ActionFor(new[]{"--screenclip",uri});
        RequirePref(clip("ms-screenclip:")=="capture" && clip("ms-screenclip:?clippingMode=Rectangle")=="capture","Windows clip");
        RequirePref(clip("MS-SCREENCLIP://capture/Image?user-agent=test")=="capture" &&
            clip("ms-screenclip://capture/video?rectangle")=="video","interactive image and video");
        RequirePref(clip("ms-screenclip://discover")==null && clip("file:///capture/image")==null &&
            DefaultCapture.ActionFor(new[]{"--screenclip","ms-screenclip:","--install"})==null,"reject other actions");
        Exception failed=null;
        host.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle,(Action)delegate{
            var window=Application.Current.Windows.Cast<Window>().Single(w=>w.FindName("lessons")!=null);
            try{
                var list=(ListBox)window.FindName("lessons");
                var titles=new HashSet<string>();
                var button=(Button)window.FindName("start");
                RequirePref(list.Items.Count==7 && list.SelectedIndex==0,"lesson count");
                RequirePref(button.IsVisible && button.Content.ToString()=="Использовать ScreenPick по умолчанию","one-click setup");
                for(int i=0;i<7;i++){
                    list.SelectedIndex=i;
                    RequirePref(!list.IsKeyboardFocusWithin || ((ListBoxItem)list.SelectedItem).IsKeyboardFocused,"lesson focus");
                    ((Button)window.FindName("replay")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    titles.Add(((TextBlock)window.FindName("heading")).Text);
                    RequirePref(!string.IsNullOrWhiteSpace(((TextBlock)window.FindName("gesture")).Text),"missing gesture");
                    RequirePref(((ScaleTransform)window.FindName("progress")).ScaleX==1,"reduced motion should end on the result");
                    RequirePref(((TextBlock)window.FindName("instruction")).Text.Length>20,"lesson instructions");
                }
                RequirePref(titles.Count==7 && boot==null && !host.IsVisible,"local lessons");
                ((CheckBox)window.FindName("offline")).IsChecked=true;
                ((Button)window.FindName("trial")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }catch(Exception ex){failed=ex;window.Close();}
        });
        snipKeys=false;
        bool accepted=Guide(null);
        if(failed!=null)throw failed;
        RequirePref(accepted && !snipKeys && offline,"independent first run choices");
    }

    internal async Task CheckPreferences(){
        animate.IsChecked=false;
        CheckGuide();
        offline=false;
        RequirePref(intensity==1.15 && Path.GetFileName(settingsFile)=="prefs-settings.ini","default brightness and isolated settings");
        File.WriteAllLines(settingsFile,new[]{"light=115","localApp=Sample","warm=0","key=Ctrl+Alt+S","delay=300","lang=ru","anim=1","color=1","snip=1","clip=0"});
        desktop=true;intensity=.35;LoadSettings();
        RequirePref(intensity==1.15 && localApps.Contains("Sample") && lang=="ru","legacy profile");
        Shots.Folder=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"prefs-source");
        var target=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"prefs-target");
        Directory.CreateDirectory(Shots.Folder);Directory.CreateDirectory(target);
        theme="dark";
        OpenPrefs();await Task.Delay(310);
        var view=preferences;
        var menu=(ListBox)view.FindName("sections");
        var rows=(StackPanel)view.FindName("rows");
        view.Topmost=true;
        view.Activate();
        var titlePoint=view.PointToScreen(new Point(50,35));
        FixtureFocus.Activate(new System.Windows.Interop.WindowInteropHelper(view).Handle,
            new System.Drawing.Point((int)titlePoint.X,(int)titlePoint.Y));
        await Task.Delay(125);
        RequirePref(PrefsOpen && !host.IsVisible && boot==null && menu.IsKeyboardFocusWithin,"standalone window, no capture");
        OpenPrefs();RequirePref(view==preferences,"opened duplicate");
        RequirePref(view.Icon!=null && ((Image)view.FindName("brand")).Source!=null,"branded preferences");
        RequirePref(((Button)view.FindName("quit")).IsVisible,"exit without tray");
        RequirePref(menu.Items.Count==7,"all seven sections");
        for(int i=0;i<menu.Items.Count;i++){
            menu.SelectedIndex=i;view.UpdateLayout();
            RequirePref(rows.ActualWidth>400 && rows.ActualHeight>100,"empty page "+i);
            var item=(ListBoxItem)menu.SelectedItem;
            RequirePref(item.Focus() && item.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)) &&
                !menu.IsKeyboardFocusWithin && view.IsKeyboardFocusWithin,"tab from section "+i);
            if(i==0)await CheckShortcut(view,rows);
            if(i==5){
                RequirePref(Descendants<CheckBox>(rows).Any(c=>System.Windows.Automation.AutomationProperties.GetName(c)=="Запускать при входе в Windows"),"startup option");
                Descendants<RadioButton>(rows).ElementAt(1).IsChecked=true;
                RequirePref(theme=="light" && File.ReadAllLines(settingsFile).Contains("light=115"),"theme change preserves legacy brightness");
                Descendants<Slider>(rows).Single().Value=65;
                RequirePref(intensity==.65 && File.ReadAllLines(settingsFile).Contains("light=65"),"brightness");
                Descendants<Slider>(rows).Single().Value=115;
                PreferencePalette(view,false,true);
                RequirePref(view.Foreground==SystemColors.WindowTextBrush && view.Background==SystemColors.WindowBrush,"contrast");
                PreferencePalette(view,true,false);
            }
            if(i==1){
                var pre=Descendants<CheckBox>(rows).First();pre.IsChecked=true;pre.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                RequirePref(editorFirst,"editor first");
                var slider=Descendants<Slider>(rows).Single();slider.Value=0;
                RequirePref(Shots.PreviewMs==0 && !Descendants<RadioButton>(rows).First().IsEnabled,"disable thumbnail");
                slider.Value=5000;RequirePref(Shots.PreviewMs==5000 && Descendants<RadioButton>(rows).First().IsEnabled,"thumbnail timing");
                Descendants<RadioButton>(rows).Last().IsChecked=true;
                RequirePref(Shots.Corner==3,"thumbnail corner");
                var accepting=AcceptFolder(new System.Windows.Interop.WindowInteropHelper(view).Handle,target);
                var button=Descendants<Button>(rows).First();
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                RequirePref(await accepting && Shots.Folder==target,"folder dialog");
            }
            if(i==2){
                Descendants<RadioButton>(rows).First().IsChecked=true;
                var cursor=Descendants<CheckBox>(rows).Single();cursor.IsChecked=false;cursor.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                RequirePref(videoFps==30 && !recordCursor,"video settings");
                var accepting=AcceptFolder(new System.Windows.Interop.WindowInteropHelper(view).Handle,Shots.Folder);
                Descendants<Button>(rows).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="Папка для видео").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                RequirePref(await accepting && videoFolder==Shots.Folder,"video folder dialog");
            }
            if(i==4){
                var options=Descendants<CheckBox>(rows).ToArray();
                var forever=options[0];
                forever.IsChecked=true;forever.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                RequirePref(privateMode && !localSession && File.ReadAllLines(settingsFile).Contains("offline=1"),"persistent offline");
                offline=false;LoadSettings();
                RequirePref(offline && !NeedsGuide(),"onboarding and offline persisted");
                forever.IsChecked=false;forever.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                var local=options[1];
                local.IsChecked=true;local.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                RequirePref(privateMode && localSession && boot==null,"local mode");
                local.IsChecked=false;local.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                RequirePref(!privateMode && !localSession,"local mode off");
                Descendants<Button>(rows).First(b=>b.Content as string=="Убрать").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                RequirePref(!localApps.Contains("Sample") && !File.ReadAllLines(settingsFile).Contains("localApp=Sample"),"remove app rule");
            }
            if(i==3){
                var choices=Descendants<RadioButton>(rows).ToArray();
                choices[0].IsChecked=true;choices[3].IsChecked=true;
                Descendants<Slider>(rows).Single().Value=650;
                RequirePref(lang=="en" && searchLeft,"search language and alignment");
            }
        }
        var esc=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(view),0,Key.Escape){RoutedEvent=Keyboard.KeyDownEvent};
        view.RaiseEvent(esc);
        RequirePref(!PrefsOpen && !host.IsVisible && boot==null,"closed preferences");
        var saved=File.ReadAllLines(settingsFile);
        foreach(var line in new[]{"light=115","key=","folder="+target,"videoFolder="+target,"videoFps=30","recordCursor=0","previewMs=5000","editorFirst=1","delay=650","theme=light","corner=3","lang=en","searchLeft=1"})
            RequirePref(saved.Contains(line),"missing "+line);
        Shots.PreviewMs=3600;videoFps=60;recordCursor=true;editorFirst=false;editDelay=300;LoadSettings();
        RequirePref(Shots.PreviewMs==5000 && videoFps==30 && !recordCursor && editorFirst && editDelay==650,"persisted values reloaded");
        OpenPrefs();
        ((Button)preferences.FindName("quit")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        RequirePref(closed && !PrefsOpen,"exit closes background session");
    }
}
