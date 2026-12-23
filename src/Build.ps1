$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
Add-Type -AssemblyName System.Drawing
$bmp=[System.Drawing.Bitmap]::new(64,64)
$gfx=[System.Drawing.Graphics]::FromImage($bmp)
$gfx.SmoothingMode='AntiAlias'
$gfx.FillEllipse([System.Drawing.SolidBrush]::new([System.Drawing.ColorTranslator]::FromHtml('#14283D')),0,0,63,63)
$pen=[System.Drawing.Pen]::new([System.Drawing.ColorTranslator]::FromHtml('#79E2C2'),5)
$pen.StartCap=$pen.EndCap='Round'
$gfx.DrawLine($pen,14,24,48,24)
$gfx.DrawLine($pen,39,15,48,24)
$gfx.DrawLine($pen,15,39,49,39)
$gfx.DrawLine($pen,15,39,24,48)
$ico=[System.Drawing.Icon]::FromHandle($bmp.GetHicon())
$f=[IO.File]::Create((Join-Path $PSScriptRoot 'App.ico'))
$ico.Save($f)
$f.Dispose()
$gfx.Dispose()
$bmp.Dispose()
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /win32icon:App.ico /optimize+ /out:CodexAccounts.exe /resource:Main.xaml,Main.xaml /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Security.dll /r:System.Web.Extensions.dll /r:"$fx\WPF\PresentationCore.dll" /r:"$fx\WPF\PresentationFramework.dll" /r:"$fx\WPF\WindowsBase.dll" Core.cs Client.cs Desktop.cs UI.cs Usage.cs DeepSeek.cs /r:System.Net.Http.dll
if($LASTEXITCODE -ne 0){throw "Compilation failed"}


