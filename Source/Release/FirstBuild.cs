using System;
using System.IO;
using System.Diagnostics;
using BepInEx;
using BepInEx.Preloader.Core.Patching;

[PatcherPluginInfo("lite2.local.prepare", "Lite Local Build", "2.0.0")]
public sealed class FirstBuild : BasePatcher
{
    public override void Initialize()
    {
        var root=Directory.GetParent(Paths.GameRootPath).FullName;
        var session=Environment.GetEnvironmentVariable("DOTABYSS_LITE_SESSION");
        if (!Guid.TryParseExact(session,"N",out _) ||
            !File.Exists(Path.Combine(root,".lite2-owner")) ||
            !File.Exists(Path.Combine(Paths.BepInExRootPath,"lite-session.txt"))) return;
        try {
            var cmd=new ProcessStartInfo(Path.Combine(root,@"Program\Runtime\python.exe"),
                @"-IBS -u -X utf8 Program\App\main.py compile") {
                WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true
            };
            using (var build=Process.Start(cmd)) {
                build.WaitForExit();
                if (build.ExitCode!=0) throw new IOException("Local build failed");
            }
            Log.LogInfo("Lite local build complete.");
        } catch (Exception e) {
            Log.LogError(e.Message);
            // Only our isolated, manager-owned startup. Never continue without its offline module.
            Environment.Exit(42);
        }
    }
}
