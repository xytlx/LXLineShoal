# Build using only the 64-bit Windows .NET Framework and WPF.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (![Environment]::Is64BitProcess -or [Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Use x64 Windows PowerShell -STA.' }
$net = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$bin = Join-Path $PSScriptRoot 'bin'
$obj = Join-Path $PSScriptRoot 'obj'
[void][IO.Directory]::CreateDirectory($bin)
[void][IO.Directory]::CreateDirectory($obj)
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
[xml]$art = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $PSScriptRoot 'icon.svg')
$sizes = @(16,24,32,48,64,128,256)
$chunks = foreach ($size in $sizes) {
    $tile = [Windows.Media.DrawingVisual]::new()
    $context = $tile.RenderOpen()
    $context.PushTransform([Windows.Media.ScaleTransform]::new(($size/256.0),($size/256.0)))
    foreach ($shape in $art.svg.path) {
        $brush = [Windows.Media.BrushConverter]::new().ConvertFromString($shape.fill)
        $context.DrawGeometry($brush,$null,[Windows.Media.Geometry]::Parse($shape.d))
    }
    $context.Pop()
    $context.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($tile)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $memory = [IO.MemoryStream]::new()
    $encoder.Save($memory)
    ,$memory.ToArray()
    $memory.Dispose()
}
$icon = Join-Path $obj 'app.ico'
$writer = [IO.BinaryWriter]::new([IO.File]::Create($icon))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Length)
    $offset = 6 + 16*$sizes.Length
    for ($i=0; $i -lt $sizes.Length; $i++) {
        $n = [byte]($sizes[$i] % 256)
        $writer.Write([byte[]]@($n,$n,0,0,1,0,32,0))
        $writer.Write([int]$chunks[$i].Length)
        $writer.Write([int]$offset)
        $offset += $chunks[$i].Length
    }
    foreach ($chunk in $chunks) { $writer.Write([byte[]]$chunk) }
} finally { $writer.Dispose() }
$target = Join-Path $bin 'LXLineShoal.exe'
$arguments = @('/nologo','/target:winexe','/platform:x64','/optimize+','/debug-','/codepage:65001','/warnaserror+',
    "/out:$target","/win32icon:$icon","/resource:$icon,app.ico","/resource:$PSScriptRoot\icon.svg,icon.svg",
    "/resource:$PSScriptRoot\src\View.xaml,View.xaml",'/r:System.Xaml.dll')
foreach ($name in 'WindowsBase','PresentationCore','PresentationFramework') {
    $arguments += "/r:$net\WPF\$name.dll"
}
$arguments += (Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File | Sort-Object Name).FullName
& "$net\csc.exe" @arguments
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
Write-Output $target
