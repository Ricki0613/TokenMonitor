param([string]$OutputPath)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutputPath) { $OutputPath = Join-Path $repoRoot 'assets\readme-hero-v4.1.2.png' }

Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Xaml,System.Net.Http,System.Windows.Forms,System.Drawing
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $repoRoot 'build\TokenMonitor.exe'))

$app = [TokenMonitor.MonitorApp]::new('readme-preview', $true)
$stream = $assembly.GetManifestResourceStream('TokenMonitor.Theme.xaml')
try { $app.Resources.MergedDictionaries.Add([Windows.Markup.XamlReader]::Load($stream)) } finally { $stream.Dispose() }

$app.Prefs = [TokenMonitor.Preferences]::new()
$app.Prefs.OpenAi = $true

$flags = [Reflection.BindingFlags]'Static,NonPublic'
$app.GptData = [TokenMonitor.MonitorApp].GetMethod('SampleGpt', $flags).Invoke($null, @())
$app.DeepData = [TokenMonitor.MonitorApp].GetMethod('SampleDeep', $flags).Invoke($null, @())
$app.OpenAiData = [TokenMonitor.MonitorApp].GetMethod('SampleOpenAi', $flags).Invoke($null, @())

$at = [DateTimeOffset]::Parse('2026-11-29T16:30:00+08:00')
$app.GptData.Fetched = $at; $app.DeepData.Fetched = $at; $app.OpenAiData.Fetched = $at
$app.GptData.Groups[0].Windows[0].Reset = $at.AddHours(3)
$app.GptData.Groups[0].Windows[1].Reset = $at.AddDays(4)

# QuotaWindow is internal - use reflection
$quotaType = $assembly.GetType('TokenMonitor.QuotaWindow')
$kimiQuota = $quotaType.GetConstructor(@()).Invoke(@())
$kimiQuota.Label = '订阅剩余额度'; $kimiQuota.Used = 32; $kimiQuota.Reset = $at.AddHours(5)

$kimiBalType = $assembly.GetType('TokenMonitor.KimiBalance')
$kimiBal = $kimiBalType.GetConstructors()[1].Invoke(@([double]38.40))
$kimiBal.Cash = 30.00; $kimiBal.Voucher = 8.40; $kimiBal.Status = '已同步 16:30:00'

function Render-ToBitmap([Windows.UIElement]$el, [double]$w, [double]$h) {
    $el.Measure([Windows.Size]::new($w, $h))
    $el.Arrange([Windows.Rect]::new(0, 0, $w, $h))
    $el.UpdateLayout()
    $bmp = [Windows.Media.Imaging.RenderTargetBitmap]::new([int]($w*2),[int]($h*2),192,192,[Windows.Media.PixelFormats]::Pbgra32)
    $dv = [Windows.Media.DrawingVisual]::new(); $ctx = $dv.RenderOpen()
    $ctx.DrawRectangle([Windows.Media.VisualBrush]::new($el),$null,[Windows.Rect]::new(0,0,$w,$h))
    $ctx.Close(); $bmp.Render($dv); return $bmp
}
function New-Color([string]$hex,[byte]$a=255){ $c=[Windows.Media.ColorConverter]::ConvertFromString($hex);$c.A=$a;return $c }
function New-SBrush([string]$hex,[byte]$a=255){ return [Windows.Media.SolidColorBrush]::new((New-Color $hex $a)) }
function Draw-RoundRect($dc,[double]$x,[double]$y,[double]$w,[double]$h,[double]$r,$fill,$stroke=$null,[double]$sw=1.0){
    $geo=[Windows.Media.RectangleGeometry]::new([Windows.Rect]::new($x,$y,$w,$h),$r,$r)
    $pen=if($stroke){[Windows.Media.Pen]::new($stroke,$sw)}else{$null}
    $dc.DrawGeometry($fill,$pen,$geo)
}
function Draw-ClippedImage($dc,$bmp,[double]$x,[double]$y,[double]$w,[double]$h,[double]$r=10){
    $dc.DrawGeometry((New-SBrush '#000000' 20),$null,[Windows.Media.RectangleGeometry]::new([Windows.Rect]::new($x+2,$y+7,$w,$h),$r,$r))
    $dc.DrawGeometry((New-SBrush '#000000' 14),$null,[Windows.Media.RectangleGeometry]::new([Windows.Rect]::new($x+1,$y+2,$w,$h),$r,$r))
    $dc.PushClip([Windows.Media.RectangleGeometry]::new([Windows.Rect]::new($x,$y,$w,$h),$r,$r))
    $dc.DrawImage($bmp,[Windows.Rect]::new($x,$y,$w,$h)); $dc.Pop()
}
function Draw-Text($dc,[string]$text,[double]$x,[double]$y,[double]$size,[string]$hex,$weight=[Windows.FontWeights]::Normal){
    $tf=[Windows.Media.Typeface]::new([Windows.Media.FontFamily]::new('Microsoft YaHei UI,Segoe UI'),[Windows.FontStyles]::Normal,$weight,[Windows.FontStretches]::Normal)
    $ft=[Windows.Media.FormattedText]::new($text,[Globalization.CultureInfo]::CurrentUICulture,[Windows.FlowDirection]::LeftToRight,$tf,$size,(New-SBrush $hex),1.0)
    $dc.DrawText($ft,[Windows.Point]::new($x,$y)); return $ft.Width
}

