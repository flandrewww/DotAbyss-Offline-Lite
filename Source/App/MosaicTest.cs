using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using BepInEx.Logging;
using UnityEngine;
using UnityEngine.SceneManagement;
using Project.Novel;
using Il2CppInterop.Runtime;

[BepInPlugin("local.dotabyss.mosaictest", "MosaicTest", "0.2.0")]
public sealed class TestPlugin : BasePlugin
{
    internal static ManualLogSource Output;
    public override void Load()
    {
        Output = Log;
        AddComponent<TestSwitch>();
        Log.LogInfo("MosaicTest OFF. F10 in Novel toggles temporary drawable suppression.");
    }
}
public sealed class TestSwitch : MonoBehaviour
{
    public TestSwitch(IntPtr ptr) : base(ptr) {}
    static readonly Dictionary<int,GameObject> changed = new();
    static bool active;
    static float nextScan;
    static int lastCount,lastTotal,lastModels;
    static void Restore()
    {
        active=false;
        foreach(var r in changed.Values)
        {
            try { if(r != null) r.SetActive(true); }
            catch(Exception ex) { TestPlugin.Output.LogWarning(ex.Message); }
        }
        changed.Clear(); lastCount=-1;
        TestPlugin.Output.LogInfo("MosaicTest OFF: restored.");
    }
    void OnDisable() { if(active) Restore(); }
    void LateUpdate()
    {
        try
        {
            bool toggle=Input.GetKeyDown(KeyCode.F10);
            if(!active && !toggle) return;
            if(SceneManager.GetActiveScene().name!="Novel") { if(active) Restore(); return; }
            if(toggle && active){ Restore(); return; }
            if(toggle){ active=true; nextScan=0; lastCount=-1; TestPlugin.Output.LogInfo("MosaicTest ON"); }
            if(Time.unscaledTime<nextScan) return;
            nextScan=Time.unscaledTime+0.35f;
            int found=0, models=0, total=0;
            foreach(var obj in Resources.FindObjectsOfTypeAll(Il2CppType.Of<NovelLive2DObject>()))
            {
                var model=obj.TryCast<NovelLive2DObject>();
                if(model==null || !model.gameObject.activeInHierarchy || !model.gameObject.scene.IsValid()) continue;
                var parts=model.GetDrawables();
                if(parts==null) continue;
                models++;
                total+=parts.Length;
                foreach(var part in parts)
                {
                    if(part==null) continue;
                    string name=part.name;
                    if(string.IsNullOrEmpty(name) || !(name.StartsWith("Mosaic_",StringComparison.OrdinalIgnoreCase) || name.StartsWith("MosaicInsted_",StringComparison.OrdinalIgnoreCase))) continue;
                    found++;
                    var node=part.gameObject;
                    if(node==null || !node.activeSelf) continue;
                    changed[node.GetInstanceID()]=node;
                    node.SetActive(false);
                }
            }
            if(found!=lastCount || total!=lastTotal || models!=lastModels)
            {
                TestPlugin.Output.LogInfo($"MosaicTest models={models} drawables={total} matched={found} disabled={changed.Count}");
                lastCount=found;lastModels=models;lastTotal=total;
            }
        }
        catch(Exception e){TestPlugin.Output.LogWarning(e.Message);Restore();}
    }
}
