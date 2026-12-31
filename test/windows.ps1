# Installs, runs and removes Pit Crew on a real Windows machine, with a stand-in for Unreal's compiler.
$ErrorActionPreference = 'Stop'
$script:bad = 0
function Ok($b, $n) { if ($b) { Write-Host "PASS $n" } else { Write-Host "FAIL $n"; $script:bad++ } }
function Setup($a) { $p = Start-Process out\PitCrew-Setup.exe $a -PassThru; if (!$p.WaitForExit(60000)) { $p.Kill(); throw 'Setup got stuck.' }; $p.ExitCode }
function Until($s, $test) { for ($i = 0; $i -lt $s * 2; $i++) { if (& $test) { return $true }; Start-Sleep -Milliseconds 500 }; $false }
function Title($p) { [void](Until 20 { $p.Refresh(); $p.MainWindowTitle }); $p.MainWindowTitle }
# closing the window only hides it by the clock, so end the process here
function Shut($p) { $p.Kill(); $p.WaitForExit() }
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\PitCrew'
$ver = (Get-Content out\latest.json -Raw | ConvertFrom-Json).version
$dir = "$env:LOCALAPPDATA\Programs\Pit Crew"
$menu = "$([Environment]::GetFolderPath('Programs'))\Pit Crew.lnk"; $desk = "$([Environment]::GetFolderPath('Desktop'))\Pit Crew.lnk"
# LOCALAPPDATA because $env:TEMP can be a shortened name
$work = "$env:LOCALAPPDATA\Temp\pit test (x)"; $port = "$work\Tools\Pit Crew"; $game = "$work\My Game"; $scan = "$work\scan"

# a stand-in Unreal and a small project
$bat = 'C:\UE_9.8\Engine\Build\BatchFiles\Build.bat'
New-Item -ItemType Directory -Force (Split-Path $bat), $scan, "$game\Source\Game", "$work\new\Source\Game", "$game\Saved" | Out-Null
'{"MajorVersion": 9,"MinorVersion": 8,"PatchVersion": 0}' | Set-Content C:\UE_9.8\Engine\Build\Build.version
"@echo off`r`necho %* > `"$work\args.txt`"`r`necho [1/2] Compile A.cpp`r`nfindstr BROKEN `"$game\Source\Game\A.cpp`" >nul && (echo $game\Source\Game\A.cpp^(7^): error C2065: 'x': undeclared identifier& exit /b 6)`r`necho Result: Succeeded`r`nexit /b 0" -replace '\(x\)\\My Game\\Source\\Game\\A.cpp\^', '^(x^)\My Game\Source\Game\A.cpp^' | Set-Content $bat
foreach ($d in $game, "$work\new") { '{"EngineAssociation": "9.8"}' | Set-Content "$d\Game.uproject"; 'Type = TargetType.Editor;' | Set-Content "$d\Source\GameEditor.Target.cs"; 'x' | Set-Content "$d\Source\Game\Game.Build.cs" }
'BROKEN' | Set-Content "$game\Source\Game\A.cpp"; 'fixed' | Set-Content "$work\new\Source\Game\A.cpp"; 'mine' | Set-Content "$game\Saved\save.sav"

