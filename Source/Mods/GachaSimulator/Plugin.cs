using System;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace DotAbyssGacha;

[BepInPlugin(Guid, Name, Version)]
public sealed class Plugin : BasePlugin
{
    public const string Guid = "dotabyss.gacha.simulator";
    public const string Name = "DotAbyss Gacha Simulator";
#if GACHA_TRIAL
    public const string Version = "0.4.2";
#else
    public const string Version = "0.3.6";
#endif

    private static Plugin _active;
    private GachaOverlay _overlay;
    private GameObject _root;
    private GachaBehaviour _behaviour;
    private volatile string _conflict;
    private bool _smoke;

    public override void Load()
    {
        // Without the launcher, do not bind config, open a save, or install a Unity component.
        var marker = Environment.GetEnvironmentVariable("DOTABYSS_GACHA_ONLY");
        if (string.IsNullOrWhiteSpace(marker))
        {
            Log.LogInfo("未通过 launch-gacha-only.ps1 启动，抽卡插件保持关闭。");
            return;
        }

        try
        {
            if (_active != null) throw new InvalidOperationException("抽卡插件已启动。");
            var client = GachaIsolation.CheckIdentity(marker, Paths.GameRootPath, Paths.ExecutablePath);
            _smoke = Environment.GetEnvironmentVariable("DOTABYSS_GACHA_SMOKE") == "1";
#if GACHA_TRIAL
            if (_smoke || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTABYSS_GACHA_TRIAL")))
                throw new InvalidOperationException("请通过抽卡专用启动器进入原生抽卡模式。");
            _smoke = true;
#endif
            GachaIsolation.CheckClient(client, Paths.PluginPath, Paths.ConfigPath, Application.dataPath);
            // AssemblyLoad can run off the Unity thread. Only record a name there.
            AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                RecordConflict(assembly.GetName().Name);
            CheckConflict();
            if (!Config.Bind("Runtime", "EnablePlugin", true, "启用独立抽卡界面。").Value)
            {
                Log.LogInfo("抽卡插件已关闭。");
                DisposeRuntime();
                StopSmokeIfNeeded();
                return;
            }
            var edition = Config.Bind("Assets", "ResourceVariant", "R18", "X 版抽卡只使用 R18 资源。").Value;
            if (!string.Equals(edition?.Trim(), "R18", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("当前插件只支持 X/R18 资源。");

            if (!ClassInjector.IsTypeRegisteredInIl2Cpp<GachaBehaviour>())
                ClassInjector.RegisterTypeInIl2Cpp<GachaBehaviour>();
            _root = new GameObject("DotAbyssGacha.Simulator");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            _behaviour = _root.AddComponent<GachaBehaviour>();
            if (_behaviour == null) throw new InvalidOperationException("无法创建抽卡界面组件。");
            _overlay = new GachaOverlay(Log);
            CheckConflict();
            _active = this;
            Log.LogInfo($"独立抽卡 X/R18 {Version} 已启用。");
        }
        catch (Exception ex)
        {
            DisposeRuntime();
            Log.LogError("抽卡插件初始化失败，已停止。 " + ex);
            StopSmokeIfNeeded();
        }
    }

    private void OnAssemblyLoad(object sender, AssemblyLoadEventArgs args) =>
        RecordConflict(args.LoadedAssembly.GetName().Name);

    private void RecordConflict(string name)
    {
        if (GachaIsolation.IsConflict(name)) _conflict = name;
    }

    private void CheckConflict()
    {
        if (_conflict != null) throw new InvalidOperationException($"检测到互斥程序集 {_conflict}。");
    }

    internal static void Dispatch(GachaBehaviour caller, bool render)
    {
        var active = _active;
        if (active == null) return;
        try
        {
            if (active._behaviour != caller) return;
            active.CheckConflict();
            if (render) active._overlay.Render();
            else active._overlay.Tick();
        }
        catch (Exception ex)
        {
            active.DisposeRuntime();
            active.Log.LogError("抽卡界面已停止并释放资源。 " + ex);
            active.StopSmokeIfNeeded();
        }
    }

    internal static void Destroyed(GachaBehaviour caller)
    {
        var active = _active;
        if (active != null && active._behaviour == caller)
            active.DisposeRuntime(destroyRoot: false);
    }

    public override bool Unload()
    {
        DisposeRuntime();
        return true;
    }

    private void StopSmokeIfNeeded()
    {
        if (_smoke) Application.Quit(1);
    }

    private void DisposeRuntime(bool destroyRoot = true)
    {
        if (ReferenceEquals(_active, this)) _active = null;
        AppDomain.CurrentDomain.AssemblyLoad -= OnAssemblyLoad;
        var overlay = _overlay;
        var root = _root;
        _overlay = null;
        _behaviour = null;
        _root = null;
        try { overlay?.Dispose(); }
        catch (Exception ex) { Log.LogWarning("抽卡资源清理失败。 " + ex); }
        try { if (destroyRoot && root != null) UnityEngine.Object.Destroy(root); }
        catch (Exception ex) { Log.LogWarning("抽卡组件清理失败。 " + ex); }
    }
}

// The injected type has no managed state or signature requiring IL2CPP type conversion.
public sealed class GachaBehaviour : MonoBehaviour
{
    public GachaBehaviour(IntPtr ptr) : base(ptr) { }
    private void Update() => Plugin.Dispatch(this, false);
    private void OnGUI() => Plugin.Dispatch(this, true);
    private void OnDestroy() => Plugin.Destroyed(this);
}
