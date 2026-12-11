using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace QuietMix {
  static class WebAssets {
    const string Core="Microsoft.Web.WebView2.Core", Forms="Microsoft.Web.WebView2.WinForms";
    static readonly object Gate=new object();
    static bool ready;
    static WebAssets(){
        AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){
          string n=new AssemblyName(e.Name).Name;
          if(n!=Core&&n!=Forms)return null;
          return Assembly.Load(Bytes(n+".dll"));
        };
    }
    internal static void Register(){}
    internal static Stream Resource(string name){
      var stream=typeof(WebAssets).Assembly.GetManifestResourceStream(name);
      if(stream==null)throw new FileNotFoundException(name);
      return stream;
    }
    internal static byte[] Bytes(string name){
      using(var stream=Resource(name))using(var mem=new MemoryStream()){stream.CopyTo(mem);return mem.ToArray();}
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr LoadLibraryW(string filename);
    static string RuntimeRoot {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuietMix","WebView2");}}
    internal static string UserData {get{return Path.Combine(RuntimeRoot,"Profile");}}
    internal const string UiUrl="https://quietmix.local/index.html";
    internal static string PageFolder(){
      var bytes=Bytes("quietmix.html");
      string digest;using(var sha=System.Security.Cryptography.SHA256.Create())digest=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
      string dir=Path.Combine(RuntimeRoot,"UI-"+digest.Substring(0,16));
      Directory.CreateDirectory(dir);string path=Path.Combine(dir,"index.html");
      if(!File.Exists(path)||!File.ReadAllBytes(path).SequenceEqual(bytes)){
        string temp=path+"."+Guid.NewGuid().ToString("N")+".new";
        try{File.WriteAllBytes(temp,bytes);if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}
        finally{if(File.Exists(temp))File.Delete(temp);}
      }
      return dir;
    }
    static Icon current;
    internal static Icon AppIcon(){
      if(current!=null)return current;
      try{
        using(var s=Resource("QuietMix.ico"))using(var icon=new Icon(s,32,32))current=(Icon)icon.Clone();
        return current;
      }catch(ArgumentException){return SystemIcons.Application;}catch(IOException){return SystemIcons.Application;}
    }

    static string ReadAppIcon(string file){
      if(String.IsNullOrEmpty(file)||!file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||!Path.IsPathRooted(file))return "";
      try{
        if(file.StartsWith(@"\\",StringComparison.Ordinal)||new DriveInfo(Path.GetPathRoot(file)).DriveType!=DriveType.Fixed||!File.Exists(file))return "";
        using(var icon=Icon.ExtractAssociatedIcon(file)){
          if(icon==null)return "";
          using(var b=icon.ToBitmap())using(var resized=new Bitmap(32,32,System.Drawing.Imaging.PixelFormat.Format32bppArgb))using(var g=Graphics.FromImage(resized))using(var output=new MemoryStream()){
            g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;g.DrawImage(b,0,0,32,32);
            resized.Save(output,System.Drawing.Imaging.ImageFormat.Png);
            return "data:image/png;base64,"+Convert.ToBase64String(output.ToArray());
          }
        }
      }catch(ArgumentException){}catch(System.ComponentModel.Win32Exception){}catch(IOException){}catch(UnauthorizedAccessException){}
      return "";
    }
    internal static string IconForProcess(uint pid){
      try{using(var p=Process.GetProcessById((int)pid))return ReadAppIcon(p.MainModule.FileName);}
      catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}catch(NotSupportedException){}
      return "";
    }
    internal static string DemoIcon(string id){
      string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
      string pf=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),pf86=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
      string[] candidates;
      switch(id){
        case "spotify":candidates=new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Spotify","Spotify.exe")};break;
        case "chrome":candidates=new[]{Path.Combine(pf,"Google","Chrome","Application","chrome.exe"),Path.Combine(pf86,"Google","Chrome","Application","chrome.exe"),Path.Combine(local,"Google","Chrome","Application","chrome.exe")};break;
        case "edge":candidates=new[]{Path.Combine(pf86,"Microsoft","Edge","Application","msedge.exe")};break;
        case "explorer":candidates=new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe")};break;
        case "notepad":candidates=new[]{Path.Combine(Environment.SystemDirectory,"notepad.exe")};break;
        default:candidates=new string[0];break;
      }
      foreach(var file in candidates){var icon=ReadAppIcon(file);if(icon.Length>0)return icon;}return "";
    }


    internal static void Prepare(){
      lock(Gate){
        if(ready)return;
        var dll=Bytes("WebView2Loader.dll");
        string digest;
        using(var sha=System.Security.Cryptography.SHA256.Create())digest=BitConverter.ToString(sha.ComputeHash(dll)).Replace("-","");
        string dir=Path.Combine(RuntimeRoot,"SDK-"+digest.Substring(0,16));
        Directory.CreateDirectory(dir);string path=Path.Combine(dir,"WebView2Loader.dll");
        if(!File.Exists(path)||!File.ReadAllBytes(path).SequenceEqual(dll)){
          string temp=path+"."+Guid.NewGuid().ToString("N")+".new";
          try{File.WriteAllBytes(temp,dll);if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}
          finally{if(File.Exists(temp))File.Delete(temp);}
        }
        // The SDK DLL is loaded by absolute path; no executable search-path expansion is needed.
        if(LoadLibraryW(path)==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        ready=true;
      }
    }
  }

  sealed partial class Mixer {
    WebView2 web;
    Timer webTimer;
    string lastWeb="", shotPath, webTest;
    readonly Dictionary<string,Tuple<uint,string>> appIcons=new Dictionary<string,Tuple<uint,string>>(StringComparer.OrdinalIgnoreCase);
    string logoData;
    bool browserReady, webClosing, webModal;
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=2097152, RecursionLimit=10};
    readonly Stopwatch shotClock=new Stopwatch();

    Panel boot;
    Label bootStatus;
    Panel bootProgress;
    FlowLayoutPanel bootActions;
    readonly Stopwatch startupClock=new Stopwatch();

    void ShowWebBoot(bool failed=false){
      baseLayout.Visible=false;
      if(boot==null){
        boot=new Panel{Dock=DockStyle.Fill};
        var table=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=Padding.Empty};
        table.RowStyles.Add(new RowStyle(SizeType.Percent,44));
        table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        table.RowStyles.Add(new RowStyle(SizeType.Percent,56));
        var center=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Margin=Padding.Empty};
        var label=new Label{Text="QuietMix",TextAlign=ContentAlignment.MiddleCenter,Font=new Font("Segoe UI",27,FontStyle.Bold),Height=57};
        bootStatus=new Label{TextAlign=ContentAlignment.MiddleCenter,Height=27};
        bootActions=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Anchor=AnchorStyles.None,Margin=new Padding(0,12,0,0)};
        var retry=new Button{Text="Повторить",AutoSize=true,MinimumSize=new Size(110,30)};
        var classic=new Button{Text="Классический вид",AutoSize=true,MinimumSize=new Size(150,30)};
        retry.Click+=delegate{StartWeb();};
        classic.Click+=delegate{HideWebBoot();baseLayout.Visible=true;};
        bootActions.Controls.Add(retry);bootActions.Controls.Add(classic);
        bootProgress=new Panel{Height=16,Margin=new Padding(0,8,0,0)};
        bootProgress.Paint+=delegate(object sender,PaintEventArgs e){
          int x=(bootProgress.ClientSize.Width-114)/2;
          e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
          using(var track=new Pen(Color.FromArgb(65,boot.ForeColor),3))
          using(var fill=new Pen(Color.FromArgb(76,136,246),3)){
            e.Graphics.DrawLine(track,x,7,x+114,7);
            double t=SystemInformation.IsMenuAnimationEnabled?(1-Math.Cos(startupClock.Elapsed.TotalSeconds*5.2))*.5:.5;
            int at=x+(int)(t*82);e.Graphics.DrawLine(fill,at,7,at+32,7);
          }
        };
        center.Controls.Add(label);center.Controls.Add(bootStatus);center.Controls.Add(bootProgress);center.Controls.Add(bootActions);
        center.SizeChanged+=delegate{label.Width=bootStatus.Width=bootProgress.Width=center.ClientSize.Width;};
        table.Controls.Add(center,0,1);boot.Controls.Add(table);Controls.Add(boot);
      }
      boot.BackColor=Theme.Bg;boot.ForeColor=Theme.Ink(Theme.Bg);
      bootStatus.Text=failed?"Не удалось открыть интерфейс. Проверь Microsoft Edge WebView2 Runtime.":"Открываем микшер…";
      bootActions.Visible=failed;bootProgress.Visible=!failed;boot.Visible=true;boot.BringToFront();
    }
    void HideWebBoot(){
      if(boot!=null){Controls.Remove(boot);boot.Dispose();boot=null;}
    }
    internal async void StartWeb(string demo=null){
      if(closing)return;
      webClosing=false;lastWeb="";startupClock.Restart();
      shotPath=demo;
      if(!String.IsNullOrEmpty(shotPath)){shotClock.Start();Theme.View=Appearance.Preset(0);MockPreview();}
      ShowWebBoot();
      var wait=new Timer{Interval=32};webTimer=wait;wait.Tick+=delegate{WebTick();};wait.Start();
      WebView2 view=null;
      try{
        WebAssets.Prepare();
        view=new WebView2{Dock=DockStyle.Fill,DefaultBackgroundColor=Theme.Bg,Visible=true};
        web=view;Controls.Add(view);view.SendToBack();
        string userFolder=shotPath==null?WebAssets.UserData:Path.Combine(Path.GetDirectoryName(shotPath),"EmbeddedTest-"+Guid.NewGuid().ToString("N"));
        var env=await CoreWebView2Environment.CreateAsync(null,userFolder,null);
        if(webClosing||web!=view)return;
        await view.EnsureCoreWebView2Async(env);
        if(webClosing||web!=view)return;
        ConfigureWeb();
        view.CoreWebView2.SetVirtualHostNameToFolderMapping("quietmix.local",WebAssets.PageFolder(),CoreWebView2HostResourceAccessKind.Deny);
        view.CoreWebView2.Navigate(WebAssets.UiUrl);
      }catch(Exception e){if(!webClosing&&web==view)WebFallback(e);}
    }
    void ConfigureWeb(){
      var core=web.CoreWebView2;
      var s=core.Settings;
      s.AreDefaultContextMenusEnabled=false;s.AreDevToolsEnabled=false;s.AreBrowserAcceleratorKeysEnabled=false;
      s.AreDefaultScriptDialogsEnabled=false;s.IsStatusBarEnabled=false;s.IsZoomControlEnabled=false;
      s.IsWebMessageEnabled=true;s.AreHostObjectsAllowed=false;s.IsScriptEnabled=true;
      core.NavigationStarting+=delegate(object sender,CoreWebView2NavigationStartingEventArgs e){if(!String.Equals(e.Uri,WebAssets.UiUrl,StringComparison.OrdinalIgnoreCase))e.Cancel=true;};
      core.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All);
      core.WebResourceRequested+=delegate(object sender,CoreWebView2WebResourceRequestedEventArgs e){
        if(!String.Equals(e.Request.Uri,WebAssets.UiUrl,StringComparison.OrdinalIgnoreCase)&&!(e.Request.Uri.Length<1048576 && e.Request.Uri.StartsWith("data:image/png;base64,",StringComparison.Ordinal)))
          e.Response=core.Environment.CreateWebResourceResponse(null,403,"Blocked","Content-Type: text/plain");
      };
      core.FrameNavigationStarting+=delegate(object sender,CoreWebView2NavigationStartingEventArgs e){e.Cancel=true;};
      core.NewWindowRequested+=delegate(object sender,CoreWebView2NewWindowRequestedEventArgs e){e.Handled=true;};
      core.PermissionRequested+=delegate(object sender,CoreWebView2PermissionRequestedEventArgs e){e.State=CoreWebView2PermissionState.Deny;};
      core.DownloadStarting+=delegate(object sender,CoreWebView2DownloadStartingEventArgs e){e.Cancel=true;};
      core.ProcessFailed+=delegate{if(!webClosing&&IsHandleCreated)BeginInvoke((MethodInvoker)delegate{WebFallback(new InvalidOperationException("WebView2 process stopped"));});};
      core.NavigationCompleted+=delegate(object sender,CoreWebView2NavigationCompletedEventArgs e){
        if(shotPath!=null)Console.WriteLine("WebView2 navigation successful="+e.IsSuccess+" ("+e.WebErrorStatus+")");
        if(!e.IsSuccess&&!webClosing)BeginInvoke((MethodInvoker)delegate{if(web!=null&&web.CoreWebView2==core)WebFallback(new InvalidOperationException("WebView2 navigation failed: "+e.WebErrorStatus));});
      };
      core.WebMessageReceived+=WebCommand;
    }
    static string ColorHex(Color c){return "#"+c.R.ToString("X2")+c.G.ToString("X2")+c.B.ToString("X2");}
    string BrandData(){
      return logoData??(logoData="data:image/png;base64,"+Convert.ToBase64String(WebAssets.Bytes("QuietMix-Icon.png")));
    }
    void RefreshAppIcons(){
      var groups=sessions.GroupBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).ToArray();
      var wanted=new HashSet<string>(groups.Select(g=>g.Key),StringComparer.OrdinalIgnoreCase);
      foreach(var key in appIcons.Keys.Where(k=>!wanted.Contains(k)&&!prefs.Pinned.Contains(k)&&!prefs.PeakApps.Contains(k)&&!prefs.Excluded.Contains(k)).ToArray())appIcons.Remove(key);
      foreach(var g in groups.Take(96)){
        uint pid=g.First().Pid;
        Tuple<uint,string> cached;
        if(!appIcons.TryGetValue(g.Key,out cached)||cached.Item1!=pid)appIcons[g.Key]=Tuple.Create(pid,WebAssets.IconForProcess(pid));
      }
    }
    string SourceIcon(string app){Tuple<uint,string> v;return appIcons.TryGetValue(app,out v)?v.Item2:"";}
    string DemoIconCache(string app){
      Tuple<uint,string> v;if(appIcons.TryGetValue(app,out v))return v.Item2;
      string uri=WebAssets.DemoIcon(app);appIcons[app]=Tuple.Create(0u,uri);return uri;
    }
    bool demoTourSeen=true;
    // A read-only probe. The live microphone, session ownership and output volume are untouched.
    const long CheckDuration=12000;
    Mic checkCapture;
    Gate checkGate;
    VoiceLatch checkLatch;
    long checkStart,checkTick,checkSignal;
    float checkRms;
    string checkStatus="";
    bool checkHadVoice,checkHadAudio;
    int previewCheck=-1;
    void StartMicCheck(){
      if(capMode||closing||checkCapture!=null)return;
      if(mic!=null||calibration!=null){checkStatus="busy";return;}
      try{
        var item=input.SelectedItem as MicChoice;
        checkCapture=new Mic(item==null?-1:item.Id);
        checkGate=new Gate{Floor=0,Threshold=threshold.Value,Smooth=prefs.Smooth};
        checkLatch=new VoiceLatch();
        checkStart=checkTick=checkSignal=clock.ElapsedMilliseconds;
        checkRms=0;checkHadVoice=false;checkHadAudio=false;checkStatus="testing";
      }catch(Exception){StopMicCheck("unavailable");}
    }
    void StopMicCheck(string status){
      if(checkCapture!=null){checkCapture.Dispose();checkCapture=null;}
      checkGate=null;checkLatch=null;checkRms=0;checkStatus=status;
    }
    void PollMicCheck(long now){
      try{
        float rms,voiced;int frames;
        bool got=checkCapture.Poll(out rms,out voiced,out frames,prefs.Filter,threshold.Value);
        if(got){checkSignal=now;checkRms=rms;if(rms>.00015f)checkHadAudio=true;}
        if(now-checkSignal>2200){StopMicCheck("noSignal");return;}
        checkGate.Threshold=threshold.Value;checkGate.Smooth=prefs.Smooth;
        checkGate.Tick(prefs.Filter?checkLatch.Accept(voiced,frames,now):rms,now,Math.Min(250,now-checkTick));
        checkTick=now;checkHadVoice|=checkGate.Speech;
        if(now-checkStart>=CheckDuration)StopMicCheck(checkHadVoice?"done":checkHadAudio?"noSpeech":"noSignal");
      }catch(Exception){StopMicCheck("unavailable");}
    }
    object CheckSnapshot(){
      if(checkCapture==null||checkGate==null)return new {phase=checkStatus,active=false,db=-65,remaining=100,seconds=0};
      double db=checkRms<=0?-65:20*Math.Log10(checkRms);
      string phase=checkGate.Speech?"speech":checkGate.Factor<.999?"returning":"listening";
      return new {phase,active=true,db=Math.Max(-65,Math.Min(0,(int)Math.Round(db))),
        remaining=(int)Math.Round(MixPrefs.Factor(checkGate.Factor,amount.Value)*100),
        seconds=Math.Max(0,(int)Math.Ceiling((CheckDuration-(clock.ElapsedMilliseconds-checkStart))/1000.0))};
    }
    object DemoCheckSnapshot(){
      bool active=previewCheck>=0&&previewCheck<=2;
      return new {active,phase=previewCheck==0?"listening":previewCheck==1?"speech":previewCheck==2?"returning":previewCheck==3?"done":"",
        db=previewCheck==1?-24:-62,remaining=previewCheck==1?25:previewCheck==2?76:100,seconds=active?8:0};
    }
    string Ui(string ru,string en){return prefs.English?en:ru;}
    static readonly Dictionary<string,string> EnglishUi=new Dictionary<string,string>(StringComparer.Ordinal){
      {"По умолчанию в Windows","Windows default"},
      {"Микрофон Windows","Windows microphone"},
      {"Голос активен. Выбранные приложения приглушены.","Speech detected. Selected apps are ducked."},
      {"Готов к запуску","Ready to start"},
      {"Автолимит включён. Микрофон не используется.","Auto-limit is on. The microphone is not in use."},
      {"Включить","Start"},
      {"Продолжить","Resume"},
      {"Пауза","Pause"},
      {"Ctrl + Alt + F9 · Пауза / Продолжить","Ctrl + Alt + F9 · Pause / Resume"},
      {"Порог можно выставить вручную.","Set the threshold manually if needed."},
      {"Выключено. Микрофон не используется.","Off. The microphone is not in use."},
      {"Пауза. Обычная громкость восстановлена.","Paused. Original volume restored."},
      {"Режим изменён. Нажми «Включить».","Mode changed. Select Start."},
      {"Нажми «Включить», чтобы применить лимит.","Select Start to apply the cap."},
      {"Микшер остановлен.","Mixer stopped."},
      {"Не удалось сохранить тему.","Could not save the theme."},
      {"Нет доступа к настройкам.","Cannot access settings."},
      {"Не удалось прочитать настройки.","Could not read settings."},
      {"Настройки не сохранились.","Could not save settings."},
      {"Нет доступа для сохранения настроек.","No permission to save settings."},
      {"Не удалось прочитать профиль.","Could not read the profile."},
      {"Нет доступа к профилю.","Cannot access the profile."},
      {"Сначала сними паузу.","Resume the mixer first."},
      {"Автопорог: проверь микрофон.","Auto threshold: check your microphone."},
      {"1 / 2   Помолчи пару секунд","1 / 2   Stay quiet for a moment"},
      {"2 / 2   Говори обычным голосом","2 / 2   Speak normally"},
      {"Не различил голос и фон. Попробуй ещё раз.","Could not distinguish your voice from background noise. Try again."},
      {"Автопорог отменён.","Auto threshold canceled."},
      {"Автопорог остановлен.","Auto threshold stopped."},
      {"Сначала отметь нужные приложения тумблерами.","Use the switches to select the apps first."},
      {"Пока нет приложений со звуком. Запусти музыку или видео.","No apps are playing audio yet. Play music or a video."},
      {"Нет сигнала от устройства. Микрофон выключен, громкость восстановлена.","No microphone signal. Capture stopped and volume restored."},
      {"Для выбранных приложений приглушение не задано.","No ducking amount is set for the selected apps."},
      {"Жду звук в выбранных приложениях.","Waiting for audio from the selected apps."},
      {"Долго слышу сигнал. Если ты молчишь, запусти «Автопорог».","The signal has stayed active. If you are quiet, run Auto threshold."},
      {"Слышу голос. Выбранные приложения тише.","Speech detected. Selected apps are ducked."},
      {"Возвращаю громкость.","Restoring volume."},
      {"Включено. Жду голос.","On. Waiting for speech."},
      {"Проводник","File Explorer"},
      {"Блокнот","Notepad"},
      {"Музыка","Music"},
      {"Медиаплеер Windows","Windows Media Player"},
      {"Яндекс Браузер","Yandex Browser"},
      {"Яндекс Музыка","Yandex Music"},
    };
    string WebText(string text){
      if(!prefs.English||String.IsNullOrEmpty(text))return text;
      string translated;
      if(EnglishUi.TryGetValue(text,out translated))return translated;
      if(text.StartsWith("Порог настроен: ",StringComparison.Ordinal))
        return "Threshold set: "+text.Substring("Порог настроен: ".Length).Replace(" дБ"," dB");
      if(text.StartsWith("Не вижу аудиосеансы Windows: ",StringComparison.Ordinal))
        return "Cannot read Windows audio sessions: "+text.Substring("Не вижу аудиосеансы Windows: ".Length);
      return text.Replace("ПАУЗА / ПРОДОЛЖИТЬ","PAUSE / RESUME")
        .Replace("БЕЗ ЗАПИСИ ЗВУКА","NO AUDIO RECORDING")
        .Replace("ПАУЗА ДОСТУПНА ИЗ ТРЕЯ","PAUSE AVAILABLE FROM TRAY");
    }

    static readonly int[] WebHotKeys=Enumerable.Range((int)Keys.F1,11).Concat(Enumerable.Range((int)Keys.D0,10)).ToArray();
    object WebBehaviorState(){return new { filter=prefs.Filter, smooth=prefs.Smooth, mods=Math.Max(0,Array.IndexOf(ModifierOptions,prefs.HotMods)), key=prefs.HotKey, keys=WebHotKeys.Select(k=>new{value=k,label=KeyName(k)}).ToArray() };}
    QuietUpdate.Release updateCandidate;
    string updatePhase=Program.UpdateInstallFailed?"installError":"idle";
    DateTime nextUpdateUtc=DateTime.UtcNow.AddSeconds(Program.UpdateInstallFailed?600:12);
    object WebUpdateState(){return new { phase=updatePhase, current=QuietUpdate.Current, next=updateCandidate==null?"":updateCandidate.Version, notes=updateCandidate==null?"":updateCandidate.Notes, auto=prefs.AutoUpdate };}

    async void CheckQuietUpdate(){
      if(shotPath!=null||closing||testMode||updatePhase=="checking"||updatePhase=="installing")return;
      nextUpdateUtc=DateTime.UtcNow.AddHours(12);
      updatePhase="checking";SendWeb();
      try{
        updateCandidate=await Task.Run(()=>QuietUpdate.Check());
        updatePhase=updateCandidate==null?"current":"available";
      }catch{updatePhase="error";}
      if(!closing&&!webClosing)SendWeb();
    }

    async void InstallQuietUpdate(){
      if(shotPath!=null||closing||testMode||updateCandidate==null||updatePhase=="installing"||updatePhase=="checking")return;
      var release=updateCandidate;
      updatePhase="installing";SendWeb();
      try{await Task.Run(()=>QuietUpdate.Prepare(release));}
      catch{updatePhase="installError";if(!closing&&!webClosing)SendWeb();return;}
      if(!closing)Close(); // existing FormClosing saves settings and restores system volume
    }

    object WebSnapshot(){
      if(shotPath!=null)return DemoSnapshot(webTest=="voice");
      RefreshAppIcons();var cards=SourceCards(routed);
      var all=new HashSet<string>(cards,StringComparer.OrdinalIgnoreCase);
      var ordered=cards.Where(prefs.Pinned.Contains).Concat(Theme.View.Order.Where(all.Contains)).Concat(cards).Distinct(StringComparer.OrdinalIgnoreCase);
      return new {
        mode=capMode?"cap":"voice", language=prefs.English?"en":"ru", micCheck=CheckSnapshot(), tourSeen=prefs.TourSeen, peakGuard=prefs.PeakGuardEnabled, value=capMode?cap.Value:amount.Value, threshold=threshold.Value, meter=meter.Value,
        behavior=WebBehaviorState(), updater=WebUpdateState(), readout=mic==null?"—":Math.Round(meter.Value*.65-65).ToString().Replace("-","−"),
        talking=mic!=null&&gate.Speech, running=capMode?capRunning:mic!=null,
        calInfo=WebText(calInfo.Text),status=WebText(state.Text),action=WebText(toggle.Text),shortcut=WebText(keyInfo.Text),
        devices=input.Items.Cast<object>().Select(x=>WebText(x.ToString())).ToArray(),device=input.SelectedIndex,profile=activeProfile,
        glass=Theme.View.Glass,glow=Theme.View.Glow,grid=Theme.View.Grid,pet=Theme.View.Pet,ring=Theme.View.Ring,
        theme=Appearance.Names[Theme.View.Kind],dark=Theme.Lum(Theme.Panel)<.22,colors=WebColors(),logo=BrandData(),
        apps=ordered.Select(k=>new{ id=k,name=WebText(RouteCard.Display(k)[0]),icon=SourceIcon(k),volume=outputs.WebLevel(k),
          rule=capMode?CapFor(k):routePrefs.Custom.ContainsKey(k)?routePrefs.Custom[k]:-1, custom=capMode?prefs.Caps.ContainsKey(k):routePrefs.Custom.ContainsKey(k),
          pinned=prefs.Pinned.Contains(k),excluded=prefs.Excluded.Contains(k),peak=prefs.PeakApps.Contains(k),on=capMode?!prefs.Excluded.Contains(k):VoiceTarget(k)}).ToArray()
      };
    }
    Dictionary<string,string> WebColors(){
      return new Dictionary<string,string>{{"bg",ColorHex(Theme.Bg)},{"panel",ColorHex(Theme.Panel)},{"ink",ColorHex(Theme.Readable(Theme.Text,Theme.Bg))},
        {"mute",ColorHex(Theme.Readable(Theme.Muted,Theme.Bg))},{"accent",ColorHex(Theme.Blue)},{"line",ColorHex(Theme.Border)},
        {"soft",ColorHex(Theme.BlueDark)},{"onAccent",ColorHex(Theme.DarkInk)},{"success",ColorHex(Theme.Mint)}};
    }
    bool webDemoMany;
    object DemoSnapshot(bool voice){
      var more=webDemoMany?new[]{"Музыка","Firefox","Spotify","Telegram","VLC","Discord"}:new string[0];
      return new {
        mode=voice?"voice":"cap",language=prefs.English?"en":"ru",micCheck=DemoCheckSnapshot(),tourSeen=demoTourSeen,peakGuard=!voice,value=voice?75:65,threshold=-38,meter=64,talking=voice,running=true,readout="−23",
        calInfo=WebText("Порог настроен: −38 дБ"),status=WebText(voice?"Голос активен. Выбранные приложения приглушены.":"Автолимит включён. Микрофон не используется."),
        action=WebText("Пауза"),shortcut=WebText("Ctrl + Alt + F9 · Пауза / Продолжить"),devices=new[]{WebText("Микрофон Windows")},device=0,profile=1,
        glass=true,glow=true,grid=true,pet=true,ring=0,theme=Appearance.Names[Theme.View.Kind],dark=Theme.Lum(Theme.Panel)<.22,colors=WebColors(),logo=BrandData(),
        apps=new[]{new{id="edge",name="Microsoft Edge",icon=DemoIconCache("edge"),volume=40,rule=40,on=true,pinned=true,excluded=false,peak=false},new{id="explorer",name=WebText("Проводник"),icon=DemoIconCache("explorer"),volume=65,rule=65,on=true,pinned=false,excluded=false,peak=false},
          new{id="chrome",name="Google Chrome",icon="",volume=60,rule=65,on=true,pinned=false,excluded=false,peak=true},new{id="notepad",name=WebText("Блокнот"),icon=DemoIconCache("notepad"),volume=72,rule=100,on=false,pinned=false,excluded=true,peak=false}}.Concat(more.Select((name,i)=>new{id="demo-"+i,name=WebText(name),icon="",volume=32+i*6,rule=65,on=i%2==0,pinned=false,excluded=false,peak=false})).ToArray()
      };
    }
    void SendWeb(){
      if(webClosing||!browserReady||web==null)return;
      var data=json.Serialize(WebSnapshot());
      if(data!=lastWeb){lastWeb=data;web.CoreWebView2.PostWebMessageAsJson(data);}
    }
    void WebTick(){
      if(boot!=null&&bootProgress.Visible&&SystemInformation.IsMenuAnimationEnabled)bootProgress.Invalidate();
      if(boot!=null&&startupClock.ElapsedMilliseconds>18000){
        WebFallback(new TimeoutException("Local WebView2 did not initialize"));return;
      }
      if(browserReady&&boot==null&&prefs.AutoUpdate&&DateTime.UtcNow>=nextUpdateUtc&&!webClosing)CheckQuietUpdate();
      if(Visible&&!webClosing)try{SendWeb();}catch(InvalidOperationException){}
    }
    static string Str(Dictionary<string,object> a,string k){
      object v;return a.TryGetValue(k,out v)?v as string:null;
    }
    static int Number(Dictionary<string,object> a,string k,int min,int max){
      object v;if(!a.TryGetValue(k,out v)||!(v is int))return -1;int n=(int)v;return n>=min&&n<=max?n:-1;
    }

    void WebCommand(object sender,CoreWebView2WebMessageReceivedEventArgs e){
      if(webClosing||!String.Equals(e.Source,WebAssets.UiUrl,StringComparison.OrdinalIgnoreCase))return;
      var raw=e.WebMessageAsJson;
      if(String.IsNullOrEmpty(raw)||raw.Length>32768)return;
      Dictionary<string,object> msg;
      try{msg=json.Deserialize<Dictionary<string,object>>(raw);}catch(ArgumentException){return;}catch(InvalidOperationException){return;}
      if(msg==null)return;
      string cmd=Str(msg,"cmd");
      if(raw.Length>2048)return;
      if(cmd=="ready"){
        if(browserReady)return;
        browserReady=true;SendWeb();return;
      }
      if(cmd=="painted"){
        if(!browserReady||boot==null)return;
        web.BringToFront();HideWebBoot();startupClock.Stop();if(webTimer!=null)webTimer.Interval=100;
        web.CoreWebView2.PostWebMessageAsJson("{\"startup\":true}");
        if(shotPath!=null)CaptureWeb();
        return;
      }
      if(browserReady&&!webModal){
        if(cmd=="tourSeen"){
          if(shotPath!=null)demoTourSeen=true;
          else if(!prefs.TourSeen){prefs.TourSeen=true;SaveSoon();}
          SendWeb();return;
        }
        if(shotPath!=null&&cmd=="testTour"){demoTourSeen=false;SendWeb();return;}
        if(cmd=="language"){
          string lang=Str(msg,"value");
          if((lang=="en"||lang=="ru")&&prefs.English!=(lang=="en")){
            prefs.English=lang=="en";
            if(shotPath==null)SaveSoon();
            SendWeb();
          }
          return;
        }
        if(cmd=="theme"){ToggleAppearance(shotPath==null&&!testMode);SendWeb();return;}
      }
      if(shotPath!=null&&cmd=="micCheckStart"){if(webTest=="voice")previewCheck=0;SendWeb();return;}
      if(shotPath!=null&&cmd=="micCheckStop"){previewCheck=-1;SendWeb();return;}
      if(shotPath!=null){if(cmd=="mode"){webTest=Str(msg,"value")=="voice"?"voice":"cap";SendWeb();}else if(cmd=="testSources"){webDemoMany=Number(msg,"value",0,1)==1;SendWeb();}return;}
      if(!browserReady||webModal)return;
      var key=Str(msg,"key");
      bool validKey=key!=null&&key.Length<=255&&outputs.Known.Contains(key,StringComparer.OrdinalIgnoreCase);
      int n=Number(msg,"value",0,100);
      switch(cmd){
        case "updateCheck": CheckQuietUpdate();return;
        case "updateInstall": InstallQuietUpdate();return;
        case "updateAuto":
          if(n==0||n==1){prefs.AutoUpdate=n==1;SaveSoon();if(prefs.AutoUpdate)nextUpdateUtc=DateTime.UtcNow.AddSeconds(1);}
          break;
        case "micCheckStart": StartMicCheck();break;
        case "micCheckStop": StopMicCheck("");break;
        case "toggle": if(checkCapture==null&&toggle.Enabled){if(capMode)ToggleLimit(true);else if(mic==null)Enable();else PauseOrResume();}break;
        case "amount": if(n>=0){if(capMode)cap.Value=n;else amount.Value=n;}break;
        case "mode": var mode=Str(msg,"value");if(calibration==null&&(mode=="cap"||mode=="voice"))ChangeMode(mode=="cap");break;
        case "threshold": int t=Number(msg,"value",-60,-15);if(!capMode&&calibration==null&&t>=-60&&t<=-15)threshold.Value=t;break;
        case "device": if(!capMode&&mic==null&&checkCapture==null&&n>=0&&n<input.Items.Count)input.SelectedIndex=n;break;
        case "profile": if(!capMode&&n>=0&&n<=3)SelectProfile(n);break;
        case "tray": MinimizeToTray();break;
        case "scan": if(mic==null&&checkCapture==null)LoadInputs();Scan(true);break;
        case "calibrate": if(!capMode&&checkCapture==null){if(calibration==null)StartCalibration();else FinishCalibration(false);}break;

        case "behaviorSave":
          if(!capMode){
            int m=Number(msg,"mods",0,ModifierOptions.Length-1), k=Number(msg,"hotkey",0,255);
            int f=Number(msg,"filter",0,1), fast=Number(msg,"smooth",0,1);
            if(m<0||!WebHotKeys.Contains(k)||f<0||fast<0)break;
            bool same=ModifierOptions[m]==prefs.HotMods&&k==prefs.HotKey;
            bool ok=same||SetHotkey(ModifierOptions[m],k);
            if(ok){prefs.Filter=f==1;prefs.Smooth=fast==1;voiceLatch=new VoiceLatch();UpdateKeysLabel();SaveSoon();}
            web.CoreWebView2.PostWebMessageAsJson(json.Serialize(new { behaviorSaved=ok }));
          }break;
        case "peakApp":
          if(capMode&&prefs.PeakGuardEnabled&&validKey&&!prefs.Excluded.Contains(key)){
            if(!prefs.PeakApps.Remove(key)&&prefs.PeakApps.Count<64)prefs.PeakApps.Add(key);
            RefreshRules();
          }break;
        case "peak":
          if(capMode){prefs.PeakGuardEnabled=!prefs.PeakGuardEnabled;nextCapTime=0;if(capRunning)UpdateCaps();SaveSoon();}break;
        case "pin":
          if(validKey){if(!prefs.Pinned.Remove(key)&&prefs.Pinned.Count<64)prefs.Pinned.Add(key);RefreshRules();}break;
        case "exclude":
          if(validKey){if(!prefs.Excluded.Add(key))prefs.Excluded.Remove(key);RefreshRules();}break;
        case "route":
          if(validKey){
            if(capMode){if(!prefs.Excluded.Add(key))prefs.Excluded.Remove(key);}
            else if(!prefs.Excluded.Contains(key)){if(!selected.Add(key))selected.Remove(key);}
            RefreshRules();
          }break;
        case "ruleSave":
          int custom=Number(msg,"custom",0,1);
          if(validKey&&custom>=0&&n>=0&&!prefs.Excluded.Contains(key)&&Str(msg,"mode")== (capMode?"cap":"voice")){
            if(capMode){
              if(custom==1)prefs.Caps[key]=n;else prefs.Caps.Remove(key);
              ShowRoutes();
            }else{
              if(custom==1)routePrefs.Custom[key]=n;else routePrefs.Custom.Remove(key);
              outputs.SetRule(key,custom==1?(int?)n:null);
            }
            SaveSoon();
          }break;
      }
      SendWeb();
    }
    void RunWebModal(Action dialog){
      webModal=true;
      BeginInvoke((MethodInvoker)delegate{
        try{if(!webClosing)dialog();}
        finally{webModal=false;if(!webClosing)SendWeb();}
      });
    }
    async void CaptureWeb(){
      try{
        await Task.Delay(750);
        await web.CoreWebView2.ExecuteScriptAsync("post('testTour')");
        await Task.Delay(350);
        var tour=await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#tourDialog').open&&document.querySelector('#tourHeading').textContent==='Выбери режим'&&!!document.querySelector('#tourMascot svg:not([id])')&&document.querySelector('#tourArrowPath').getAttribute('d').length>5");
        if(tour!="true")throw new InvalidOperationException("The guided tour did not open or point to the controls");
        using(var picture=File.Create(Path.Combine(Path.GetDirectoryName(shotPath),"QuietMix-Tour.png")))await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,picture);
        await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#tourDialog').dispatchEvent(new KeyboardEvent('keydown',{key:'Escape',bubbles:true}))");
        await Task.Delay(180);
        tour=await web.CoreWebView2.ExecuteScriptAsync("!document.querySelector('#tourDialog').open&&state.tourSeen");
        if(tour!="true")throw new InvalidOperationException("Dismissing the guide did not reach the native host");
        tour=await web.CoreWebView2.ExecuteScriptAsync("(()=>{document.querySelector('#tourHelp').click();const a=[];for(let i=0;i<4;i++){a.push(document.querySelector('#tourHeading').textContent);document.querySelector('#tourNext').click()}return !document.querySelector('#tourDialog').open&&new Set(a).size===4;})()");
        if(tour!="true")throw new InvalidOperationException("The guide did not reopen or reach all four steps");
        tour=await web.CoreWebView2.ExecuteScriptAsync("(()=>{const cat=document.querySelector('#cat');cat.click();return cat instanceof HTMLButtonElement&&(matchMedia('(prefers-reduced-motion: reduce)').matches||cat.classList.contains('petHappy'));})()");
        if(tour!="true")throw new InvalidOperationException("The interactive pet did not react");
        Console.WriteLine("PASS: guide opens automatically, points to controls, closes on Escape, and restarts; the cat reacts.");
        var icons=await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#brandIcon').naturalWidth>0 && [...document.querySelectorAll('.card .icon img')].some(i=>i.naturalWidth===32) && document.querySelector('#brandName').textContent==='QuietMix'");
        var chrome=await web.CoreWebView2.ExecuteScriptAsync("!![...document.querySelectorAll('.card')].find(e=>e.textContent.includes('Google Chrome'))?.querySelector('.chrome-mark circle[stroke]')");
        if(chrome!="true")throw new InvalidOperationException("Chrome fallback did not render without a process icon");
        Console.WriteLine("PASS: Chrome fallback renders without an executable icon.");
        var rules=await web.CoreWebView2.ExecuteScriptAsync("!!document.querySelector(\".pinAction[aria-pressed=true]\") && !!document.querySelector(\".safeAction[aria-pressed=true]\")");
        if(rules!="true")throw new InvalidOperationException("Pin and exclusion controls not rendered");
        Console.WriteLine("PASS: persistent source labels and exclusion controls rendered.");
        var peak=await web.CoreWebView2.ExecuteScriptAsync("document.querySelectorAll('.peakAction[aria-pressed=true]:not([hidden])').length===1 && [...document.querySelectorAll('.card')].find(e=>e.textContent.includes('Google Chrome')).querySelector('.peakAction').getAttribute('aria-pressed')==='true' && document.querySelectorAll('.peakAction:disabled').length===1");
        if(peak!="true")throw new InvalidOperationException("Peak selection controls rendered incorrectly");
        Console.WriteLine("PASS: one selected peak source and one excluded source rendered correctly.");
        if(icons!="true")throw new InvalidOperationException("App icon or Windows source icon did not render");
        Console.WriteLine("PASS: new application icon and real Windows source icons decoded.");
        if(boot!=null||baseLayout.Visible)throw new InvalidOperationException("Startup showed the native interface");
        var launch=await web.CoreWebView2.ExecuteScriptAsync("(()=>{const a=document.querySelector('#app');return document.documentElement.classList.contains('qm-open')&&!document.documentElement.classList.contains('qm-boot')&&(matchMedia('(prefers-reduced-motion: reduce)').matches||getComputedStyle(a).animationName==='qmOpen'&&getComputedStyle(a).animationDuration==='0.52s');})()");
        if(launch!="true")throw new InvalidOperationException("Startup animation was not armed after the first snapshot");
        Console.WriteLine("PASS: Startup reveals the modern interface after its first snapshot, without showing the classic layout.");
        var dom=await web.CoreWebView2.ExecuteScriptAsync("document.querySelectorAll('.card').length===4&&document.querySelector('#center').textContent==='65%'&&!!document.querySelector('#qm-volume-lens feDisplacementMap')&&document.querySelector('#qm-volume-lens feImage').getAttribute('href').startsWith('data:image/png')&&getComputedStyle(document.querySelector('.volumeTile')).backdropFilter.includes('qm-volume-lens')&&getComputedStyle(document.querySelector('#target')).writingMode==='vertical-lr'");
        if(dom!="true")throw new InvalidOperationException("Preview state did not reach WebView2");
        await web.CoreWebView2.ExecuteScriptAsync("(()=>{let e=document.querySelector('.volumeTile'),r=e.getBoundingClientRect();e.dispatchEvent(new PointerEvent('pointermove',{clientX:r.left+r.width*.73,clientY:r.top+r.height*.12}));})()");
        await Task.Delay(150);
        dom=await web.CoreWebView2.ExecuteScriptAsync("window.matchMedia('(prefers-reduced-motion: reduce)').matches||document.querySelector('.volumeTile').style.getPropertyValue('--px')==='73%'");
        if(dom!="true")throw new InvalidOperationException("Specular highlight did not follow synthetic pointer");
        using(var fs=File.Create(shotPath))await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,fs);
        await web.CoreWebView2.ExecuteScriptAsync("(()=>{const b=document.querySelector('#more');window.qmPanelWidth=b.offsetWidth;window.qmPanelClosedY=document.querySelector('.foot').getBoundingClientRect().top;b.focus();b.click();})()");
        await Task.Delay(180);
        dom=await web.CoreWebView2.ExecuteScriptAsync("(()=>{const b=document.querySelector('#more'),p=document.querySelector('.deckFold');return b.getAttribute('aria-expanded')==='true'&&b.offsetWidth===window.qmPanelWidth&&!p.inert&&(matchMedia('(prefers-reduced-motion: reduce)').matches||p.getAnimations().some(a=>a.transitionProperty==='grid-template-rows'&&a.effect.getTiming().duration===860&&a.playState==='running'));})()");
        if(dom!="true")throw new InvalidOperationException("More did not animate the panel or the button width changed");
        await Task.Delay(830);
        dom=await web.CoreWebView2.ExecuteScriptAsync("!document.querySelector('.advFold').inert&&document.querySelector('#peakToggle').getBoundingClientRect().width>0&&getComputedStyle(document.querySelector('.moreText span+span')).opacity==='1'");
        if(dom!="true"){
            var details=await web.CoreWebView2.ExecuteScriptAsync("(()=>{const q=s=>document.querySelector(s),p=q('.advFold'),b=q('#peakToggle'),t=q('.moreText span+span');return {inert:p.inert,width:b.getBoundingClientRect().width,hidden:b.hidden,opacity:getComputedStyle(t).opacity,display:getComputedStyle(b).display,mode:q('#app').className};})()");
            using(var picture=File.Create(Path.Combine(Path.GetDirectoryName(shotPath),"More-Debug.png")))await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,picture);
            throw new InvalidOperationException("More did not settle into its open state: "+details);
        }
        using(var picture=File.Create(Path.Combine(Path.GetDirectoryName(shotPath),"QuietMix-Auto-More.png")))await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,picture);
        await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#more').click()");
        await Task.Delay(150);
        dom=await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('.deckFold').inert&&document.querySelector('.advFold').inert&&(matchMedia('(prefers-reduced-motion: reduce)').matches||document.querySelector('.deckFold').getBoundingClientRect().height>0)");
        if(dom!="true")throw new InvalidOperationException("More did not animate shut or block focus");
        await Task.Delay(810);
        dom=await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('.deckFold').getBoundingClientRect().height<1&&Math.abs(document.querySelector('.foot').getBoundingClientRect().top-window.qmPanelClosedY)<2");
        if(dom!="true")throw new InvalidOperationException("Closing More left a blank row or shifted the footer");
        Console.WriteLine("PASS: More opens and closes smoothly, its label does not shift adjacent buttons, and hidden settings cannot receive focus.");
        await web.CoreWebView2.ExecuteScriptAsync("window.qmCapsuleX=()=>new DOMMatrixReadOnly(getComputedStyle(document.querySelector('.segment'),'::before').transform).m41;document.querySelector('[data-mode=voice]').click()");
        await Task.Delay(150);
        dom=await web.CoreWebView2.ExecuteScriptAsync("(()=>{const b=document.querySelector('[data-mode=voice]'),x=window.qmCapsuleX();return b.getAttribute('aria-pressed')==='true'&&(matchMedia('(prefers-reduced-motion: reduce)').matches||x>0&&x<b.offsetWidth-1);})()");
        if(dom!="true")throw new InvalidOperationException("Mode capsule did not slide to voice mode");
        await Task.Delay(670);
        dom=await web.CoreWebView2.ExecuteScriptAsync("Math.abs(window.qmCapsuleX()-document.querySelector('[data-mode=voice]').getBoundingClientRect().width)<1");
        if(dom!="true")throw new InvalidOperationException("Mode capsule did not align under voice mode");
        await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('[data-mode=cap]').click()");
        await Task.Delay(150);
        dom=await web.CoreWebView2.ExecuteScriptAsync("(()=>{const b=document.querySelector('[data-mode=cap]'),x=window.qmCapsuleX();return b.getAttribute('aria-pressed')==='true'&&(matchMedia('(prefers-reduced-motion: reduce)').matches||x>0&&x<b.offsetWidth-1);})()");
        if(dom!="true")throw new InvalidOperationException("Mode capsule did not slide back to auto-limit");
        await Task.Delay(670);
        dom=await web.CoreWebView2.ExecuteScriptAsync("Math.abs(window.qmCapsuleX())<1");
        if(dom!="true")throw new InvalidOperationException("Mode capsule did not align under auto-limit");
        Console.WriteLine("PASS: one capsule slides and aligns in both directions when switching modes.");
        await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('[data-mode=voice]').click()");
        await Task.Delay(350);
        dom=await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#centerCaption').textContent==='Микрофон'");
        if(dom!="true")throw new InvalidOperationException("Web UI did not send mode change");
        await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#more').click()");
        await Task.Delay(320);
        dom=await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#device').getBoundingClientRect().width>0&&document.querySelector('#profile').getBoundingClientRect().width>0");
        if(dom!="true")throw new InvalidOperationException("Voice settings not visible");
        await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#micCheckOpen').click()");
        await Task.Delay(130);
        dom=await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#micCheckDialog').open&&document.querySelector('#micCheckLevel').getAttribute('aria-valuenow')==='-62'");
        if(dom!="true"||previewCheck!=0||mic!=null||checkCapture!=null||levels.Count!=0)throw new InvalidOperationException("Microphone check opened live input or failed to start its simulated fixture");
        previewCheck=1;SendWeb();
        await Task.Delay(140);
        dom=await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#micCheckResult').dataset.phase==='speech'&&document.querySelector('#micCheckLevel').getAttribute('aria-valuenow')==='-24'&&document.querySelector('#micCheckGain').textContent.includes('25%')");
        if(dom!="true")throw new InvalidOperationException("Speech and simulated attenuation were not shown");
        using(var picture=File.Create(Path.Combine(Path.GetDirectoryName(shotPath),"QuietMix-Microphone-Test.png")))await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,picture);
        previewCheck=2;SendWeb();
        await Task.Delay(130);
        dom=await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#micCheckResult').dataset.phase==='returning'&&document.querySelector('#micCheckGain').textContent.includes('76%')");
        if(dom!="true")throw new InvalidOperationException("Simulated volume recovery did not display");
        previewCheck=3;SendWeb();
        await Task.Delay(130);
        dom=await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#micCheckResult').dataset.phase==='done'&&!document.querySelector('#micCheckRepeat').disabled");
        if(dom!="true")throw new InvalidOperationException("Test did not show completion");
        await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#micCheckClose').click()");
        await Task.Delay(140);
        if(previewCheck!=-1||checkCapture!=null||mic!=null||levels.Count!=0)throw new InvalidOperationException("Closing test did not stop or touched live state");
        Console.WriteLine("PASS: microphone check listens in the mock, shows attenuation and recovery, finishes and closes without touching audio output.");
        using(var picture=File.Create(Path.Combine(Path.GetDirectoryName(shotPath),"QuietMix-Voice-Redesign.png")))await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,picture);
        await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#themeToggle').click()");
        await Task.Delay(260);
        dom=await web.CoreWebView2.ExecuteScriptAsync("(()=>{if(!document.startViewTransition||matchMedia('(prefers-reduced-motion: reduce)').matches)return true;const b=document.querySelector('#themeToggle').getBoundingClientRect(),s=document.documentElement.style;return Math.abs(parseFloat(s.getPropertyValue('--theme-x'))-(b.left+b.width/2))<1&&Math.abs(parseFloat(s.getPropertyValue('--theme-y'))-(b.top+b.height/2))<1&&parseFloat(s.getPropertyValue('--theme-radius'))>0&&[...document.styleSheets].flatMap(x=>[...x.cssRules]).some(x=>x.style&&x.style.animationName==='qmThemeReveal'&&['2.4s','2400ms'].includes(x.style.animationDuration));})()");
        if(dom!="true")throw new InvalidOperationException("Theme reveal is not anchored to the button or lacks the slower animation");
        dom=await web.CoreWebView2.ExecuteScriptAsync("(()=>{if(!document.startViewTransition||matchMedia('(prefers-reduced-motion: reduce)').matches)return true;const a=document.getAnimations().find(x=>x.animationName==='qmThemeReveal');if(!a||a.effect.getTiming().duration!==2400)return false;const f=a.effect.getKeyframes();return f.length===3&&f[0].offset===0&&f[1].offset===.22&&f[0].clipPath.startsWith('circle(0px at ')&&f[1].clipPath.startsWith('circle(12px at ');})()");
        if(dom!="true")throw new InvalidOperationException("Theme reveal does not start small inside its button");
        await Task.Delay(2550);
        dom=await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#app').classList.contains('dark')&&getComputedStyle(document.body).backgroundColor==='rgb(0, 0, 0)'&&getComputedStyle(document.querySelector('#brandName')).color==='rgb(255, 255, 255)'&&!document.querySelector('dialog[open]')&&getComputedStyle(document.querySelector('.themeSun')).display!=='none'&&getComputedStyle(document.querySelector('.themeMoon')).display==='none'");
        if(dom!="true"||Theme.View.Kind!=2||Theme.View.Ring!=0||!Theme.View.Pet||!Theme.View.Glass)throw new InvalidOperationException("One-click black theme failed");
        using(var picture=File.Create(Path.Combine(Path.GetDirectoryName(shotPath),"QuietMix-Black-Voice.png")))await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,picture);
        await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#themeToggle').click()");
        await Task.Delay(2550);
        dom=await web.CoreWebView2.ExecuteScriptAsync("!document.querySelector('#app').classList.contains('dark')&&!document.querySelector('dialog[open]')&&getComputedStyle(document.querySelector('.themeMoon')).display!=='none'");
        if(dom!="true"||Theme.View.Kind!=0||Theme.View.Ring!=0)throw new InvalidOperationException("One-click light theme failed");
        Console.WriteLine("PASS: one click toggles each theme, with a 2400 ms reveal that starts at the button center, without a dialog.");
        webTest="cap";ApplyLook(Appearance.Preset(0));SendWeb();
        await Task.Delay(260);
        string dir=Path.GetDirectoryName(shotPath);
        using(var picture=File.Create(Path.Combine(dir,"QuietMix-Tiles.png")))await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,picture);
        await web.CoreWebView2.ExecuteScriptAsync("(()=>{const run=Element.prototype.animate;Element.prototype.animate=function(...args){const a=run.apply(this,args);if((this.classList.contains('card')||this.classList.contains('meter')||this.classList.contains('meterShine')||this.classList.contains('qmScrollGlass')||this.classList.contains('qmScrollShine')||this.classList.contains('qmScrollThumb'))){a.pause();a.currentTime=0;}return a;};post('testSources',{value:1});})()");
        await Task.Delay(230);
        dom=await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#sourceMatrix').dataset.layout==='list'&&document.querySelector('#sourceMatrix').dataset.variant==='tabs'&&document.querySelectorAll('#sourceMatrix .card').length===10&&document.querySelector('#sourceMatrix').scrollHeight>document.querySelector('#sourceMatrix').clientHeight&&document.querySelector('#sourceMatrix').clientHeight<document.querySelector('.stage').clientHeight&&(!matchMedia('(prefers-reduced-motion: reduce)').matches?document.querySelector('#sourceMatrix').getAnimations({subtree:true}).some(a=>a.id==='qm-card-layout'):true)");
        if(dom!="true")throw new InvalidOperationException("The fifth source did not switch to a scrollable list contained within the stage");
        var unscaled=await web.CoreWebView2.ExecuteScriptAsync("document.getAnimations().filter(a=>a.id==='qm-card-layout').every(a=>a.effect.getKeyframes().every(k=>!String(k.transform||'').includes('scale')))");
        if(unscaled!="true")throw new InvalidOperationException("List transition stretched a card");
        Console.WriteLine("PASS: responsive transition uses translation and crossfade, not stretching.");
        var focus=await web.CoreWebView2.ExecuteScriptAsync("(()=>{if(matchMedia('(prefers-reduced-motion: reduce)').matches)return true;const m=document.querySelector('#sourceMatrix'),a=m.querySelector('.card').getAnimations().filter(x=>x.id==='qm-card-layout'),b=a.find(x=>x.effect.getKeyframes().some(k=>k.filter==='blur(2px)')),t=a.find(x=>x.effect.getKeyframes().some(k=>k.transform==='translateY(8px)'));return !!(b&&t&&b.effect.getTiming().duration===430&&t.effect.getTiming().duration===790&&b.effect.getTiming().delay===t.effect.getTiming().delay&&b.effect.getKeyframes().at(-1).filter==='blur(0px)'&&m.children[1].getAnimations().some(x=>x.id==='qm-card-layout'&&x.effect.getTiming().delay-t.effect.getTiming().delay===110));})()");
        if(focus!="true")throw new InvalidOperationException("Soft focus timing or stagger did not match the layout design");
        Console.WriteLine("PASS: slower stagger, subtle 2px entry blur clears before the motion ends.");
        const string glassTest="(()=>{const g=document.querySelector('.qmScrollGlass'),p=document.querySelector('.volFill'),m=document.querySelector('#sourceMatrix');if(g.hidden||!g.querySelector('.qmScrollThumb').style.height||getComputedStyle(g).pointerEvents!=='none'||m.clientWidth>=m.offsetWidth)return false;if(matchMedia('(prefers-reduced-motion: reduce)').matches)return true;return g.getAnimations().some(a=>a.id==='qm-card-layout'&&a.effect.getKeyframes()[0].clipPath.includes('100%'))&&p.getAnimations().length===0&&getComputedStyle(p).clipPath==='none';})()";
        if(await web.CoreWebView2.ExecuteScriptAsync(glassTest)!="true")throw new InvalidOperationException("Missing right scroll reveal or unintended motion on large slider");
        Console.WriteLine("PASS: right native scroll thumb has a visual vertical reveal; large vertical slider stays still.");
        const string meterTest="(()=>{const m=document.querySelector('#sourceMatrix .card .meter'); if(!m||!getComputedStyle(m.firstElementChild).backgroundImage.includes('rgb(50, 123, 255)'))return false;if(matchMedia('(prefers-reduced-motion: reduce)').matches)return true;const a=m.getAnimations().find(x=>x.id==='qm-card-layout'),r=m.closest('.card').getAnimations().find(x=>x.id==='qm-card-layout'&&x.effect.getTiming().duration===790);return !!(a&&r&&a.effect.getTiming().duration===850&&a.effect.getTiming().delay-r.effect.getTiming().delay===145&&a.effect.getKeyframes()[0].opacity==='0'&&a.effect.getKeyframes().at(-1).opacity==='1'&&a.effect.getKeyframes()[0].clipPath.includes('100%')&&m.querySelector('.meterShine').getAnimations().some(s=>s.id==='qm-card-layout'&&s.effect.getTiming().delay-r.effect.getTiming().delay===330&&s.effect.getKeyframes().at(-1).opacity==='0'));})()";
        if(await web.CoreWebView2.ExecuteScriptAsync(meterTest)!="true")throw new InvalidOperationException("List meter did not reveal in blue after its row");
        await web.CoreWebView2.ExecuteScriptAsync("document.getAnimations().filter(a=>a.id==='qm-card-layout').forEach(a=>a.currentTime=1650)");
        using(var picture=File.Create(Path.Combine(dir,"QuietMix-List-Tabs.png")))await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,picture);
        dom=await web.CoreWebView2.ExecuteScriptAsync("(()=>{const l=document.querySelector('#sourceMatrix');l.scrollTop=l.scrollHeight;return l.scrollTop>0&&document.querySelector('#sourceMatrix .card:last-child').getBoundingClientRect().bottom<=l.getBoundingClientRect().bottom+2;})()");
        if(dom!="true")throw new InvalidOperationException("All sources were not reachable by scrolling");
        await Task.Delay(50);
        dom=await web.CoreWebView2.ExecuteScriptAsync("parseFloat(document.querySelector('.qmScrollThumb').style.top)>12");
        if(dom!="true")throw new InvalidOperationException("Visual thumb did not follow native scrolling");
        await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#sourceMatrix').scrollTop=0;document.querySelector('.qmScrollGlass').getAnimations({subtree:true}).filter(a=>a.id==='qm-card-layout').forEach(a=>a.finish());");
        await Task.Delay(50);
        await web.CoreWebView2.ExecuteScriptAsync("post('testSources',{value:0})");
        await Task.Delay(250);
        dom=await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('#sourceMatrix').dataset.layout==='tiles'&&document.querySelectorAll('#sourceMatrix .card').length===4&&document.querySelector('#sourceMatrix').scrollTop===0");
        if(dom!="true")throw new InvalidOperationException("Tiles did not return after sources stopped");
        dom=await web.CoreWebView2.ExecuteScriptAsync("(()=>{const g=document.querySelector('.qmScrollGlass'),m=document.querySelector('#sourceMatrix');if(m.scrollHeight-m.clientHeight>1)return !g.hidden;if(matchMedia('(prefers-reduced-motion: reduce)').matches)return g.hidden;const r=g.getAnimations().find(a=>a.effect.getKeyframes().at(-1).clipPath?.startsWith('inset(100%')),t=g.querySelector('.qmScrollThumb').getAnimations().find(a=>a.id==='qm-card-layout');return !g.hidden&&!!r&&r.effect.getTiming().duration===930&&!!t&&parseFloat(t.effect.getKeyframes().at(-1).transform.slice(11))>0;})()");
        if(dom!="true")throw new InvalidOperationException("Scrollbar did not drain from top to bottom on return to tiles");
        Console.WriteLine("PASS: four tiles became a ten-source list, the last source was reachable, and tiles came back when sources stopped.");
        if(await web.CoreWebView2.ExecuteScriptAsync(meterTest)!="true")throw new InvalidOperationException("Tile meter did not reveal in blue after its card");
        Console.WriteLine("PASS: list and tile meters are blue and appear 145ms after their cards.");
        for(int frame=0;frame<100;frame++){
          await web.CoreWebView2.ExecuteScriptAsync("document.getAnimations().filter(a=>a.id==='qm-card-layout').forEach(a=>a.currentTime="+(frame*1000.0/60.0).ToString(System.Globalization.CultureInfo.InvariantCulture)+")");
          using(var picture=File.Create(Path.Combine(dir,"TileFrame"+frame.ToString("000")+".png")))await web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png,picture);
        }
        await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('.qmScrollGlass').getAnimations({subtree:true}).filter(a=>a.id==='qm-card-layout').forEach(a=>a.finish())");
        await Task.Delay(80);
        dom=await web.CoreWebView2.ExecuteScriptAsync("(()=>{const m=document.querySelector('#sourceMatrix');return document.querySelector('.qmScrollGlass').hidden===(m.scrollHeight-m.clientHeight<=1);})()");
        if(dom!="true")throw new InvalidOperationException("Scrollbar persisted after finishing exit without overflow");
        if(await web.CoreWebView2.ExecuteScriptAsync("document.querySelector('.volFill').getAnimations().length===0&&getComputedStyle(document.querySelector('.volFill')).clipPath==='none'")!="true")throw new InvalidOperationException("Large slider moved on return to tiles");
        Console.WriteLine("PASS: downward exit clears, large slider stays still in both directions.");
        Close();
      }catch(Exception e){WebFallback(e);}
    }
    void WebFallback(Exception error){
      StopWeb();
      if(shotPath==null){ShowWebBoot(true);return;}
      if(shotPath!=null){Console.Error.WriteLine(error.GetType().Name+": "+error.Message);Environment.ExitCode=12;Close();}
    }
    void StopWeb(){
      webClosing=true;browserReady=false;
      if(webTimer!=null){webTimer.Stop();webTimer.Dispose();webTimer=null;}
      if(web!=null){Controls.Remove(web);web.Dispose();web=null;}
    }
  }
}