# ── Render WPF controls ───────────────────────────────────────────────────────
# Dark main view
[TokenMonitor.Appearance]::Apply('dark'); [TokenMonitor.FontSizing]::Apply('medium')
$mainDark = [TokenMonitor.MainView]::new($app); $app.Main = $mainDark
$mainDark.GptInfo.Text='已同步 16:30:00 · 剩余额度'
$mainDark.DeepInfo.Text='已同步 16:30:00 · API'
$mainDark.OpenAiInfo.Text='历史用量已连接 · 16:30:00'
$darkBmp = Render-ToBitmap $mainDark.Surface 1060 700
$mainDark.Exiting = $true

# Light main view
[TokenMonitor.Appearance]::Apply('light')
$mainLight = [TokenMonitor.MainView]::new($app); $app.Main = $mainLight
$mainLight.GptInfo.Text='已同步 16:30:00 · 剩余额度'
$mainLight.DeepInfo.Text='已同步 16:30:00 · API'
$mainLight.OpenAiInfo.Text='历史用量已连接 · 16:30:00'
$lightBmp = Render-ToBitmap $mainLight.Surface 1060 700
$mainLight.Exiting = $true

# GPT Orb
[TokenMonitor.Appearance]::Apply('dark')
$orbGpt = [TokenMonitor.OrbView]::new($app, $false)
$orbGpt.Render($app.GptData, $null, $false)
$orbGptBmp = Render-ToBitmap $orbGpt.Content 108 108; $orbGpt.Exiting=$true

# Kimi Orb - use reflection as QuotaWindow is internal
$orbKimi = [TokenMonitor.OrbView]::new($app, $true)
$renderKimiMethod = $assembly.GetType('TokenMonitor.OrbView').GetMethod('RenderKimi', [Reflection.BindingFlags]'Public,NonPublic,Instance')
$renderKimiMethod.Invoke($orbKimi, @($kimiQuota, $null))
$orbKimiBmp = Render-ToBitmap $orbKimi.Content 108 108; $orbKimi.Exiting=$true

function Render-Fitted($view) {
 $view.ShowActivated=$false; $view.ShowInTaskbar=$false; $view.Left=-20000; $view.Top=-20000; $view.Show()
 $view.FitToContent()
 $view.Measure([Windows.Size]::new($view.Width,$view.Height))
 $view.Arrange([Windows.Rect]::new(0,0,$view.Width,$view.Height))
 $view.UpdateLayout()
 $view.FitHeight()
 $view.Measure([Windows.Size]::new($view.Width,$view.Height))
 $view.Arrange([Windows.Rect]::new(0,0,$view.Width,$view.Height))
 $view.UpdateLayout()
 return Render-ToBitmap $view.Surface ($view.Width-$view.Surface.Margin.Left-$view.Surface.Margin.Right) ($view.Height-$view.Surface.Margin.Top-$view.Surface.Margin.Bottom)
}

# Compact windows (light)
[TokenMonitor.Appearance]::Apply('light')
# CompactView.Render takes (object snapshot, string error, bool busy); internal types passed as object work fine
$cGpt=[TokenMonitor.CompactView]::new('ChatGPT',0,{},{}); $cGpt.Render($app.GptData,$null,$false)
$cGptBmp=Render-Fitted $cGpt; $cGpt.Exiting=$true
$cDeep=[TokenMonitor.CompactView]::new('DeepSeek',1,{},{}); $cDeep.Render($app.DeepData,$null,$false)
$cDeepBmp=Render-Fitted $cDeep; $cDeep.Exiting=$true
$cOAI=[TokenMonitor.CompactView]::new('OpenAI API',2,{},{}); $cOAI.Render($app.OpenAiData,$null,$false)
$cOAIBmp=Render-Fitted $cOAI; $cOAI.Exiting=$true
$renderKimiCard = $assembly.GetType('TokenMonitor.CompactView').GetMethod('Render', [Reflection.BindingFlags]'Public,Instance')
$cKimi=[TokenMonitor.CompactView]::new('Kimi 订阅',3,{},{}); $renderKimiCard.Invoke($cKimi,@($kimiQuota,$null,$false))
$cKimiBmp=Render-Fitted $cKimi; $cKimi.Exiting=$true
$cKimiApi=[TokenMonitor.CompactView]::new('Kimi API',4,{},{}); $renderKimiCard.Invoke($cKimiApi,@($kimiBal,$null,$false))
$cKimiApiBmp=Render-Fitted $cKimiApi; $cKimiApi.Exiting=$true

