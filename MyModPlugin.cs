using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Reactor;

namespace MyMod;

[BepInAutoPlugin("com.yourname.mymod", "My Mod", "1.0.0")]
[BepInProcess("Among Us.exe")]
[BepInDependency(ReactorPlugin.Id)]
public partial class MyModPlugin : BasePlugin
{
    public Harmony Harmony { get; } = new(Id);

    public override void Load()
    {
        Log.LogInfo("My Mod loaded!");
        Harmony.PatchAll();
    }
}
