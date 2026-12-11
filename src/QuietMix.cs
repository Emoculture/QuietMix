using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion("1.0.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.2.0")]
[assembly: System.Reflection.AssemblyInformationalVersion(QuietMix.QuietUpdate.Current)]

namespace QuietMix {
  static class Program {
    internal static bool UseWeb=true, UpdateInstallFailed;
    [STAThread] static void Main(string[] args){WebAssets.Register();MainCore(args);}
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void MainCore(string[] args) {
      if(args.Length==1&&args[0]=="--restore-audio-on-exit"){VolumeRecovery.Run();return;}
      if(args.Length>0&&args[0]=="--quietmix-apply"){QuietUpdate.Apply(args);return;}
      if(args.Length>=2&&args[0]=="--quietmix-clean"){QuietUpdate.CleanAfterHelper(args[1]);UpdateInstallFailed=args.Contains("--quietmix-update-failed");}
      UseWeb=!args.Contains("--classic");
      if(args.Length==2&&args[0]=="--web-preview"){WebPreview(args[1]);return;}
      if(args.Length==2 && (args[0]=="--preview"||args[0]=="--preview-flat")) { Theme.View.Glass=args[0]=="--preview"; Preview(args[1]); return; }
      if(args.Contains("--self-test")) { SelfTest.Run(args.Contains("--devices"), args.Contains("--silent-output"), args.Contains("--ui")); return; }
      Application.EnableVisualStyles();
      Application.SetCompatibleTextRenderingDefault(false);
      bool first;
      using(var exclusive=new System.Threading.Mutex(true,VolumeRecovery.InstanceMutex,out first)) {
        if(!first){MessageBox.Show("Тихий микшер уже запущен.","Тихий микшер");return;}
        try{using(var mixer=new Mixer())Application.Run(mixer);}
        finally{VolumeRecovery.Finish();}
      }
    }
    static void WebPreview(string file) {
      Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
      using(var m=new Mixer(true){ShowInTaskbar=false,Opacity=0}){
        m.Shown+=delegate{m.StartWeb(file);};
        Application.Run(m);
      }
    }
    static void Preview(string file) {
      Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
      using(var m=new Mixer(true){ShowInTaskbar=false,Opacity=0}) {
        m.Shown+=delegate{
          m.MockPreview();m.PerformLayout();
          if(m.PreviewMeterValue!=64) throw new InvalidOperationException("Preview meter did not update");
          using(var b=new Bitmap(m.Size.Width,m.Size.Height)) {
            m.DrawToBitmap(b,new Rectangle(Point.Empty,b.Size));
            b.Save(file,System.Drawing.Imaging.ImageFormat.Png);
          }
          m.BeginInvoke((MethodInvoker)delegate{m.Close();});
        };
        Application.Run(m);
      }
    }
  }

  sealed class Gate {
    public double Floor=.25, Threshold=-38, Factor=1;
    public long HoldMs=210, LastSpeech=long.MinValue/2, SpeechSince=-1;
    public bool Speech, Smooth;
    public static double FloorFromPercent(int percent) { return 1-Math.Max(0,Math.Min(100,percent))/100.0; }
    public void Tick(float rms, long ms, double dt) {
      if(rms>0 && 20*Math.Log10(rms) >= Threshold) LastSpeech=ms;
      Speech=ms-LastSpeech<=HoldMs+(Smooth?170:0);
      if(Speech){if(SpeechSince<0)SpeechSince=ms;}else SpeechSince=-1;
      double target=Speech?Floor:1;
      double tau=target<Factor?42:Smooth?160:60;
      Factor=target+(Factor-target)*Math.Exp(-Math.Max(1,dt)/tau);
      if(Math.Abs(Factor-target)<.008) Factor=target;
    }
  }