# Brand mark
$brandMark=[TokenMonitor.Brand]::Mark(96)
$brandBmp=Render-ToBitmap $brandMark 96 96

# ── Compose 1200x780 Bento poster @ 2x ───────────────────────────────────────
$W=1200.0; $H=780.0
$poster=[Windows.Media.DrawingVisual]::new(); $dc=$poster.RenderOpen()

# Background gradient
$bgGrad=[Windows.Media.LinearGradientBrush]::new()
$bgGrad.StartPoint=[Windows.Point]::new(0,0); $bgGrad.EndPoint=[Windows.Point]::new(1,1)
$bgGrad.GradientStops.Add([Windows.Media.GradientStop]::new((New-Color '#F0F4F8'),0.0))
$bgGrad.GradientStops.Add([Windows.Media.GradientStop]::new((New-Color '#E8EFF7'),0.6))
$bgGrad.GradientStops.Add([Windows.Media.GradientStop]::new((New-Color '#EEF2F9'),1.0))
$dc.DrawRectangle($bgGrad,$null,[Windows.Rect]::new(0,0,$W,$H))

# Ambient glows
$g1=[Windows.Media.RadialGradientBrush]::new()
$g1.GradientStops.Add([Windows.Media.GradientStop]::new((New-Color '#10A37F' 28),0))
$g1.GradientStops.Add([Windows.Media.GradientStop]::new((New-Color '#10A37F' 0),1))
$dc.DrawEllipse($g1,$null,[Windows.Point]::new(190,160),400,290)
$g2=[Windows.Media.RadialGradientBrush]::new()
$g2.GradientStops.Add([Windows.Media.GradientStop]::new((New-Color '#6366F1' 20),0))
$g2.GradientStops.Add([Windows.Media.GradientStop]::new((New-Color '#6366F1' 0),1))
$dc.DrawEllipse($g2,$null,[Windows.Point]::new(1040,640),420,310)

# Header
$dc.DrawImage($brandBmp,[Windows.Rect]::new(44,30,52,52))
Draw-Text $dc 'Token Monitor' 110 28 29 '#0F172A' ([Windows.FontWeights]::Bold) | Out-Null
Draw-Text $dc '额度、余额与 API 用量 · 一眼可见  |  Windows 桌面置顶监控工具' 111 68 12.5 '#475569' | Out-Null
Draw-RoundRect $dc 940 36 216 32 16 (New-SBrush '#10A37F' 20) (New-SBrush '#10A37F' 100) 1.2
Draw-Text $dc 'Windows 10 / 11  ·  v4.1.2' 960 46 11.5 '#047857' ([Windows.FontWeights]::SemiBold) | Out-Null

# Panel shared brushes
$cardFill=New-SBrush '#FFFFFF' 210; $cardStroke=New-SBrush '#CBD5E1' 170

# ── LEFT PANEL: 双主题控制台 ──────────────────────────────────────────────────
Draw-RoundRect $dc 44 102 714 630 20 $cardFill $cardStroke 1.0
Draw-Text $dc 'CONTROL CENTER  ·  深色与浅色主控台' 68 120 11 '#475569' ([Windows.FontWeights]::SemiBold) | Out-Null
# Light behind, dark in front
Draw-ClippedImage $dc $lightBmp 184 148 554 364 11
Draw-ClippedImage $dc $darkBmp  68  248 648 428 13

# Feature chips
$chips=@('五大平台同屏','7/30 天历史趋势','DPAPI 密钥加密','应用内更新·可回退')
$cx=68.0
foreach($chip in $chips){
    $cw=142.0
    Draw-RoundRect $dc $cx 690 $cw 26 13 (New-SBrush '#F1F5F9') (New-SBrush '#CBD5E1') 0.9
    Draw-Text $dc $chip ($cx+14) 695 10.5 '#334155' ([Windows.FontWeights]::Medium) | Out-Null
    $cx+=$cw+10
}