Ok ((Setup "/S /PORTABLE /D=$port") -eq 0) 'portable: setup finishes'
Ok ((Get-ChildItem $port | ForEach-Object Name | Sort-Object) -join ',' -eq 'PitCrew.exe,README.txt') 'portable: only the app and its readme'
Ok (!(Test-Path $key) -and !(Test-Path $menu) -and !(Test-Path $desk)) 'portable: nothing added to Windows'
New-Item -ItemType Directory "$port\Data" | Out-Null
"folders`t$scan`nadded|$scan`t1`nsince|$scan`t1`naddAuto`t1`nproject`t$game\Game.uproject`nlatest|$game\Game.uproject`t$work\Latest" | Set-Content "$port\Data\settings.txt"
$p = Start-Process "$port\PitCrew.exe" -PassThru; Ok ((Title $p) -eq 'Pit Crew (portable)') 'portable: opens'
Ok ((Setup '/S') -eq 3 -and !(Test-Path $dir)) 'setup refuses while the app is open'
$log = "$port\Data\Logs\Game-last.log"
Ok (Until 40 { Test-Path $log }) 'compiles by itself'
Write-Host "     $(Get-Content "$work\args.txt" -Raw)"
Ok ((Get-Content "$work\args.txt" -Raw).Trim() -eq "GameEditor Win64 Development `"-Project=$game\Game.uproject`" -WaitMutex") 'passes the right project to Unreal'
Start-Sleep 2
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
try {
  Add-Type 'using System;using System.Runtime.InteropServices;public class W{[DllImport("user32.dll")]public static extern bool PrintWindow(IntPtr h,IntPtr d,uint f);[DllImport("user32.dll")]public static extern bool GetWindowRect(IntPtr h,out R r);public struct R{public int l,t,r,b;}}'
  $r = New-Object W+R; [void][W]::GetWindowRect($p.MainWindowHandle, [ref]$r); $b = New-Object Drawing.Bitmap ($r.r - $r.l), ($r.b - $r.t); $g = [Drawing.Graphics]::FromImage($b); $h = $g.GetHdc(); [void][W]::PrintWindow($p.MainWindowHandle, $h, 2); $g.ReleaseHdc($h)
  $b.Save("$PWD\out\shot.png"); Write-Host "SHOT $([Convert]::ToBase64String([IO.File]::ReadAllBytes("$PWD\out\shot.png")))"
} catch { Write-Host "No picture: $_" }
Remove-Item "$work\args.txt" -ErrorAction SilentlyContinue
Compress-Archive "$work\new\*" "$scan\Game v2.zip"
Ok (Until 60 { ((Get-Content "$game\Source\Game\A.cpp") -eq 'fixed') -and (Test-Path "$work\args.txt") }) 'finds an update, adds it and compiles'
Start-Sleep 5
Ok (Test-Path "$scan\Game v2.zip") 'the zip keeps its name'
Ok ((Get-Content "$game\Source\Game\A.cpp") -eq 'fixed' -and (Get-Content "$game\Saved\save.sav") -eq 'mine') 'new code is in and the save is untouched'
# the Share game button runs the project's own batch file
"@echo off`r`necho ran> `"%~dp0shared.txt`"" | Set-Content "$game\Share Game.bat"
Add-Type 'using System;using System.Text;using System.Runtime.InteropServices;public class Click{delegate bool P(IntPtr h,IntPtr l);[DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr p,P f,IntPtr l);[DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder s,int n);[DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,int m,IntPtr w,IntPtr l);public static bool Button(IntPtr top,string text){bool hit=false;EnumChildWindows(top,(h,l)=>{var s=new StringBuilder(128);GetWindowText(h,s,128);if(s.ToString()==text){PostMessage(h,0xF5,IntPtr.Zero,IntPtr.Zero);hit=true;return false;}return true;},IntPtr.Zero);return hit;}}'
# the button appears once the app looks at the project again, after a compile
"// changed" | Add-Content "$game\Source\Game\A.cpp"
Start-Sleep 12
$p.Refresh()
Ok ([Click]::Button($p.MainWindowHandle, 'Share game')) 'share: button is there'
Ok (Until 20 { Test-Path "$game\shared.txt" }) 'share: runs Share Game.bat'
"@echo off`r`necho ran> `"%~dp0played.txt`"" | Set-Content "$game\Play Game.bat"
# a finished game and a players' page, so the post button shows up. The sign-in opens, and nothing is posted without it
New-Item -ItemType Directory -Force "$game\Updater\Share", "$game\Saved\Share" | Out-Null
'https://github.com/Example-Owner/Example-Game' | Set-Content "$game\Updater\Share\repo.txt"
'pretend' | Set-Content "$game\Saved\Share\Game-Windows.zip"; $z = Get-Item "$game\Saved\Share\Game-Windows.zip"
@{ version = '1.0.0'; file = $z.Name; size = $z.Length; sha256 = (Get-FileHash $z).Hash; notes = 'n' } | ConvertTo-Json | Set-Content "$game\Saved\Share\latest.json"
Start-Sleep 3
"// changed again" | Add-Content "$game\Source\Game\A.cpp"
Start-Sleep 12
$p.Refresh()
Ok ([Click]::Button($p.MainWindowHandle, 'Play game')) 'play: button is there'
Ok (Until 20 { Test-Path "$game\played.txt" }) 'play: runs Play Game.bat'
Start-Sleep 5
$p.Refresh()
Add-Type 'using System;using System.Runtime.InteropServices;public class Top{[DllImport("user32.dll",CharSet=CharSet.Unicode)]public static extern IntPtr FindWindow(string c,string t);}'
Ok ([Click]::Button($p.MainWindowHandle, 'Post to players')) 'post: button is there'
$script:sign = [IntPtr]::Zero
Ok (Until 20 { $script:sign = [Top]::FindWindow([NullString]::Value, 'Sign in to post games'); $script:sign -ne [IntPtr]::Zero }) 'post: asks to sign in first'
Ok ([Click]::Button($script:sign, 'Cancel')) 'post: sign-in can be cancelled'
# a click sent before the box has focus is dropped by Windows, so press again until it goes
Ok (Until 10 { $h = [Top]::FindWindow([NullString]::Value, 'Sign in to post games'); if ($h -ne [IntPtr]::Zero) { [void][Click]::Button($h, 'Cancel') }; $h -eq [IntPtr]::Zero }) 'post: sign-in closes'
# Share game that packs a game goes on to posting without being asked to
"@echo off`r`ncd /d `"%~dp0Saved\Share`"`r`ncopy /b latest.json+,, >nul" | Set-Content "$game\Share Game.bat"
'1.0.0' | Set-Content "$game\Version.txt"
Start-Sleep 3
$p.Refresh()
Ok ([Click]::Button($p.MainWindowHandle, 'Share game')) 'auto post: share pressed'
$script:ask = [IntPtr]::Zero
Ok (Until 20 { $script:ask = [Top]::FindWindow([NullString]::Value, 'New version of Game'); $script:ask -ne [IntPtr]::Zero }) 'version: asked before sharing'
Ok (Until 10 { $h = [Top]::FindWindow([NullString]::Value, 'New version of Game'); if ($h -ne [IntPtr]::Zero) { [void][Click]::Button($h, 'Share game') }; $h -eq [IntPtr]::Zero }) 'version: box closes'
Ok ((Get-Content "$game\Version.txt" -Raw).Trim() -eq '1.0.1') 'version: moved up by one'
Ok (Until 30 { $script:sign = [Top]::FindWindow([NullString]::Value, 'Sign in to post games'); $script:sign -ne [IntPtr]::Zero }) 'auto post: posting starts by itself'
Ok ([Click]::Button($script:sign, 'Cancel')) 'auto post: can still be cancelled'
Start-Sleep 2
# a phone build, with a stand-in for Unreal's packaging tool
"@echo off`r`nmkdir `"$game\Saved\Phone`" 2>nul`r`necho apk> `"$game\Saved\Phone\Game.apk`"" | Set-Content "C:\UE_9.8\Engine\Build\BatchFiles\RunUAT.bat"
Ok (Until 20 { [Click]::Button($p.MainWindowHandle, 'Build phone APK') }) 'phone: build pressed'
Ok (Until 30 { Test-Path "$game\Saved\Phone\Game.apk" }) 'phone: the packaging tool ran'
Start-Sleep 3
# a broken compile, fixed by a stand-in for LM Studio
$lm = Start-Job {
  $l = New-Object Net.HttpListener; $l.Prefixes.Add('http://127.0.0.1:1234/'); $l.Start()
  while ($true) {
    $c = $l.GetContext()
    $body = if ($c.Request.Url.AbsolutePath -like '*completions') { @{ choices = @(@{ finish_reason = 'stop'; message = @{ content = "x was never declared.`nFILE: Source/Game/A.cpp`n``````cpp`nfixed`n``````" } }) } } else { @{ data = @(@{ id = 'test-coder'; state = 'loaded' }) } }
    $b = [Text.Encoding]::UTF8.GetBytes(($body | ConvertTo-Json -Depth 6)); $c.Response.OutputStream.Write($b, 0, $b.Length); $c.Response.Close()
  }
}
'BROKEN' | Set-Content "$game\Source\Game\A.cpp"
$script:w = [IntPtr]::Zero
# the button is there but hidden until the compile has failed, so press until the window comes
Ok (Until 60 { $p.Refresh(); [void][Click]::Button($p.MainWindowHandle, 'LM Studio fix'); Start-Sleep 1; $script:w = [Top]::FindWindow([NullString]::Value, 'Fix with LM Studio'); $script:w -ne [IntPtr]::Zero }) 'lm: window opens after a failed compile'
if ($script:w -eq [IntPtr]::Zero) { Get-ChildItem "$([Environment]::GetFolderPath('MyDocuments'))" -Recurse -Filter *.txt | Sort-Object LastWriteTime | Select-Object -Last 1 | Get-Content -Tail 25 | ForEach-Object { Write-Host "     $_" } }
Start-Sleep 4
Ok ([Click]::Button($script:w, 'Ask')) 'lm: ask'
Start-Sleep 4
Ok ([Click]::Button($script:w, 'Apply fix')) 'lm: apply'
Ok (Until 10 { $h = [Top]::FindWindow('#32770', 'Pit Crew'); if ($h -ne [IntPtr]::Zero) { [void][Click]::Button($h, 'OK') }; (Get-Content "$game\Source\Game\A.cpp") -eq 'fixed' }) 'lm: the file is replaced after confirming'
Start-Sleep 8
# the same by itself, once that is switched on
Ok ([Click]::Button($p.MainWindowHandle, 'LM Studio...')) 'lm: settings button'
$script:w = [IntPtr]::Zero
Ok (Until 10 { $script:w = [Top]::FindWindow([NullString]::Value, 'LM Studio'); $script:w -ne [IntPtr]::Zero }) 'lm: settings open'
Start-Sleep 2
try { $r = New-Object W+R; [void][W]::GetWindowRect($script:w, [ref]$r); $b = New-Object Drawing.Bitmap ($r.r - $r.l), ($r.b - $r.t); $g = [Drawing.Graphics]::FromImage($b); $h = $g.GetHdc(); [void][W]::PrintWindow($script:w, $h, 2); $g.ReleaseHdc($h); $b.Save("$PWD\out\lm.png"); Write-Host "PICLM $([Convert]::ToBase64String([IO.File]::ReadAllBytes("$PWD\out\lm.png")))" } catch { Write-Host "No picture: $_" }
Ok ([Click]::Button($script:w, 'Fix failed compiles by itself (up to 3 tries, then your files go back)')) 'lm: fixing by itself switched on'
Start-Sleep 1
[void][Click]::Button($script:w, 'Close')
Start-Sleep 2
'BROKEN' | Set-Content "$game\Source\Game\A.cpp"
Ok (Until 60 { (Get-Content "$game\Source\Game\A.cpp") -eq 'fixed' }) 'lm: fixes a failed compile by itself'
Start-Sleep 12
Stop-Job $lm; Remove-Job $lm
Start-Sleep 5
# the Claude app, using Pit Crew through the bridge
New-Item -ItemType Directory -Force "$env:APPDATA\Claude" | Out-Null
'{"mcpServers":{"other":{"command":"x"}}}' | Set-Content "$env:APPDATA\Claude\claude_desktop_config.json"
$p.Refresh()
Ok ([Click]::Button($p.MainWindowHandle, 'Claude...')) 'claude: button is there'
$script:w = [IntPtr]::Zero
Ok (Until 10 { $script:w = [Top]::FindWindow([NullString]::Value, 'Claude'); $script:w -ne [IntPtr]::Zero }) 'claude: window opens'
Start-Sleep 1
Ok ([Click]::Button($script:w, 'Connect')) 'claude: connect'
Start-Sleep 3
try { $r = New-Object W+R; [void][W]::GetWindowRect($script:w, [ref]$r); $b = New-Object Drawing.Bitmap ($r.r - $r.l), ($r.b - $r.t); $g = [Drawing.Graphics]::FromImage($b); $h = $g.GetHdc(); [void][W]::PrintWindow($script:w, $h, 2); $g.ReleaseHdc($h); $b.Save("$PWD\out\cl.png"); Write-Host "PICCL $([Convert]::ToBase64String([IO.File]::ReadAllBytes("$PWD\out\cl.png")))" } catch { Write-Host "No picture: $_" }
[void][Click]::Button($script:w, 'Close')
Start-Sleep 2
$cfg = Get-Content "$env:APPDATA\Claude\claude_desktop_config.json" -Raw | ConvertFrom-Json
$mine = $cfg.mcpServers.'pit-crew'
Ok ($mine -and $cfg.mcpServers.other -and (Test-Path $mine.command)) 'claude: added to its settings, the rest kept'
$si = New-Object Diagnostics.ProcessStartInfo $mine.command, "--mcp `"$($mine.args[1])`""; $si.UseShellExecute = $false; $si.RedirectStandardInput = $true; $si.RedirectStandardOutput = $true
$br = [Diagnostics.Process]::Start($si); $script:id = 0
function Rpc($method, $params) { $script:id++; $br.StandardInput.WriteLine((@{ jsonrpc = '2.0'; id = $script:id; method = $method; params = $params } | ConvertTo-Json -Depth 8 -Compress)); $br.StandardInput.Flush(); $t = $br.StandardOutput.ReadLineAsync(); if ($t.Wait(90000)) { $t.Result | ConvertFrom-Json } else { Write-Host "     no answer to $method" } }
function Use($tool, $a = @{}) { $r = (Rpc 'tools/call' @{ name = $tool; arguments = $a }).result; Write-Host "     $tool`: $(($r.content[0].text -replace '\s+', ' ') -replace '^(.{300}).*', '$1')"; $r }
Ok ((Rpc 'initialize' @{ protocolVersion = '2025-06-18' }).result.serverInfo.name -eq 'pit-crew') 'claude: bridge says hello'
Ok ((Rpc 'tools/list' @{}).result.tools.Count -ge 12) 'claude: sees the tools'
Ok ((Use 'status').content[0].text -match 'Project 1: Game') 'claude: sees the project'
Ok ((Use 'read_file' @{ path = 'Source/Game/A.cpp' }).content[0].text -match 'fixed') 'claude: reads code'
Ok ((Use 'read_file' @{ path = '../../Data/settings.txt' }).isError) 'claude: nothing outside the project'
Ok (!(Use 'change_file' @{ path = 'Source/Game/A.cpp'; content = "BROKEN`r`n" }).isError) 'claude: changes code'
Ok (!(Use 'compile').isError) 'claude: compiles'
Ok ((Use 'wait').content[0].text -match 'C2065') 'claude: gets the errors'
Ok (!(Use 'change_file' @{ path = 'Source/Game/A.cpp'; old_text = 'BROKEN'; new_text = 'fixed' }).isError) 'claude: fixes them'
[void](Use 'compile'); $st = (Use 'wait').content[0].text
Ok ($st -match 'Ready to run' -and $st -notmatch 'C2065') 'claude: it compiles again'
'param([switch]$NoAsk)' | Set-Content "$game\Updater\Share.ps1"
Ok ((Use 'package_game' @{ version = '1.0.0'; notes = 'x' }).isError) 'claude: an old version number is refused'
Ok (!(Use 'package_game' @{ version = '3.1.0'; notes = 'New car' }).isError) 'claude: packs the game'
Ok ((Use 'wait').content[0].text -match 'Game packed' -and (Get-Content "$game\Version.txt") -eq '3.1.0' -and (Get-Content "$game\NOTES.txt") -eq 'New car') 'claude: with its version and notes'
Ok ((Use 'post_to_players').isError) 'claude: no posting without the sign-in'
Ok (!(Use 'undo_last_change').isError -and (Get-Content "$game\Source\Game\A.cpp") -eq 'BROKEN') 'claude: undo'
[void](Use 'change_file' @{ path = 'Source/Game/A.cpp'; content = "fixed`r`n" }); [void](Use 'compile'); [void](Use 'wait')
# a phone build that fails says why
"@echo off`r`necho ERROR: Platform Android is not a valid platform to build.`r`nexit /b 5" | Set-Content "C:\UE_9.8\Engine\Build\BatchFiles\RunUAT.bat"
[void](Use 'build_phone_apk'); Ok ((Use 'wait').content[0].text -match 'phone build failed.*Android tools') 'claude: hears why a phone build failed'
$br.StandardInput.Close(); Ok ($br.WaitForExit(10000)) 'claude: the bridge ends with Claude'
Ok (!(Test-Path "$port\Data\crash.txt")) 'claude: no crashes'
# delete the project while the app is open: it must wait quietly, not stack error boxes
Add-Type 'using System;using System.Text;using System.Runtime.InteropServices;public class Wins{delegate bool P(IntPtr h,IntPtr l);[DllImport("user32.dll")]static extern bool EnumWindows(P p,IntPtr l);[DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);[DllImport("user32.dll")]static extern int GetWindowThreadProcessId(IntPtr h,out int id);[DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr h,StringBuilder s,int n);public static int Boxes(int pid){int c=0;EnumWindows((h,l)=>{int id;GetWindowThreadProcessId(h,out id);var s=new StringBuilder(64);GetClassName(h,s,64);if(id==pid&&IsWindowVisible(h)&&s.ToString()=="#32770")c++;return true;},IntPtr.Zero);return c;}}'
Start-Sleep 3
Remove-Item -Recurse -Force $game
Start-Sleep 15
Ok ([Wins]::Boxes($p.Id) -eq 0) 'deleted project: no error boxes'
Remove-Item "$work\args.txt"
Compress-Archive "$work\new\*" "$work\Fresh.zip"
Start-Process "$port\PitCrew.exe" "`"$work\Fresh.zip`"" -Wait
Ok (Until 60 { (Test-Path "$work\Fresh\Game.uproject") -and (Test-Path "$work\args.txt") }) 'dropped project zip is unpacked and compiled'
Ok ([Wins]::Boxes($p.Id) -eq 0) 'no boxes after the zip'
$given = "$([Environment]::GetFolderPath('MyDocuments'))\Give to Claude.txt"
$text = Get-Content $given -Raw
Ok ($text -match 'Compile finished: worked' -and $text -match 'Unreal says' -and $text -match 'Share game' -and $text -match 'Copied:') 'log: in Documents with what happened'
Ok ([Click]::Button($p.MainWindowHandle, 'Plugins...')) 'plugins: button is there'
$script:plug = [IntPtr]::Zero
Ok (Until 20 { $script:plug = [Top]::FindWindow([NullString]::Value, 'Plugins for Game (Unreal 9.8.0)'); $script:plug -ne [IntPtr]::Zero }) 'plugins: window opens'
Ok ([Click]::Button($script:plug, 'Add to this project')) 'plugins: buttons are in it'
# links ignore the button message, so they get a real mouse press
Add-Type 'using System;using System.Text;using System.Runtime.InteropServices;public class Link{delegate bool P(IntPtr h,IntPtr l);[DllImport("user32.dll")]static extern bool EnumChildWindows(IntPtr p,P f,IntPtr l);[DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder s,int n);[DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);[DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,int m,IntPtr w,IntPtr l);public static bool Press(IntPtr top,string text){bool hit=false;EnumChildWindows(top,(h,l)=>{var s=new StringBuilder(128);GetWindowText(h,s,128);if(s.ToString()==text&&IsWindowVisible(h)){var at=(IntPtr)((8<<16)|8);PostMessage(h,0x200,IntPtr.Zero,at);PostMessage(h,0x201,(IntPtr)1,at);PostMessage(h,0x202,IntPtr.Zero,at);hit=true;return false;}return true;},IntPtr.Zero);return hit;}}'
$p.Refresh()
Ok ([Link]::Press($p.MainWindowHandle, 'Open second project')) 'tabs: open second project'
# adding without asking was on, so it says it has turned that off
$script:note = [IntPtr]::Zero
Ok (Until 10 { $script:note = [Top]::FindWindow('#32770', 'Pit Crew'); $script:note -ne [IntPtr]::Zero }) 'tabs: says auto add is now off'
Ok (Until 10 { $h = [Top]::FindWindow('#32770', 'Pit Crew'); if ($h -ne [IntPtr]::Zero) { [void][Click]::Button($h, 'OK') }; $h -eq [IntPtr]::Zero }) 'tabs: message closes'
Ok (Until 10 { Test-Path "$port\Data\Second\settings.txt" }) 'tabs: it has its own settings'
Start-Sleep 3
$p.Refresh()
try { $r = New-Object W+R; [void][W]::GetWindowRect($p.MainWindowHandle, [ref]$r); $b = New-Object Drawing.Bitmap ($r.r - $r.l), ($r.b - $r.t); $g = [Drawing.Graphics]::FromImage($b); $h = $g.GetHdc(); [void][W]::PrintWindow($p.MainWindowHandle, $h, 2); $g.ReleaseHdc($h); $b.Save("$PWD\out\tabs.png"); Write-Host "SHOT $([Convert]::ToBase64String([IO.File]::ReadAllBytes("$PWD\out\tabs.png")))" } catch { Write-Host "No picture: $_" }
Ok ([Link]::Press($p.MainWindowHandle, 'Close this tab')) 'tabs: the second screen is inside the window'
Start-Sleep 2
Ok (!$p.HasExited -and !(Test-Path "$port\Data\crash.txt")) 'tabs: closing it leaves the app running'
Ok (!(Test-Path "$port\Data\crash.txt")) 'no crashes'
Ok (Until 30 { (Test-Path "$work\Latest\Game-Windows.zip") -and (Test-Path "$work\Latest\latest.json") }) 'builds: packed game copied to the latest folder'
Shut $p
Ok (!(Test-Path $key) -and !(Test-Path "$env:LOCALAPPDATA\PitCrew")) 'portable: nothing left in Windows after running'

# paste and send, for real, into a browser page that stands in for Claude
'<title>Chat - Claude</title><textarea autofocus onkeydown="if(event.key==''Enter''){event.preventDefault();document.title=''GOT ''+this.value+'' - Claude''}" style="width:600px;height:300px"></textarea>' | Set-Content "$work\chat.html"
$asm = [Reflection.Assembly]::LoadFrom("$PWD\out\PitCrew.exe"); Add-Type -AssemblyName System.Windows.Forms
$edge = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
Start-Process $edge "--user-data-dir=`"$work\edge`" --no-first-run --no-default-browser-check --new-window `"$(([Uri]"$work\chat.html").AbsoluteUri)`""
$script:sent = $null
$asm.GetType('PitCrew.Paster').GetMethod('Send').Invoke($null, @('report-from-pitcrew', $true, [Action[bool]] { param($ok) $script:sent = $ok }))
for ($i = 0; $i -lt 800 -and $null -eq $script:sent; $i++) { [Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 50 }
Start-Sleep 1
Ok ($script:sent -eq $true) 'send: pressed Enter'
Ok ([bool](Get-Process msedge -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowTitle -like 'GOT report-from-pitcrew*' })) 'send: the page got the text and Enter'
Get-Process msedge -ErrorAction SilentlyContinue | Stop-Process -Force

# the real plugin search, only reported: GitHub limits how often a shared machine may ask.
# Windows PowerShell, so it runs on the same .NET as the app
@'
param($exe, $into)
try {
    $lib = [Reflection.Assembly]::LoadFrom($exe).GetType('PitCrew.PluginLib')
    $hits = $lib.GetMethod('Search').Invoke($null, @('', '5.4.0'))
    foreach ($h in $hits) { Write-Host "     FOUND $($h.GetType().GetField('Repo').GetValue($h))" }
    if ($hits.Count) { $at = $lib.GetMethod('Download').Invoke($null, @($hits[0], $into)); Write-Host "     GOT $(Test-Path "$at\*.uplugin")" }
    else { Write-Host '     FOUND nothing' }
} catch { Write-Host "     SEARCH SAID $($_.Exception.GetBaseException().Message)" }
'@ | Set-Content "$work\search.ps1"
powershell -NoProfile -ExecutionPolicy Bypass -File "$work\search.ps1" "$PWD\out\PitCrew.exe" "$work\plib"

Ok ((Setup '/S') -eq 0) 'install: setup finishes'
Ok ((Test-Path "$dir\PitCrew.exe") -and (Test-Path $menu) -and (Test-Path $desk)) 'install: app and shortcuts are there'
Ok ((Get-ItemProperty $key).DisplayVersion -eq $ver -and (Get-ItemProperty $key).InstallLocation -eq $dir) 'install: listed in Windows'
Set-ItemProperty $key DisplayVersion '0.0.1'
$p = Start-Process "$dir\PitCrew.exe" -PassThru; Ok ((Title $p) -eq 'Pit Crew') 'install: opens'
Ok ((Get-ItemProperty $key).DisplayVersion -eq $ver) 'install: listed version follows updates'
Shut $p
Ok ((Setup '/S') -eq 0 -and (Test-Path "$dir\Data\settings.txt")) 'install: running setup again keeps settings'
Start-Process "$dir\Uninstall.exe" '/S' -Wait
Ok (Until 20 { !(Test-Path $key) }) 'uninstall: finishes'
Ok (!(Test-Path $menu) -and !(Test-Path $desk) -and !(Test-Path "$dir\PitCrew.exe")) 'uninstall: app and shortcuts are gone'
Ok (Test-Path "$dir\Data\settings.txt") 'uninstall: settings and backups are kept unless you say otherwise'
if ($script:bad) { throw "$script:bad Windows checks failed." }
Write-Host 'ALL WINDOWS CHECKS PASS'
