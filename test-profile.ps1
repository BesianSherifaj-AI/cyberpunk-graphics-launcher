[CmdletBinding()]
param()
$ErrorActionPreference = "Stop"
$exe = Join-Path $PSScriptRoot "build\Cyberpunk Graphics Launcher.exe"
if (!(Test-Path -LiteralPath $exe)) { $null = & (Join-Path $PSScriptRoot "build.ps1") }
Add-Type -AssemblyName PresentationFramework
$type = [Reflection.Assembly]::LoadFrom($exe).GetType("Launcher", $true)
$flags = [Reflection.BindingFlags]"NonPublic,Static"
$apply = $type.GetMethod("Apply", $flags)
$profile = $type.GetNestedType("Profile", [Reflection.BindingFlags]"NonPublic")
$hqProfile = [Enum]::Parse($profile, "HQ")
$combatProfile = [Enum]::Parse($profile, "Combat")
$showcaseProfile = [Enum]::Parse($profile, "Showcase")
$scratchRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$scratch = Join-Path $scratchRoot ("cyberpunk-launcher-test-" + [Guid]::NewGuid().ToString("N"))
$null = New-Item -Path $scratch -ItemType Directory
try {
    $type.GetField("Bin", $flags).SetValue($null, $scratch)
    foreach ($name in "Cyberpunk2077.exe","dxgi.dll","nvngx_dlssnr.dll","nvngx.dll_dlssnr.dll") {
        [IO.File]::WriteAllBytes((Join-Path $scratch $name), [byte[]]@())
    }
    $ini = Join-Path $scratch "OptiScaler.ini"
    $sample = @("[Other]", "Enabled=keep", "[DlssNr]", "Enabled = auto ; retain comment", "ToggleKey=auto", "CompareKey=117",
        "WorkingScale=1.0", "Passes=1", "Style=auto", "PassStyles=auto", "CacheEnabled=auto",
        "CacheInterval=auto", "CacheAdaptive=auto", "MotionFade=auto", "PreSr=auto", "ScalingDownscaler=auto",
        "[Unrelated]", "MotionFade=retain") -join [Environment]::NewLine
    [IO.File]::WriteAllText($ini, $sample, [Text.UTF8Encoding]::new($true))
    $before = (Get-FileHash -LiteralPath $ini).Hash
    $apply.Invoke($null, [object[]]@($hqProfile,$false))
    $hq = [IO.File]::ReadAllText($ini)
    foreach ($entry in "Enabled = true ; retain comment","ToggleKey=-1","CompareKey=-1","WorkingScale=2.0","CacheEnabled=true",
        "Passes=2","CacheInterval=2","MotionFade=0.35","Enabled=keep","MotionFade=retain") {
        if ($hq.Split([char]10).Trim() -notcontains $entry) { throw "Missing expected setting $entry." }
    }
    $hash = (Get-FileHash $ini).Hash
    $apply.Invoke($null, [object[]]@($combatProfile,$false))
    if ([IO.File]::ReadAllText($ini) -cne $hq.Replace("Enabled = true", "Enabled = false")) { throw "Combat changed other settings." }
    $apply.Invoke($null, [object[]]@($showcaseProfile,$false))
    $showcase = [IO.File]::ReadAllText($ini)
    if ($showcase -cne $hq.Replace("Passes=2","Passes=4").Replace("PassStyles=1","PassStyles=1,1,1").Replace("CacheEnabled=true","CacheEnabled=false")) {
        throw "Four-pass Showcase mismatch."
    }
    $apply.Invoke($null, [object[]]@($hqProfile,$true))
    if ([IO.File]::ReadAllText($ini) -cne $hq.Replace("CacheEnabled=true","CacheEnabled=false")) { throw "Full-rate HQ mismatch." }
    $apply.Invoke($null, [object[]]@($hqProfile,$false))
    $apply.Invoke($null, [object[]]@($hqProfile,$false))
    if ((Get-FileHash $ini).Hash -ne $hash -or (Get-FileHash "$ini.before-graphics-launcher.bak").Hash -ne $before) {
        throw "Profile round trip or original backup mismatch."
    }
    [IO.File]::WriteAllText($ini, $hq.Replace("ToggleKey=-1","ToggleKey=-1" + [Environment]::NewLine + "ToggleKey=120"))
    $duplicate = (Get-FileHash $ini).Hash
    $rejected = $false
    try { $apply.Invoke($null, [object[]]@($combatProfile,$false)) } catch { $rejected = $true }
    if (!$rejected -or (Get-FileHash $ini).Hash -ne $duplicate) { throw "Duplicate key should fail before writing." }
    $clear = $type.GetMethod("ClearPreviousCommand", $flags)
    $drop = $type.GetMethod("DropToCombat", $flags)
    $type.GetField("status",$flags).SetValue($null,(New-Object System.Windows.Controls.TextBlock))
    $session = [Diagnostics.Process]::GetCurrentProcess()
    $type.GetField("session",$flags).SetValue($null,$session)
    $cmdPath = Join-Path $scratch "dlssnr-set.txt"
    $type.GetField("active",$flags).SetValue($null,$combatProfile)
    $drop.Invoke($null,@())
    if (Test-Path $cmdPath) { throw "Cold Combat should never submit a live command." }
    $type.GetField("active",$flags).SetValue($null,$hqProfile)
    [IO.File]::WriteAllText($cmdPath,"Compare=0")
    $drop.Invoke($null,@())
    $rejected = $false
    try { $clear.Invoke($null,@()) } catch { $rejected = $true }
    if (!$rejected -or [IO.File]::ReadAllText($cmdPath) -cne "Compare=0") { throw "Foreign command was overwritten." }
    [IO.File]::Delete($cmdPath)
    $drop.Invoke($null,@())
    if (([IO.File]::ReadAllLines($cmdPath) | Select-Object -Last 1) -cne "Compare=2") { throw "Expected Combat only." }
    $clear.Invoke($null,@())
    $drop.Invoke($null,@())
    if (Test-Path $cmdPath) { throw "Repeated F8 should never submit a second command." }
    $restore = $type.GetMethod("RestoreBenchmarkDifficulty",$flags)
    $options = Join-Path $scratch "UserSettings.json"
    $originalJson = '{"name":"GameDifficulty","type":"string_list","value":"Easy","index":1,"default_index":2}'
    $resetJson = $originalJson.Replace('"Easy","index":1','"Hard","index":2')
    [IO.File]::WriteAllText($options,$originalJson,[Text.UTF8Encoding]::new($true))
    $originalBytes = [IO.File]::ReadAllBytes($options)
    $originalHash = (Get-FileHash $options).Hash
    [IO.File]::WriteAllText($options,$resetJson,[Text.UTF8Encoding]::new($true))
    $restore.Invoke($null,[object[]]@([string]$options,[byte[]]$originalBytes))
    if ((Get-FileHash $options).Hash -ne $originalHash) { throw "Benchmark difficulty was not restored byte-for-byte." }
    [IO.File]::WriteAllText($options,$resetJson.Replace('string_list','edited'),[Text.UTF8Encoding]::new($true))
    $editedHash = (Get-FileHash $options).Hash
    $restore.Invoke($null,[object[]]@([string]$options,[byte[]]$originalBytes))
    if ((Get-FileHash $options).Hash -ne $editedHash) { throw "An independent settings edit was overwritten." }
    $session.Dispose()
    "Three profiles, full-rate HQ, original backup, idempotence, invalid INI, one-way switching and benchmark difficulty checks passed."
} finally {
    $resolved = (Resolve-Path -LiteralPath $scratch).ProviderPath
    if ([IO.Path]::GetDirectoryName($resolved).TrimEnd('\') -ne $scratchRoot.TrimEnd('\') -or
        [IO.Path]::GetFileName($resolved) -notmatch '^cyberpunk-launcher-test-[a-f0-9]{32}$') { throw "Unexpected test directory." }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
