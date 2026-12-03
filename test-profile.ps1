[CmdletBinding()]
param()
$ErrorActionPreference = "Stop"
$exe = Join-Path $PSScriptRoot "build\Cyberpunk Graphics Launcher.exe"
if (!(Test-Path -LiteralPath $exe)) { $null = & (Join-Path $PSScriptRoot "build.ps1") }
Add-Type -AssemblyName PresentationFramework
$type = [Reflection.Assembly]::LoadFrom($exe).GetType("Launcher", $true)
$flags = [Reflection.BindingFlags]"NonPublic,Static"
$apply = $type.GetMethod("Apply", $flags)
$scratchRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$scratch = Join-Path $scratchRoot ("cyberpunk-launcher-test-" + [Guid]::NewGuid().ToString("N"))
$null = New-Item -Path $scratch -ItemType Directory
try {
    $type.GetField("Bin", $flags).SetValue($null, $scratch)
    foreach ($name in "Cyberpunk2077.exe","dxgi.dll","nvngx_dlssnr.dll","nvngx.dll_dlssnr.dll") {
        [IO.File]::WriteAllBytes((Join-Path $scratch $name), [byte[]]@())
    }
    $ini = Join-Path $scratch "OptiScaler.ini"
    $sample = @("[Other]", "Enabled=keep", "[DlssNr]", "Enabled = auto ; retain comment", "ToggleKey=auto",
        "WorkingScale=1.0", "Passes=1", "Style=auto", "PassStyles=auto", "CacheEnabled=auto",
        "CacheInterval=auto", "CacheAdaptive=auto", "MotionFade=auto", "PreSr=auto", "ScalingDownscaler=auto",
        "[Unrelated]", "MotionFade=retain") -join [Environment]::NewLine
    [IO.File]::WriteAllText($ini, $sample, [Text.UTF8Encoding]::new($true))
    $before = (Get-FileHash -LiteralPath $ini).Hash
    $apply.Invoke($null, [object[]]@($true,$false))
    $hq = [IO.File]::ReadAllText($ini)
    foreach ($entry in "Enabled = true ; retain comment","ToggleKey=119","WorkingScale=2.0","CacheEnabled=true",
        "Passes=2","CacheInterval=2","MotionFade=0.35","Enabled=keep","MotionFade=retain") {
        if ($hq.Split([char]10).Trim() -notcontains $entry) { throw "Missing expected setting $entry." }
    }
    $hash = (Get-FileHash $ini).Hash
    $apply.Invoke($null, [object[]]@($false,$false))
    if ([IO.File]::ReadAllText($ini) -cne $hq.Replace("Enabled = true", "Enabled = false")) { throw "Combat changed other settings." }
    $apply.Invoke($null, [object[]]@($true,$true))
    if ([IO.File]::ReadAllText($ini) -cne $hq.Replace("CacheEnabled=true","CacheEnabled=false")) { throw "Full-rate HQ mismatch." }
    $apply.Invoke($null, [object[]]@($true,$false))
    $apply.Invoke($null, [object[]]@($true,$false))
    if ((Get-FileHash $ini).Hash -ne $hash -or (Get-FileHash "$ini.before-graphics-launcher.bak").Hash -ne $before) {
        throw "Profile round trip or original backup mismatch."
    }
    [IO.File]::WriteAllText($ini, $hq.Replace("ToggleKey=119","ToggleKey=119" + [Environment]::NewLine + "ToggleKey=120"))
    $duplicate = (Get-FileHash $ini).Hash
    $rejected = $false
    try { $apply.Invoke($null, [object[]]@($false,$false)) } catch { $rejected = $true }
    if (!$rejected -or (Get-FileHash $ini).Hash -ne $duplicate) { throw "Duplicate key should fail before writing." }
    "HQ, Combat, full-rate HQ, backup, idempotence and invalid INI checks passed."
} finally {
    $resolved = (Resolve-Path -LiteralPath $scratch).ProviderPath
    if ([IO.Path]::GetDirectoryName($resolved).TrimEnd('\') -ne $scratchRoot.TrimEnd('\') -or
        [IO.Path]::GetFileName($resolved) -notmatch '^cyberpunk-launcher-test-[a-f0-9]{32}$') { throw "Unexpected test directory." }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