  sealed class MixPrefs {
    public int Amount=75, Threshold=-38, Profile=0, HotMods=3, HotKey=(int)Keys.F9;
    public bool Smooth, Filter=true, LimitMode=true;
    public bool PeakGuardEnabled, TourSeen, English;
    public bool AutoUpdate=true;
    public readonly HashSet<string> PeakApps=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public bool GuardsPeaks(string app){return PeakGuardEnabled&&PeakApps.Contains(app)&&!Excluded.Contains(app);}
    public int GlobalCap=65;
    public readonly Dictionary<string,int> Caps=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
    public readonly HashSet<string> Excluded=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public readonly HashSet<string> Pinned=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public string Device="";
    public readonly HashSet<string> Selected=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string,int> Custom=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
    public static string DefaultPath { get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QuietMix","settings-v1.txt");} }
    public static string ProfilePath(int index){return index==0?DefaultPath:Path.Combine(Path.GetDirectoryName(DefaultPath),"profile-"+index+".txt");}
    public static bool ValidKey(int k){return k>=(int)Keys.F1&&k<=(int)Keys.F11 || k>=(int)Keys.D0&&k<=(int)Keys.D9;}
    static string Encode(string s){return Convert.ToBase64String(Encoding.UTF8.GetBytes(s));}
    static string Decode(string s){return Encoding.UTF8.GetString(Convert.FromBase64String(s));}
    public int Percent(string app){int custom;return Custom.TryGetValue(app,out custom)?custom:Amount;}
    public static double Factor(double envelope,int percent){return 1-(1-envelope)*(1-Gate.FloorFromPercent(percent));}
    public static MixPrefs Load(string path){
      var x=new MixPrefs();
      if(!File.Exists(path))return x;
      if(new FileInfo(path).Length>262144)throw new IOException("Файл настроек слишком большой");
      foreach(string line in File.ReadAllLines(path,Encoding.UTF8)){
        try {
          var p=line.Split('|');int v;
          if(p.Length==2&&p[0]=="amount"&&int.TryParse(p[1],out v)) x.Amount=Math.Max(0,Math.Min(100,v));
          if(p.Length==2&&p[0]=="threshold"&&int.TryParse(p[1],out v))x.Threshold=Math.Max(-60,Math.Min(-15,v));
          if(p.Length==2&&p[0]=="mic")x.Device=Decode(p[1]);
          if(p.Length==2&&p[0]=="profile"&&int.TryParse(p[1],out v)) x.Profile=Math.Max(0,Math.Min(3,v));
          if(p.Length==2&&p[0]=="hotmods"&&int.TryParse(p[1],out v)&&(v==3||v==5||v==6||v==7))x.HotMods=v;
          if(p.Length==2&&p[0]=="hotkey"&&int.TryParse(p[1],out v)&&ValidKey(v))x.HotKey=v;
          if(p.Length==2&&p[0]=="smooth")x.Smooth=p[1]=="1";
          if(p.Length==2&&p[0]=="filter")x.Filter=p[1]!="0";
          if(p.Length==2&&p[0]=="limitmode")x.LimitMode=p[1]!="0";
          if(p.Length==2&&p[0]=="tourseen")x.TourSeen=p[1]=="1";
          if(p.Length==2&&p[0]=="autoUpdate")x.AutoUpdate=p[1]!="0";
          if(p.Length==2&&p[0]=="language")x.English=p[1]=="en";
          if(p.Length==2&&p[0]=="peakguard")x.PeakGuardEnabled=p[1]=="1";
          if(p.Length==2&&p[0]=="peakapp"){var k=Decode(p[1]);if(k.Length>0&&k.Length<=255&&x.PeakApps.Count<64)x.PeakApps.Add(k);}
          if(p.Length==2&&p[0]=="globalcap"&&int.TryParse(p[1],out v))x.GlobalCap=Math.Max(0,Math.Min(100,v));
          if(p.Length==2&&p[0]=="pinned"){var k=Decode(p[1]);if(k.Length>0&&k.Length<=255&&x.Pinned.Count<64)x.Pinned.Add(k);}
          if(p.Length==2&&p[0]=="excluded"){var k=Decode(p[1]);if(k.Length>0)x.Excluded.Add(k);}
          if(p.Length==3&&p[0]=="cap"&&int.TryParse(p[2],out v)){var k=Decode(p[1]);if(k.Length>0)x.Caps[k]=Math.Max(0,Math.Min(100,v));}
          if(p.Length==2&&p[0]=="selected"){var s=Decode(p[1]);if(s.Length>0)x.Selected.Add(s);}
          if(p.Length==3&&p[0]=="app"&&int.TryParse(p[2],out v)){
            var s=Decode(p[1]);if(s.Length>0)x.Custom[s]=Math.Max(0,Math.Min(100,v));
          }
        } catch(FormatException){}
      }
      return x;
    }
    public void Save(string path){
      Directory.CreateDirectory(Path.GetDirectoryName(path));
      string temp=path+"."+Guid.NewGuid().ToString("N")+".new";
      var lines=new List<string>{"amount|"+Amount,"threshold|"+Threshold,"mic|"+Encode(Device),"profile|"+Profile,"hotmods|"+HotMods,"hotkey|"+HotKey,"smooth|"+(Smooth?1:0),"filter|"+(Filter?1:0)};
      lines.Add("tourseen|"+(TourSeen?1:0));
      lines.Add("language|"+(English?"en":"ru"));
      lines.Add("autoUpdate|"+(AutoUpdate?"1":"0"));
      lines.Add("peakguard|"+(PeakGuardEnabled?1:0));
      lines.AddRange(PeakApps.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).Select(x=>"peakapp|"+Encode(x)));
      lines.Add("limitmode|"+(LimitMode?1:0));lines.Add("globalcap|"+GlobalCap);
      lines.AddRange(Pinned.OrderBy(x=>x).Select(x=>"pinned|"+Encode(x)));
      lines.AddRange(Excluded.OrderBy(x=>x).Select(x=>"excluded|"+Encode(x)));
      lines.AddRange(Caps.OrderBy(x=>x.Key).Select(x=>"cap|"+Encode(x.Key)+"|"+x.Value));
      lines.AddRange(Selected.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).Select(x=>"selected|"+Encode(x)));
      lines.AddRange(Custom.OrderBy(x=>x.Key,StringComparer.OrdinalIgnoreCase).Select(x=>"app|"+Encode(x.Key)+"|"+x.Value));
      try {
        File.WriteAllLines(temp,lines,Encoding.UTF8);
        if(File.Exists(path)) File.Replace(temp,path,null);
        else File.Move(temp,path);
      } finally { if(File.Exists(temp))File.Delete(temp); }
    }
  }

  static class Presets {
    public static MixPrefs Create(int index){
      var x=new MixPrefs{Amount=index==1?80:index==2?72:65};
      foreach(string name in new[]{"chrome","msedge","firefox","yandex","browser","opera","opera_gx","spotify","yandexmusic","vlc","wmplayer","microsoft.media.player"})
        x.Selected.Add(name);
      if(index==1){
        foreach(string name in new[]{"FlightSimulator","FlightSimulator2024"}){x.Selected.Add(name);x.Custom[name]=30;}
      }
      if(index==1||index==2)x.Custom["discord"]=0;
      if(index==3){x.Selected.Clear();foreach(string n in new[]{"spotify","yandexmusic","vlc","wmplayer","microsoft.media.player"})x.Selected.Add(n);}
      return x;
    }
  }

  sealed class VoiceFilter {
    readonly double[] signal=new double[300], bands=new double[5];
    public bool Candidate(short[] pcm,int n,int rate){
      int stride=Math.Max(1,rate/8000), length=Math.Min(n/stride,signal.Length), hz=rate/stride;
      if(length<120)return false;
      double dc=0,total=0,max=0;
      Array.Clear(bands,0,bands.Length);
      for(int i=0;i<length;i++){
        int sum=0;for(int j=0;j<stride;j++)sum+=pcm[i*stride+j];
        double raw=sum/(32768.0*stride);
        dc+=.15*(raw-dc);
        double v=raw-dc;signal[i]=v;total+=v*v;max=Math.Max(max,Math.Abs(v));
        bands[Math.Min(4,i*5/length)]+=v*v;
      }
      if(total<1e-8||max*max*length>total*24 || bands.Count(x=>x>total*.045)<3)return false;
      int crosses=0;
      for(int i=1;i<length;i++)if((signal[i]>0)!=(signal[i-1]>0))crosses++;
      if(crosses<4||crosses>.34*length)return false;
      double best=0;
      for(int lag=hz/440;lag<=hz/78&&lag<length/2;lag++){
        double cross=0,a=0,b=0;
        for(int i=lag;i<length;i++){
          double u=signal[i],v=signal[i-lag];cross+=u*v;a+=u*u;b+=v*v;
        }
        if(a*b>1e-12)best=Math.Max(best,cross/Math.Sqrt(a*b));
      }
      return best>.55;
    }
  }

  sealed class VoiceLatch {
    long last=-1000;int hits;
    public float Accept(float voiced,int frames,long now){
      if(frames==0)return 0;
      if(now-last>110)hits=0;
      last=now;hits=Math.Min(2,hits+frames);
      return hits>=2?voiced:0;
    }
  }

  sealed class Calibration {
    readonly List<double> quiet=new List<double>(), voice=new List<double>();
    public const long QuietMs=2000, TotalMs=5300;
    public void Add(long ms,double db){
      if(ms>=250 && ms<QuietMs) quiet.Add(db);
      if(ms>=QuietMs+330 && ms<TotalMs) voice.Add(db);
    }
    static double Percentile(List<double> data,double p){
      data.Sort();return data[(int)((data.Count-1)*p)];
    }
    public bool TryThreshold(out int threshold){
      threshold=0;
      if(quiet.Count<20 || voice.Count<20)return false;
      double noise=Percentile(quiet,.85), signal=Percentile(voice,.78);
      if(signal-noise<9)return false;
      int candidate=Math.Max(-60,Math.Min(-15,(int)Math.Round(noise+(signal-noise)*.5)));
      if(candidate<noise+3||candidate>signal-3)return false;
      threshold=candidate;return true;
    }
  }

  // Reactive session metering only; not a look-ahead PCM brick-wall limiter.
  sealed class PeakGuard {
    const float Ceiling=.63f;
    const int Hold=420,Release=650;
    float gain=1f, dip=1f;
    long holdUntil;
    public float Update(float peak,long now){
      if(!Single.IsNaN(peak)&&!Single.IsInfinity(peak)&&peak>Ceiling+.015f&&peak<=1f){
        var requested=Ceiling/peak;
        dip=Math.Min(gain,requested);
        gain=dip;holdUntil=now+Hold;
      }else if(now>holdUntil){
        var progress=Math.Min(1f,(now-holdUntil)/(float)Release);
        gain=dip+(1f-dip)*progress;
      }
      return gain;
    }
    public void Reset(){gain=dip=1f;holdUntil=0;}
  }

  sealed class CapLevel {
    public readonly PeakGuard Peaks=new PeakGuard();
    public float Baseline, LastWritten;
    public bool Owned;
    public float? Target(float current,int limit,bool selected,out bool ownsAfter,float peakGain=1f){
      if(Owned&&Math.Abs(current-LastWritten)>.003f)Owned=false;
      if(!Owned)Baseline=current;
      var cap=selected?Math.Min(Baseline,limit/100f)*Math.Max(0f,Math.Min(1f,peakGain)):Baseline;
      ownsAfter=cap<Baseline-.001f;
      if(Math.Abs(current-cap)<=.001f){
        if(!ownsAfter)Owned=false;
        return null;
      }
      return cap;
    }
    public void Wrote(float value,bool ownsAfter){LastWritten=value;Owned=ownsAfter;}
  }

  sealed class Level {
    public float Baseline, LastWritten;
    public bool Owns, Ignore;
    public float? Target(float current, double factor, bool selected) {
      if(Owns && Math.Abs(current-LastWritten)>.012f) { Owns=false; Ignore=true; }
      if(!selected || factor>=.999) {
        Ignore=false;
        // Keep ownership until the original volume has actually been written.
        return Owns ? (float?)Baseline : null;
      }
      if(Ignore) return null;
      if(!Owns) Baseline=current;
      float next=(float)(Baseline*factor);
      if(next==0 ? current==0 : Math.Abs(current-next)<.006f) return null;
      return next;
    }
    public void Wrote(float value, bool ducking) { Owns=ducking; LastWritten=value; }
  }

  [StructLayout(LayoutKind.Sequential, Pack=2)] struct WaveFormat {
    public ushort Format, Channels;
    public uint Rate, BytesPerSecond;
    public ushort Block, Bits, Extra;
  }
  [StructLayout(LayoutKind.Sequential)] struct WaveHeader {
    public IntPtr Data;
    public uint Length, Recorded;
    public UIntPtr User;
    public uint Flags, Loops;
    public IntPtr Next;
    public UIntPtr Reserved;
  }
  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] struct WaveCaps {
    public ushort Manufacturer, Product;
    public uint Driver;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Name;
    public uint Formats;
    public ushort Channels, Reserved;
  }
  sealed class MicChoice {
    public int Id; public string Text;
    public override string ToString(){return Text;}
  }
  sealed class Mic : IDisposable {
    [DllImport("winmm.dll")] static extern uint waveInGetNumDevs();
    [DllImport("winmm.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint waveInGetDevCapsW(UIntPtr id,out WaveCaps c,uint bytes);
    [DllImport("winmm.dll")] static extern uint waveInOpen(out IntPtr h,uint id,ref WaveFormat fmt,IntPtr cb,IntPtr instance,uint flags);
    [DllImport("winmm.dll")] static extern uint waveInPrepareHeader(IntPtr h,IntPtr header,uint bytes);
    [DllImport("winmm.dll")] static extern uint waveInUnprepareHeader(IntPtr h,IntPtr header,uint bytes);
    [DllImport("winmm.dll")] static extern uint waveInAddBuffer(IntPtr h,IntPtr header,uint bytes);
    [DllImport("winmm.dll")] static extern uint waveInStart(IntPtr h);
    [DllImport("winmm.dll")] static extern uint waveInReset(IntPtr h);
    [DllImport("winmm.dll")] static extern uint waveInClose(IntPtr h);
    static readonly uint HSize=(uint)Marshal.SizeOf(typeof(WaveHeader));
    sealed class Buffer {public IntPtr Header,Data;public bool Prepared;}
    readonly List<Buffer> buffers=new List<Buffer>();
    IntPtr handle;
    short[] samples;
    int sampleRate;
    readonly VoiceFilter classifier=new VoiceFilter();
    public static List<MicChoice> Devices() {
      var result=new List<MicChoice>();
      result.Add(new MicChoice{Id=-1,Text="По умолчанию в Windows"});
      for(uint i=0;i<waveInGetNumDevs();i++){
        WaveCaps c;
        if(waveInGetDevCapsW((UIntPtr)i,out c,(uint)Marshal.SizeOf(typeof(WaveCaps)))==0)
          result.Add(new MicChoice{Id=(int)i,Text=c.Name});
      }
      return result;
    }
    static void Check(uint code,string step) {
      if(code!=0) throw new InvalidOperationException(step+" (код Windows "+code+"). Проверь микрофон и разрешение для классических приложений.");
    }
    public Mic(int device) {
      uint result=0;
      uint selectedRate=0;
      foreach(uint rate in new uint[]{48000,44100,16000}) {
        var fmt=new WaveFormat{Format=1,Channels=1,Rate=rate,BytesPerSecond=rate*2,Block=2,Bits=16,Extra=0};
        result=waveInOpen(out handle,unchecked((uint)device), ref fmt,IntPtr.Zero,IntPtr.Zero,0);
        if(result==0){ selectedRate=rate; break; }
        handle=IntPtr.Zero;
      }
      Check(result,"Не удалось открыть выбранный микрофон");
      try {
        sampleRate=(int)selectedRate;
        int n=(int)(selectedRate*25/1000);
        samples=new short[n];
        for(int i=0;i<5;i++){
          var b=new Buffer(); buffers.Add(b);
          b.Data=Marshal.AllocHGlobal(n*2);
          b.Header=Marshal.AllocHGlobal((int)HSize);
          Marshal.StructureToPtr(new WaveHeader{Data=b.Data,Length=(uint)(n*2)},b.Header,false);
          Check(waveInPrepareHeader(handle,b.Header,HSize),"Подготовка микрофона");
          b.Prepared=true;
          Check(waveInAddBuffer(handle,b.Header,HSize),"Запуск буфера микрофона");
        }
        Check(waveInStart(handle),"Запуск микрофона");
      } catch {Dispose(); throw;}
    }
    public bool Poll(out float rms,out float voiced,out int frames,bool classify,int thresholdDb) {
      rms=voiced=0;frames=0;bool received=false;
      double cutoff=Math.Pow(10,thresholdDb/20.0);
      foreach(var b in buffers) {
        var header=(WaveHeader)Marshal.PtrToStructure(b.Header,typeof(WaveHeader));
        if((header.Flags&1)==0) continue;
        int n=Math.Min(samples.Length,(int)(header.Recorded/2));
        if(n>0) {
          Marshal.Copy(b.Data,samples,0,n);
          double sum=0;
          for(int i=0;i<n;i++){double f=samples[i]/32768.0; sum+=f*f;}
          float power=(float)Math.Sqrt(sum/n);
          rms=Math.Max(rms,power);
          if(classify&&power>=cutoff&&classifier.Candidate(samples,n,sampleRate)){voiced=Math.Max(voiced,power);frames++;}
          Array.Clear(samples,0,n);
          received=true;
        }
        header.Recorded=0;
        Marshal.StructureToPtr(header,b.Header,false);
        Check(waveInAddBuffer(handle,b.Header,HSize),"Микрофон отключился");
      }
      return received;
    }
    public void Dispose() {
      if(handle!=IntPtr.Zero) waveInReset(handle);
      foreach(var b in buffers) {
        bool canFree=!b.Prepared || (handle!=IntPtr.Zero && waveInUnprepareHeader(handle,b.Header,HSize)==0);
        if(canFree) {
          if(b.Header!=IntPtr.Zero) Marshal.FreeHGlobal(b.Header);
          if(b.Data!=IntPtr.Zero) Marshal.FreeHGlobal(b.Data);
        }
      }
      buffers.Clear();
      if(handle!=IntPtr.Zero){waveInClose(handle);handle=IntPtr.Zero;}
    }
  }

  [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator {}
  [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IDevices {
    [PreserveSig] int EnumAudioEndpoints(int flow,uint mask,out IDeviceCollection collection);
    [PreserveSig] int GetDefaultAudioEndpoint(int flow,int role,out IDevice dev);
  }
  [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IDeviceCollection {
    [PreserveSig] int GetCount(out uint count);
    [PreserveSig] int Item(uint index,out IDevice dev);
  }
  [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IDevice {
    [PreserveSig] int Activate(ref Guid iid, uint clsctx, IntPtr param, [MarshalAs(UnmanagedType.IUnknown)] out object value);
    [PreserveSig] int OpenPropertyStore(uint flags,out IntPtr props);
    [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
  }
  [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IManager {
    [PreserveSig] int GetAudioSessionControl(ref Guid id,uint flags,out IntPtr session);
    [PreserveSig] int GetSimpleAudioVolume(ref Guid id,uint flags,out IntPtr volume);
    [PreserveSig] int GetSessionEnumerator(out ISessions sessions);
  }
  [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface ISessions {
    [PreserveSig] int GetCount(out int n);
    [PreserveSig] int GetSession(int i,out IControl ctl);
  }
  [ComImport,Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IControl {
    [PreserveSig] int GetState(out int state);
  }
  [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IControl2 {
    [PreserveSig] int GetState(out int state);
    [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)]out string text);
    [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)]string text,ref Guid context);
    [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)]out string text);
    [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)]string text,ref Guid context);
    [PreserveSig] int GetGroupingParam(out Guid group);
    [PreserveSig] int SetGroupingParam(ref Guid group,ref Guid context);
    [PreserveSig] int RegisterAudioSessionNotification(IntPtr events);
    [PreserveSig] int UnregisterAudioSessionNotification(IntPtr events);
    [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)]out string id);
    [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)]out string id);
    [PreserveSig] int GetProcessId(out uint pid);
    [PreserveSig] int IsSystemSoundsSession();
  }
  [ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IVolume {
    [PreserveSig] int SetMasterVolume(float level,ref Guid context);
    [PreserveSig] int GetMasterVolume(out float level);
  }
  [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface ISessionMeter {
    [PreserveSig] int GetPeakValue(out float peak);
  }
  sealed class Session : IDisposable {
    ISessionMeter meter;
    bool meterChecked;
    public float Peak(){
      try{
        if(!meterChecked){meterChecked=true;meter=Control as ISessionMeter;}
        float result;
        if(meter!=null&&meter.GetPeakValue(out result)>=0)return result;
      }catch(COMException){}catch(InvalidComObjectException){}
      return 0f;
    }
    public string Key,Name; public uint Pid; public IControl Control; public IVolume Volume;
    public bool IsActive(){int state;return Control!=null&&Control.GetState(out state)>=0&&state==1;}
    public void Dispose(){Sound.Drop(Control);Control=null;Volume=null;meter=null;}
  }
  // Windows retains session volume after a forced process stop. This companion
  // only restores volumes QuietMix owned, and only after its private pipe closes.
  static class VolumeRecovery {
    internal const string InstanceMutex="Local\\QuietMix.SingleInstance";
    static Process worker;
    static StreamWriter pipe;
    static readonly HashSet<string> tracked=new HashSet<string>(StringComparer.Ordinal);
    static readonly Stopwatch retry=Stopwatch.StartNew();
    static long retryAt;

    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static readonly Guid Context=Guid.NewGuid();
    sealed class Entry {public float Base, Before, After;}
    static bool Start(){
      try{
        var dir=Path.Combine(Path.GetDirectoryName(MixPrefs.DefaultPath),"AudioRecovery");
        Directory.CreateDirectory(dir);
        var source=Application.ExecutablePath;
        var helper=Path.Combine(dir,"QuietMix.AudioRestore.exe");
        // Refresh from this exact build, never execute a previously saved helper.
        File.Copy(source,helper,true);
        worker=Process.Start(new ProcessStartInfo(helper,"--restore-audio-on-exit"){
          UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardInput=true,
          WorkingDirectory=dir
        });
        if(worker==null)return false;
        pipe=worker.StandardInput;
        return true;
      }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.ComponentModel.Win32Exception){}
      Finish();return false;
    }
    static string Key(Session s){return Convert.ToBase64String(Encoding.UTF8.GetBytes(s.Key));}
    static bool Send(string line){
      try{pipe.WriteLine(line);pipe.Flush();return true;}catch(IOException){}catch(ObjectDisposedException){}
      Finish();return false;
    }
    public static bool Record(Session s,float baseline,float before,float after){
      if(pipe==null&&(retry.ElapsedMilliseconds<retryAt||!Start()))return false;
      var key=Key(s);
      if(!Send(key+" "+baseline.ToString("R",Inv)+" "+before.ToString("R",Inv)+" "+after.ToString("R",Inv)))return false;
      tracked.Add(key);return true;
    }
    public static void Forget(Session s){
      if(pipe==null||tracked.Count==0)return;
      var key=Key(s);
      if(tracked.Remove(key))Send(key);
    }
    public static void Finish(bool wait=false){
      var input=pipe;pipe=null;
      var p=worker;worker=null;
      tracked.Clear();retryAt=retry.ElapsedMilliseconds+1200;
      if(input!=null)try{input.Dispose();}catch(IOException){}
      if(p!=null){if(wait)p.WaitForExit(4500);p.Dispose();}
    }
    static bool Value(string s,out float f){return float.TryParse(s,NumberStyles.Float,Inv,out f)&&f>=0&&f<=1;}
    public static void Run(){
      var owned=new Dictionary<string,Entry>(StringComparer.Ordinal);
      string line;
      while((line=Console.ReadLine())!=null){
        if(line.Length>16384)continue;
        var parts=line.Split(' ');
        if(parts.Length==1){owned.Remove(parts[0]);continue;}
        float b,c,n;
        if(parts.Length==4&&Value(parts[1],out b)&&Value(parts[2],out c)&&Value(parts[3],out n)&&(owned.Count<4096||owned.ContainsKey(parts[0])))
          owned[parts[0]]=new Entry{Base=b,Before=c,After=n};
      }
      if(owned.Count==0)return;
      using(var mutex=new System.Threading.Mutex(false,InstanceMutex)){
        bool acquired=false;
        try{
          try{acquired=mutex.WaitOne(1200);}catch(System.Threading.AbandonedMutexException){acquired=true;}
          if(!acquired)return;
          List<Session> sessions;
          try{sessions=Sound.List();}catch(COMException){return;}
          try{
            foreach(var s in sessions)try{
              Entry e;float now;
              if(!owned.TryGetValue(Key(s),out e)||s.Volume.GetMasterVolume(out now)<0)continue;
              const float near=.002f;
              if(Math.Abs(now-e.Base)>near&&(Math.Abs(now-e.After)<=near||Math.Abs(now-e.Before)<=near)){
                var ctx=Context;s.Volume.SetMasterVolume(e.Base,ref ctx);
              }
            }catch(COMException){}catch(InvalidComObjectException){}
          }finally{foreach(var s in sessions)s.Dispose();}
        }finally{if(acquired)mutex.ReleaseMutex();}
      }
    }
  }

  static class Sound {
    static readonly Guid Context=Guid.NewGuid();
    public static void Drop(object o){if(o!=null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o);}
    static void Check(int hr){if(hr<0) Marshal.ThrowExceptionForHR(hr);}
    public static List<Session> List(bool includeSelf=false) {
      var list=new List<Session>();
      IDevices devices=null;
      IDeviceCollection collection=null;
      try {
        devices=(IDevices)new MMDeviceEnumerator();
        Check(devices.EnumAudioEndpoints(0,1,out collection));
        uint n; Check(collection.GetCount(out n));
        int self=Process.GetCurrentProcess().Id;
        for(uint i=0;i<n;i++) {
          IDevice dev=null; object mgr=null; ISessions ss=null;
          try {
            string deviceId;
            Check(collection.Item(i,out dev));
            Check(dev.GetId(out deviceId));
            Guid iid=typeof(IManager).GUID;
            Check(dev.Activate(ref iid,23,IntPtr.Zero,out mgr));
            Check(((IManager)mgr).GetSessionEnumerator(out ss));
            int count; Check(ss.GetCount(out count));
            for(int j=0;j<count;j++) {
              IControl ctl=null;
              try {
                if(ss.GetSession(j,out ctl)<0 || ctl==null) continue;
                var c=ctl as IControl2; var vol=ctl as IVolume;
                uint pid; int state; string key;
                if(c==null || vol==null || c.GetState(out state)<0 || state==2 ||
                  c.IsSystemSoundsSession()==0 || c.GetProcessId(out pid)<0 || pid==0 || (!includeSelf && pid==self) ||
                  c.GetSessionInstanceIdentifier(out key)<0 || String.IsNullOrEmpty(key)) continue;
                string name;
                try {using(var p=Process.GetProcessById((int)pid)) name=p.ProcessName;}
                catch(ArgumentException) {continue;}
                catch(InvalidOperationException) {continue;}
                list.Add(new Session{Key=deviceId+"|"+key,Name=name,Pid=pid,Control=ctl,Volume=vol});
                ctl=null;
              } finally {Drop(ctl);}
            }
          } catch(COMException) {
            if(n==1) throw;
          } finally {Drop(ss);Drop(mgr);Drop(dev);}
        }
        return list;
      } catch {foreach(var s in list)s.Dispose();throw;}
      finally {Drop(collection);Drop(devices);}
    }
    public static void Apply(Session s,Level level,double factor,bool selected) {
      float current;
      if(s.Volume.GetMasterVolume(out current)<0) return;
      var val=level.Target(current,factor,selected);
      if(!val.HasValue){if(!level.Owns)VolumeRecovery.Forget(s);return;}
      Guid id=Context;
      bool wasDucking=selected && factor<.999;
      float next=Math.Max(0,Math.Min(1,val.Value));
      if(wasDucking&&!VolumeRecovery.Record(s,level.Baseline,current,next))return;
      if(s.Volume.SetMasterVolume(next,ref id)>=0){
        level.Wrote(next,wasDucking);
        if(!wasDucking)VolumeRecovery.Forget(s);
      }

    }
  }


  sealed class Appearance {
    public int Kind, Ring;
    public bool Grid=true,Glow=true,Glass=true,Pet=true;
    public Color Canvas=Color.FromArgb(232,239,250), Card=Color.White, Accent=Color.FromArgb(44,91,206);
    public readonly List<string> Order=new List<string>();
    public static readonly string[] Names={"Gravity","Pulse","Eclipse","Своя тема"};
    public static string DefaultPath {get{return Path.Combine(Path.GetDirectoryName(MixPrefs.DefaultPath),"appearance-v1.txt");}}
    public static Appearance Preset(int n){
      var a=new Appearance{Kind=n,Ring=n};
      if(n==1){a.Canvas=Color.FromArgb(12,21,17);a.Card=Color.FromArgb(23,39,30);a.Accent=Color.FromArgb(171,239,124);}
      if(n==2){a.Canvas=Color.Black;a.Card=Color.FromArgb(22,22,22);a.Accent=Color.FromArgb(137,196,255);}
      return a;
    }
    public bool IsDark { get {return Theme.Lum(Card)<.22;} }
    public Appearance WithPalette(bool dark){
      var a=Copy();
      var palette=Preset(dark?2:0);
      if(!dark&&!IsDark)return a;
      a.Kind=palette.Kind;a.Canvas=palette.Canvas;a.Card=palette.Card;a.Accent=palette.Accent;
      return a;
    }
    public Appearance Copy(){
      var a=new Appearance{Kind=Kind,Ring=Ring,Grid=Grid,Glow=Glow,Glass=Glass,Pet=Pet,Canvas=Canvas,Card=Card,Accent=Accent};a.Order.AddRange(Order);return a;
    }
    public static Appearance Load(string path){
      if(!File.Exists(path))return Preset(0);
      if(new FileInfo(path).Length>262144)throw new IOException("Appearance file too large");
      var v=File.ReadAllLines(path,Encoding.UTF8);
      int n,r,bg,card,ac;
      if(v.Length<7||!int.TryParse(v[0],out n)||n<0||n>3||!int.TryParse(v[1],out r)||r<0||r>2||
        !int.TryParse(v[4],out bg)||!int.TryParse(v[5],out card)||!int.TryParse(v[6],out ac))return Preset(0);
      var a=new Appearance{Kind=n,Ring=r,Grid=v[2]=="1",Glow=v[3]=="1",Canvas=Opaque(bg),Card=Opaque(card),Accent=Opaque(ac),Glass=v.Length<8||v[7]=="1",Pet=v.Length<9||v[8]=="1"};
      foreach(var row in v.Skip(9))try{var key=Encoding.UTF8.GetString(Convert.FromBase64String(row));if(key.Length>0&&!a.Order.Contains(key,StringComparer.OrdinalIgnoreCase))a.Order.Add(key);}catch(FormatException){}
      return a;
    }
    static Color Opaque(int v){Color c=Color.FromArgb(v);return Color.FromArgb(c.R,c.G,c.B);}
    public void Save(string path){
      Directory.CreateDirectory(Path.GetDirectoryName(path));
      string temp=path+"."+Guid.NewGuid().ToString("N")+".new";
      try{
        File.WriteAllLines(temp,new[]{Kind.ToString(),Ring.ToString(),Grid?"1":"0",Glow?"1":"0",Canvas.ToArgb().ToString(),Card.ToArgb().ToString(),Accent.ToArgb().ToString(),Glass?"1":"0",Pet?"1":"0"}.Concat(Order.Select(k=>Convert.ToBase64String(Encoding.UTF8.GetBytes(k)))),Encoding.UTF8);
        if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
      }finally{if(File.Exists(temp))File.Delete(temp);}
    }
  }

  static class Theme {
    public static Appearance View=Appearance.Preset(0);
    public static Color Mix(Color a,Color b,double x){return Color.FromArgb((int)(a.R+(b.R-a.R)*x),(int)(a.G+(b.G-a.G)*x),(int)(a.B+(b.B-a.B)*x));}
    static double Linear(double c){c/=255;return c<=.04045?c/12.92:Math.Pow((c+.055)/1.055,2.4);}
    public static double Lum(Color c){return .2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);}
    public static double Contrast(Color a,Color b){double x=Lum(a),y=Lum(b);return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);}
    public static Color Ink(Color c){return Contrast(Color.White,c)>Contrast(Color.FromArgb(12,17,28),c)?Color.White:Color.FromArgb(12,17,28);}
    public static Color Readable(Color c,Color back){for(int i=0;i<16&&Contrast(c,back)<4.5;i++)c=Mix(c,Ink(back),.17);return c;}
    public static Color Bg{get{return View.Canvas;}} public static Color Panel{get{return View.Card;}}
    public static Color Field{get{return Mix(Bg,Panel,.65);}}
    public static Color Border{get{return Mix(Panel,Ink(Panel),.18);}}
    public static Color Text{get{return Ink(Panel);}}
    public static Color Muted{get{return Readable(Mix(Text,Panel,.30),Panel);}}
    public static Color Blue{get{return Readable(View.Accent,Panel);}}
    public static Color BlueDark{get{return Mix(Panel,Blue,.15);}}
    public static Color DarkInk{get{return Ink(Blue);}}
    public static Color Mint{get{return Readable(Lum(Panel)>.35?Color.FromArgb(16,123,95):Color.FromArgb(119,242,196),Panel);}}
    public static Color MintDark{get{return Mix(Panel,Mint,.14);}}
    public static Font Font(float size,bool bold=false){return new Font("Segoe UI",size,bold?FontStyle.Bold:FontStyle.Regular);}
    public static GraphicsPath Round(RectangleF r,float q){
      var p=new GraphicsPath();
      float d=Math.Min(Math.Min(r.Width,r.Height),q*2);
      if(d<1){p.AddRectangle(r);return p;}
      p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);
      p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
    }
  }

  sealed class GlassButton:Button {
    bool hover, down;
    public GlassButton(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;down=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);down=e.Button==MouseButtons.Left;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);down=false;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Parent==null?Theme.Bg:Parent.BackColor);
      if(Width<4||Height<4)return;
      var b=new RectangleF(1,1,Width-3,Height-3);
      using(var p=Theme.Round(b,b.Height/2)){
        bool high=BackColor.ToArgb()==Theme.Blue.ToArgb();
        if(Theme.View.Glass){
          var src=high?Theme.Blue:Theme.Mix(BackColor,Theme.Bg,.21);
          float add=high?.18f:.52f;
          var top=Theme.Mix(src,Color.White,add);
          var bot=Theme.Mix(src,Theme.View.Accent,down?.42:hover?.27:.11);
          using(var fill=new LinearGradientBrush(b,top,bot,101f))g.FillPath(fill,p);
          using(var under=new Pen(Color.FromArgb(high?130:163,Color.White),1.2f))g.DrawPath(under,p);
          using(var edge=new Pen(Color.FromArgb(110,Theme.Border),1f)){
            var rim=RectangleF.Inflate(b,-1.7f,-1.7f);
            using(var inner=Theme.Round(rim,rim.Height/2))g.DrawPath(edge,inner);
          }
        }else using(var solid=new SolidBrush(hover?Theme.BlueDark:BackColor))g.FillPath(solid,p);
      }
      var ink=Enabled?ForeColor:Theme.Muted;
      TextRenderer.DrawText(g,Text,Font,ClientRectangle,ink,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
      if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(ClientRectangle,-5,-5),Theme.Blue,Theme.Panel);
    }
  }

  sealed class GlassSwitch:CheckBox {
    bool hover;
    public GlassSwitch(){SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);Cursor=Cursors.Hand;AutoSize=false;}
    public override Size GetPreferredSize(Size proposed){
      return new Size(41+(Text.Length==0?0:TextRenderer.MeasureText(Text,Font).Width+10),Math.Max(25,Font.Height+7));
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
    protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Parent==null?Theme.Bg:Parent.BackColor);
      if(Width<38||Height<19)return;
      int cy=Height/2-10, w=37;
      var track=new RectangleF(1,cy,w,20);
      bool light=Theme.Lum(Theme.Panel)>.22;
      var green=light?Color.FromArgb(43,182,93):Color.FromArgb(51,185,108);
      var fill=Checked?green:Theme.Mix(Theme.Panel,Theme.Text,hover?.24:.18);
      if(!Enabled)fill=Theme.Mix(fill,Theme.Panel,.5);
      using(var p=Theme.Round(track,10))
      using(var b=new LinearGradientBrush(track,Theme.Mix(fill,Color.White,Theme.View.Glass?.20:0),fill,90f))g.FillPath(b,p);
      int x=Checked?21:3;
      using(var shade=new SolidBrush(Color.FromArgb(65,0,20,30)))g.FillEllipse(shade,x-1,cy+3,17,17);
      using(var thumb=new SolidBrush(Color.White))g.FillEllipse(thumb,x,cy+2,15,15);
      if(Text.Length>0)TextRenderer.DrawText(g,Text,Font,new Rectangle(45,0,Math.Max(1,Width-45),Height),Enabled?ForeColor:Theme.Muted,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
      if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(0,0,Width,Height),Theme.Blue,Theme.Panel);
    }
  }

  sealed class MeterMotion {
    public double Level, Peak;
    int hold;
    public void Add(int raw){
      raw=Math.Max(0,Math.Min(100,raw));
      Level+=(raw-Level)*(raw>Level?.43:.20);
      if(Math.Abs(raw-Level)<.15)Level=raw;
      if(raw>=Peak){Peak=raw;hold=17;}
      else if(hold>0)hold--;
      else Peak=Math.Max(Level,Peak-3);
    }
    public void Clear(){Peak=Level=0;hold=0;}
  }

  sealed class SignalMeter:Control {
    int value;
    public int Value{get{return value;}set{this.value=Math.Max(0,Math.Min(100,value));Invalidate();}}
    public SignalMeter(){
      SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint,true);
      TabStop=false;AccessibleName="Уровень микрофона";
    }
    protected override void OnPaint(PaintEventArgs e) {
      e.Graphics.Clear(Theme.Panel);
      const int total=24;
      int span=Math.Max(1,Width/total), gap=3;
      for(int i=0;i<total;i++) {
        int x=i*span;
        int w=Math.Max(1,span-gap);
        bool on=(i+1)*100<=value*total;
        using(var b=new SolidBrush(on?(i>20?Color.FromArgb(255,182,89):Theme.Blue):Theme.Border))
          e.Graphics.FillRectangle(b,x,6,w,Math.Max(2,Height-12));
      }
    }
  }

  sealed class SignalHistory:Control {
    readonly int[] ring=new int[64]; int cursor,count;
    public int Threshold;
    static readonly Color Grid=Color.FromArgb(36,39,58);
    public SignalHistory() {
      SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
      TabStop=false;AccessibleName="История уровня микрофона";
    }
    public void Add(int v){ring[cursor]=Math.Max(0,Math.Min(100,v));cursor=(cursor+1)%ring.Length;count=Math.Min(ring.Length,count+1);Invalidate();}
    public void Clear(){if(count==0)return;Array.Clear(ring,0,ring.Length);cursor=count=0;Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;var body=ClientRectangle;g.Clear(Theme.Field);
      if(body.Width<40||body.Height<38)return;
      var graph=new Rectangle(13,9,body.Width-25,body.Height-19);
      g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
      using(var p=new Pen(Grid)){
        for(int i=0;i<5;i++){int y=graph.Top+graph.Height*i/4;g.DrawLine(p,graph.Left,y,graph.Right,y);}
        for(int i=0;i<13;i++){int x=graph.Left+graph.Width*i/12;g.DrawLine(p,x,graph.Top,x,graph.Bottom);}
      }
      int mark=graph.Bottom-graph.Height*Math.Max(0,Math.Min(100,Threshold))/100;
      using(var p=new Pen(Color.FromArgb(160,177,122,52))){p.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;g.DrawLine(p,graph.Left,mark,graph.Right,mark);}
      if(count<2) return;
      var pts=new PointF[ring.Length];
      for(int i=0;i<ring.Length;i++)pts[i]=new PointF(graph.Left+graph.Width*i/(float)(ring.Length-1),graph.Bottom-graph.Height*ring[(cursor+i)%ring.Length]/100f);
      var fill=pts.Concat(new[]{new PointF(graph.Right,graph.Bottom),new PointF(graph.Left,graph.Bottom)}).ToArray();
      using(var b=new System.Drawing.Drawing2D.LinearGradientBrush(graph,Color.FromArgb(64,Theme.Blue),Color.FromArgb(4,Theme.Blue),90f))g.FillPolygon(b,fill);
      using(var p=new Pen(Theme.Blue,2.1f))g.DrawLines(p,pts);
    }
  }

  sealed class RouteCard:Control {
    readonly string title, initials, kind;
    readonly Font nameFont=Theme.Font(10.5f,true), smallFont=Theme.Font(8.5f,true);
    public readonly string Key;
    public event Action<string,string> Edit;
    readonly Button levelButton=new GlassButton();
    readonly GlassSwitch channelSwitch=new GlassSwitch();
    public int Slot;
    public bool CapsMode;
    int? ruleValue;
    public bool Active {get{return Chosen&&(CapsMode?ruleValue!=100:ruleValue!=0);}}
    public Color Channel {
      get{
        Color raw=Slot==0?Color.FromArgb(15,131,102):Slot==1?Color.FromArgb(175,106,35):Slot==2?Theme.View.Accent:Color.FromArgb(145,81,161);
        if(Theme.Lum(Theme.Panel)<.25)raw=Theme.Mix(raw,Color.White,.42);
        return Theme.Readable(raw,Theme.Panel);
      }
    }
    public void RefreshLook(){
      levelButton.BackColor=Theme.Field;
      levelButton.ForeColor=ruleValue.HasValue?Channel:Theme.Muted;
      levelButton.FlatAppearance.BorderColor=Theme.Border;
      levelButton.FlatAppearance.MouseOverBackColor=Theme.BlueDark;
      Invalidate();
    }


    public bool Chosen;
    int volume=-1;
    bool hover;
    public RouteCard(string key,bool chosen){
      Key=key;Chosen=chosen;
      string[] display=Display(key);title=display[0];initials=display[1];kind=display[2];
      Height=82;Margin=new Padding(0,0,0,6);TabStop=true; Cursor=Cursors.Hand;
      SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable,true);
      AccessibleRole=AccessibleRole.CheckButton;AccessibleName=title;
      levelButton.Size=new Size(65,24);levelButton.Top=40;levelButton.FlatStyle=FlatStyle.Flat;
      levelButton.FlatAppearance.BorderColor=Theme.Border;levelButton.FlatAppearance.MouseOverBackColor=Theme.BlueDark;
      levelButton.Font=smallFont;levelButton.BackColor=Theme.Field;levelButton.ForeColor=Theme.Muted;levelButton.Cursor=Cursors.Hand;
      levelButton.Click+=delegate{ChangePercent();};Controls.Add(levelButton);
      channelSwitch.Size=new Size(38,23);channelSwitch.AccessibleName="Приглушать "+title;
      channelSwitch.BackColor=Theme.Field;channelSwitch.Checked=chosen;
      channelSwitch.CheckedChanged+=delegate{if(channelSwitch.Checked!=Chosen)OnClick(EventArgs.Empty);};
      Controls.Add(channelSwitch);
      SetRule(null);
      Accessibility();
    }
    void ChangePercent(){if(Edit!=null)Edit(Key,title);}
    protected override void OnResize(EventArgs e){base.OnResize(e);if(levelButton!=null)levelButton.Left=Math.Max(85,Width-78);if(channelSwitch!=null)channelSwitch.Location=new Point(Math.Max(85,Width-53),9);}
    public void SetChosen(bool value){if(Chosen==value)return;Chosen=value;channelSwitch.Checked=value;Accessibility();Invalidate();}
    public void SetRule(int? rule){
      ruleValue=rule;
      levelButton.Text=rule.HasValue?rule.Value+"%":"Общ.";
      RefreshLook();
      levelButton.AccessibleName="Приглушение: "+title+(rule.HasValue?", на "+rule.Value+" процентов":", общее");
    }
    internal static string[] Display(string key){
      switch(key.ToLowerInvariant()){
        case "flightsimulator":case "flightsimulator2024":return new[]{"Flight Simulator","FS","ИГРА"};
        case "chrome":return new[]{"Google Chrome","CH","БРАУЗЕР"};
        case "msedge":return new[]{"Microsoft Edge","ED","БРАУЗЕР"};
        case "yandex":case "browser":return new[]{"Яндекс Браузер","ЯБ","БРАУЗЕР"};
        case "firefox":return new[]{"Firefox","FX","БРАУЗЕР"};
        case "opera":case "opera_gx":return new[]{"Opera","OP","БРАУЗЕР"};
        case "spotify":return new[]{"Spotify","SP","МУЗЫКА"};
        case "yandexmusic":return new[]{"Яндекс Музыка","ЯМ","МУЗЫКА"};
        case "vlc":return new[]{"VLC Media Player","VL","ПЛЕЕР"};
        case "wmplayer":case "microsoft.media.player":return new[]{"Медиаплеер Windows","MP","ПЛЕЕР"};
        case "discord":return new[]{"Discord","DC","СВЯЗЬ"};
        case "telegram":return new[]{"Telegram","TG","СВЯЗЬ"};
        default:return new[]{key,key.Substring(0,Math.Min(2,key.Length)).ToUpperInvariant(),"ПРИЛОЖЕНИЕ"};
      }
    }
    internal int CurrentVolume{get{return volume;}}
    public void PutLevel(int v){if(v==volume)return;volume=v;Invalidate();Accessibility();}
    void Accessibility(){AccessibleDescription=(Chosen?"Выбрано. ":"Не выбрано. ")+(volume<0?"Громкость недоступна.":"Громкость "+volume+" процентов.");}
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left) Focus();}
    protected override void OnClick(EventArgs e){SetChosen(!Chosen);base.OnClick(e);}
    protected override void OnKeyDown(KeyEventArgs e){if(e.KeyCode==Keys.F2){ChangePercent();e.Handled=true;e.SuppressKeyPress=true;}else if(e.KeyCode==Keys.Space||e.KeyCode==Keys.Enter){OnClick(e);e.Handled=true;e.SuppressKeyPress=true;}else base.OnKeyDown(e);}
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
      var owner=Parent as RouteList;
      if(owner!=null)owner.UnderCard(g,Bounds);else g.Clear(Theme.Mix(Theme.Bg,Theme.Panel,.60));
      var box=new RectangleF(1,1,Math.Max(1,Width-3),Math.Max(1,Height-3));
      var col=Active?Channel:Theme.Muted;
      using(var card=Theme.Round(box,17)){
        var top=Theme.View.Glass?Theme.Mix(Theme.Panel,Color.White,.13):Theme.Panel;
        var bottom=Theme.Mix(Theme.Panel,hover?col:Theme.Bg,Theme.View.Glass?.52:hover?.10:0);
        if(Theme.View.Glass&&owner!=null){
          var saved=g.Save();g.SetClip(card);
          owner.Refract(g,ClientRectangle,Bounds);
          g.Restore(saved);
          bool light=Theme.Lum(Theme.Panel)>.22;
          var tint=light?Color.White:Theme.Panel;
          using(var surface=new LinearGradientBrush(box,Color.FromArgb(light?111:105,tint),Color.FromArgb(light?36:78,tint),105f))g.FillPath(surface,card);
          using(var rim=Theme.Round(RectangleF.Inflate(box,-3,-3),14))
          using(var sheen=new LinearGradientBrush(box,Color.FromArgb(229,Color.White),Color.FromArgb(light?55:48,Theme.View.Accent),128f))
          using(var highlight=new Pen(sheen,2.1f))g.DrawPath(highlight,rim);
        }else using(var surface=new LinearGradientBrush(box,top,bottom,104f))g.FillPath(surface,card);
        using(var edge=new Pen(Theme.Mix(Theme.Border,col,Active?.27:.06),1.1f))g.DrawPath(edge,card);
      }
      if(Theme.View.Glass){
        using(var highlight=Theme.Round(new RectangleF(3,3,Width-7,Height-7),15))
        using(var p=new Pen(Color.FromArgb(155,Color.White),1))g.DrawPath(p,highlight);
      }
      using(var tile=new SolidBrush(Theme.Mix(Theme.Panel,col,.13)))g.FillEllipse(tile,12,12,32,32);
      var mid=TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine;
      TextRenderer.DrawText(g,initials,smallFont,new Rectangle(12,12,32,32),col,mid);
      var left=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis;
      TextRenderer.DrawText(g,title,nameFont,new Rectangle(51,9,Math.Max(48,Width-130),24),Theme.Text,left);
      TextRenderer.DrawText(g,kind,smallFont,new Rectangle(51,33,Math.Max(48,Width-130),15),Theme.Muted,left);
      int bx=14,bw=Math.Max(30,Width-122);
      using(var bar=Theme.Round(new RectangleF(bx,61,bw,5),3))
      using(var b=new SolidBrush(Theme.Border))g.FillPath(b,bar);
      if(volume>0)using(var bar=Theme.Round(new RectangleF(bx,61,bw*volume/100f,5),3))
        using(var b=new SolidBrush(col))g.FillPath(b,bar);
      TextRenderer.DrawText(g,volume<0?"—":volume+"%",smallFont,new Rectangle(Width-105,53,35,22),Theme.Text,mid);
      if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,new Rectangle(5,5,Width-10,Height-10),Theme.Blue,Theme.Panel);
    }

    protected override void Dispose(bool disposing){if(disposing){nameFont.Dispose();smallFont.Dispose();}base.Dispose(disposing);}
  }

  sealed class RouteList:Panel {
    public event Action<string,bool> Toggled;
    public event Action<string,string> Edit;
    readonly Dictionary<string,RouteCard> cards=new Dictionary<string,RouteCard>(StringComparer.OrdinalIgnoreCase);
    readonly Button back=new Button(), next=new Button();
    readonly Font phase=Theme.Font(9,true), large=Theme.Font(42,true), caption=Theme.Font(9);
    string[] inputKeys=new string[0], keys=new string[0];
    int page, index, level, db=-65, threshold=-38;
    readonly MeterMotion motion=new MeterMotion();
    double visibleDb=-65;
    bool talking, audible;
    readonly int[] ring=new int[48];
    readonly PointF[] wave=new PointF[48];
    public string[] Known { get{return inputKeys;} }
    public int WebLevel(string key){RouteCard c;return cards.TryGetValue(key,out c)?c.CurrentVolume:-1;}
    public bool CapsMode, CapsRunning;
    public int CapValue=65;
    public RouteList(){
      Dock=DockStyle.Fill;Margin=new Padding(0,4,0,6);AccessibleName="Карта микшера Voice Orbit";
      SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.ResizeRedraw,true);
      foreach(var b in new[]{back,next}){
        b.FlatStyle=FlatStyle.Flat;b.Size=new Size(42,27);b.Cursor=Cursors.Hand;Controls.Add(b);
      }
      back.Text="‹";next.Text="›";back.AccessibleName="Предыдущие приложения";next.AccessibleName="Следующие приложения";
      back.Click+=delegate{ChangePage(-1);};next.Click+=delegate{ChangePage(1);};
    }
    int Pages{get{return Math.Max(1,(keys.Length+3)/4);}}
    internal int VisibleCards { get {return keys.Skip(page*4).Take(4).Count();} }
    internal int PageCount { get{return Pages;} }
    Bitmap backdrop;
    Appearance backdropTheme;
    Size backdropSize;
    void MakeBackdrop(){
      if(backdrop!=null&&backdropSize==ClientSize&&Object.ReferenceEquals(backdropTheme,Theme.View))return;
      if(backdrop!=null)backdrop.Dispose();
      backdrop=new Bitmap(Math.Max(1,Width/2),Math.Max(1,Height/2),System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
      backdropSize=ClientSize;backdropTheme=Theme.View;
      using(var g=Graphics.FromImage(backdrop)){
        g.SmoothingMode=SmoothingMode.AntiAlias;
        int w=backdrop.Width,h=backdrop.Height;
        var baseBox=new Rectangle(0,0,w,h);
        using(var fill=new LinearGradientBrush(baseBox,Theme.Mix(Theme.Bg,Theme.Panel,.65),Theme.Mix(Theme.Bg,Theme.View.Accent,.055),83f))g.FillRectangle(fill,baseBox);
        if(!Theme.View.Glass)return;
        g.ScaleTransform(w/1000f,h/500f);
        bool light=Theme.Lum(Theme.Panel)>.22;
        var blue=Theme.Mix(light?Color.FromArgb(118,159,255):Color.FromArgb(38,77,157),Theme.View.Accent,.22);
        var lilac=Theme.Mix(light?Color.FromArgb(188,166,251):Color.FromArgb(91,62,155),Theme.View.Accent,.15);
        var aqua=light?Color.FromArgb(122,202,214):Color.FromArgb(28,81,103);
        using(var path=new GraphicsPath()){
          path.AddBezier(-130,210,151,-161,382,378,612,150);path.AddBezier(612,150,803,-32,876,92,1110,48);
          path.AddLine(1110,48,1110,144);
          path.AddBezier(1110,144,867,198,813,91,648,227);
          path.AddBezier(648,227,401,475,135,-18,-130,291);path.CloseFigure();
          using(var b=new LinearGradientBrush(new Rectangle(0,0,1000,500),Color.FromArgb(54,blue),Color.FromArgb(101,lilac),23f))g.FillPath(b,path);
          using(var p=new Pen(Color.FromArgb(133,Color.White),2f))g.DrawBezier(p,-130,210,151,-161,382,378,612,150);
        }
        using(var path=new GraphicsPath()){
          path.AddBezier(-120,395,118,473,339,153,548,289);path.AddBezier(548,289,700,390,924,487,1126,263);
          path.AddLine(1126,263,1126,346);
          path.AddBezier(1126,346,961,563,731,485,536,357);
          path.AddBezier(536,357,369,224,112,550,-120,468);path.CloseFigure();
          using(var b=new LinearGradientBrush(new Rectangle(0,0,1000,500),Color.FromArgb(93,aqua),Color.FromArgb(74,blue),13f))g.FillPath(b,path);
          using(var p=new Pen(Color.FromArgb(119,Color.White),1.6f))g.DrawBezier(p,548,289,700,390,924,487,1126,263);
        }
      }
    }
    void DrawBackdrop(Graphics g,Rectangle dest,RectangleF source){
      MakeBackdrop();
      var old=g.InterpolationMode;g.InterpolationMode=InterpolationMode.HighQualityBicubic;
      g.DrawImage(backdrop, dest,source.X*backdrop.Width/Math.Max(1,Width),source.Y*backdrop.Height/Math.Max(1,Height),
        source.Width*backdrop.Width/Math.Max(1,Width),source.Height*backdrop.Height/Math.Max(1,Height),GraphicsUnit.Pixel);
      g.InterpolationMode=old;
    }
    public void UnderCard(Graphics g,Rectangle at){DrawBackdrop(g,new Rectangle(Point.Empty,at.Size),at);}
    public void Refract(Graphics g,Rectangle dest,Rectangle at){
      if(!Theme.View.Glass||Width<10||Height<10||dest.Width<10||dest.Height<10)return;
      MakeBackdrop();
      var old=g.InterpolationMode;g.InterpolationMode=InterpolationMode.Bilinear;
      using(var attr=new System.Drawing.Imaging.ImageAttributes()){
        attr.SetWrapMode(WrapMode.TileFlipXY);
        for(int y=0;y<dest.Height;y+=3){
          float t=2f*y/dest.Height-1, pull=t*t*t;
          var row=new Rectangle(dest.X,dest.Y+y,dest.Width,Math.Min(3,dest.Height-y));
          var src=new RectangleF(at.X+6+pull*17,at.Y+y+pull*14,at.Width-12,4);
          g.DrawImage(backdrop,row,src.X*backdrop.Width/Math.Max(1,Width),src.Y*backdrop.Height/Math.Max(1,Height),
            src.Width*backdrop.Width/Math.Max(1,Width),src.Height*backdrop.Height/Math.Max(1,Height),GraphicsUnit.Pixel,attr);
        }
      }
      g.InterpolationMode=old;
    }


    public void ChangePage(int d){page=Math.Max(0,Math.Min(Pages-1,page+d));SizeRows();}
    public void ApplyOrder(){
      var pinned=Theme.View.Order;
      keys=pinned.Where(k=>cards.ContainsKey(k)).Concat(inputKeys.Where(k=>!pinned.Contains(k,StringComparer.OrdinalIgnoreCase))).ToArray();
      page=Math.Min(page,Pages-1);SizeRows();
    }
    public void Set(string[] names,HashSet<string> marked,Dictionary<string,int> custom){
      bool changed=!inputKeys.SequenceEqual(names,StringComparer.OrdinalIgnoreCase);
      inputKeys=names;
      SuspendLayout();
      if(changed){
        var wanted=new HashSet<string>(names,StringComparer.OrdinalIgnoreCase);
        foreach(var key in cards.Keys.Where(k=>!wanted.Contains(k)).ToArray()){
          var row=cards[key];Controls.Remove(row);row.Dispose();cards.Remove(key);
        }
      }
      foreach(string key in names){
        RouteCard row;
        if(!cards.TryGetValue(key,out row)){
          row=new RouteCard(key,marked.Contains(key));
          row.Click+=delegate(object sender,EventArgs e){var c=(RouteCard)sender;if(Toggled!=null)Toggled(c.Key,c.Chosen);Invalidate();};
          row.Edit+=delegate(string k,string title){if(Edit!=null)Edit(k,title);};
          cards.Add(key,row); Controls.Add(row);
        }
        row.CapsMode=CapsMode;row.SetChosen(marked.Contains(key));
        int rule;row.SetRule(custom.TryGetValue(key,out rule)?(int?)rule:null);
      }
      if(changed)ApplyOrder();
      ResumeLayout();Invalidate();
    }
    public void SetRule(string key,int? v){RouteCard row;if(cards.TryGetValue(key,out row))row.SetRule(v);Invalidate();}
    public void Levels(Dictionary<string,int> data){
      foreach(var pair in cards){int v;pair.Value.PutLevel(data.TryGetValue(pair.Key,out v)?v:-1);}
    }
    public void Feed(int strength,int signal,int limit,bool speech,bool live){
      if(!live){motion.Clear();visibleDb=-65;}else{motion.Add(strength);visibleDb+=(signal-visibleDb)*(signal>visibleDb?.40:.22);}
      audible=live;talking=speech;level=(int)Math.Round(motion.Level);db=(int)Math.Round(visibleDb);threshold=limit;
      ring[index]=level;index=(index+1)%ring.Length;Invalidate();
    }
    public void ClearSignal(){Array.Clear(ring,0,ring.Length);index=0;Feed(0,-65,threshold,false,false);}
    public void RefreshLook(){SizeRows();foreach(var card in cards.Values)card.RefreshLook();Invalidate();}
    protected override void OnResize(EventArgs e){base.OnResize(e);if(back!=null)SizeRows();}
    void SizeRows(){
      if(Width<60||Height<70)return;
      int pad=18,w=Math.Min(325,Math.Max(180,(Width-302)/2-pad)),h=82;
      int mid=Height/2-9,vertical=Math.Max(24,Math.Min(111,Height/3-h/3));
      foreach(var card in cards.Values)card.Visible=false;
      for(int j=0;j<4&&page*4+j<keys.Length;j++){
        var row=cards[keys[page*4+j]];row.Slot=j;row.TabIndex=j;
        row.Bounds=new Rectangle(j%2==0?pad:Width-pad-w,mid+(j<2?-vertical:vertical)-h/2,w,h);
        row.Visible=true;
      }
      back.Location=new Point(Width/2-93,Height-31);next.Location=new Point(Width/2+51,Height-31);
      back.TabIndex=4;next.TabIndex=5;back.BringToFront();next.BringToFront();
      foreach(var b in new[]{back,next}){b.BackColor=Theme.Field;b.ForeColor=Theme.Text;b.FlatAppearance.BorderColor=Theme.Border;}
      back.Visible=next.Visible=Pages>1;back.Enabled=page>0;next.Enabled=page<Pages-1;
      Invalidate();
    }
    public void IdlePet(){if(Theme.View.Pet&&Visible)Invalidate(new Rectangle(Math.Max(0,Width-130),Math.Max(0,Height-75),130,75));}
    void DrawPet(Graphics g){
      if(!Theme.View.Pet||Width<300||Height<260)return;
      int x=Width-67,y=Height-29;
      bool blink=Environment.TickCount%4600>4380;
      var ink=Theme.Readable(Theme.View.Accent,Theme.Panel);
      var fill=Theme.Mix(Theme.Panel,Theme.View.Accent,.21);
      using(var b=new SolidBrush(Color.FromArgb(36,Theme.View.Accent)))g.FillEllipse(b,x-35,y+9,66,12);
      using(var p=new Pen(ink,1.5f))
      using(var b=new SolidBrush(fill)){
        g.DrawBezier(p,x+19,y+6,x+47,y+14,x+35,y-33,x+22,y-20);
        using(var body=new GraphicsPath()){
          body.AddPolygon(new[]{new Point(x-21,y-7),new Point(x-22,y-28),new Point(x-9,y-20),new Point(x+8,y-20),new Point(x+22,y-29),new Point(x+22,y-8),new Point(x+25,y+3),new Point(x+18,y+13),new Point(x-18,y+13),new Point(x-25,y+3)});
          g.FillPath(b,body);g.DrawPath(p,body);
        }
        using(var eyes=new SolidBrush(ink)){
          foreach(int n in new[]{-9,9}){if(!audible||blink)g.DrawArc(p,x+n-4,y-8,8,7,10,160);else g.FillEllipse(eyes,x+n-2,y-9,4,talking?8:6);}
          g.FillEllipse(eyes,x-2,y+2,4,3);
        }
        if(talking)g.DrawArc(p,x-3,y+3,6,6,0,180);
      }
    }
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Theme.Bg);
      if(Width<60||Height<70)return;
      var bounds=new Rectangle(0,0,Width-1,Height-1);
      using(var frame=Theme.Round(bounds,23)){
        var saved=g.Save();g.SetClip(frame);
        DrawBackdrop(g,bounds,new RectangleF(0,0,Width,Height));g.Restore(saved);
        using(var pen=new Pen(Color.FromArgb(115,Theme.Border)))g.DrawPath(pen,frame);
      }
      if(Theme.View.Grid){
        using(var b=new SolidBrush(Color.FromArgb(54,Theme.Border))){
          for(int y=15;y<Height-9;y+=17)for(int x=15;x<Width-9;x+=17)g.FillEllipse(b,x,y,1.3f,1.3f);
        }
      }
      int cx=Width/2,cy=Height/2-9;
      int radius=Math.Max(48,Math.Min(Math.Min(118,Height/3-7),Width/8+4));
      var orb=new Rectangle(cx-radius,cy-radius,radius*2,radius*2);
      if(Theme.View.Glow){
        using(var halo=new GraphicsPath()){
          halo.AddEllipse(cx-radius-49,cy-radius-49,(radius+49)*2,(radius+49)*2);
          using(var b=new PathGradientBrush(halo)){b.CenterColor=Color.FromArgb(talking?87:50,Theme.View.Accent);b.SurroundColors=new[]{Color.FromArgb(0,Theme.View.Accent)};g.FillPath(b,halo);}
        }
      }
      var accent=Theme.Readable(Theme.View.Accent,Theme.Mix(Theme.Bg,Theme.Panel,.6));
      for(int j=0;j<4&&page*4+j<keys.Length;j++){
        var row=cards[keys[page*4+j]];bool left=j%2==0;
        var start=new Point(left?row.Right:row.Left,row.Top+row.Height/2);
        var end=new Point(cx+(left?-1:1)*(radius+5),cy+(j<2?-1:1)*radius/2);
        var col=row.Channel;
        using(var p=new Pen(Color.FromArgb(talking&&row.Active?235:row.Active?155:105,col),talking&&row.Active?3f:1.55f)){
          if(!row.Active || CapsMode&&!CapsRunning)p.DashStyle=DashStyle.Dash;
          g.DrawBezier(p,start,new Point(start.X+(left?38:-38),start.Y),new Point(end.X+(left?-25:25),end.Y),end);
        }
        using(var b=new SolidBrush(col))g.FillEllipse(b,end.X-3,end.Y-3,6,6);
      }
      using(var p=new Pen(Color.FromArgb(77,accent),1)){
        if(Theme.View.Ring==0){
          var snap=g.Save();g.TranslateTransform(cx,cy);g.RotateTransform(-21);g.DrawEllipse(p,-radius-46,-radius-9,(radius+46)*2,(radius+9)*2);g.RotateTransform(42);g.DrawEllipse(p,-radius-46,-radius-9,(radius+46)*2,(radius+9)*2);g.Restore(snap);
        }else g.DrawEllipse(p,cx-radius-12,cy-radius-12,(radius+12)*2,(radius+12)*2);
      }
      if(Theme.View.Ring==1){
        using(var quiet=new Pen(Color.FromArgb(66,accent),1.2f))
        using(var hot=new Pen(accent,2)){
          for(int j=0;j<64;j++){
            double theta=j/64.0*Math.PI*2-Math.PI/2;
            float a=(float)Math.Cos(theta),b=(float)Math.Sin(theta);
            int start=radius+8,last=start+(j<level*64/100?Math.Max(3,ring[(index+j%48)%48]/6):4);
            g.DrawLine(j<level*64/100?hot:quiet,cx+a*start,cy+b*start,cx+a*last,cy+b*last);
          }
        }
      }
      var centerTop=Theme.Mix(Theme.Panel,Color.White,Theme.View.Glass?.18:0);
      var centerBottom=Theme.Mix(Theme.Panel,Theme.Bg,Theme.View.Glass?.47:0);
      if(Theme.View.Glass){
        using(var lens=new GraphicsPath()){
          lens.AddEllipse(orb);var saved=g.Save();g.SetClip(lens);Refract(g,orb,orb);g.Restore(saved);
        }
        centerTop=Color.FromArgb(193,centerTop);centerBottom=Color.FromArgb(91,centerBottom);
      }
      using(var surface=new LinearGradientBrush(orb,centerTop,centerBottom,93f))
      using(var edge=new Pen(Theme.Mix(Theme.Border,accent,.20),1.3f)){
        g.FillEllipse(surface,orb);g.DrawEllipse(edge,orb);
      }
      if(Theme.View.Glass){
        using(var lens=new GraphicsPath()){
          lens.AddEllipse(Rectangle.Inflate(orb,-1,-1));
          var old=g.Save();g.SetClip(lens);
          var flare=new Rectangle(orb.X-10,orb.Y+6,orb.Width+20,Math.Max(12,orb.Height/4));
          using(var sheen=new LinearGradientBrush(flare,Color.FromArgb(126,Color.White),Color.FromArgb(0,Color.White),90f))g.FillEllipse(sheen,flare);
          g.Restore(old);
        }
      }
      using(var p=new Pen(Color.FromArgb(Theme.View.Glass?205:75,Color.White),2f))g.DrawArc(p,Rectangle.Inflate(orb,-3,-3),202,131);
      using(var p=new Pen(accent,Theme.View.Ring==2?5:3)){p.StartCap=p.EndCap=LineCap.Round;if(CapsMode||level>0)g.DrawArc(p,Rectangle.Inflate(orb,-6,-6),-90,Math.Max(4,(CapsMode?CapValue:level)*3.3f));}
      if(!CapsMode&&motion.Peak>7){
        double t=(motion.Peak*3.3-90)*Math.PI/180;
        float xx=(float)Math.Cos(t),yy=(float)Math.Sin(t);
        using(var p=new Pen(Color.FromArgb(180,accent),2.6f)){
          p.StartCap=p.EndCap=LineCap.Round;
          g.DrawLine(p,cx+(radius-14)*xx,cy+(radius-14)*yy,cx+(radius-5)*xx,cy+(radius-5)*yy);
        }
      }
      var tf=TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine;
      TextRenderer.DrawText(g,CapsMode?"МАКС. ГРОМКОСТЬ":"МИКРОФОН",phase,new Rectangle(cx-radius,cy-59,2*radius,24),accent,tf);
      TextRenderer.DrawText(g,CapsMode?(CapValue==100?"∞":CapValue+"%"):audible?db.ToString().Replace("-","−"):"—",large,new Rectangle(cx-radius,cy-39,2*radius,63),Theme.Text,tf);
      TextRenderer.DrawText(g,CapsMode?(CapsRunning?"Лимит включён":"Готов к запуску"):"дБ  ·  порог "+threshold.ToString().Replace("-","−"),caption,new Rectangle(cx-radius,cy+21,2*radius,23),Theme.Muted,tf);
      int ww=Math.Max(40,Math.Min(142,radius*2-27));
      for(int k=0;k<ring.Length;k++)wave[k]=new PointF(cx-ww/2+ww*k/(float)(ring.Length-1),cy+64-(ring[(index+k)%ring.Length]-20)*.25f);
      if(!CapsMode)using(var p=new Pen(accent,1.7f))g.DrawCurve(p,wave,.29f);
      if(keys.Length==0)TextRenderer.DrawText(g,"Запусти музыку или видео, чтобы появились каналы.",caption,new Rectangle(8,Height-29,Width-16,23),Theme.Readable(Theme.Muted,Theme.Bg),tf);
      DrawPet(g);
      if(Pages>1)TextRenderer.DrawText(g,(page+1)+" / "+Pages,caption,new Rectangle(cx-50,Height-30,100,25),Theme.Readable(Theme.Muted,Theme.Bg),tf);
    }
    protected override void Dispose(bool disposing){if(disposing){phase.Dispose();large.Dispose();caption.Dispose();if(backdrop!=null){backdrop.Dispose();backdrop=null;}}base.Dispose(disposing);}
  }

  sealed class DialSlider:Control {
    int value;
    public int Minimum{get;set;} public int Maximum{get;set;}
    public event EventHandler ValueChanged;
    public int Value{
      get{return value;}
      set{
        int next=Math.Max(Minimum,Math.Min(Maximum,value));
        if(this.value==next)return;
        this.value=next;Invalidate();if(ValueChanged!=null)ValueChanged(this,EventArgs.Empty);
      }
    }
    public DialSlider() {
      SetStyle(ControlStyles.Selectable|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint,true);
      TabStop=true; Cursor=Cursors.Hand; Height=32; AccessibleRole=AccessibleRole.Slider;
    }
    protected override void OnPaint(PaintEventArgs e){
      var g=e.Graphics;g.Clear(Theme.Panel);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
      int x0=10, x1=Math.Max(x0+1,Width-11), y=Height/2;
      int x=x0+(int)((x1-x0)*(Value-Minimum)/(double)Math.Max(1,Maximum-Minimum));
      using(var p=new Pen(Theme.Border,4)){p.StartCap=p.EndCap=System.Drawing.Drawing2D.LineCap.Round;g.DrawLine(p,x0,y,x1,y);}
      using(var p=new Pen(Theme.Blue,4)){p.StartCap=p.EndCap=System.Drawing.Drawing2D.LineCap.Round;g.DrawLine(p,x0,y,x,y);}
      using(var b=new SolidBrush(Theme.Blue)) g.FillEllipse(b,x-7,y-7,14,14);
      using(var b=new SolidBrush(Theme.Panel)) g.FillEllipse(b,x-3,y-3,6,6);
      if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,new Rectangle(1,1,Width-2,Height-2),Theme.Blue,Theme.Panel);
    }
    void ChangeAt(int x){
      var k=Math.Max(0,Math.Min(1,(x-10)/(double)Math.Max(1,Width-21)));
      Value=Minimum+(int)Math.Round((Maximum-Minimum)*k);
    }
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){Focus();Capture=true;ChangeAt(e.X);}}
    protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(Capture&&e.Button==MouseButtons.Left)ChangeAt(e.X);}
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(e.Button==MouseButtons.Left)Capture=false;}
    protected override bool IsInputKey(Keys k){
      var key=k&Keys.KeyCode;
      return key==Keys.Left||key==Keys.Right||key==Keys.Up||key==Keys.Down||key==Keys.Home||key==Keys.End||base.IsInputKey(k);
    }
    protected override void OnKeyDown(KeyEventArgs e){
      base.OnKeyDown(e);
      if(e.KeyCode==Keys.Left||e.KeyCode==Keys.Down) Value--;
      else if(e.KeyCode==Keys.Right||e.KeyCode==Keys.Up) Value++;
      else if(e.KeyCode==Keys.Home)Value=Minimum;
      else if(e.KeyCode==Keys.End)Value=Maximum;
      else return;
      e.Handled=true;
    }
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
  }

  sealed partial class Mixer : Form {
    readonly ComboBox input=new ComboBox();
    readonly RouteList outputs=new RouteList();
    readonly SignalHistory history=new SignalHistory();
    readonly DialSlider threshold=new DialSlider(), amount=new DialSlider(), cap=new DialSlider();
    readonly ComboBox modePicker=new ComboBox();
    bool capMode=true,capRunning,capPaused,settingMode;
    readonly Dictionary<string,CapLevel> capsLive=new Dictionary<string,CapLevel>();
    string[] routed=new string[0];
    Label micLabel;
    readonly Label autoInfo=new Label();
    readonly SignalMeter meter=new SignalMeter();
    Label badge,selectedText,micValue,scaleText;
    readonly ToolTip hint=new ToolTip();
    readonly Label state=new Label(), sensText=new Label(), duckText=new Label();
    readonly Button toggle=new GlassButton(), refresh=new GlassButton(), calibrate=new GlassButton(), trayButton=new GlassButton();
    readonly Label calInfo=new Label(), keyInfo=new Label();
    readonly NotifyIcon tray=new NotifyIcon();
    readonly ContextMenuStrip trayMenu=new ContextMenuStrip();
    ToolStripMenuItem trayPause;
    readonly ToolStripMenuItem trayPresets=new ToolStripMenuItem();
    readonly ToolStripMenuItem[] trayPresetItems=new ToolStripMenuItem[4];
    MixPrefs prefs=new MixPrefs(), routePrefs;
    readonly MixPrefs[] cached=new MixPrefs[4];
    readonly ComboBox profiles=new ComboBox();
    readonly Button settings=new GlassButton(), themeButton=new GlassButton(), behaviorButton=new GlassButton();
    TableLayoutPanel baseLayout,micLayout,volumeLayout,controlsLayout,presetLayout;
    bool advanced;
    readonly List<Button> presetButtons=new List<Button>();
    Label nameplate;
    long nextPet;
    int activeProfile, registeredId;
    bool switching;
    VoiceLatch voiceLatch=new VoiceLatch();
    Calibration calibration;
    long calStart, saveAt;
    bool calOnly, loadingInputs, ready, dirty, paused, hotkey, testMode;
    string preferredMic="", prefsWarning="";
    const int HotkeyId=713;
    readonly Timer timer=new Timer();
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly HashSet<string> selected=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Level> levels=new Dictionary<string,Level>();
    List<Session> sessions=new List<Session>();
    Mic mic;
    Gate gate=new Gate();
    long lastTick,lastMic,nextScan,nextVolumes;
    bool closing;
    string lastOutputWarning="";

    public Mixer(bool preview=false,bool testing=false) {
      testMode=preview||testing;routePrefs=prefs;
      if(!testMode)try{var saved=Appearance.Load(Appearance.DefaultPath);Theme.View=saved.IsDark?saved.WithPalette(true):saved;}catch(IOException){}catch(UnauthorizedAccessException){}
      Text="QuietMix · Voice Orbit";StartPosition=FormStartPosition.CenterScreen;
      MinimumSize=new Size(850,640);ClientSize=new Size(1070,674);
      AutoScaleMode=AutoScaleMode.Font;Font=Theme.Font(10);BackColor=Theme.Bg;ForeColor=Theme.Text;
      var root=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(23,16,23,11),ColumnCount=1,RowCount=5,BackColor=Theme.Bg};
      baseLayout=root;
      root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      foreach(int height in new[]{80,0,124,44,22})root.RowStyles.Add(new RowStyle(height==0?SizeType.Percent:SizeType.Absolute,height==0?100:height));
      Controls.Add(root);
      var head=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(0),ColumnCount=5,RowCount=2};
      head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      foreach(int w in new[]{145,134,140,99})head.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,w));
      head.RowStyles.Add(new RowStyle(SizeType.Absolute,24));head.RowStyles.Add(new RowStyle(SizeType.Percent,100));
      head.Controls.Add(Lab("QUIETMIX  /  VOICE ORBIT",9,Theme.Blue,true),0,0);
      nameplate=Lab("Gravity",27,Theme.Readable(Theme.Text,Theme.Bg),true);head.Controls.Add(nameplate,0,1);
      badge=Lab("ВЫКЛЮЧЕНО",9,Theme.Muted,true,ContentAlignment.MiddleCenter);
      badge.BackColor=Theme.Panel;badge.Margin=new Padding(0,8,7,9);head.Controls.Add(badge,1,1);
      head.Controls.Add(Lab("РЕЖИМ",8,Theme.Muted,true),2,0);
      SetupCombo(modePicker,"Режим");modePicker.Margin=new Padding(0,11,8,0);
      modePicker.Items.AddRange(new[]{"Авто: лимит","По голосу"});modePicker.SelectedIndex=0;
      modePicker.SelectedIndexChanged+=delegate{if(!settingMode)ChangeMode(modePicker.SelectedIndex==0);};head.Controls.Add(modePicker,2,1);
      SetupCombo(profiles,"Профиль микшера");profiles.Margin=new Padding(0,11,8,0);
      profiles.Items.AddRange(new[]{"Мой","Игра","Звонок","Музыка"});profiles.SelectedIndex=0;
      profiles.SelectedIndexChanged+=delegate{if(!switching&&profiles.SelectedIndex>=0)SelectProfile(profiles.SelectedIndex);};

      StyleButton(themeButton,false);themeButton.Text=Theme.View.IsDark?"Светлая тема":"Чёрная тема";themeButton.Margin=new Padding(0,8,6,9);
      themeButton.Click+=delegate{ToggleAppearance(!testMode);};head.Controls.Add(themeButton,3,1);
      StyleButton(settings,false);settings.Text="Настройки";settings.Margin=new Padding(0,8,0,9);
      settings.Click+=delegate{SetAdvanced(!advanced);};head.Controls.Add(settings,4,1);
      root.Controls.Add(head,0,0);
      root.Controls.Add(outputs,0,1);
      var bottom=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0,4,0,4)};
      bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
      root.Controls.Add(bottom,0,2);
      var left=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=4,Padding=new Padding(13,6,13,5),Margin=new Padding(0,0,6,0),BackColor=Theme.Panel};micLayout=left;
      left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));left.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,130));
      left.RowStyles.Add(new RowStyle(SizeType.Absolute,24));left.RowStyles.Add(new RowStyle(SizeType.Absolute,36));
      left.RowStyles.Add(new RowStyle(SizeType.Absolute,32));left.RowStyles.Add(new RowStyle(SizeType.Percent,100));
      micLabel=Lab("Микрофон",9,Theme.Text,true);left.Controls.Add(micLabel,0,0);left.Controls.Add(profiles,1,0);
      SetupCombo(input,"Микрофон");input.Margin=new Padding(0,0,6,0);left.Controls.Add(input,0,1);
      autoInfo.Dock=DockStyle.Fill;autoInfo.ForeColor=Theme.Muted;autoInfo.TextAlign=ContentAlignment.MiddleLeft;autoInfo.AutoEllipsis=true;left.Controls.Add(autoInfo,0,1);
      StyleButton(calibrate,false);calibrate.Text="Автопорог";calibrate.Margin=new Padding(0,0,0,3);left.Controls.Add(calibrate,1,1);
      StyleButton(behaviorButton,false);behaviorButton.Text="Настройки звука";behaviorButton.Font=Theme.Font(8.5f,true);behaviorButton.Click+=delegate{EditBehavior();};left.Controls.Add(behaviorButton,1,2);
      foreach(var l in new[]{sensText,duckText,calInfo}){l.Dock=DockStyle.Fill;l.Margin=new Padding(0);l.ForeColor=Theme.Text;l.AutoEllipsis=true;l.TextAlign=ContentAlignment.MiddleLeft;}
      sensText.Font=Theme.Font(9,true);duckText.Font=Theme.Font(9,true);
      calInfo.Text="Порог можно выставить вручную.";calInfo.ForeColor=Theme.Muted;calInfo.Font=Theme.Font(8.5f);
      left.Controls.Add(sensText,0,2);
      threshold.Minimum=-60;threshold.Maximum=-15;threshold.Value=-38;threshold.AccessibleName="Порог микрофона";
      threshold.Dock=DockStyle.Fill;threshold.Margin=new Padding(0,0,8,0);
      left.Controls.Add(threshold,0,3);left.Controls.Add(calInfo,1,3);
      bottom.Controls.Add(left,0,0);
      var right=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(13,6,13,5),Margin=new Padding(6,0,0,0),BackColor=Theme.Panel};volumeLayout=right;
      right.RowStyles.Add(new RowStyle(SizeType.Absolute,24));right.RowStyles.Add(new RowStyle(SizeType.Absolute,36));right.RowStyles.Add(new RowStyle(SizeType.Percent,100));
      right.Controls.Add(duckText,0,0);
      amount.Minimum=0;amount.Maximum=100;amount.Value=75;amount.AccessibleName="Общее приглушение";
      amount.Dock=DockStyle.Fill;amount.Margin=new Padding(0);
      right.Controls.Add(amount,0,1);
      cap.Minimum=0;cap.Maximum=100;cap.Value=65;cap.AccessibleName="Максимум громкости";cap.Dock=DockStyle.Fill;cap.Margin=new Padding(0);right.Controls.Add(cap,0,1);
      cap.ValueChanged+=delegate{Labels();ShowRoutes();SaveSoon();};
      var presets=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=new Padding(0,2,0,0)};
      foreach(int n in new[]{0,1,2,3}){
        presets.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
        var b=new GlassButton{Text="",Tag=n};StyleButton(b,false);b.Margin=new Padding(2,0,3,2);
        b.Click+=delegate(object sender,EventArgs e){int i=(int)((Button)sender).Tag;if(capMode)cap.Value=CapPresets[i];else amount.Value=VoicePresets[i];};
        presets.Controls.Add(b);presetButtons.Add(b);
      }
      right.Controls.Add(presets,0,2);presetLayout=presets;bottom.Controls.Add(right,1,0);
      scaleText=Lab("",9,Theme.Muted);micValue=Lab("",9,Theme.Muted);
      threshold.ValueChanged+=delegate{Labels();SaveSoon();};amount.ValueChanged+=delegate{Labels();SaveSoon();};
      hint.SetToolTip(threshold,"Подними порог, если микшер реагирует на фоновый шум.");
      var footer=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=4,RowCount=1,Margin=new Padding(0,4,0,3)};
      controlsLayout=footer;footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      foreach(int w in new[]{91,112,124})footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,w));
      StyleButton(refresh,false);StyleButton(toggle,true);StyleButton(trayButton,false);
      trayButton.Text="В трей";refresh.Text="Обновить";toggle.Text="Включить";
      state.Dock=DockStyle.Fill;state.Padding=new Padding(0,0,8,0);state.TextAlign=ContentAlignment.MiddleLeft;state.ForeColor=Theme.Readable(Theme.Muted,Theme.Bg);
      state.Text="Выключено. Микрофон не используется.";state.AutoEllipsis=true;
      footer.Controls.Add(state,0,0);footer.Controls.Add(trayButton,1,0);footer.Controls.Add(refresh,2,0);footer.Controls.Add(toggle,3,0);
      root.Controls.Add(footer,0,3);
      selectedText=Lab("",8,Theme.Muted,true);
      var strip=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};
      strip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));strip.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,210));
      keyInfo=Lab("CTRL + ALT + F9 · ПАУЗА / ПРОДОЛЖИТЬ",8,Theme.Muted,true);
      strip.Controls.Add(keyInfo,0,0);strip.Controls.Add(selectedText,1,0);root.Controls.Add(strip,0,4);

      outputs.Toggled+=delegate(string name,bool on) {
        if(capMode){if(on)prefs.Excluded.Remove(name);else prefs.Excluded.Add(name);}
        else if(!prefs.Excluded.Contains(name)){if(on)selected.Add(name);else selected.Remove(name);}
        RefreshRules();
      };
      outputs.Edit+=delegate(string key,string title){if(capMode)EditLimit(key,title);else EditRule(key,title);};
      toggle.Click+=delegate{if(capMode)ToggleLimit(true);else if(mic==null)Enable();else PauseOrResume();};
      refresh.Click+=delegate {if(mic==null) LoadInputs(); Scan(true);};
      calibrate.Click+=delegate{if(calibration==null)StartCalibration();else FinishCalibration(false);};
      trayButton.Click+=delegate{MinimizeToTray();};
      Icon=WebAssets.AppIcon();tray.Icon=Icon;tray.Text="QuietMix";
      trayPause=new ToolStripMenuItem("Пауза / Продолжить",null,delegate{PauseOrResume();});
      var trayOpen=new ToolStripMenuItem("Открыть QuietMix",null,delegate{ShowFromTray();});trayMenu.Items.Add(trayOpen);
      trayMenu.Items.Add(trayPause);
      for(int i=0;i<trayPresetItems.Length;i++){
        int index=i;
        var item=new ToolStripMenuItem();
        item.Click+=delegate{ApplyTrayPreset(index);};
        trayPresetItems[i]=item;
        trayPresets.DropDownItems.Add(item);
      }
      trayMenu.Items.Add(trayPresets);
      var trayStop=new ToolStripMenuItem("Остановить микшер",null,delegate{if(capMode)StopLimit(false);else Disable("Микшер остановлен.");});trayMenu.Items.Add(trayStop);
      var trayExit=new ToolStripMenuItem("Выход",null,delegate{Close();});trayMenu.Items.Add(trayExit);
      trayMenu.Opening+=delegate{
        RefreshTrayPresets();
        trayOpen.Text=Ui("Открыть QuietMix","Open QuietMix");
        trayStop.Text=Ui("Остановить микшер","Stop mixer");
        trayExit.Text=Ui("Выход","Exit");
        trayPause.Enabled=(capMode?capRunning||capPaused:(mic!=null||paused)&&calibration==null);
        trayPause.Text=(capMode?capPaused:paused)?Ui("Продолжить","Resume"):Ui("Пауза","Pause");
      };
      tray.ContextMenuStrip=trayMenu;tray.DoubleClick+=delegate{ShowFromTray();};
      Resize+=delegate{if(WindowState==FormWindowState.Minimized)MinimizeToTray();};
      input.SelectedIndexChanged+=delegate{if(ready&&!loadingInputs){preferredMic=input.SelectedItem==null?"":input.SelectedItem.ToString();SaveSoon();}};
      FormClosing+=delegate{
        closing=true;timer.Stop();RestoreCaps();Disable(null);CloseSessions();SavePreferences();StopWeb();HideWebBoot();
        if(hotkey){UnregisterHotKey(Handle,registeredId);hotkey=false;}
        tray.Visible=false;tray.Dispose();trayMenu.Dispose();
      };
      Application.ApplicationExit+=delegate{if(!closing) Disable(null);};
      Shown+=delegate {
        if(preview) return;
        if(!testMode)RestorePreferences();
        LoadInputs();Scan(true);timer.Start();ready=true;
        if(!testMode)SetHotkey(prefs.HotMods,prefs.HotKey);
        UpdateKeysLabel();
        if(prefsWarning.Length>0)calInfo.Text=prefsWarning;
        if(!testMode&&Program.UseWeb)StartWeb();
      };
      timer.Interval=30;timer.Tick+=delegate{Update();};
      ApplyMode();
      nameplate.Text="QuietMix";
      if(!preview&&!testMode&&Program.UseWeb)ShowWebBoot();
    }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int value,int size);
    protected override void OnHandleCreated(EventArgs e){
      base.OnHandleCreated(e);SetWindowLight();
    }
    void SetWindowLight(){int on=Theme.Lum(Theme.Bg)<.22?1:0;
      try{DwmSetWindowAttribute(Handle,20,ref on,4);}catch(DllNotFoundException){} catch(EntryPointNotFoundException){}
    }
    static TableLayoutPanel Card(int[] heights){
      var p=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=heights.Length,BackColor=Theme.Panel,BorderStyle=BorderStyle.FixedSingle,Padding=new Padding(16,12,16,9),Margin=new Padding(0)};
      p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
      foreach(int h in heights) p.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
      return p;
    }
    static Label Lab(string s,float font,Color c,bool bold=false,ContentAlignment align=ContentAlignment.MiddleLeft){
      return new Label{Text=s,Dock=DockStyle.Fill,ForeColor=c,Font=Theme.Font(font,bold),Margin=new Padding(0),TextAlign=align,AutoEllipsis=true};
    }
    static void ClipRounded(object sender,EventArgs e){
      var c=(Control)sender;
      if(c.Width<10||c.Height<10)return;
      using(var shape=Theme.Round(new RectangleF(0,0,c.Width,c.Height),Math.Min(15,c.Height/2f))){
        var old=c.Region;
        c.Region=new Region(shape);
        if(old!=null)old.Dispose();
      }
    }
    static void StyleButton(Button b,bool hot){
      b.SizeChanged-=ClipRounded;b.SizeChanged+=ClipRounded;ClipRounded(b,EventArgs.Empty);
      b.Dock=DockStyle.Fill;b.Margin=new Padding(4,0,0,0);b.FlatStyle=FlatStyle.Flat;b.Cursor=Cursors.Hand;
      b.BackColor=hot?Theme.Blue:Theme.Field;b.ForeColor=hot?Theme.DarkInk:Theme.Text;b.Font=Theme.Font(10,true);
      b.FlatAppearance.BorderColor=hot?Theme.Blue:Theme.Border;
      b.FlatAppearance.MouseOverBackColor=hot?Theme.Mix(Theme.Blue,Color.White,.14):Theme.BlueDark;
      b.FlatAppearance.BorderSize=0;
    }
    void CountTargets(){selectedText.Text=capMode?"Источников: "+routed.Length:"Выбрано каналов: "+selected.Count;}
    internal int PreviewMeterValue {get{return meter.Value;}}
    internal void MockPreview(){
      capMode=true;ApplyMode();cap.Value=65;capRunning=true;outputs.CapsMode=true;outputs.CapsRunning=true;
      routed=new[]{"spotify","flightsimulator2024","chrome","discord"};
      outputs.Set(routed,new HashSet<string>{"spotify","flightsimulator2024","chrome"},new Dictionary<string,int>{{"spotify",40},{"flightsimulator2024",65},{"chrome",65},{"discord",100}});
      outputs.Levels(new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase){{"chrome",60},{"spotify",40},{"flightsimulator2024",65},{"discord",72}});
      CountTargets();meter.Value=64;
      state.Text="Автолимит включён. Микрофон не используется.";
      SetBadge("ЛИМИТ ВКЛЮЧЁН",Theme.Mint,Theme.MintDark);toggle.Text="Пауза";
    }

    [DllImport("user32.dll",SetLastError=true)]
    static extern bool RegisterHotKey(IntPtr hwnd,int id,uint keys,uint key);
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    protected override void WndProc(ref Message m){
      if(m.Msg==0x0312 && hotkey && m.WParam.ToInt32()==registeredId){PauseOrResume();return;}
      base.WndProc(ref m);
    }
    void RefreshTrayPresets(){
      trayPresets.Text=capMode?Ui("Лимит громкости","Volume cap"):Ui("Голосовой профиль","Voice profile");
      trayPresets.Enabled=!closing&&calibration==null;
      for(int i=0;i<trayPresetItems.Length;i++){
        var item=trayPresetItems[i];int preset=CapPresets[i];
        item.Text=capMode?(preset==100?Ui("Без лимита","Unlimited"):preset+"%"):prefs.English?new[]{"Custom","Gaming","Call","Music"}[i]:profiles.Items[i].ToString();
        item.Checked=capMode?cap.Value==preset:activeProfile==i;
      }
    }
    void ApplyTrayPreset(int index){
      if(closing||calibration!=null)return;
      if(capMode)cap.Value=CapPresets[index];
      else if(activeProfile!=index)SelectProfile(index);
    }
    void ExerciseTrayPresets(){
      bool priorMode=capMode,priorCapPause=capPaused,priorVoicePause=paused;
      int priorCap=cap.Value,priorProfile=activeProfile;
      MinimizeToTray();
      capMode=true;capPaused=true;
      RefreshTrayPresets();
      if(trayPresetItems[0].Text!="40%"||trayPresetItems[3].Text!="Без лимита")
        throw new InvalidOperationException("Tray cap preset labels missing");
      trayPresetItems[0].PerformClick();
      RefreshTrayPresets();
      if(cap.Value!=40||!trayPresetItems[0].Checked||!capPaused||capRunning||Visible||mic!=null)
        throw new InvalidOperationException("Tray cap preset state invalid");
      capMode=false;paused=true;
      RefreshTrayPresets();
      if(trayPresetItems[2].Text!="Звонок")throw new InvalidOperationException("Tray voice profile labels missing");
      trayPresetItems[2].PerformClick();
      RefreshTrayPresets();
      if(activeProfile!=2||!trayPresetItems[2].Checked||!paused||Visible||mic!=null)
        throw new InvalidOperationException("Tray voice profile state invalid");
      SelectProfile(priorProfile);
      capMode=priorMode;capPaused=priorCapPause;paused=priorVoicePause;cap.Value=priorCap;
      ApplyMode();ShowFromTray();
      Console.WriteLine("PASS: tray presets switch cap and voice profiles without opening or resuming audio.");
    }
    void MinimizeToTray(){
      StopMicCheck("");
      if(closing)return;
      tray.Visible=!testMode;
      Hide();
    }
    void ShowFromTray(){
      WindowState=FormWindowState.Normal;Show();Activate();tray.Visible=false;
    }
    internal void ExerciseUi(){
      if(mic!=null||paused||!Visible)throw new InvalidOperationException("Bad initial UI");
      PauseOrResume();
      if(mic!=null||paused)throw new InvalidOperationException("Idle hotkey started microphone");
      MinimizeToTray();
      if(Visible)throw new InvalidOperationException("Tray did not hide window");
      ShowFromTray();
      if(!Visible||WindowState!=FormWindowState.Normal)throw new InvalidOperationException("Tray did not restore window");
      ExerciseTrayPresets();
      bool ok=SetHotkey(3,(int)Keys.F9);bool changed=SetHotkey(6,(int)Keys.F8);
      if(changed)RequireShortcut();
      SelectProfile(1);
      if(AppPercent("FlightSimulator")!=30||!selected.Contains("spotify"))throw new InvalidOperationException("Game profile did not load");
      amount.Value=48;
      SelectProfile(3);
      if(selected.Contains("flightSimulator")||AppPercent("spotify")!=65)throw new InvalidOperationException("Music profile contaminated");
      SelectProfile(1);
      if(amount.Value!=48)throw new InvalidOperationException("Profile edits did not persist across switching");
      ExerciseOrbit();
      Console.WriteLine(changed?"PASS: hotkey change registered and retained; live profile switching.":"NOTE: alternate hotkey unavailable; live profile switching passed.");
      Console.WriteLine(ok?"PASS: global hotkey registered and released; tray hide and restore.":"NOTE: hotkey currently unavailable; tray hide and restore passed.");
    }
    void RequireShortcut(){if(!hotkey||prefs.HotMods!=6||prefs.HotKey!=(int)Keys.F8)throw new InvalidOperationException("Shortcut not saved");}
    void ExerciseOrbit(){
      capMode=false;ApplyMode();
      var keys=new[]{"chrome","spotify","discord","firefox","vlc","opera","browser","telegram","msedge"};
      outputs.Set(keys,new HashSet<string>{"chrome","spotify"},new Dictionary<string,int>{{"chrome",72}});
      if(outputs.PageCount!=3||outputs.VisibleCards!=4)throw new InvalidOperationException("Orbit does not page");
      outputs.ChangePage(2);if(outputs.VisibleCards!=1)throw new InvalidOperationException("Last orbit page missing");
      outputs.ChangePage(-2);
      var other=Appearance.Preset(2);other.Order.Add("spotify");ApplyLook(other);
      if(Theme.View.Ring!=2||nameplate.Text!="QuietMix")throw new InvalidOperationException("Theme switch failed");
      outputs.Feed(65,-23,-38,true,true);outputs.Refresh();
      ApplyLook(Appearance.Preset(0));
      if(advanced||behaviorButton.Visible)throw new InvalidOperationException("Home did not start simple");
      SetAdvanced(true);if(!advanced||!behaviorButton.Visible||!threshold.Visible)throw new InvalidOperationException("Advanced controls missing");
      SetAdvanced(false);if(advanced||behaviorButton.Visible||threshold.Visible)throw new InvalidOperationException("Advanced collapse failed");
      Console.WriteLine("PASS: orbit paging, themes, and simple / advanced controls.");
    }
    void PauseOrResume(){
      if(closing||calibration!=null)return;
      if(capMode){ToggleLimit(false);return;}
      if(paused){Enable();return;}
      if(mic==null)return;
      Disable("Пауза. Обычная громкость восстановлена.");
      paused=true;toggle.Text="Продолжить";
      SetBadge("●  ПАУЗА",Theme.Blue,Theme.BlueDark);
    }
    static readonly int[] CapPresets={40,65,85,100}, VoicePresets={0,50,75,100};
    long nextCapTime;
    void ApplyMode(){
      settingMode=true;try{modePicker.SelectedIndex=capMode?0:1;}finally{settingMode=false;}
      outputs.CapsMode=capMode;outputs.CapsRunning=capRunning;
      autoInfo.Text="QuietMix сам найдёт играющие приложения. % на карточке задаёт свой максимум.";
      SetAdvanced(false);Labels();CountTargets();
    }
    void ChangeMode(bool useCap){
      if(capMode==useCap)return;
      if(capMode)StopLimit(false);else Disable("Режим изменён. Нажми «Включить».");
      capMode=useCap;ApplyMode();Scan(true);SaveSoon();
    }
    void ToggleLimit(bool start){
      if(capRunning){StopLimit(true);return;}
      if(!start&&!capPaused)return;
      capRunning=true;capPaused=false;toggle.Text="Пауза";outputs.CapsRunning=true;
      SetBadge("ЛИМИТ ВКЛЮЧЁН",Theme.Mint,Theme.MintDark);
      state.Text="Автолимит включён. Микрофон не используется.";
      ShowRoutes();UpdateCaps();
    }
    void StopLimit(bool keepPaused){
      RestoreCaps();capRunning=false;capPaused=keepPaused;outputs.CapsRunning=false;outputs.Invalidate();
      toggle.Text=keepPaused?"Продолжить":"Включить";
      if(keepPaused){SetBadge("ПАУЗА",Theme.Blue,Theme.BlueDark);state.Text="Пауза. Обычная громкость восстановлена.";}
      else {SetBadge("ВЫКЛЮЧЕНО",Theme.Muted,Theme.Panel);state.Text="Нажми «Включить», чтобы применить лимит.";}
    }
    static void SetCap(Session s,CapLevel level,int percent,bool enabled,float peakGain=1f){
      try{
        float now;bool owned;
        if(s.Volume.GetMasterVolume(out now)<0)return;
        var target=level.Target(now,percent,enabled,out owned,peakGain);
        if(!target.HasValue){if(!level.Owned)VolumeRecovery.Forget(s);return;}
        Guid id=Guid.Empty;
        if(owned&&!VolumeRecovery.Record(s,level.Baseline,now,target.Value))return;
        if(s.Volume.SetMasterVolume(target.Value,ref id)>=0){
          level.Wrote(target.Value,owned);
          if(!owned)VolumeRecovery.Forget(s);
        }
      }catch(COMException){}catch(InvalidComObjectException){}
    }
    int CapFor(string key){int n;return prefs.Caps.TryGetValue(key,out n)?n:cap.Value;}
    static bool ActiveStream(Session s){
      try{return s.IsActive();}catch(COMException){return false;}catch(InvalidComObjectException){return false;}
    }
    internal static string[] PlayingNames(IEnumerable<Session> list,Func<Session,bool> active){
      return list.Where(active).Select(s=>s.Name).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    string[] SourceCards(IEnumerable<string> names){
      var live=new HashSet<string>(names,StringComparer.OrdinalIgnoreCase);
      return prefs.Pinned.Where(live.Contains).OrderBy(k=>k,StringComparer.OrdinalIgnoreCase).Concat(names).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    bool VoiceTarget(string name){return selected.Contains(name)&&!prefs.Excluded.Contains(name);}
    void RefreshVoiceCards(IEnumerable<string> names){
      outputs.Set(SourceCards(names),new HashSet<string>(selected.Where(VoiceTarget),StringComparer.OrdinalIgnoreCase),routePrefs.Custom);CountTargets();
    }
    void RefreshRules(){
      if(capMode){ShowRoutes();nextCapTime=0;if(capRunning)UpdateCaps();}
      else{
        RefreshVoiceCards(routed);
        foreach(var s in sessions){Level l;if(!VoiceTarget(s.Name)&&levels.TryGetValue(s.Key,out l))TrySet(s,l,1,false);}
      }
      SaveSoon();
    }
    void ShowRoutes(){
      if(!capMode)return;
      routed=PlayingNames(sessions,ActiveStream);
      var cards=SourceCards(routed);
      var marked=new HashSet<string>(cards.Where(k=>!prefs.Excluded.Contains(k)),StringComparer.OrdinalIgnoreCase);
      var pct=cards.ToDictionary(k=>k,k=>CapFor(k),StringComparer.OrdinalIgnoreCase);
      outputs.Set(cards,marked,pct);CountTargets();
    }
    void UpdateCaps(){
      long n=clock.ElapsedMilliseconds;if(n<nextCapTime)return;nextCapTime=n+(prefs.PeakGuardEnabled&&prefs.PeakApps.Count>0?30:120);
      var active=new HashSet<string>(routed,StringComparer.OrdinalIgnoreCase);
      foreach(var s in sessions){
        bool enabled=active.Contains(s.Name)&&!prefs.Excluded.Contains(s.Name);
        CapLevel l;
        if(!capsLive.TryGetValue(s.Key,out l)){
          if(!enabled)continue;
          l=new CapLevel();capsLive.Add(s.Key,l);
        }
        float peakGain=1f;
        if(enabled&&prefs.GuardsPeaks(s.Name)&&ActiveStream(s))peakGain=l.Peaks.Update(s.Peak(),n);
        else l.Peaks.Reset();
        SetCap(s,l,CapFor(s.Name),enabled,peakGain);
      }
    }
    void RestoreCaps(){
      foreach(var s in sessions){CapLevel l;if(capsLive.TryGetValue(s.Key,out l))SetCap(s,l,100,false);}
      capsLive.Clear();
    }
    void EditLimit(string key,string title){
      using(var dlg=new Form{Text="QuietMix · "+title,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(400,162),BackColor=Theme.Panel,ForeColor=Theme.Text,Font=Theme.Font(10),ShowInTaskbar=false,MaximizeBox=false,MinimizeBox=false}){
        var box=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=3,Padding=new Padding(14,12,14,12)};
        box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,69));box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,31));
        foreach(int h in new[]{40,36,49})box.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        dlg.Controls.Add(box);
        var label=Lab(title,15,Theme.Text,true);box.Controls.Add(label,0,0);box.SetColumnSpan(label,2);
        var custom=new GlassSwitch{Text=Ui("Свой максимум","Custom volume cap"),ForeColor=Theme.Text,Dock=DockStyle.Fill,Checked=prefs.Caps.ContainsKey(key)};
        var value=new NumericUpDown{Minimum=0,Maximum=100,Value=CapFor(key),Dock=DockStyle.Fill,Enabled=custom.Checked,AccessibleName=Ui("Максимум громкости в процентах","Maximum volume percentage"),Margin=new Padding(8,5,0,5)};
        custom.CheckedChanged+=delegate{value.Enabled=custom.Checked;};
        box.Controls.Add(custom,0,1);box.Controls.Add(value,1,1);
        var cancel=new GlassButton{Text=Ui("Отмена","Cancel"),DialogResult=DialogResult.Cancel};
        var accept=new GlassButton{Text=Ui("Готово","Done"),DialogResult=DialogResult.OK};
        StyleButton(cancel,false);StyleButton(accept,true);
        box.Controls.Add(cancel,0,2);box.Controls.Add(accept,1,2);dlg.AcceptButton=accept;dlg.CancelButton=cancel;
        if(dlg.ShowDialog(this)!=DialogResult.OK)return;
        if(custom.Checked)prefs.Caps[key]=(int)value.Value;else prefs.Caps.Remove(key);
        ShowRoutes();SaveSoon();
      }
    }

    void SetAdvanced(bool show){
      if(!show&&calibration!=null)return;
      advanced=show;
      baseLayout.SuspendLayout();
      try{
        baseLayout.RowStyles[2].Height=capMode?112:show?156:79;
        micLayout.ColumnStyles[1].Width=capMode?0:137;
        micLayout.RowStyles[2].Height=show&&!capMode?32:0;
        controlsLayout.ColumnStyles[2].Width=show?112:0;
        presetLayout.Visible=capMode||show;refresh.Visible=show;
        calibrate.Visible=sensText.Visible=threshold.Visible=calInfo.Visible=behaviorButton.Visible=show&&!capMode;
        profiles.Visible=input.Visible=amount.Visible=!capMode;
        cap.Visible=autoInfo.Visible=capMode;
        micLabel.Text=capMode?"Источники звука":"Микрофон";
        settings.Text=show?"Свернуть":"Ещё";
      }finally{baseLayout.ResumeLayout(true);}
    }

    static void SetupCombo(ComboBox combo,string label){
      combo.Dock=DockStyle.Fill;combo.DropDownStyle=ComboBoxStyle.DropDownList;combo.FlatStyle=FlatStyle.Flat;
      combo.BackColor=Theme.Field;combo.ForeColor=Theme.Text;combo.AccessibleName=label;
      combo.DrawMode=DrawMode.OwnerDrawFixed;combo.ItemHeight=22;
      combo.DrawItem+=delegate(object sender,DrawItemEventArgs e){
        if(e.Index<0)return;
        bool selected=(e.State&DrawItemState.Selected)!=0;
        var back=selected?Theme.BlueDark:Theme.Field;
        using(var b=new SolidBrush(back))e.Graphics.FillRectangle(b,e.Bounds);
        TextRenderer.DrawText(e.Graphics,combo.Items[e.Index].ToString(),combo.Font,Rectangle.Inflate(e.Bounds,-8,0),Theme.Readable(Theme.Text,back),TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine);
      };
    }
    static Color[] CurrentColors(){
      return new[]{Theme.Bg,Theme.Panel,Theme.Field,Theme.Border,Theme.Text,Theme.Muted,Theme.Blue,Theme.BlueDark,Theme.DarkInk,Theme.Mint,Theme.MintDark};
    }
    static Color Transpose(Color color,Color[] from,Color[] to){
      for(int i=0;i<from.Length;i++)if(color.ToArgb()==from[i].ToArgb())return to[i];
      return color;
    }
    static void Retint(Control root,Color[] from,Color[] to){
      root.BackColor=Transpose(root.BackColor,from,to);root.ForeColor=Transpose(root.ForeColor,from,to);
      var b=root as Button;
      if(b!=null){
        b.FlatAppearance.BorderColor=b.BackColor.ToArgb()==Theme.Blue.ToArgb()?Theme.Blue:Theme.Border;
        b.FlatAppearance.MouseOverBackColor=Theme.BlueDark;
      }
      foreach(Control child in root.Controls)Retint(child,from,to);
      root.Invalidate();
    }
    void ApplyLook(Appearance picked){
      var old=CurrentColors();Theme.View=picked;Retint(this,old,CurrentColors());
      nameplate.Text="QuietMix";

      nameplate.ForeColor=Theme.Readable(Theme.Text,Theme.Bg);state.ForeColor=Theme.Readable(Theme.Muted,Theme.Bg);
      keyInfo.ForeColor=selectedText.ForeColor=Theme.Readable(Theme.Muted,Theme.Bg);
      themeButton.Text=Theme.View.IsDark?"Светлая тема":"Чёрная тема";
      StyleButton(toggle,true);toggle.Margin=new Padding(4,0,0,0);
      if(IsHandleCreated)SetWindowLight();
      outputs.ApplyOrder();outputs.RefreshLook();Labels();Invalidate(true);
    }
    void ToggleAppearance(bool save){
      var picked=Theme.View.WithPalette(!Theme.View.IsDark);
      try{if(save)picked.Save(Appearance.DefaultPath);}
      catch(IOException){state.Text="Не удалось сохранить тему.";return;}
      catch(UnauthorizedAccessException){state.Text="Нет доступа к настройкам.";return;}
      ApplyLook(picked);
    }

    void RestorePreferences(){
      try { prefs=MixPrefs.Load(MixPrefs.DefaultPath); }
      catch(IOException){prefsWarning="Не удалось прочитать настройки."; }
      catch(UnauthorizedAccessException){prefsWarning="Нет доступа к настройкам."; }
      cached[0]=prefs;
      threshold.Value=prefs.Threshold;preferredMic=prefs.Device;
      capMode=prefs.LimitMode;cap.Value=prefs.GlobalCap;
      SelectProfile(prefs.Profile);ApplyMode();
    }
    void SaveSoon(){
      if(!ready||testMode||closing||switching)return;
      dirty=true;saveAt=clock.ElapsedMilliseconds+400;
    }
    void SnapshotRoute(){
      routePrefs.Amount=amount.Value;
      routePrefs.Selected.Clear();routePrefs.Selected.UnionWith(selected);
    }
    bool SavePreferences(){
      if(!dirty||testMode)return true;
      dirty=false;SnapshotRoute();
      prefs.Threshold=threshold.Value;prefs.Device=preferredMic;prefs.Profile=activeProfile;prefs.LimitMode=capMode;prefs.GlobalCap=cap.Value;
      try {
        if(activeProfile!=0)routePrefs.Save(MixPrefs.ProfilePath(activeProfile));
        prefs.Save(MixPrefs.DefaultPath);return true;
      } catch(IOException){calInfo.Text="Настройки не сохранились."; }
      catch(UnauthorizedAccessException){calInfo.Text="Нет доступа для сохранения настроек."; }
      return false;
    }
    void SelectProfile(int index){
      if(index<0||index>=cached.Length)return;
      if(ready)SnapshotRoute();
      if(dirty&&!SavePreferences()){
        dirty=true;saveAt=clock.ElapsedMilliseconds+5000;
        switching=true;profiles.SelectedIndex=activeProfile;switching=false;
        return;
      }
      if(cached[index]==null){
        string path=MixPrefs.ProfilePath(index);
        try{cached[index]=index==0?prefs:!testMode&&File.Exists(path)?MixPrefs.Load(path):Presets.Create(index);}
        catch(IOException){cached[index]=Presets.Create(index);calInfo.Text="Не удалось прочитать профиль.";}
        catch(UnauthorizedAccessException){cached[index]=Presets.Create(index);calInfo.Text="Нет доступа к профилю.";}
      }
      switching=true;
      try{
        activeProfile=index;routePrefs=cached[index];profiles.SelectedIndex=index;
        amount.Value=routePrefs.Amount;
        selected.Clear();selected.UnionWith(routePrefs.Selected);
        if(!capMode)RefreshVoiceCards(routed);else ShowRoutes();
        foreach(var s in sessions){Level l;if(!VoiceTarget(s.Name)&&levels.TryGetValue(s.Key,out l))TrySet(s,l,1,false);}
      } finally {switching=false;}
      SaveSoon();
    }

    static readonly int[] ModifierOptions={3,6,5,7};
    static readonly string[] ModifierNames={"Ctrl + Alt","Ctrl + Shift","Alt + Shift","Ctrl + Alt + Shift"};
    static string KeyName(int key){return key>=(int)Keys.D0&&key<=(int)Keys.D9?(key-(int)Keys.D0).ToString():((Keys)key).ToString();}
    string ShortcutText(){
      int at=Array.IndexOf(ModifierOptions,prefs.HotMods);
      return ModifierNames[Math.Max(at,0)]+" + "+KeyName(prefs.HotKey);
    }
    bool SetHotkey(int modifiers,int key){
      if(hotkey&&modifiers==prefs.HotMods&&key==prefs.HotKey)return true;
      int candidate=registeredId==HotkeyId?HotkeyId+1:HotkeyId;
      if(!RegisterHotKey(Handle,candidate,(uint)(0x4000|modifiers),(uint)key))return false;
      if(hotkey)UnregisterHotKey(Handle,registeredId);
      hotkey=true;registeredId=candidate;prefs.HotMods=modifiers;prefs.HotKey=key;
      return true;
    }
    void UpdateKeysLabel(){
      keyInfo.Text=hotkey?ShortcutText()+"   ·   ПАУЗА / ПРОДОЛЖИТЬ   /   БЕЗ ЗАПИСИ ЗВУКА":"БЕЗ ЗАПИСИ ЗВУКА   /   ПАУЗА ДОСТУПНА ИЗ ТРЕЯ";
      hint.SetToolTip(trayButton,hotkey?ShortcutText()+" — пауза / продолжить":"Горячая клавиша недоступна. Смени её в настройках или используй трей.");
    }
    ComboBox SettingChoice(TableLayoutPanel box,int row,string label,object[] options){
      var list=new ComboBox{Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,BackColor=Theme.Field,ForeColor=Theme.Text,AccessibleName=label,Margin=new Padding(5,3,0,0)};
      list.Items.AddRange(options);box.Controls.Add(list,1,row);return list;
    }
    void EditBehavior(){
      using(var dlg=new Form{Text=Ui("QuietMix · Настройки","QuietMix · Settings"),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(460,274),BackColor=Theme.Panel,ForeColor=Theme.Text,Font=Theme.Font(10),ShowInTaskbar=false,MaximizeBox=false,MinimizeBox=false}){
        var box=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=7,Padding=new Padding(16,12,16,12)};
        box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,51));box.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,49));
        foreach(int h in new[]{34,36,33,33,27,34,41})box.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        dlg.Controls.Add(box);
        var heading=Lab(Ui("Речь и управление","Speech and controls"),15,Theme.Text,true);box.Controls.Add(heading,0,0);box.SetColumnSpan(heading,2);
        var filter=new GlassSwitch{Text=Ui("Фильтр речи","Speech filter"),ForeColor=Theme.Text,Dock=DockStyle.Fill,Checked=prefs.Filter};box.Controls.Add(filter,0,1);
        box.Controls.Add(Lab(Ui("Меньше реакции на щелчки","Respond less to clicks"),9,Theme.Muted),1,1);
        box.Controls.Add(Lab(Ui("Возврат громкости","Volume recovery"),10,Theme.Text),0,2);
        var release=SettingChoice(box,2,Ui("Возврат","Recovery"),new object[]{Ui("Быстро","Fast"),Ui("Плавно","Smooth")});release.SelectedIndex=prefs.Smooth?1:0;
        box.Controls.Add(Lab(Ui("Клавиши паузы","Pause shortcut"),10,Theme.Text),0,3);
        var mods=SettingChoice(box,3,Ui("Модификаторы","Modifiers"),ModifierNames);mods.SelectedIndex=Math.Max(0,Array.IndexOf(ModifierOptions,prefs.HotMods));
        var codes=Enumerable.Range((int)Keys.F1,11).Concat(Enumerable.Range((int)Keys.D0,10)).ToArray();
        var key=SettingChoice(box,4,Ui("Клавиша","Key"),codes.Select(k=>(object)KeyName(k)).ToArray());key.SelectedIndex=Array.IndexOf(codes,prefs.HotKey);
        var status=Lab(hotkey?Ui("Сейчас: ","Current: ")+ShortcutText():Ui("Клавиша не зарегистрирована","No shortcut is registered"),9,Theme.Muted);box.Controls.Add(status,0,5);box.SetColumnSpan(status,2);
        var cancel=new Button{Text=Ui("Отмена","Cancel"),DialogResult=DialogResult.Cancel};
        var accept=new Button{Text=Ui("Сохранить","Save")};
        StyleButton(cancel,false);StyleButton(accept,true);
        box.Controls.Add(cancel,0,6);box.Controls.Add(accept,1,6);dlg.AcceptButton=accept;dlg.CancelButton=cancel;
        accept.Click+=delegate{
          if(!SetHotkey(ModifierOptions[mods.SelectedIndex],codes[key.SelectedIndex])){
            bool unchanged=ModifierOptions[mods.SelectedIndex]==prefs.HotMods&&codes[key.SelectedIndex]==prefs.HotKey;
            if(!unchanged){status.Text=Ui("Сочетание занято. Прежнее не изменено.","Shortcut is in use. The previous shortcut was kept.");return;}
          }
          prefs.Filter=filter.Checked;prefs.Smooth=release.SelectedIndex==1;
          voiceLatch=new VoiceLatch();UpdateKeysLabel();SaveSoon();dlg.DialogResult=DialogResult.OK;
        };
        dlg.ShowDialog(this);
      }
    }
    int AppPercent(string key){
      int v;return routePrefs.Custom.TryGetValue(key,out v)?v:amount.Value;
    }
    void EditRule(string key,string title){
      using(var dlg=new Form{Text="QuietMix · "+title,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,ClientSize=new Size(385,184),BackColor=Theme.Panel,ForeColor=Theme.Text,Font=Theme.Font(10),ShowInTaskbar=false,MaximizeBox=false,MinimizeBox=false}){
        var box=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(17,12,17,12)};
        foreach(int h in new[]{32,31,34,40})box.RowStyles.Add(new RowStyle(SizeType.Absolute,h));
        dlg.Controls.Add(box);
        box.Controls.Add(Lab(title,15,Theme.Text,true),0,0);
        int current;
        var own=new GlassSwitch{Text=Ui("Свой процент вместо общего","Use a custom percentage"),ForeColor=Theme.Text,Dock=DockStyle.Fill,Checked=routePrefs.Custom.TryGetValue(key,out current)};
        box.Controls.Add(own,0,1);
        var adjust=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(0),ColumnCount=2,RowCount=1};
        adjust.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));adjust.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,62));
        var slider=new DialSlider{Minimum=0,Maximum=100,Value=own.Checked?current:amount.Value,Enabled=own.Checked,Dock=DockStyle.Fill,AccessibleName=Ui("На сколько приглушать","Amount to duck")};
        var value=Lab(slider.Value+"%",12,Theme.Blue,true,ContentAlignment.MiddleRight);
        slider.ValueChanged+=delegate{value.Text=slider.Value+"%";};
        own.CheckedChanged+=delegate{slider.Enabled=own.Checked;if(!own.Checked)slider.Value=amount.Value;};
        adjust.Controls.Add(slider,0,0);adjust.Controls.Add(value,1,0);box.Controls.Add(adjust,0,2);
        var buttons=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(0),ColumnCount=2,RowCount=1};
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        var cancel=new Button{Text=Ui("Отмена","Cancel"),DialogResult=DialogResult.Cancel};
        var accept=new Button{Text=Ui("Сохранить","Save"),DialogResult=DialogResult.OK};
        StyleButton(cancel,false);StyleButton(accept,true);
        buttons.Controls.Add(cancel,0,0);buttons.Controls.Add(accept,1,0);box.Controls.Add(buttons,0,3);
        dlg.AcceptButton=accept;dlg.CancelButton=cancel;
        if(dlg.ShowDialog(this)!=DialogResult.OK)return;
        if(own.Checked)routePrefs.Custom[key]=slider.Value;else routePrefs.Custom.Remove(key);
        outputs.SetRule(key,own.Checked?(int?)slider.Value:null);SaveSoon();
      }
    }
    void StartCalibration(){
      if(checkCapture!=null)return;
      if(paused){calInfo.Text="Сначала сними паузу.";return;}
      try{
        calOnly=mic==null;
        if(calOnly){
          var item=input.SelectedItem as MicChoice;
          mic=new Mic(item==null?-1:item.Id);
        }
        RestoreVolume();
        calibration=new Calibration();calStart=lastTick=lastMic=clock.ElapsedMilliseconds;
        input.Enabled=false;toggle.Enabled=false;threshold.Enabled=false;
        calibrate.Text="Отменить автопорог";history.Clear();
        SetBadge("●  АВТОПОРОГ",Theme.Blue,Theme.BlueDark);
        SetCalibrationCue(0);
      }catch(Exception e){Disable(e.Message);calInfo.Text="Автопорог: проверь микрофон.";}
    }
    void SetCalibrationCue(long elapsed){
      string text=elapsed<Calibration.QuietMs?"1 / 2   Помолчи пару секунд":"2 / 2   Говори обычным голосом";
      if(calInfo.Text!=text)calInfo.Text=text;
    }
    void ResetCalibration(){
      calibration=null;calOnly=false;toggle.Enabled=true;threshold.Enabled=true;calibrate.Text="Автопорог · 5 сек";
    }
    void FinishCalibration(bool apply){
      int result=0;
      bool use=apply&&calibration.TryThreshold(out result);
      bool only=calOnly;
      ResetCalibration();
      if(use)threshold.Value=result;
      calInfo.Text=use?"Порог настроен: "+result+" дБ":apply?"Не различил голос и фон. Попробуй ещё раз.":"Автопорог отменён.";
      if(only) Disable("Выключено. Микрофон не используется.");
      else { gate=new Gate{Floor=0};lastTick=clock.ElapsedMilliseconds; }
    }

    void SetBadge(string value, Color fg, Color bg){
      if(badge.Text==value) return;
      badge.Text=value;badge.ForeColor=fg;badge.BackColor=bg;
    }
    void Labels() {
      sensText.Text="Порог микрофона  ·  "+threshold.Value+" дБ";
      history.Threshold=(threshold.Value+65)*100/65;history.Invalidate();
      foreach(var b in presetButtons){
        int n=(int)b.Tag;int v=(capMode?CapPresets:VoicePresets)[n];bool chosen=v==(capMode?cap.Value:amount.Value);
        b.Text=capMode&&v==100?"Без лимита":v+"%";
        b.BackColor=chosen?Theme.BlueDark:Theme.Field;b.ForeColor=Theme.Readable(chosen?Theme.Blue:Theme.Text,b.BackColor);
      }
      outputs.CapValue=cap.Value;outputs.Invalidate();
      duckText.Text=capMode?(cap.Value==100?"Общий максимум: без лимита":"Общий максимум: "+cap.Value+"%"):"Приглушение на "+amount.Value+"%";

      scaleText.Text=amount.Value==0?"Без приглушения по умолчанию":amount.Value==100?"По умолчанию без звука":"По умолчанию останется "+(100-amount.Value)+"% громкости";
    }
    void LoadInputs(){
      loadingInputs=true;
      try{
        input.Items.Clear();foreach(var m in Mic.Devices())input.Items.Add(m);
        var choose=input.Items.Cast<MicChoice>().FirstOrDefault(m=>m.Text==preferredMic);
        input.SelectedItem=choose??input.Items[0];
      } finally {loadingInputs=false;}
    }
    void Enable(){
      if(checkCapture!=null)return;
      if(!selected.Any(VoiceTarget)) {state.Text="Сначала отметь нужные приложения тумблерами.";return;}
      try{
        var item=input.SelectedItem as MicChoice;
        mic=new Mic(item==null?-1:item.Id);
        paused=false;
        voiceLatch=new VoiceLatch();gate=new Gate{Floor=0};
        lastMic=lastTick=clock.ElapsedMilliseconds;
        toggle.Text="Пауза";input.Enabled=false;
        SetBadge("●  ЖДУ ГОЛОС",Theme.Blue,Theme.BlueDark);
      }catch(Exception e){Disable(e.Message);}
    }
    void RestoreVolume(){
      foreach(var s in sessions){Level l;if(levels.TryGetValue(s.Key,out l))TrySet(s,l,1,false);}
    }
    void Disable(string message){
      StopMicCheck("");
      if(calibration!=null)calInfo.Text="Автопорог остановлен.";
      ResetCalibration();paused=false;
      if(mic!=null){mic.Dispose();mic=null;}
      RestoreVolume();levels.Clear();meter.Value=0;history.Clear();outputs.ClearSignal();micValue.Text="Сигнал микрофона  ·  — дБ";input.Enabled=true;toggle.Text="Включить";
      SetBadge("●  ВЫКЛЮЧЕНО",Theme.Muted,Theme.Panel);
      if(message!=null) state.Text=message;
    }
    void TrySet(Session s,Level level,double factor,bool active){
      try{Sound.Apply(s,level,factor,active);}catch(COMException){}
      catch(InvalidComObjectException){}
    }
    void CloseSessions(){foreach(var s in sessions)s.Dispose();sessions.Clear();}
    void Scan(bool force) {
      List<Session> replacement;
      try{replacement=Sound.List();lastOutputWarning="";} catch(Exception e) {
        lastOutputWarning="Не вижу аудиосеансы Windows: "+e.Message;
        if(mic==null) state.Text=lastOutputWarning;
        return;
      }
      var live=new HashSet<string>(replacement.Select(s=>s.Key));
      foreach(var s in sessions) {
        Level l;
        if(!live.Contains(s.Key) && levels.TryGetValue(s.Key,out l)){
          TrySet(s,l,1,false);levels.Remove(s.Key);
        }
        CapLevel capState;
        if(!live.Contains(s.Key)&&capsLive.TryGetValue(s.Key,out capState)){SetCap(s,capState,100,false);capsLive.Remove(s.Key);}
        s.Dispose();
      }
      sessions=replacement;
      if(capMode){ShowRoutes();return;}
      routed=PlayingNames(sessions,ActiveStream);
      RefreshVoiceCards(routed);
      if(mic==null && !paused && force) state.Text=routed.Length==0?"Пока нет приложений со звуком. Запусти музыку или видео.":"Выключено. Микрофон не используется.";
    }
    void ReadVolumes(){
      var data=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
      foreach(var s in sessions)try{
        if(!ActiveStream(s))continue;
        float f;int previous;
        if(s.Volume.GetMasterVolume(out f)>=0){
          int n=Math.Max(0,Math.Min(100,(int)Math.Round(f*100)));
          if(!data.TryGetValue(s.Name,out previous)||n>previous)data[s.Name]=n;
        }
      }catch(COMException){} catch(InvalidComObjectException){}
      outputs.Levels(data);
    }
    new void Update(){
      if(closing) return;
      long now=clock.ElapsedMilliseconds;
      if(now>=nextPet){outputs.IdlePet();nextPet=now+180;}
      if(dirty&&now>=saveAt)SavePreferences();
      if(now>=nextScan){Scan(false);nextScan=now+900;}
      if(now>=nextVolumes){if(capMode)ShowRoutes();else{
        var names=PlayingNames(sessions,ActiveStream);
        if(!names.SequenceEqual(routed,StringComparer.OrdinalIgnoreCase)){routed=names;RefreshVoiceCards(routed);}
      }ReadVolumes();nextVolumes=now+240;}
      if(capMode){if(capRunning)UpdateCaps();return;}
      if(checkCapture!=null){PollMicCheck(now);return;}
      if(mic==null) return;
      float rms,voiced;int frames;bool got;
      try{got=mic.Poll(out rms,out voiced,out frames,prefs.Filter&&calibration==null,threshold.Value);if(got)lastMic=now;}
      catch(Exception e){Disable(e.Message);return;}
      if(now-lastMic>2200){Disable("Нет сигнала от устройства. Микрофон выключен, громкость восстановлена.");return;}
      gate.Threshold=threshold.Value;gate.Smooth=prefs.Smooth;
      if(calibration==null)gate.Tick(prefs.Filter?voiceLatch.Accept(voiced,frames,now):rms,now,Math.Min(250,now-lastTick));
      lastTick=now;
      double db=rms<=0?-65:20*Math.Log10(rms);
      int strength=Math.Max(0,Math.Min(100,(int)((db+65)*100/65)));
      meter.Value=strength;history.Add(strength);
      if(Visible)outputs.Feed(strength,(int)Math.Round(db),threshold.Value,gate.Speech&&calibration==null,true);
      string indication=rms<=0?"Сигнал микрофона  ·  — дБ":"Сигнал микрофона  ·  "+Math.Round(db)+" дБ";
      if(micValue.Text!=indication)micValue.Text=indication;
      if(calibration!=null){
        long elapsed=now-calStart;
        if(got)calibration.Add(elapsed,db);
        if(elapsed>=Calibration.TotalMs)FinishCalibration(true);
        else SetCalibrationCue(elapsed);
        return;
      }
      foreach(var s in sessions){
        Level l;
        if(!levels.TryGetValue(s.Key,out l)){
          if(!VoiceTarget(s.Name)) continue;
          l=new Level();levels[s.Key]=l;
        }
        int percent=AppPercent(s.Name);
        TrySet(s,l,MixPrefs.Factor(gate.Factor,percent),percent>0 && VoiceTarget(s.Name));
      }
      bool anyAmount=selected.Any(x=>VoiceTarget(x)&&AppPercent(x)>0);
      bool enabled=anyAmount && sessions.Any(s=>VoiceTarget(s.Name)&&AppPercent(s.Name)>0);
      if(enabled && gate.Speech) SetBadge("●  ПРИГЛУШЕНО",Theme.Mint,Theme.MintDark);
      else if(enabled && (gate.Factor<.999||levels.Values.Any(l=>l.Owns))) SetBadge("●  ВОЗВРАТ",Theme.Blue,Theme.BlueDark);
      else SetBadge(!anyAmount?"●  БЕЗ ПРИГЛУШЕНИЯ":"●  ЖДУ ГОЛОС",Theme.Blue,Theme.BlueDark);
      state.Text=lastOutputWarning.Length>0?lastOutputWarning:
        !anyAmount?"Для выбранных приложений приглушение не задано.":!enabled?"Жду звук в выбранных приложениях.":
        gate.Speech?(gate.SpeechSince>=0&&now-gate.SpeechSince>6500?"Долго слышу сигнал. Если ты молчишь, запусти «Автопорог».":"Слышу голос. Выбранные приложения тише."):
        gate.Factor<.999||levels.Values.Any(l=>l.Owns)?"Возвращаю громкость.":"Включено. Жду голос.";
    }
  }

  static class SelfTest {
    static void Require(bool good,string label){if(!good) throw new Exception(label);}
    public static void Run(bool devices,bool silentOutput,bool ui){
      var demoSessions=new[]{new Session{Name="Chrome",Pid=1},new Session{Name="chrome",Pid=2},new Session{Name="Discord",Pid=3},new Session{Name="Edge",Pid=4}};
      Require(Mixer.PlayingNames(demoSessions,s=>s.Pid!=3).SequenceEqual(new[]{"Chrome","Edge"}),"source display includes idle or duplicates an app");
      Console.WriteLine("PASS: source display tracks active sessions and groups duplicate app sessions.");
      var peak=new PeakGuard();
      Require(peak.Update(.4f,30)==1f,"peak guard attenuated quiet input");
      var dip=peak.Update(.9f,60);
      Require(Math.Abs(dip-.7f)<.001f&&peak.Update(.2f,479)==dip,"peak guard attack or hold failed");
      Require(Math.Abs(peak.Update(.2f,805)-.85f)<.001f&&peak.Update(.2f,1130)==1f,"peak guard release failed");
      var guarded=new CapLevel();bool didOwn;
      var guardedTarget=guarded.Target(.8f,65,true,out didOwn,dip);
      Require(guardedTarget.HasValue&&didOwn&&Math.Abs(guardedTarget.Value-.455f)<.001f,"peak guard and cap did not compose");
      guarded.Wrote(guardedTarget.Value,didOwn);
      Require(Math.Abs(guarded.Target(guardedTarget.Value,65,false,out didOwn,dip).GetValueOrDefault()-.8f)<.001f&&!didOwn,"peak guard bypass failed to restore");
      peak.Update(.9f,1160);peak.Reset();Require(peak.Update(.1f,1170)==1f,"peak guard reset failed");
      Console.WriteLine("PASS: peak guard quiet bypass, attack, hold, release, cap composition, and restore.");
      var detector=new VoiceFilter();var wave=new short[400];var rng=new Random(412);
      for(int i=0;i<wave.Length;i++)wave[i]=(short)(2400*Math.Sin(i*2*Math.PI*180/16000)*(.75+.25*Math.Sin(i*2*Math.PI*33/16000)));
      Require(detector.Candidate(wave,wave.Length,16000),"did not detect voiced frame");
      Array.Clear(wave,0,wave.Length);wave[85]=25000;wave[86]=-12500;
      Require(!detector.Candidate(wave,wave.Length,16000),"classified keyboard impulse as speech");
      for(int i=0;i<wave.Length;i++)wave[i]=(short)rng.Next(-2500,2500);
      Require(!detector.Candidate(wave,wave.Length,16000),"classified noise as speech");
      var latch=new VoiceLatch();
      Require(latch.Accept(.1f,1,25)==0 && latch.Accept(.1f,1,50)>.09f && latch.Accept(.1f,1,275)==0,"voice onset protection failed");
      var fast=new Gate{Floor=0};var smooth=new Gate{Floor=0,Smooth=true};
      for(int i=0;i<=24;i++){float input=i<=12?.1f:0;fast.Tick(input,i*30,30);smooth.Tick(input,i*30,30);}
      Require(fast.Factor>.9 && smooth.Factor<.1,"release profiles do not differ");
      Require(Presets.Create(1).Percent("FlightSimulator")==30 && Presets.Create(1).Percent("Spotify")==80 && Presets.Create(2).Percent("Discord")==0 && !Presets.Create(3).Selected.Contains("chrome"),"preset routing failed");
      Console.WriteLine("PASS: voice impulse/noise rejection, voice onset, release behavior, preset routing.");
      var mtr=new MeterMotion();mtr.Add(95);Require(mtr.Level>25&&mtr.Level<60&&mtr.Peak==95,"meter attack or peak marker failed");for(int k=0;k<8;k++)mtr.Add(0);Require(mtr.Level<9&&mtr.Peak==95,"meter peak hold failed");for(int k=0;k<45;k++)mtr.Add(0);Require(mtr.Level==0&&mtr.Peak==0,"meter did not settle");
      var capper=new CapLevel();bool owns;
      var cutCap=capper.Target(.85f,65,true,out owns);
      Require(cutCap.HasValue&&Math.Abs(cutCap.Value-.65f)<.004&&owns,"cap did not apply");
      capper.Wrote(cutCap.Value,owns);
      var restoreCap=capper.Target(.65f,100,false,out owns);
      Require(restoreCap.HasValue&&Math.Abs(restoreCap.Value-.85f)<.004&&!owns,"cap did not restore original");
      Require(!capper.Target(.43f,65,true,out owns).HasValue&&!owns,"cap raised or overwrote manual lower volume");
      var looks=Appearance.Preset(0);
      Require(looks.Kind==0 && looks.Glass && looks.Pet,"default Gravity glass/pet missing");
      looks.Kind=3;looks.Ring=2;looks.Canvas=Color.Navy;looks.Accent=Color.Cyan;looks.Pet=false;looks.Grid=false;
      looks.Order.AddRange(new[]{"discord","chrome"});
      string style=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"appearance-"+Guid.NewGuid().ToString("N")+".test");
      try{
        looks.Save(style);looks.Glow=false;looks.Save(style);var stored=Appearance.Load(style);
        Require(stored.Accent.ToArgb()==Color.Cyan.ToArgb()&&stored.Canvas.ToArgb()==Color.Navy.ToArgb()&&stored.Kind==3&&stored.Ring==2&&stored.Glass&&!stored.Pet&&!stored.Grid&&!stored.Glow&&stored.Order.SequenceEqual(looks.Order),"appearance roundtrip failed");
      }finally{if(File.Exists(style))File.Delete(style);}
      var darkLook=Appearance.Preset(0);darkLook.Ring=1;darkLook.Pet=false;darkLook.Order.Add("discord");
      var switched=darkLook.WithPalette(true);
      Require(switched.IsDark && switched.Canvas.ToArgb()==Color.Black.ToArgb() && switched.Kind==2 && switched.Ring==1 && !switched.Pet && switched.Glass && switched.Order.SequenceEqual(darkLook.Order) && !darkLook.IsDark && !switched.WithPalette(false).IsDark,"theme switch changed existing layout or effects");
      Require(looks.WithPalette(looks.IsDark).Accent.ToArgb()==looks.Accent.ToArgb(),"current palette was reset");
      Console.WriteLine("PASS: light/dark palette switch keeps ring, effects and source order; legacy preferences still load.");
      var cal=new Calibration();int measured;
      for(int ms=0;ms<5300;ms+=30)cal.Add(ms,ms<2000?-55:-26);
      Require(cal.TryThreshold(out measured) && measured>=-42 && measured<=-39,"calibration did not separate speech from noise");
      var bad=new Calibration();for(int ms=0;ms<5300;ms+=30)bad.Add(ms,-52);
      Require(!bad.TryThreshold(out measured),"calibration accepted no speech");
      var profile=new MixPrefs{English=true,Amount=70,Threshold=-44,Device="Микрофон",Profile=2,HotMods=6,HotKey=(int)Keys.F8,Smooth=true,Filter=false};
      profile.Pinned.Add("Chrome");profile.Excluded.Add("Discord");
      profile.TourSeen=true;profile.PeakGuardEnabled=true;profile.PeakApps.Add("Chrome");profile.PeakApps.Add("Discord");
      profile.Selected.Add("Chrome");profile.Custom["spotify"]=80;profile.Custom["Discord"]=0;
      string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"profile-"+Guid.NewGuid().ToString("N")+".test");
      try{
        profile.Save(file);
        profile.Amount=75;profile.Save(file);
        var round=MixPrefs.Load(file);
        Require(round.English && round.Threshold==-44 && round.Device=="Микрофон" && round.Selected.Contains("CHROME"),"profile selection did not roundtrip");
        Require(round.Profile==2 && round.HotMods==6 && round.HotKey==(int)Keys.F8 && round.Smooth && !round.Filter,"behavior settings did not roundtrip");
        Require(round.TourSeen&&!new MixPrefs().TourSeen,"tour dismissal did not persist");Require(round.PeakApps.Count==2&&round.GuardsPeaks("chrome")&&!round.GuardsPeaks("discord")&&!round.GuardsPeaks("edge"),"peak selection, exclusion or fallback");
        round.PeakGuardEnabled=false;Require(!round.GuardsPeaks("chrome")&&!new MixPrefs{PeakGuardEnabled=true}.GuardsPeaks("chrome"),"peak guard is not opt-in");
        Require(round.Pinned.Contains("chrome")&&round.Excluded.Contains("discord"),"pinned and excluded sources did not persist");
        Require(round.Percent("chrome")==75 && round.Percent("Spotify")==80 && round.Percent("discord")==0,"per-app settings did not roundtrip");
        Require(Math.Abs(MixPrefs.Factor(0,round.Percent("spotify"))-.2)<.00001 && MixPrefs.Factor(0,round.Percent("discord"))==1,"per-app envelope failed");
      } finally { if(File.Exists(file))File.Delete(file); }
      Console.WriteLine("PASS: calibration, preferences replace and reload, per-app volume curves.");
      var gate=new Gate();
      for(int i=0;i<12;i++) gate.Tick(.1f,30*i,30);
      Require(gate.Speech && gate.Factor<.27,"attack didn't duck");
      gate.Tick(0,510,30);
      Require(gate.Speech,"hold too short");
      for(int i=18;i<=23;i++) gate.Tick(0,30*i,30);
      Require(!gate.Speech && gate.Factor>=.93,"fast release failed within 360ms");
      for(int i=24;i<=28;i++) gate.Tick(0,30*i,30);
      Require(gate.Factor==1,"release didn't return within 510ms");
      Require(Gate.FloorFromPercent(0)==1 && Gate.FloorFromPercent(50)==.5 && Gate.FloorFromPercent(75)==.25 && Gate.FloorFromPercent(100)==0,"attenuation endpoints wrong");
      var l=new Level(); var cut=l.Target(.8f,.25,true);
      Require(cut.HasValue && Math.Abs(cut.Value-.2)<.01,"relative volume incorrect");
      l.Wrote(cut.Value,true);
      Require(Math.Abs(l.Target(.2f,1,true).Value-.8)<.01,"volume not restored");
      // Simulate an interrupted Windows write: do not call Wrote on this tick.
      Require(l.Owns&&Math.Abs(l.Target(.2f,1,true).GetValueOrDefault()-.8)<.01,"retry lost the original volume");
      l.Wrote(.8f,false);
      Require(!l.Owns&&!l.Target(.8f,1,true).HasValue,"successful restore did not release ownership");
      Require(fast.SpeechSince==-1,"speech indicator was not cleared on silence");
      Console.WriteLine("PASS: restoration retains ownership through an interrupted volume write and then releases it.");
      l=new Level();cut=l.Target(.8f,.25,true);l.Wrote(cut.Value,true);
      Require(!l.Target(.55f,.25,true).HasValue && !l.Target(.55f,1,true).HasValue,"manual adjustment overridden");
      l=new Level();cut=l.Target(.8f,Gate.FloorFromPercent(100),true);
      Require(cut.HasValue && cut.Value==0,"100% did not silence");l.Wrote(0,true);
      Require(Math.Abs(l.Target(0,0,false).Value-.8)<.01,"0% did not immediately restore");
      if(devices) {
        var m=Mic.Devices();
        var sessions=Sound.List();
        foreach(var s in sessions)s.Dispose();
        Console.WriteLine("Output session enumeration OK. {0} explicit microphone(s), {1} session(s).",m.Count-1,sessions.Count);
      }
      if(silentOutput) SilentOutput();
      if(ui) Ui();
      Console.WriteLine("PASS: attack, hold, release, restore, manual override.");
    }
    static void Ui(){
      Application.EnableVisualStyles();
      Application.SetCompatibleTextRenderingDefault(false);
      using(var m=new Mixer(false,true){ShowInTaskbar=false,Opacity=0}) {
        using(var t=new Timer{Interval=300}){
          t.Tick+=delegate{t.Stop();m.ExerciseUi();m.Close();};
          m.Shown+=delegate{t.Start();};
          Application.Run(m);
        }
      }
      Console.WriteLine("PASS: WinForms startup and clean close, microphone not enabled.");
    }
    static void SilentOutput(){
      const int rate=16000, bytes=rate*2*2;
      using(var wave=new System.IO.MemoryStream()){
        var w=new System.IO.BinaryWriter(wave);
        w.Write(new byte[]{82,73,70,70}); w.Write(bytes+36);
        w.Write(new byte[]{87,65,86,69,102,109,116,32}); w.Write(16);
        w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate*2); w.Write((short)2); w.Write((short)16);
        w.Write(new byte[]{100,97,116,97}); w.Write(bytes); w.Write(new byte[bytes]); w.Flush();
        wave.Position=0;
        using(var player=new System.Media.SoundPlayer(wave)){
          player.Load(); player.PlayLooping();
          try{
            int self=Process.GetCurrentProcess().Id; List<Session> all=null; Session own=null;
            for(int i=0;i<20;i++){
              System.Threading.Thread.Sleep(60);
              all=Sound.List(true);
              own=all.FirstOrDefault(x=>x.Pid==self);
              if(own!=null) break;
              foreach(var x in all)x.Dispose();
              all=null;
            }
            Require(own!=null,"silent test session not visible");
            try{
              Guid ctx=Guid.NewGuid();float start,v;
              Require(own.Volume.GetMasterVolume(out start)>=0,"test session read failed");
              try{
                Require(own.Volume.SetMasterVolume(.8f,ref ctx)>=0,"test volume not writable");
                Require(own.IsActive(),"silent output did not expose a running source");
                var limit=new CapLevel();
                bool adjusted;
                var top=limit.Target(.8f,65,true,out adjusted);
                Require(top.HasValue&&adjusted&&own.Volume.SetMasterVolume(top.Value,ref ctx)>=0,"cap write failed");
                limit.Wrote(top.Value,adjusted);
                Require(own.Volume.GetMasterVolume(out v)>=0&&Math.Abs(v-.65f)<.006f,"cap not observable");
                var backLimit=limit.Target(v,100,false,out adjusted);
                Require(backLimit.HasValue&&!adjusted&&own.Volume.SetMasterVolume(backLimit.Value,ref ctx)>=0,"cap restore failed");
                Require(own.Volume.GetMasterVolume(out v)>=0&&Math.Abs(v-.8f)<.006f,"cap restore not observable");
                var l=new Level();Sound.Apply(own,l,.25,true);
                Require(own.Volume.GetMasterVolume(out v)>=0 && Math.Abs(v-.2f)<.012f,"test stream not ducked");
                float? abandoned=l.Target(v,1,true);
                Require(abandoned.HasValue&&l.Owns,"original level lost before simulated Windows write interruption");
                Sound.Apply(own,l,1,true);
                Require(own.Volume.GetMasterVolume(out v)>=0 && Math.Abs(v-.8f)<.012f,"test stream not restored");
                var g=new Gate{Floor=Gate.FloorFromPercent(100)};
                for(int i=0;i<15;i++){
                  g.Tick(.1f,30*i,30); Sound.Apply(own,l,g.Factor,true);
                }
                Require(own.Volume.GetMasterVolume(out v)>=0 && v==0,"100% did not reach zero on Windows");
                for(int i=15;i<=26;i++){
                  g.Tick(0,30*i,30); Sound.Apply(own,l,g.Factor,true);
                }
                Require(own.Volume.GetMasterVolume(out v)>=0 && v>=.72f,"less than 90% restored within 360ms");
                for(int i=27;i<=31;i++){
                  g.Tick(0,30*i,30); Sound.Apply(own,l,g.Factor,true);
                }
                Require(own.Volume.GetMasterVolume(out v)>=0 && Math.Abs(v-.8f)<.004f,"test stream did not fully restore within 510ms");
                Sound.Apply(own,l,Gate.FloorFromPercent(50),true);
                Require(own.Volume.GetMasterVolume(out v)>=0 && Math.Abs(v-.4f)<.006f,"50% did not halve volume");
                Sound.Apply(own,l,Gate.FloorFromPercent(0),false);
                Require(own.Volume.GetMasterVolume(out v)>=0 && Math.Abs(v-.8f)<.004f,"0% bypass did not restore volume");
                var crash=new Level();
                Sound.Apply(own,crash,.25,true);
                Require(own.Volume.GetMasterVolume(out v)>=0&&Math.Abs(v-.2f)<.004f,"crash test duck missing");
                VolumeRecovery.Finish(true);
                Require(own.Volume.GetMasterVolume(out v)>=0&&Math.Abs(v-.8f)<.004f,"audio helper failed to restore after parent pipe closed");
                Console.WriteLine("PASS: helper restored the isolated silent session after parent pipe closed.");
              } finally {own.Volume.SetMasterVolume(start,ref ctx);}
            } finally {foreach(var x in all)x.Dispose();}
          } finally {player.Stop();}
        }
      }
      Console.WriteLine("PASS: an isolated silent Windows audio session reduced and restored; no other output changed.");
    }
  }
}
