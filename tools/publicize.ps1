# Writes a copy of Assembly-CSharp with everything public. Only used as a compile reference.
param([string]$Managed, [string]$Core, [string]$Out)
Add-Type -Path "$Core\Mono.Cecil.dll"
$res = New-Object Mono.Cecil.DefaultAssemblyResolver
$res.AddSearchDirectory($Managed)
$p = New-Object Mono.Cecil.ReaderParameters
$p.AssemblyResolver = $res
$m = [Mono.Cecil.ModuleDefinition]::ReadModule("$Managed\Assembly-CSharp.dll", $p)
foreach ($t in $m.GetTypes()) {
    if ($t.IsNested) { $t.IsNestedPublic = $true } else { $t.IsPublic = $true }
    foreach ($f in $t.Fields) { $f.IsPublic = $true }
    foreach ($x in $t.Methods) { $x.IsPublic = $true }
}
$m.Write($Out)
