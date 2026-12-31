using System; using System.IO; using System.IO.Compression; using System.Linq; using PitCrew;
static class Tests {
  static int bad; static void Ok(bool c,string n){ Console.WriteLine((c?"PASS ":"FAIL ")+n); if(!c)bad++; }
  static void W(string f,string t){ Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllText(f,t); File.SetLastWriteTimeUtc(f,new DateTime(2020,1,1)); }
  static string Throws(Action a){ try{a();return null;}catch(Oops e){return e.Message;} }
  static string R(string f){return File.Exists(f)?File.ReadAllText(f):null;}
  static void Proj(string d,string v){ W(d+"/Game.uproject","{\"EngineAssociation\": \"5.8\", \"v\":\""+v+"\"}"); W(d+"/Source/GameEditor.Target.cs","Type = TargetType.Editor;"); W(d+"/Source/Game.Target.cs","Type = TargetType.Game;"); W(d+"/Source/Game/Game.Build.cs","x"); W(d+"/Source/Game/A.cpp","a"+v); W(d+"/Source/Game/Same.cpp","same"); }
  // a pretend GitHub on this PC, to check the sign-in and the private download
  static void SignInTests(string t){
    Sys.Home=t+"/gh"; int port; var probe=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0); probe.Start(); port=((System.Net.IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
    string at="http://localhost:"+port; var l=new System.Net.HttpListener(); l.Prefixes.Add(at+"/"); l.Start(); int polls=0; string leaked="no"; var sent=new System.Collections.Generic.List<string>();
    new System.Threading.Thread(()=>{ try{ while(true){ var c=l.GetContext(); string path=c.Request.Url.AbsolutePath, auth=c.Request.Headers["Authorization"], form=new StreamReader(c.Request.InputStream).ReadToEnd(), body=""; int code=200;
      if(path=="/login/device/code") body="{\"device_code\":\"dev\",\"user_code\":\"ABCD-1234\",\"verification_uri\":\"http://evil.example/\",\"interval\":1,\"expires_in\":900}";
      else if(path=="/login/oauth/access_token"&&form.Contains("refresh_token=r1")) body="{\"access_token\":\"a2\",\"refresh_token\":\"r2\",\"expires_in\":28800}";
      else if(path=="/login/oauth/access_token") body=++polls<2?"{\"error\":\"authorization_pending\"}":"{\"access_token\":\"a1\",\"refresh_token\":\"r1\",\"expires_in\":1}";
      else if(path.EndsWith("/releases/latest")){ sent.Add(auth); body="{\"assets\":[{\"name\":\"latest.json\",\"url\":\""+at+"/asset/1\"},{\"name\":\"other\",\"url\":\"http://evil.example/x\"}]}"; }
      else if(path=="/asset/1"){ sent.Add(auth); code=302; c.Response.RedirectLocation=at+"/storage"; }
      else if(path=="/storage"){ leaked=auth??"none"; body="the file"; }
      else code=404;
      c.Response.StatusCode=code; var b=System.Text.Encoding.UTF8.GetBytes(body); c.Response.OutputStream.Write(b,0,b.Length); c.Response.Close(); } }catch(Exception){} }){IsBackground=true}.Start();
    GitHub.Web=GitHub.Api=at; Ok(!GitHub.SignedIn,"starts signed out");
    var d=GitHub.Start("Iv1.0123456789abcdef"); Ok(d.User=="ABCD-1234"&&d.Uri=="https://github.com/login/device","code shown, odd address ignored");
    Ok(!GitHub.Poll("Iv1.0123456789abcdef",d)&&GitHub.Poll("Iv1.0123456789abcdef",d)&&GitHub.SignedIn,"waits, then signs in");
    Ok(!System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(Sys.Home+"/github.dat")).Contains("a1"),"sign-in saved encrypted");
    Ok(new StreamReader(GitHub.Asset("latest","latest.json")).ReadToEnd()=="the file","private file downloaded");
    Ok(sent.Count==2&&sent[0]=="Bearer a2"&&sent[1]=="Bearer a2"&&leaked=="none","expired sign-in renewed, storage gets none of it");
    GitHub.SignOut(); Ok(!GitHub.SignedIn,"signs out"); l.Stop();
  }
  // itch.io: a pretend butler that writes down what it was asked and answers the way the real one does
  static void ItchTests(string t){
    Ok(Itch.PageOf(" https://Half-Mile.itch.io/quarter-mile-ladder?x=1 ")=="half-mile/quarter-mile-ladder"&&Itch.PageOf("me/my-game")=="me/my-game"&&Itch.PageOf("https://itch.io/dashboard")==null&&Itch.PageOf("https://a.itch.io.evil.com/b")==null&&Itch.PageOf("a/b --hidden")==null&&Itch.PageOf("")==null,"itch.io address read");
    Ok(Itch.Address("me/my-game")=="https://me.itch.io/my-game"&&Itch.WebOf(t)==null,"itch.io address made"); W(t+"/it/Web/index.html","x"); Ok(Itch.WebOf(t+"/it")!=null,"browser version found");
    string b=t+"/it/butler"+(Sys.Windows?".cmd":""), said=t+"/it/said.txt"; Itch.Butler=b; Itch.Creds=t+"/it/creds"; Ok(!Itch.HasTool&&!Itch.SignedIn,"itch.io starts without tool or sign-in");
    Action<string,int> be=(line,code)=>{ if(Sys.Windows) File.WriteAllText(b,"@echo off\r\necho %*>>\""+said+"\"\r\necho "+line+"\r\nexit /b "+code+"\r\n"); else { File.WriteAllText(b,"#!/bin/sh\necho \"$@\" >> '"+said+"'\necho '"+line+"'\nexit "+code+"\n"); System.Diagnostics.Process.Start("chmod","+x '"+b+"'").WaitForExit(); } };
    be("{\"type\":\"progress\",\"progress\":0.5}",0); double most=0; var i=new Itch{Page="me/my-game",Version="2.0.0",Zip=t+"/it/My Game.zip",Web=t+"/it/Web"}; i.Progress=(w,x)=>most=Math.Max(most,x); i.Run();
    var s=File.ReadAllLines(said); Ok(s.Length==2&&s[0].Contains("push --json --if-changed --userversion 2.0.0")&&s[0].Contains("My Game.zip")&&s[0].TrimEnd().EndsWith("me/my-game:windows")&&s[1].TrimEnd().EndsWith("me/my-game:web"),"both versions sent to itch.io"); Ok(most==0.5,"itch.io progress read");
    be("{\"type\":\"error\",\"message\":\"itch.io API error (400): invalid game\"}",1); Ok(Throws(()=>i.Run()).Contains("has no page at https://me.itch.io/my-game"),"missing itch.io page explained");
    be("{\"type\":\"error\",\"message\":\"invalid key\"}",1); Ok(Throws(()=>i.Run()).Contains("sign in again"),"old itch.io sign-in explained"); i.Stop=true; bool st=false; try{i.Run();}catch(OperationCanceledException){st=true;} Ok(st,"itch.io upload stops");
    if(Sys.Windows&&Environment.GetEnvironmentVariable("CI")!=null){ Itch.Butler=t+"/it/real/butler.exe"; string e=null; try{Itch.Get();}catch(Exception x){e=x.Message;} Ok(e==null&&Itch.HasTool,"the real upload tool downloads "+e);
      if(Itch.HasTool){ var r=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Itch.Butler,"push --help"){UseShellExecute=false,RedirectStandardError=true,RedirectStandardOutput=true}); string o=r.StandardError.ReadToEnd()+r.StandardOutput.ReadToEnd(); r.WaitForExit(); Ok(o.Contains("--if-changed")&&o.Contains("--userversion"),"it knows the options Pit Crew uses"); if(!o.Contains("--if-changed")) Console.WriteLine(o);
        var v=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Itch.Butler,"push --json --if-changed --dry-run --userversion 2.0.0 \""+t+"/it/Web\" me/my-game:web"){UseShellExecute=false,RedirectStandardError=true,RedirectStandardOutput=true}); string vo=v.StandardOutput.ReadToEnd()+v.StandardError.ReadToEnd(); v.WaitForExit(); Console.WriteLine("     butler says "+v.ExitCode+": "+vo.Replace("\n"," | ")); Ok(vo.TrimStart().StartsWith("{"),"it answers in the form Pit Crew reads"); } }
  }
  // posting: a pretend GitHub that keeps releases, breaks the first upload and refuses when told to
  static void PostTests(string t){
    Sys.Home=t+"/ghp"; var probe=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0); probe.Start(); int port=((System.Net.IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
    string at="http://localhost:"+port; var l=new System.Net.HttpListener(); l.Prefixes.Add(at+"/"); l.Start(); var did=new System.Collections.Generic.List<string>(); string rel="", assets="", posted=""; int refuse=0, breaks=1; bool auths=true; long got=0;
    new System.Threading.Thread(()=>{ while(true){ System.Net.HttpListenerContext c; try{ c=l.GetContext(); }catch(Exception){ return; } try{ string path=c.Request.Url.AbsolutePath, m=c.Request.HttpMethod, body="{}"; int code=200; var ms=new MemoryStream();
      if(path=="/login/oauth/access_token"){ c.Request.InputStream.CopyTo(ms); body="{\"access_token\":\"w1\",\"refresh_token\":\"\"}"; }
      else { if(c.Request.Headers["Authorization"]!="Bearer w1") auths=false; did.Add(m+" "+path);
        if(m=="POST"&&path.EndsWith("/assets")&&breaks-->0){ c.Response.Abort(); continue; }
        c.Request.InputStream.CopyTo(ms); string text=System.Text.Encoding.UTF8.GetString(ms.ToArray());
        if(refuse!=0&&m!="GET"){ code=refuse; body="{\"message\":\"Resource not accessible by integration\"}"; }
        else if(m=="GET"&&path.EndsWith("/releases")) body="["+rel+"]";
        else if(m=="GET") body="["+assets+"]";
        else if(m=="DELETE"){ code=204; body=""; assets=""; }
        else if(m=="POST"&&path.EndsWith("/releases")){ posted=text; body="{\"id\":7,\"draft\":true}"; }
        else if(m=="POST"){ got+=ms.Length; string nm=c.Request.QueryString["name"]; var h=string.Concat(System.Security.Cryptography.SHA256.Create().ComputeHash(ms.ToArray()).Select(b=>b.ToString("x2")).ToArray()); body="{\"id\":9,\"name\":\""+nm+"\",\"state\":\"uploaded\",\"size\":"+ms.Length+",\"digest\":\"sha256:"+h+"\"}"; assets+=(assets==""?"":",")+body; }
        else if(m=="PATCH"){ posted=text; body="{\"draft\":false,\"tag_name\":\"v2.0.0\"}"; } }
      c.Response.StatusCode=code; var o=System.Text.Encoding.UTF8.GetBytes(body); if(code!=204) c.Response.OutputStream.Write(o,0,o.Length); c.Response.Close(); }catch(Exception){} } }){IsBackground=true}.Start();
    GitHub.Web=GitHub.Api=GitHub.Uploads=at; Poster.Wait=100; string g=t+"/pg", s=g+"/Saved/Share"; var big=new byte[3000000]; new Random(1).NextBytes(big);
    Ok(Poster.RepoOf(g)==null&&Throws(()=>Poster.Read(g,"X"))!=null,"no players' page, no posting"); W(g+"/Updater/Share/repo.txt","https://github.com/Some-One/My-Game\n"); Ok(Poster.RepoOf(g)=="Some-One/My-Game","players' page read");
    W(t+"/pe/Updater/Share/repo.txt","https://github.com.evil.example/a/b"); Ok(Poster.RepoOf(t+"/pe")==null,"other sites refused"); Ok(Throws(()=>Poster.Read(g,"X")).Contains("Share game first"),"nothing made yet");
    Directory.CreateDirectory(s); File.WriteAllBytes(s+"/G-Windows.zip",big); string sha=string.Concat(System.Security.Cryptography.SHA256.Create().ComputeHash(big).Select(b=>b.ToString("x2")).ToArray());
    W(s+"/latest.json","{\"version\":\"2.0.0\",\"file\":\"G-Windows.zip\",\"size\":3000000,\"sha256\":\""+sha+"\",\"notes\":\"It's \\\"new\\\".\"}");
    var q=Poster.Read(g,"QuarterMileLadder"); Ok(q.Title=="Quarter Mile Ladder 2.0.0"&&q.Notes=="It's \"new\".","finished game read"); Ok(Throws(()=>q.Run()).Contains("Sign in"),"needs its own sign-in");
    GitHub.Poll("Iv1.0123456789abcdef",new DeviceCode{Device="d",Interval=1},GitHub.Post_); Ok(GitHub.CanPost&&!GitHub.SignedIn,"posting sign-in is separate");
    rel="{\"tag_name\":\"v1.9.0\",\"draft\":false,\"id\":1}"; double top=0; q.Progress=(w,p)=>top=Math.Max(top,p); q.Run();
    Ok(got==3000000+new FileInfo(s+"/latest.json").Length&&top==1,"both files sent whole after a broken upload"); Ok(did[did.Count-1]=="PATCH /repos/Some-One/My-Game/releases/7"&&posted.Contains("\"draft\":false")&&posted.Contains("\"make_latest\":\"true\""),"public only at the very end"); Ok(did.Count(x=>x=="POST /repos/Some-One/My-Game/releases")==1&&auths,"one release, always signed in");
    rel="{\"tag_name\":\"v2.0.0\",\"draft\":true,\"id\":7}"; got=0; did.Clear(); q.Run(); Ok(got==0&&!did.Contains("POST /repos/Some-One/My-Game/releases"),"an unfinished draft is finished, not repeated");
    rel="{\"tag_name\":\"v2.0.0\",\"draft\":false,\"id\":7}"; Ok(Throws(()=>q.Run()).Contains("already posted"),"same version refused"); rel="{\"tag_name\":\"v2.0.1\",\"draft\":false,\"id\":7}"; Ok(Throws(()=>q.Run()).Contains("newer"),"older version refused");
    rel=""; refuse=403; Ok(Throws(()=>q.Run()).Contains("Read and write"),"missing permission explained"); refuse=0;
    { assets=""; W(t+"/pg-web/MyGame-Web.zip","web"); q.Web=t+"/pg-web/MyGame-Web.zip"; var said=new System.Collections.Generic.List<string>(); var keep=q.Progress; q.Progress=(w,p)=>said.Add(w); q.Run(); Ok(said.Contains("Uploading the browser version")||assets.Contains("MyGame-Web.zip"),"browser version goes on the release"); q.Web=null; q.Progress=keep; }
    assets=""; did.Clear(); q.Progress=(w,p)=>{ if(p>.3) q.Stop=true; }; bool st=false; try{ q.Run(); }catch(OperationCanceledException){ st=true; } Ok(st&&!did.Any(x=>x.StartsWith("PATCH")),"stopping leaves nothing public"); q.Stop=false; q.Progress=(w,p)=>{};
    big[5]++; File.WriteAllBytes(s+"/G-Windows.zip",big); Ok(Throws(()=>q.Run()).Contains("has changed"),"altered game refused"); File.WriteAllText(s+"/G-Windows.zip","x"); Ok(Throws(()=>Poster.Read(g,"X")).Contains("doesn't belong"),"mismatched files refused");
    GitHub.SignOut(GitHub.Post_); l.Stop();
  }
  static int Main(){
    string t=Path.Combine(Path.GetTempPath(),"pc test "+Guid.NewGuid().ToString("N").Substring(0,6)); Sys.Home=t+"/home"; string g=t+"/My Game",n=t+"/new/Game";
    Proj(g,"1"); W(g+"/Source/Game/Old.cpp","old"); W(g+"/Plugins/DLSS/DLSS.uplugin","{}"); W(g+"/Plugins/Mine/Mine.uplugin","{}"); W(g+"/Plugins/Mine/Source/gone.cpp","g"); W(g+"/Saved/save.sav","mysave"); W(g+"/Binaries/x.dll","b");
    Proj(n,"2"); W(n+"/Source/Game/New.cpp","new"); W(n+"/Plugins/Mine/Mine.uplugin","{}"); W(n+"/Plugins/Mine/Source/m.cpp","m"); W(n+"/Saved/save.sav","EVIL"); W(n+"/Config/DefaultGame.ini","c");
    var p=Project.Load(g+"/Game.uproject"); Ok(p.HasCode&&p.Target=="GameEditor"&&p.Association=="5.8","project read");
    string zip=t+"/Game v2.zip"; ZipFile.CreateFromDirectory(t+"/new",zip);
    string f0=p.Fingerprint(); Ok(f0==p.Fingerprint(),"fingerprint steady");
    var plan=Intake.Make(new[]{zip},p); Ok(!plan.Copies.Any(c=>c.To.Contains("Same.cpp")),"same files skipped"); Ok(plan.Removes.Count==2,"old source removed, others kept: "+plan.Removes.Count);
    Intake.Apply(plan,p); plan.Clean(); Ok(!Directory.Exists(plan.Temp),"temp cleaned");
    Ok(R(g+"/Source/Game/A.cpp")=="a2"&&R(g+"/Source/Game/New.cpp")=="new"&&!File.Exists(g+"/Source/Game/Old.cpp"),"update applied");
    Ok(R(g+"/Saved/save.sav")=="mysave"&&File.Exists(g+"/Plugins/DLSS/DLSS.uplugin")&&File.Exists(g+"/Binaries/x.dll"),"save, DLSS and binaries kept");
    Ok(File.GetLastWriteTimeUtc(g+"/Source/Game/A.cpp").Year>2020,"changed files get today's date"); Ok(p.Fingerprint()!=f0,"change noticed");
    Intake.Restore(Intake.LastBackup(p),p); Ok(R(g+"/Source/Game/A.cpp")=="a1"&&R(g+"/Source/Game/Old.cpp")=="old"&&!File.Exists(g+"/Source/Game/New.cpp")&&R(g+"/Plugins/Mine/Source/gone.cpp")=="g","undo"); Ok(Intake.LastBackup(p)==null,"undo used up");
    W(t+"/dl/A (1).cpp","fixed"); Ok(Intake.ForProject(t+"/dl/A (1).cpp",p),"download matched"); plan=Intake.Make(new[]{t+"/dl/A (1).cpp"},p); Intake.Apply(plan,p); Ok(R(g+"/Source/Game/A.cpp")=="fixed","'A (1).cpp' replaces A.cpp");
    W(t+"/dl/Fresh.h","h"); plan=Intake.Make(new[]{t+"/dl/Fresh.h"},p); Ok(plan.Copies[0].To.Replace('\\','/').EndsWith("Source/Game/Fresh.h"),"new file goes in the module");
    W(g+"/Source/Game/Sub/A.cpp","dup"); Ok(Throws(()=>Intake.Make(new[]{t+"/dl/A (1).cpp"},p)).Contains("2 files"),"ambiguous name refused"); File.Delete(g+"/Source/Game/Sub/A.cpp");
    W(t+"/other/X/Other.uproject","{}"); ZipFile.CreateFromDirectory(t+"/other",t+"/o.zip"); var op=Intake.Make(new[]{t+"/o.zip"},p); Ok(op.Unpacked&&File.Exists(op.SwitchTo)&&op.SwitchTo.Replace('\\','/').EndsWith("/o/X/Other.uproject"),"another project's zip is unpacked beside it");
    var np=Intake.Make(new[]{t+"/o.zip"},null); Ok(np.Unpacked&&np.SwitchTo.Replace('\\','/').EndsWith("/o 2/X/Other.uproject"),"zip with no project open, nothing overwritten"); Ok(!Intake.ForProject(t+"/o.zip",p)&&Intake.ForProject(zip,p),"downloads filter");
    using(var z=ZipFile.Open(t+"/evil.zip",ZipArchiveMode.Create)){ using(var w=new StreamWriter(z.CreateEntry("../../out.cpp").Open())) w.Write("x"); } Ok(Throws(()=>Intake.Make(new[]{t+"/evil.zip"},p)).Contains("outside"),"zip escape refused");
    File.WriteAllText(t+"/half.zip","PK not really"); Ok(Throws(()=>Intake.Make(new[]{t+"/half.zip"},p)).Contains("damaged"),"damaged zip"); Ok(Directory.GetDirectories(Sys.Home+"/Unpacked").Length==0,"nothing left unpacked");
    Ok(Intake.Make(new[]{t+"/other/X"},p).SwitchTo!=null&&Intake.Make(new[]{n},p).AskSwitch!=null,"folders: switch or ask");
    W(t+"/pl/Cool/Cool.uplugin","{}"); plan=Intake.Make(new[]{t+"/pl/Cool"},p); Ok(plan.Copies[0].To.Replace('\\','/').EndsWith("Plugins/Cool/Cool.uplugin"),"plugin folder");
    // latest and old builds
    { string sh=t+"/share", la=t+"/latest", ol=t+"/oldb";
      Action<string,string> mk=(v,body)=>{ W(sh+"/G.zip",body); W(sh+"/latest.json","{\"version\":\""+v+"\",\"file\":\"G.zip\"}"); };
      Ok(Builds.Keep(sh,la,ol,DateTime.Now)==null,"no build, nothing kept");
      mk("1.0.0","one"); Builds.Keep(sh,la,ol,DateTime.Now); Ok(R(la+"/G.zip")=="one"&&!Directory.Exists(ol),"first build copied");
      mk("1.1.0","two"); Builds.Keep(sh,la,ol,DateTime.Now); var d1=Directory.GetDirectories(ol); Ok(R(la+"/G.zip")=="two"&&d1.Length==1&&Path.GetFileName(d1[0]).StartsWith("1.0.0")&&R(d1[0]+"/G.zip")=="one"&&R(sh+"/G.zip")=="two","old build moved, source kept");
      mk("1.2.0","three"); Builds.Keep(sh,la,"",DateTime.Now); Ok(Directory.GetDirectories(la+"/Old versions").Length==1,"default old folder");
      Ok(Throws(()=>Builds.Keep(sh,sh,"",DateTime.Now)).Contains("different")&&Throws(()=>Builds.Keep(sh,la,la,DateTime.Now)).Contains("different"),"same folders refused"); }
    // plugin library
    { string lib=t+"/plib";
      W(t+"/src/Nice/Nice.uplugin","{\"EngineVersion\":\"5.8.0\",\"VersionName\":\"2.0\",\"Modules\":[{}]}"); W(t+"/src/Nice/Source/n.cpp","x");
      Ok(PluginLib.Import(t+"/src",lib)==1&&PluginLib.List(lib).Single().Name=="Nice","plugin imported and listed");
      var i=PluginLib.List(lib)[0];
      Ok(PluginLib.Check(i,"5.8.1",false).Rank==0&&PluginLib.Check(i,"5.9",false).Rank==1&&PluginLib.Check(i,"5.4",false).Rank==2&&PluginLib.Check(i,"5.9",true).Rank==2&&PluginLib.Check(PluginLib.Parse("junk","J"),"5.8",false).Rank==1,"version fit");
      Ok(Throws(()=>PluginLib.Import(t+"/src",lib)).Contains("already"),"library copy not overwritten");
      var pl=Intake.Make(new[]{i.Dir},p); Ok(pl.Copies.Count==2&&pl.Copies.All(c=>c.To.Replace('\\','/').Contains("/Plugins/Nice/")),"plugin goes into the project's Plugins"); }
    // searching and downloading, against a stand-in for GitHub
    { string zd=t+"/zsrc/Repo-main/Plug"; W(zd+"/Far.uplugin","{}"); W(zd+"/Source/f.cpp","x"); ZipFile.CreateFromDirectory(t+"/zsrc",t+"/dl.zip");
      var web=new System.Net.HttpListener(); web.Prefixes.Add("http://127.0.0.1:8766/"); web.Start();
      var th=new System.Threading.Thread(()=>{ try { while(true){ var c=web.GetContext(); string url=c.Request.RawUrl; byte[] b=null;
          Func<string,byte[]> enc=x=>System.Text.Encoding.UTF8.GetBytes(x.Replace('\'','"'));
          if(url.StartsWith("/search")) b=enc("{'items':[{'full_name':'a/gone','default_branch':'main'},{'full_name':'a/old','default_branch':'main','stargazers_count':9},{'full_name':'a/Repo','default_branch':'main','stargazers_count':1,'license':{'spdx_id':'MIT'}},{'full_name':'a/nothing','default_branch':'main'}]}");
          else if(url.Contains("a/old/git")) b=enc("{'tree':[{'path':'O.uplugin'}]}"); else if(url.Contains("a/Repo/git")) b=enc("{'tree':[{'path':'Plug/Far.uplugin'}]}"); else if(url.Contains("nothing/git")) b=enc("{'tree':[{'path':'readme.md'}]}");
          else if(url.EndsWith("O.uplugin")) b=enc("{'EngineVersion':'4.27.0'}"); else if(url.EndsWith("Far.uplugin")) b=enc("{'EngineVersion':'5.8.0'}"); else if(url.StartsWith("/a/Repo/zip")) b=File.ReadAllBytes(t+"/dl.zip");
          if(b==null) c.Response.StatusCode=404; else c.Response.OutputStream.Write(b,0,b.Length); c.Response.Close(); } } catch(Exception){} }){IsBackground=true}; th.Start();
      PluginLib.Api=PluginLib.Raw=PluginLib.Zips="http://127.0.0.1:8766";
      var r=PluginLib.Search("x","5.8.0"); Ok(r.Count==2&&r[0].Repo=="a/Repo"&&r[0].Fit.Rank==0&&r[0].License=="MIT"&&r[1].Fit.Rank==1,"search: plugins only, best version first");
      var at=PluginLib.Download(r[0],t+"/dlib"); Ok(File.Exists(at+"/Far.uplugin")&&File.Exists(at+"/Source/f.cpp"),"download lands in the library");
      web.Stop(); }
    // next version, and trimming old builds
    { Ok(Builds.Next("1.2.9","1.2.9")=="1.2.10"&&Builds.Next("1.3.0","1.2.9")=="1.3.0"&&Builds.Next("1.0.0","")=="1.0.0","next version");
      string o=t+"/trim"; for(int k=1;k<=7;k++) W(o+"/1.0."+k+" saved 2026-01-0"+k+" 10.00.00/G.zip","z"); W(o+"/mine/keep.zip","z"); W(o+"/1.0.1 saved 2026-01-01 10.00.00/notes.txt","n");
      var ex=Builds.Extra(o,5); Ok(ex.Length==2&&ex.All(d=>d.Contains("1.0.1 ")||d.Contains("1.0.2 ")),"only the oldest of Pit Crew's own folders");
      foreach(var d in ex) Builds.Delete(d); Ok(File.Exists(o+"/mine/keep.zip")&&File.Exists(o+"/1.0.1 saved 2026-01-01 10.00.00/notes.txt")&&!Directory.Exists(o+"/1.0.2 saved 2026-01-02 10.00.00"),"other files are left"); }
    // the second window's settings
    { string m=t+"/main2", h=m+"/Second"; W(m+"/settings.txt","project\tC:/a.uproject\naddAuto\t1\nfolders\tD:/x"); Sys.SeedSecond(m,h); var st=R(h+"/settings.txt");
      Ok(!st.Contains("project\t")&&!st.Contains("addAuto")&&st.Contains("folders\tD:/x")&&st.Contains("pluginLib\t"),"second window starts with no project"); }
    // back to the last working code
    { string gd=t+"/good proj"; W(gd+"/G.uproject","{}"); W(gd+"/Source/a.cpp","one"); W(gd+"/Content/x.uasset","art"); var gp=new Project{File=gd+"/G.uproject",Dir=gd,Name="G"};
      Ok(!LastGood.Has(gp),"nothing kept yet"); LastGood.Save(gp); W(gd+"/Source/a.cpp","broken"); W(gd+"/Source/b.cpp","new"); W(gd+"/Content/x.uasset","art2");
      var bk=LastGood.Back(gp); Intake.Apply(bk,gp); Ok(R(gd+"/Source/a.cpp")=="one"&&!File.Exists(gd+"/Source/b.cpp")&&R(gd+"/Content/x.uasset")=="art2","code put back, content left alone"); }
    // the web version zip
    { string wd=t+"/wz", dl=wd+"/dl", pr=wd+"/proj"; Directory.CreateDirectory(dl); Directory.CreateDirectory(pr); W(wd+"/in/top/index.html","hi"); W(wd+"/in/top/js/a.js","a");
      ZipFile.CreateFromDirectory(wd+"/in",dl+"/My-Game web.zip"); ZipFile.CreateFromDirectory(wd+"/in",dl+"/tv remote web.zip"); File.SetLastWriteTimeUtc(dl+"/tv remote web.zip",DateTime.UtcNow.AddHours(1));
      string webz=WebBuild.Find(pr,"MyGame",new[]{dl}); Ok(webz!=null&&Path.GetFileName(webz)=="My-Game web.zip","web zip found, other apps left out");
      string made=WebBuild.Pack(webz,"My Game",wd+"/out"); using(var z=ZipFile.OpenRead(made)) Ok(Path.GetFileName(made)=="MyGame-Web.zip"&&z.GetEntry("index.html")!=null&&z.GetEntry("js/a.js")!=null,"index.html moved to the top"); }
    // a local model's fix
    { string ld=t+"/lm"; W(ld+"/Source/G/A.cpp","int a = x;\r\n"); W(ld+"/Source/G/A.h","#pragma once\r\n"); W(ld+"/Source/G/B.cpp","b");
      var src=LmStudio.Sources(ld,new[]{new Problem{File="C:\\pc\\Source\\G\\A.cpp",Line=1,Text="x"}}); Ok(src.Count==2&&src.ContainsKey("Source/G/A.cpp")&&src.ContainsKey("Source/G/A.h"),"files with errors and their headers");
      var got=LmStudio.Files("Because.\n**FILE: Source/G/A.cpp**\n```cpp\nint a = 1;\n```\nFILE: ../../evil.cpp\n```\nbad\n```\n",src); Ok(got.Count==1&&got["Source/G/A.cpp"]=="int a = 1;\r\n","only files that were sent can change"); }
    // the rest a local model does
    { string a=t+"/ch/a", b=t+"/ch/b"; W(a+"/Source/A.cpp","one\ntwo\n"); W(b+"/Source/A.cpp","one\nthree\n"); W(b+"/Source/New.cpp","hello\n"); string c=LmStudio.Changes(a,b);
      Ok(c.Contains("- two")&&c.Contains("+ three")&&!c.Contains("one")&&c.Contains("Source/New.cpp (new)"),"what changed since the last version"); Ok(LmStudio.Changes(a,a)=="","no changes, nothing listed");
      W(b+"/Source/Nitrous.cpp","float NitrousBoost = 2;"); Ok(LmStudio.About(b,"Where is the nitrous boost set?").Keys.First()=="Source/Nitrous.cpp"&&LmStudio.About(b,"what is it").Count==0,"finds the file a question is about");
      var many=Enumerable.Range(0,5000).Select(nn=>nn==7?"ERROR: Android SDK missing":"line "+nn).ToArray(); string dg=LmStudio.Digest(many); Ok(dg.Contains("SDK missing")&&dg.Contains("line 4999")&&dg.Length<3000,"long log cut to what matters"); }
    // Claude using Pit Crew
    { Func<string,System.Collections.Generic.Dictionary<string,object>,System.Collections.Generic.KeyValuePair<bool,string>> yes=(nm,q)=>new System.Collections.Generic.KeyValuePair<bool,string>(nm!="stop",nm+" ran "+(q.ContainsKey("path")?q["path"]:""));
      Ok(Mcp.Answer("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-03-26\"}}",yes).Contains("\"protocolVersion\":\"2025-03-26\""),"claude: hello");
      Ok(Mcp.Answer("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}",yes)==null,"claude: no reply to a notice"); string tls=Mcp.Answer("{\"id\":\"x\",\"method\":\"tools/list\"}",yes); Ok(tls.Contains("\"change_file\"")&&tls.Contains("\"id\":\"x\"")&&tls.Contains("\"required\":[\"path\"]"),"claude: lists what it can do");
      Ok(Mcp.Answer("{\"id\":2,\"method\":\"tools/call\",\"params\":{\"name\":\"read_file\",\"arguments\":{\"path\":\"p\"}}}",yes).Contains("read_file ran p"),"claude: a call gets through"); Ok(Mcp.Answer("{\"id\":2,\"method\":\"tools/call\",\"params\":{\"name\":\"stop\"}}",yes).Contains("\"isError\":true"),"claude: a refusal is marked"); Ok(Mcp.Answer("{\"id\":2,\"method\":\"tools/call\",\"params\":{\"name\":\"format_c\"}}",yes).Contains("-32602")&&Mcp.Answer("nonsense",yes).Contains("-32700"),"claude: unknown tools and junk refused");
      string pd=t+"/mc proj"; W(pd+"/Source/G/A.cpp","x"); W(t+"/mc proj2/Source/A.cpp","x"); Ok(Mcp.Inside(pd,"Source/G/A.cpp").EndsWith("A.cpp"),"claude: project code allowed");
      foreach(var bad in new[]{"../mc proj2/Source/A.cpp","Source/../../x.cpp","C:/Windows/x.ini","Share Game.bat","Source/run.bat","Saved/x.ini","Source/Saved/x.ini","Source/../Saved/x.ini","",null}) Ok(Throws(()=>Mcp.Inside(pd,bad))!=null,"claude: refused "+bad);
      Ok(Mcp.Changed("a\r\nb\r\n","a\nb","c",null)=="c\r\n"&&Throws(()=>Mcp.Changed("a a","a","b",null)).Contains("more than once")&&Throws(()=>Mcp.Changed("a","z","b",null)).Contains("isn't in")&&Mcp.Changed(null,null,null,"new")=="new","claude: changes land in one place");
      string ro=t+"/cl/roam", lo=t+"/cl/loc"; Ok(Mcp.Configs(ro,lo).Length==0,"claude app not there"); Directory.CreateDirectory(ro+"/Claude"); Directory.CreateDirectory(lo+"/Packages/Claude_x1"); var cf=Mcp.Configs(ro,lo); Ok(cf.Length==2&&cf[0].Contains("LocalCache"),"both kinds of claude app found");
      W(cf[1],"{\"scale\":1.5,\"mcpServers\":{\"other\":{\"command\":\"x\",\"args\":[]}}}"); Ok(Mcp.Register(cf[1],"C:\\b.exe","C:\\Pit Crew\\PitCrew.exe")&&!Mcp.Register(cf[1],"C:\\b.exe","C:\\Pit Crew\\PitCrew.exe")&&R(cf[1]).Contains("\"other\"")&&R(cf[1]).Contains("1.5")&&R(cf[1]).Contains("C:\\\\b.exe"),"claude settings keep what was there");
      Ok(Mcp.Register(cf[1],null,null)&&!R(cf[1]).Contains("pit-crew")&&R(cf[1]).Contains("\"other\""),"claude disconnected again"); W(cf[1],"{broken"); Ok(Throws(()=>Mcp.Register(cf[1],"a","b"))!=null&&R(cf[1])=="{broken","unreadable claude settings left alone"); Ok(Mcp.Register(cf[0],"a","b")&&R(cf[0]).Contains("pit-crew"),"claude settings made when missing"); }
    // sending errors to Claude
    Ok(Builder.IsClaudeWindow("claude","Claude")&&Builder.IsClaudeWindow("chrome","Drag game - Claude - Google Chrome")&&Builder.IsClaudeWindow("msedge","Claude and 3 more pages - Personal - Microsoft Edge")&&Builder.IsClaudeWindow("firefox","Claude \u2014 Mozilla Firefox"),"Claude windows");
    Ok(!Builder.IsClaudeWindow("notepad","Give to Claude.txt - Notepad")&&!Builder.IsClaudeWindow("PitCrew","Send errors to Claude")&&!Builder.IsClaudeWindow("chrome","Give to Claude.txt - Google Chrome")&&!Builder.IsClaudeWindow("chrome","Claude Monet - Wikipedia - Google Chrome"),"other windows are left alone");
    W(g+"/Source/Game/A.cpp","one\ntwo\nbad line\nfour\nfive\nsix"); var res=new Result(); res.Problems.Add(new Problem{File=Path.GetFullPath(g+"/Source/Game/A.cpp"),Line=3,Code="C2065",Text="oops"});
    string rep=Builder.Report(p,"5.8.0",res); Ok(rep.Contains("> 3: bad line")&&rep.Contains("  1: one")&&!rep.Contains("6: six")&&!rep.Contains(p.Dir)&&rep.Contains("C2065: oops"),"report shows the code, not your folders");
    string id="0a1b2c3d-1111-2222-3333-444455556666"; Ok(Builder.ChatId(" https://claude.ai/chat/"+id+"?x=1 ")==id&&Builder.ChatId("https://claude.ai.evil.com/chat/"+id)==null&&Builder.ChatId("https://evil.com/?claude.ai/chat/"+id)==null&&Builder.ChatId("https://claude.ai/new")==null,"chat links checked");
    bool fil; string li=Builder.ClaudeLink("new","a & b\r\n#1",false,out fil); Ok(fil&&li=="https://claude.ai/new?q=a%20%26%20b%0D%0A%231","short report filled in"); li=Builder.ClaudeLink("new",new string('x',5000),true,out fil); Ok(!fil&&li=="claude://claude.ai/new","long report pasted"); Ok(Builder.ClaudeLink(id,rep,false,out fil)=="https://claude.ai/chat/"+id&&!fil,"existing chat opened");
    W(g+"/Source/Game/A.cpp","fixed");
    // scanned folders
    string s=t+"/scan"; Directory.CreateDirectory(s); File.Copy(zip,s+"/v3.zip"); W(s+"/notes.txt","n"); var fo=new[]{s}; Func<string,DateTime> z0=x=>DateTime.MinValue; var no=new string[0];
    Ok(Intake.Newest(p,fo,z0,no)==null,"first sight waits"); var hit=Intake.Newest(p,fo,z0,no); Ok(hit!=null&&hit.Path.EndsWith("v3.zip"),"second sight offers it"); Ok(Intake.Newest(p,fo,x=>DateTime.UtcNow.AddHours(1),no)==null,"older ones skipped");
    File.Move(s+"/v3.zip",s+"/v3 compiled.zip"); Intake.Newest(p,fo,z0,no); Ok(Intake.Newest(p,fo,z0,no)==null,"files an older version renamed are not offered again");
    Proj(s+"/Game new","9"); Intake.Newest(p,fo,z0,no); hit=Intake.Newest(p,fo,z0,no); Ok(hit!=null&&hit.Path.EndsWith("Game new"),"unpacked copy found");
    Ok(!Intake.ForProject(g,p),"own project is never an update");
    // a file that can't be written rolls everything back
    W(t+"/r/Source/Game/A.cpp","zz"); W(t+"/r/Source/Game/B.cpp","b"); plan=Intake.Make(new[]{t+"/r"},p); plan.Copies.Add(new Copy{From=t+"/missing",To=g+"/Source/Game/Z.cpp"}); Ok(Throws(()=>Intake.Apply(plan,p)).Contains("put back")&&R(g+"/Source/Game/A.cpp")=="fixed"&&!File.Exists(g+"/Source/Game/B.cpp"),"failed copy rolled back");
    var e=Builder.Parse(new[]{@"C:\Users\Dan\Downloads\QuarterMileLadder 5.8\Source\Q\SQmlLife.cpp(212): error C4458: declaration of 'X' hides class member",@"C:\Users\Dan\Downloads\QuarterMileLadder 5.8\Source\Q\SQmlLife.cpp(212): error C4458: declaration of 'X' hides class member",@"C:/a/My.h(12): Error: Unable to find 'class'","Module.Q.cpp.obj : error LNK2019: unresolved external symbol foo","LINK : fatal error LNK1104: cannot open file 'C:\\x\\UnrealEditor-Q.dll'",@"D:\a\b.lib : error LNK2001: zz","[3/9] Compile [x64] SQmlLife.cpp","  C:\\e\\f.cpp(9): warning C4996: old","ERROR: Couldn't find target rules file"});
    foreach(var q in e)Console.WriteLine("   "+q); Ok(e.Count==6&&e[0].Line==212&&e[0].Code=="C4458"&&e[0].File.EndsWith("SQmlLife.cpp"),"errors read");
    Ok(Builder.Explain(new[]{"Some Platforms were skipped due to invalid SDK setup: Win64."}).Contains("Visual Studio"),"Dan's earlier error explained");
    var u=Updater.Read("{\"version\": \"9.1.2\", \"size\":  5, \"sha256\":\""+new string('a',64)+"\",\"notes\":\"One, \\\"two\\\".\\r\\nThree\"}"); Ok(u.Version=="9.1.2"&&u.Size==5&&u.Notes=="One, \"two\".\r\nThree","update info read"); Ok(Throws(()=>Updater.Read("<html>"))!=null,"bad update info refused");
    W(t+"/u/P.exe","old"); W(t+"/u/P.exe.new","hello"); u.Sha="2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824"; Ok(Updater.Matches(t+"/u/P.exe.new",u),"good download accepted"); u.Sha=new string('0',64); Ok(!Updater.Matches(t+"/u/P.exe.new",u),"wrong download refused"); Updater.Swap(t+"/u/P.exe",t+"/u/P.exe.new"); Ok(R(t+"/u/P.exe")=="hello"&&R(t+"/u/P.exe.old")=="old","update swapped in");
    W(t+"/old/settings.txt","s"); W(t+"/old/Backups/a/list.txt","b"); Directory.CreateDirectory(t+"/exe"); Sys.Home=null;
    Ok(Sys.FindHome(t+"/exe",t+"/old")&&R(t+"/exe/Data/settings.txt")=="s"&&R(t+"/exe/Data/Backups/a/list.txt")=="b"&&!Directory.Exists(t+"/old"),"1.0 settings and backups move in");
    W(t+"/old/settings.txt","older"); Sys.Home=null; Sys.FindHome(t+"/exe",t+"/old"); Ok(R(t+"/exe/Data/settings.txt")=="s"&&File.Exists(t+"/old/settings.txt"),"existing Data never overwritten");
    W(t+"/block/Data","a file"); Sys.Home=null; Ok(!Sys.FindHome(t+"/block",t+"/old")&&Sys.Home==t+"/old","falls back when the folder can't be written");
    if(Sys.Windows){ string real=Path.GetFullPath(g+"/Game.uproject"); Ok(Sys.OnThisDrive("Q"+real.Substring(1),t)==real,"drive letter changed"); }
    SignInTests(t); PostTests(t); ItchTests(t);
    Ok(Sound.Wave(523,659).Length==44+2*2*(22050*16/100),"sound is a whole wave file");
    Log.File=t+"/tail.txt"; Log.Write("Compile started"); Log.Write("Unreal says:\nnoise"); var tl=Log.Tail(5); Ok(tl.Contains("Compile started")&&!tl.Contains("noise"),"report gets the app's steps, not the noise");
    Log.File=t+"/Give to Claude.txt"; Log.Limit=2000; Log.Write("one\ntwo"); Ok(File.ReadAllText(Log.File).Contains("one\r\n    two"),"log written");
    for(int i=0;i<100;i++)Log.Write("line "+i); var lg=File.ReadAllText(Log.File); Ok(lg.Length<3000&&lg.Contains("line 99")&&lg.Contains("older entries removed"),"log stays small, newest kept");
    Directory.Delete(t,true); Console.WriteLine(bad+" failed"); return bad; } }
