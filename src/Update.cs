using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace QuietMix {
  internal static class QuietUpdate {
    const string Repo="Emoculture/QuietMix";
    const string Api="https://api.github.com/repos/"+Repo+"/releases/latest";
    const string Asset="QuietMix-Windows-x64.zip";
    const string StagePrefix=".quietmix-update-";
    internal const string Current="1.0.2-preview.3";
    const int ZipLimit=32*1024*1024, FileLimit=24*1024*1024;
    internal sealed class Release {
      internal string Version, Url, Digest, Notes;
      internal int Size;
    }

    [DataContract] sealed class ReleaseDocument {
      [DataMember(Name="draft",IsRequired=true)] public bool Draft {get;set;}
      [DataMember(Name="prerelease",IsRequired=true)] public bool Prerelease {get;set;}
      [DataMember(Name="tag_name",IsRequired=true)] public string Tag {get;set;}
      [DataMember(Name="body")] public string Notes {get;set;}
      [DataMember(Name="assets")] public AssetDocument[] Assets {get;set;}
    }
    [DataContract] sealed class AssetDocument {
      [DataMember(Name="name")] public string Name {get;set;}
      [DataMember(Name="size")] public long Size {get;set;}
      [DataMember(Name="digest")] public string Digest {get;set;}
      [DataMember(Name="browser_download_url")] public string Url {get;set;}
    }
    internal static Version Stable(string s){
      Version v;
      return s!=null&&Regex.IsMatch(s,@"\A(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\.(0|[1-9][0-9]{0,4})\z")&&Version.TryParse(s,out v)?v:null;
    }
    internal static bool IsNewer(string current,string candidate){
      var next=Stable(candidate);
      if(next==null||current==null)return false;
      int hyphen=current.IndexOf('-');
      var old=Stable(hyphen<0?current:current.Substring(0,hyphen));
      return old!=null&&(next>old||(next==old&&hyphen>0));
    }
    internal static Release Select(string json,string current){
      var reader=new DataContractJsonSerializer(typeof(ReleaseDocument),new DataContractJsonSerializerSettings{MaxItemsInObjectGraph=4096});
      ReleaseDocument root;
      using(var stream=new MemoryStream(Encoding.UTF8.GetBytes(json),false))root=(ReleaseDocument)reader.ReadObject(stream);
      if(root==null||root.Draft||root.Prerelease)return null;
      string tag=root.Tag??"";
      if(!tag.StartsWith("v",StringComparison.Ordinal)||!IsNewer(current,tag.Substring(1)))return null;
      Release match=null;
      string notes=root.Notes??"";
      if(notes.Length>16000)notes=notes.Substring(0,16000);
      foreach(var a in root.Assets??new AssetDocument[0]){
        if(a==null||a.Name!=Asset)continue;
        string digest=a.Digest??"",url=a.Url??"";
        if(match!=null||a.Size<1||a.Size>ZipLimit||!Regex.IsMatch(digest,@"\Asha256:[0-9a-f]{64}\z",RegexOptions.IgnoreCase)
            ||url!="https://github.com/"+Repo+"/releases/download/"+tag+"/"+Asset)return null;
        match=new Release {Version=tag.Substring(1),Notes=notes,Digest=digest.Substring(7),Url=url,Size=(int)a.Size};
      }
      return match;
    }
    static bool Allowed(Uri u,bool api){
      if(u==null||!u.IsAbsoluteUri||u.Scheme!="https"||!u.IsDefaultPort||u.UserInfo.Length!=0||u.Fragment.Length!=0)return false;
      if(api)return u.AbsoluteUri==Api;
      return u.Host=="release-assets.githubusercontent.com"||u.Host=="objects.githubusercontent.com"||
        (u.Host=="github.com"&&u.AbsolutePath.StartsWith("/"+Repo+"/releases/download/",StringComparison.Ordinal));
    }
    static byte[] Get(string address,int maximum,bool api){
      var uri=new Uri(address);
      for(int hops=0;hops<4;hops++){
        if(!Allowed(uri,api))throw new InvalidDataException("Unexpected update host.");
        var request=(HttpWebRequest)WebRequest.Create(uri);
        request.AllowAutoRedirect=false;
        request.ReadWriteTimeout=12000;request.Timeout=15000;
        request.UserAgent="QuietMix/"+Current;
        request.Accept=api?"application/vnd.github+json":"application/octet-stream";
        using(var response=(HttpWebResponse)request.GetResponse()){
          int code=(int)response.StatusCode;
          if(code==301||code==302||code==303||code==307||code==308){
            string location=response.Headers["Location"];
            if(String.IsNullOrEmpty(location))throw new InvalidDataException("Missing redirect.");
            uri=new Uri(uri,location);continue;
          }
          if(code!=200||response.ContentLength>maximum)throw new InvalidDataException("Unexpected update size or response.");
          using(var src=response.GetResponseStream()){
            if(src==null)throw new EndOfStreamException();
            return ReadBounded(src,maximum);
          }
        }
      }
      throw new InvalidDataException("Too many redirects.");
    }
    internal static byte[] ReadBounded(Stream src,int maximum){
      using(var dst=new MemoryStream()){
        byte[] buffer=new byte[32768];int count;var elapsed=Stopwatch.StartNew();
        while((count=src.Read(buffer,0,buffer.Length))>0){
          if(elapsed.ElapsedMilliseconds>45000)throw new IOException("Update timed out.");
          if(dst.Length+count>maximum)throw new InvalidDataException("Update exceeds limit.");
          dst.Write(buffer,0,count);
        }
        return dst.ToArray();
      }
    }
    internal static Release Check(){return Select(Encoding.UTF8.GetString(Get(Api,512*1024,true)),Current);}
    static string Hex(byte[] value){return BitConverter.ToString(value).Replace("-","").ToLowerInvariant();}
    internal static string Hash(byte[] bytes){using(var sha=SHA256.Create())return Hex(sha.ComputeHash(bytes));}
    static string HashFile(string path){using(var sha=SHA256.Create())using(var stream=File.OpenRead(path))return Hex(sha.ComputeHash(stream));}
    internal static byte[] Extract(byte[] zipped){
      using(var data=new MemoryStream(zipped,false))
      using(var archive=new ZipArchive(data,ZipArchiveMode.Read,false)){
        ZipArchiveEntry entry=null;
        foreach(var e in archive.Entries){
          if(!String.Equals(e.FullName,"QuietMix.exe",StringComparison.OrdinalIgnoreCase))continue;
          if(entry!=null)throw new InvalidDataException("Duplicate executable.");
          entry=e;
        }
        if(entry==null||entry.Length<256||entry.Length>FileLimit)throw new InvalidDataException("Invalid executable size.");
        byte[] bytes;
        using(var f=entry.Open())bytes=ReadBounded(f,FileLimit);
        if(bytes.LongLength!=entry.Length||bytes[0]!='M'||bytes[1]!='Z')throw new InvalidDataException("Invalid executable.");
        int pe=BitConverter.ToInt32(bytes,60);
        if(pe<64||pe>bytes.Length-26||BitConverter.ToInt32(bytes,pe)!=0x00004550||BitConverter.ToUInt16(bytes,pe+4)!=0x8664||
          BitConverter.ToUInt16(bytes,pe+24)!=0x20b)throw new InvalidDataException("Not a Windows x64 executable.");
        return bytes;
      }
    }
    static bool Reparse(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;}
    static void ClearStage(string dir){
      try{File.Delete(Path.Combine(dir,"incoming.exe"));}catch{}
      try{File.Delete(Path.Combine(dir,"apply.exe"));}catch{}
      try{Directory.Delete(dir,false);}catch{}
    }
    internal static void CleanAfterHelper(string name){
      if(!Regex.IsMatch(name??"", @"\A\.quietmix-update-[0-9a-f]{32}\z"))return;
      string dir=Path.Combine(Path.GetDirectoryName(OwnPath()),name);
      ThreadPool.QueueUserWorkItem(delegate{
        for(int i=0;i<5;i++){
          Thread.Sleep(1200);
          try{if(!Directory.Exists(dir)||Reparse(dir))return;ClearStage(dir);}catch{return;}
        }
      });
    }
    static string OwnPath(){return System.Reflection.Assembly.GetExecutingAssembly().Location;}
    static void Launch(string path,string args,string directory){
      using(var process=Process.Start(new ProcessStartInfo(path,args){UseShellExecute=false,WorkingDirectory=directory,CreateNoWindow=true})){
        if(process==null)throw new InvalidOperationException("Could not launch QuietMix.");
      }
    }
    // Starts a dedicated helper before the app quits; only successful preparation can request Close().
    internal static void Prepare(Release release){
      if(release==null||!IsNewer(Current,release.Version))throw new InvalidDataException();
      string own=OwnPath(),root=Path.GetDirectoryName(own);
      if(!String.Equals(Path.GetFileName(own),"QuietMix.exe",StringComparison.OrdinalIgnoreCase)||Reparse(root)||Reparse(own))
        throw new IOException("Extract QuietMix.exe into a regular writable folder.");
      byte[] zip=Get(release.Url,release.Size,false);
      if(zip.Length!=release.Size||!String.Equals(Hash(zip),release.Digest,StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("The update checksum did not match.");
      byte[] next=Extract(zip);
      string dir=Directory.CreateDirectory(Path.Combine(root,StagePrefix+Guid.NewGuid().ToString("N"))).FullName;
      try{
        string ready=Path.Combine(dir,"incoming.exe"),helper=Path.Combine(dir,"apply.exe");
        using(var output=new FileStream(ready,FileMode.CreateNew,FileAccess.Write,FileShare.None)){output.Write(next,0,next.Length);output.Flush(true);}
        var info=FileVersionInfo.GetVersionInfo(ready);
        if(info.ProductVersion!=release.Version)throw new InvalidDataException("Executable version does not match the tag.");
        File.Copy(own,helper,false);
        using(var me=Process.GetCurrentProcess()){
          Launch(helper,"--quietmix-apply "+me.Id+" "+me.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture)+" "+Hash(next)+" "+HashFile(own)+" "+release.Version,root);
        }
      }catch{ClearStage(dir);throw;}
    }
    static bool ValidHash(string h){return Regex.IsMatch(h??"",@"\A[0-9a-f]{64}\z");}
    internal static void Apply(string[] args){
      string own=OwnPath(),dir=Path.GetDirectoryName(own);int pid;long start;
      if(args.Length!=6||Path.GetFileName(own)!="apply.exe"||
         !Regex.IsMatch(Path.GetFileName(dir),@"\A\.quietmix-update-[0-9a-f]{32}\z")||
         !Int32.TryParse(args[1],out pid)||pid<=0||!Int64.TryParse(args[2],out start)||
         !ValidHash(args[3])||!ValidHash(args[4])||!IsNewer(Current,args[5]))return;
      string parent=Path.GetDirectoryName(dir),target=Path.Combine(parent,"QuietMix.exe"),staged=Path.Combine(dir,"incoming.exe"),backup=Path.Combine(parent,"QuietMix.previous.exe");
      try{
        using(var old=Process.GetProcessById(pid)){
          if(old.StartTime.ToUniversalTime().Ticks!=start||!String.Equals(old.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase)||!old.WaitForExit(45000))throw new IOException();
        }
      }catch(ArgumentException){ } // The original process has already exited.
      catch{ClearStage(dir);return;}
      bool swapped=false;
      try{
        using(var guard=new Mutex(false,@"Local\QuietMix.SingleInstance")){
          bool acquired=false;
          try{
            try{acquired=guard.WaitOne(12000);}catch(AbandonedMutexException){acquired=true;}
            if(!acquired||Reparse(dir)||Reparse(parent)||Reparse(target)||Reparse(staged)||(File.Exists(backup)&&Reparse(backup)))throw new IOException();
            if(HashFile(target)!=args[4]||HashFile(staged)!=args[3]||FileVersionInfo.GetVersionInfo(staged).ProductVersion!=args[5])throw new InvalidDataException();
            File.Replace(staged,target,backup,true);swapped=true;
          }finally{if(acquired)guard.ReleaseMutex();}
        }
        Launch(target,"--quietmix-clean "+Path.GetFileName(dir),parent);
      }catch{
        try{
          if(swapped)File.Replace(backup,target,null,true);
          if(File.Exists(target)&&!Reparse(target)&&HashFile(target)==args[4])Launch(target,"--quietmix-clean "+Path.GetFileName(dir)+" --quietmix-update-failed",parent);
        }catch{}
      }finally{ClearStage(dir);}
    }
  }
}
