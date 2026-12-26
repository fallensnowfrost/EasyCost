using namespace System.Windows
using namespace System.Windows.Media
using namespace System.Windows.Media.Imaging
param([ValidateSet('Wallet','Cards','Letter','Ledger')][string]$Design='Wallet')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore
Add-Type -AssemblyName PresentationFramework
$root=Join-Path $PSScriptRoot '../src/EasyCost.Desktop/Assets'
function Draw-Logo($dc,$svg,$x,$y,$size) {
    $dc.PushTransform([TranslateTransform]::new($x,$y))
    $dc.PushTransform([ScaleTransform]::new($size/100,$size/100))
    foreach($p in $svg.svg.path) {
        if($p.fill -eq 'url(#blue)') {
            $brush=[LinearGradientBrush]::new([Color]'#459DFF',[Color]'#1547CE',[Point]::new(0,0),[Point]::new(.65,1))
        } else { $brush=[SolidColorBrush]::new([Color]$p.fill) }
        $dc.DrawGeometry($brush,$null,[Geometry]::Parse($p.d))
    }
    $dc.Pop()
    $dc.Pop()
}
function Encode-Icon($visual,$w,$h) {
    $bitmap=[RenderTargetBitmap]::new($w,$h,96,96,[PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $enc=[PngBitmapEncoder]::new()
    $enc.Frames.Add([BitmapFrame]::Create($bitmap))
    $stream=[IO.MemoryStream]::new()
    $enc.Save($stream)
    return ,$stream.ToArray()
}
$board=[DrawingVisual]::new()
$context=$board.RenderOpen()
$context.DrawRectangle([Brushes]::WhiteSmoke,$null,[Rect]::new(0,0,720,272))
$context.DrawRectangle([SolidColorBrush]::new([Color]'#152C50'),$null,[Rect]::new(0,208,720,64))
$col=0
foreach($name in 'Wallet','Ledger','Cards','Letter'){
    [xml]$svg=Get-Content "$root/Logo/$name.svg" -Encoding UTF8 -Raw
    $left=180*$col
    Draw-Logo $context $svg ($left+26) 12 128
    foreach($top in 144,208){
        Draw-Logo $context $svg ($left+24) ($top+24) 16
        Draw-Logo $context $svg ($left+56) ($top+20) 24
        Draw-Logo $context $svg ($left+96) ($top+8) 48
    }
    $col++
}
$context.Close()
[IO.File]::WriteAllBytes("$root/Logo/Comparison.png",(Encode-Icon $board 720 272))
[xml]$svg=Get-Content "$root/Logo/$Design.svg" -Encoding UTF8 -Raw
$frames=@{}
$sizes=16,24,32,48,64,128,256
foreach($n in ($sizes+1024)){
    $visual=[DrawingVisual]::new()
    $dc=$visual.RenderOpen()
    Draw-Logo $dc $svg 0 0 $n
    $dc.Close()
    $frames[$n]=Encode-Icon $visual $n $n
}
[IO.File]::WriteAllBytes("$root/Logo/EasyCost-1024.png",$frames[1024])
$writer=[IO.BinaryWriter]::new([IO.File]::Create("$root/EasyCost.ico"))
try {
    $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$sizes.Length)
    $offset=6+16*$sizes.Length
    foreach($n in $sizes) {
        $writer.Write([byte]($n%256));$writer.Write([byte]($n%256))
        $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]32)
        $writer.Write([int]$frames[$n].Length);$writer.Write([int]$offset)
        $offset+=$frames[$n].Length
    }
    foreach($n in $sizes) { $writer.Write($frames[$n]) }
} finally { $writer.Dispose() }
$lines=@('<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">')
foreach($group in 'Navigation','Categories'){
    foreach($item in Get-ChildItem "$root/$group" -Filter '*.svg' | Sort-Object Name){
        [xml]$source=Get-Content $item.FullName -Encoding UTF8 -Raw
        $lines+='  <Geometry x:Key="icon.'+$item.BaseName+'">'+$source.svg.path.d+'</Geometry>'
    }
}
$lines+='</ResourceDictionary>'
[IO.File]::WriteAllLines("$root/Glyphs.xaml",[string[]]$lines,[Text.UTF8Encoding]::new($false))
