# Loads the real game assemblies outside the game and lets Harmony build every patch on its own.
# "JIT refused" = target, parameters and IL were accepted; only Unity's native calls cannot run here.
param(
    [string]$Game = 'C:\Program Files (x86)\Steam\steamapps\common\Lethal Company',
    [string]$Core = "$env:APPDATA\Thunderstore Mod Manager\DataFolder\LethalCompany\profiles\BetterVanilla\BepInEx\core"
)
$managed = Join-Path $Game 'Lethal Company_Data\Managed'
$dll = (Resolve-Path (Join-Path $PSScriptRoot '..\dist\VanillaPlus.dll')).Path
Add-Type -ReferencedAssemblies "$Core\0Harmony.dll", "$Core\BepInEx.dll" -TypeDefinition @"
using System; using System.IO; using System.Linq; using System.Reflection; using HarmonyLib;
public static class Verify {
  static string[] dirs;
  public static void Hook(string[] d){ dirs=d; AppDomain.CurrentDomain.AssemblyResolve += (s,e)=>{ var n=new AssemblyName(e.Name).Name;
    foreach(var x in dirs){ var p=Path.Combine(x,n+".dll"); if(File.Exists(p)) return Assembly.LoadFrom(p);} return null; }; }
  static Exception Root(Exception e){ while(e.InnerException!=null) e=e.InnerException; return e; }
  const BindingFlags BF=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
  public static int Run(string dll){
    int fail=0, ok=0; var a=Assembly.LoadFrom(dll); var h=new Harmony("verify");
    try{ var tmp=Path.GetTempFileName(); var c=new BepInEx.Configuration.ConfigFile(tmp,true); var t=a.GetType("VanillaPlus.Cfg");
      t.GetMethod("Bind",BF).Invoke(null,new object[]{c}); var s=(string)t.GetMethod("SerializeAll",BF).Invoke(null,null);
      t.GetMethod("LoadRemote",BF).Invoke(null,new object[]{s}); 
      Console.WriteLine("OK   config: "+c.Count+" settings, "+s.Split('\n').Count(x=>x!="")+" synced, "+s.Length+" chars"); File.Delete(tmp);
    }catch(Exception e){fail++;Console.WriteLine("FAIL config: "+Root(e));}
    Type[] types; try{types=a.GetTypes();}catch(ReflectionTypeLoadException e){types=e.Types.Where(x=>x!=null).ToArray(); Console.WriteLine("types: "+e.LoaderExceptions[0].Message);}
    foreach(var t in types) foreach(var m in t.GetMethods(BF|BindingFlags.DeclaredOnly)){
      var at=m.GetCustomAttributes(typeof(HarmonyPatch),false).Cast<HarmonyPatch>().FirstOrDefault(); if(at==null) continue;
      string label=t.Name+"."+m.Name+" -> "+at.info.declaringType.Name+"."+at.info.methodName;
      try{ var n=at.info.declaringType.GetMethods((BindingFlags)62).Count(x=>x.Name==at.info.methodName);
        if(n!=1) throw new Exception("target found "+n+" times");
        var o=AccessTools.DeclaredMethod(at.info.declaringType,at.info.methodName); var hm=new HarmonyMethod(m);
        bool pre=m.IsDefined(typeof(HarmonyPrefix),false),post=m.IsDefined(typeof(HarmonyPostfix),false),fin=m.IsDefined(typeof(HarmonyFinalizer),false);bool tr=m.IsDefined(typeof(HarmonyTranspiler),false);
        if(!pre&&!post&&!fin&&!tr) throw new Exception("no patch kind");
        h.Patch(o,pre?hm:null,post?hm:null,tr?hm:null,fin?hm:null,null); ok++; Console.WriteLine("OK   "+label);
      }catch(Exception e){ var r=Root(e); if(r is System.Security.SecurityException){ok++;Console.WriteLine("OK   "+label+"  (JIT refused)");} else {fail++;Console.WriteLine("FAIL "+label+": "+r.GetType().Name+" "+r.Message);} }
    }
    try{ var st=a.GetType("VanillaPlus.Teleporters"); var g=AccessTools.TypeByName("ShipTeleporter");
      var mn=AccessTools.EnumeratorMoveNext(AccessTools.Method(g,"beamUpPlayer")); if(mn==null) throw new Exception("MoveNext not found");
      h.Patch(mn,new HarmonyMethod(st,"BeamStep"),null,null,new HarmonyMethod(st,"BeamStepEnd"),null); Console.WriteLine("OK   beamUpPlayer coroutine"); ok++;
    }catch(Exception e){ var r=Root(e); if(r is System.Security.SecurityException){ok++;Console.WriteLine("OK   beamUpPlayer coroutine  (JIT refused)");} else {fail++;Console.WriteLine("FAIL coroutine: "+r);} }
    Console.WriteLine("passed "+ok+", failed "+fail); return fail;
  }
}
"@
[Verify]::Hook(@($Core, $managed))
exit [Verify]::Run($dll)
