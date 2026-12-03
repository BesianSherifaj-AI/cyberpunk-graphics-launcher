[CmdletBinding()]
param([string] $OutputDirectory)
$ErrorActionPreference = "Stop"
if (!$OutputDirectory) { $OutputDirectory = Join-Path $PSScriptRoot "build" }
$framework = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
$compiler = Join-Path $framework "csc.exe"
if (!(Test-Path -LiteralPath $compiler)) { throw "Install the 64-bit .NET Framework 4.8 Windows components to build this launcher." }
$null = New-Item -Path $OutputDirectory -ItemType Directory -Force
$exe = Join-Path $OutputDirectory "Cyberpunk Graphics Launcher.exe"
$references = @("WPF\PresentationFramework.dll", "WPF\PresentationCore.dll", "WPF\WindowsBase.dll", "System.Xaml.dll")
$argsForCompiler = @("/nologo", "/target:winexe", "/platform:x64", "/optimize+", "/utf8output", "/codepage:65001", "/out:$exe")
foreach ($reference in $references) { $argsForCompiler += "/reference:$(Join-Path $framework $reference)" }
$argsForCompiler += "/resource:$(Join-Path $PSScriptRoot 'Launcher.xaml'),Launcher.xaml"
$argsForCompiler += Join-Path $PSScriptRoot "Launcher.cs"
& $compiler @argsForCompiler
if ($LASTEXITCODE -ne 0) { throw "Launcher compilation failed with exit code $LASTEXITCODE." }
Get-Item -LiteralPath $exe