# ── RIGHT-TOP PANEL: 独立浮窗 ────────────────────────────────────────────────
Draw-RoundRect $dc 778 102 378 428 20 $cardFill $cardStroke 1.0
Draw-Text $dc 'DESKTOP WIDGETS  ·  独立置顶浮窗' 800 120 11 '#475569' ([Windows.FontWeights]::SemiBold) | Out-Null
# Preserve each fitted window's aspect ratio; never stretch the captured UI.
$widgetWidth=162.0
$gptH=$widgetWidth*$cGptBmp.PixelHeight/$cGptBmp.PixelWidth
$deepH=$widgetWidth*$cDeepBmp.PixelHeight/$cDeepBmp.PixelWidth
$kimiH=$widgetWidth*$cKimiBmp.PixelHeight/$cKimiBmp.PixelWidth
$apiH=$widgetWidth*$cKimiApiBmp.PixelHeight/$cKimiApiBmp.PixelWidth
$oaiH=$widgetWidth*$cOAIBmp.PixelHeight/$cOAIBmp.PixelWidth
Draw-ClippedImage $dc $cGptBmp 800 150 $widgetWidth $gptH 9
Draw-ClippedImage $dc $cDeepBmp 984 150 $widgetWidth $deepH 9
Draw-ClippedImage $dc $cKimiBmp 984 (164+$deepH) $widgetWidth $kimiH 9
Draw-ClippedImage $dc $cKimiApiBmp 800 (164+$gptH) $widgetWidth $apiH 9
Draw-ClippedImage $dc $cOAIBmp 984 (178+$deepH+$kimiH) $widgetWidth $oaiH 9
Draw-Text $dc '紧凑显示，随内容自动贴合' 800 443 15 '#334155' ([Windows.FontWeights]::SemiBold) | Out-Null
Draw-Text $dc '独立开关 · 自由拖动 · 透明度调节' 800 477 11 '#64748B' | Out-Null
Draw-Text $dc '三档字号 · 双击切换悬浮球' 800 500 11 '#64748B' | Out-Null

# ── RIGHT-BOTTOM PANEL: Quota Orbs (dark) ────────────────────────────────────
$darkPanelFill=[Windows.Media.LinearGradientBrush]::new()
$darkPanelFill.StartPoint=[Windows.Point]::new(0,0); $darkPanelFill.EndPoint=[Windows.Point]::new(1,1)
$darkPanelFill.GradientStops.Add([Windows.Media.GradientStop]::new((New-Color '#0F172A'),0))
$darkPanelFill.GradientStops.Add([Windows.Media.GradientStop]::new((New-Color '#1E2D3D'),1))
Draw-RoundRect $dc 778 550 378 182 20 $darkPanelFill (New-SBrush '#334155') 1.0
$innerGlow=[Windows.Media.RadialGradientBrush]::new()
$innerGlow.Center=[Windows.Point]::new(0.3,0.3); $innerGlow.GradientOrigin=[Windows.Point]::new(0.3,0.3)
$innerGlow.RadiusX=0.7; $innerGlow.RadiusY=0.7
$innerGlow.GradientStops.Add([Windows.Media.GradientStop]::new((New-Color '#10A37F' 20),0))
$innerGlow.GradientStops.Add([Windows.Media.GradientStop]::new((New-Color '#10A37F' 0),1))
$dc.DrawRectangle($innerGlow,$null,[Windows.Rect]::new(778,550,378,182))
Draw-Text $dc 'QUOTA ORBS  ·  双平台悬浮球' 800 568 11 '#94A3B8' ([Windows.FontWeights]::SemiBold) | Out-Null
$dc.DrawImage($orbGptBmp, [Windows.Rect]::new(816,596,90,90))
$dc.DrawImage($orbKimiBmp,[Windows.Rect]::new(928,596,90,90))
Draw-Text $dc 'ChatGPT  5h / 周' 814 694 10 '#94A3B8' | Out-Null
Draw-Text $dc 'Kimi 订阅额度' 930 694 10 '#94A3B8' | Out-Null
Draw-Text $dc '• 双击切换详情' 1052 606 10.5 '#CBD5E1' | Out-Null
Draw-Text $dc '• 五档缩放大小' 1052 630 10.5 '#CBD5E1' | Out-Null
Draw-Text $dc '• 品牌强调色环' 1052 654 10.5 '#CBD5E1' | Out-Null

# Footer
Draw-Text $dc 'FIVE SERVICES  ·  DUAL THEMES  ·  REAL-TIME MONITORING  ·  MOCK DATA' 44 750 10.5 '#94A3B8' ([Windows.FontWeights]::SemiBold) | Out-Null
Draw-Text $dc 'github.com/Ricki0613/TokenMonitor' 950 750 10.5 '#94A3B8' | Out-Null

$dc.Close()

$finalBmp=[Windows.Media.Imaging.RenderTargetBitmap]::new(2400,1560,192,192,[Windows.Media.PixelFormats]::Pbgra32)
$finalBmp.Render($poster)
$encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
$encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($finalBmp))
$file=[IO.File]::Create($OutputPath)
try{$encoder.Save($file)}finally{$file.Dispose()}

$app.Shutdown()
Write-Output ('README hero updated: ' + $OutputPath + ' (2400 x 1560, v4.1.2, mock data)')
