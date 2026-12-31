# Quick local build on Linux with Mono. build.ps1 builds the published app on Windows.
set -e; A=/usr/lib/mono/4.7.2-api; mkdir -p out
R="-nostdlib -noconfig -langversion:7 $(for r in mscorlib System System.Core System.Drawing System.Windows.Forms System.IO.Compression System.IO.Compression.FileSystem System.Security System.Web.Extensions; do echo -r:$A/$r.dll; done)"
V=$(grep -oP 'AssemblyVersion\("\K[0-9.]+' src/Version.cs); sed "s/1,1,0,0/${V//./,},0/g;s/1\.1\.0\.0/$V.0/g" src/app.rc > src/local.rc
(cd src; x86_64-w64-mingw32-windres --preprocessor=gcc --preprocessor-arg=-E --preprocessor-arg=-xc-header --preprocessor-arg=-DRC_INVOKED -O res -i local.rc -o ../out/app.res; rm local.rc)
mcs $R -target:winexe -optimize+ -win32res:out/app.res -out:out/PitCrew.exe src/*.cs 2>&1 | grep -v "CS1702\|succeeded" || true
mcs $R -out:out/Tests.exe src/Core.cs src/Updater.cs src/GitHub.cs src/Poster.cs src/Itch.cs src/Plugins.cs src/LastGood.cs src/WebBuild.cs src/LmStudio.cs src/Mcp.cs src/Log.cs src/Sound.cs src/Version.cs test/Tests.cs 2>&1 | grep -v "CS1702\|succeeded" || true
cp README.txt out/; makensis -V2 -DVERSION=$V installer.nsi
