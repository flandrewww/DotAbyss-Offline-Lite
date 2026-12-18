using System;
using System.Diagnostics;
using System.IO;
using BepInEx;
using BepInEx.Preloader.Core.Patching;
[PatcherPluginInfo("lite.story.localbuild", "Lite Local Build", "1.0.0")]
public sealed class FirstBuild : BasePatcher {
 public override void Initialize(){
  var root=Directory.GetParent(Paths.GameRootPath).FullName;
  if(File.Exists(Path.Combine(root,"Data","built.ok")))return;
  var psi=new ProcessStartInfo(Path.Combine(root,"Runtime","python.exe"),"-IBS -u -X utf8 App/lite.py build"){WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true};
  using(var process=Process.Start(psi)) {process.WaitForExit();if(process.ExitCode!=0)throw new InvalidOperationException("Lite component build failed. See Data/build.log");}
  Log.LogInfo("Lite local build complete.");
 }
}
