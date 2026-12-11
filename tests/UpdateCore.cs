using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using QuietMix;

internal static class UpdateCoreTest {
  static int checks;
  static void Assert(bool condition,string name){if(!condition)throw new Exception(name);checks++;}
  static void Reject(Action fn,string name){try{fn();}catch(InvalidDataException){checks++;return;}throw new Exception(name);}
  static string Document(string version,string name="QuietMix-Windows-x64.zip",string hash=null,bool pre=false,bool draft=false,string owner="Emoculture"){
    return "{\"tag_name\":\"v"+version+"\",\"draft\":"+(draft?"true":"false")+",\"prerelease\":"+(pre?"true":"false")+
      ",\"body\":\"## New\\n- Detail\",\"assets\":[{\"name\":\""+name+"\",\"size\":1000,\"digest\":\""+(hash??("sha256:"+new string('a',64)))+
      "\",\"browser_download_url\":\"https://github.com/"+owner+"/QuietMix/releases/download/v"+version+"/"+name+"\"}]}";
  }
  static byte[] Zip(byte[] payload,params string[] names){
    using(var ms=new MemoryStream()){
      using(var z=new ZipArchive(ms,ZipArchiveMode.Create,true))foreach(string name in names)using(var b=z.CreateEntry(name).Open())b.Write(payload,0,payload.Length);
      return ms.ToArray();
    }
  }
  static void Main(string[] args){
    const string installed=QuietUpdate.Current;
    Assert(QuietUpdate.IsNewer(installed,"1.0.2"),"stable replaces preview at same numeric version");
    Assert(!QuietUpdate.IsNewer("1.0.2","1.0.2"),"stable equality");
    Assert(!QuietUpdate.IsNewer(installed,"1.0.1"),"downgrade");
    Assert(!QuietUpdate.IsNewer(installed,"1.0.3-preview.1"),"prerelease");
    Assert(QuietUpdate.IsNewer("1.9.9","1.10.0"),"numeric comparison");
    var next=QuietUpdate.Select(Document("1.0.3"),installed);
    Assert(next!=null&&next.Version=="1.0.3"&&next.Notes.Contains("Detail"),"exact asset and notes selected");
    Assert(QuietUpdate.Select(Document("1.0.3",pre:true),installed)==null,"prerelease rejected");
    Assert(QuietUpdate.Select(Document("1.0.3",draft:true),installed)==null,"draft rejected");
    Assert(QuietUpdate.Select(Document("1.0.3",owner:"Other"),installed)==null,"foreign repo rejected");
    Assert(QuietUpdate.Select(Document("1.0.3",hash:"invalid"),installed)==null,"missing SHA rejected");
    Assert(QuietUpdate.Select(Document("1.0.3",name:"alternative.zip"),installed)==null,"unexpected filename rejected");
    Reject(()=>QuietUpdate.ReadBounded(new MemoryStream(new byte[64]),32),"bounded read");
    var real=File.ReadAllBytes(args[0]);
    var included=QuietUpdate.Extract(Zip(real,"QuietMix.exe","../never-written.txt"));
    Assert(QuietUpdate.Hash(included)==QuietUpdate.Hash(real),"extract x64 executable only to memory");
    Assert(FileVersionInfo.GetVersionInfo(args[0]).ProductVersion==installed,"published binary version");
    Reject(()=>QuietUpdate.Extract(Zip(real,"../QuietMix.exe")),"nested zip member");
    Reject(()=>QuietUpdate.Extract(Zip(real,"QuietMix.exe","quietmix.exe")),"duplicate names");
    Reject(()=>QuietUpdate.Extract(Zip(new byte[501],"QuietMix.exe")),"not an executable");
    if(args.Length>1){
      Assert(QuietUpdate.Select(File.ReadAllText(args[1]),installed)==null,"live release feed does not offer a downgrade");
    }
    Console.WriteLine(checks+" updater checks passed");
  }
}
