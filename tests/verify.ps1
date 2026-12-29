[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Exe, [string]$Screens)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Use -STA' }
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
$root = Join-Path ([IO.Path]::GetTempPath()) ('shoal-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root)
$utf = [Text.UTF8Encoding]::new($false)
function Assert-True($Condition, $Description) {
    if (!$Condition) { throw "Failed - $Description" }
    Write-Output "OK  $Description"
}
function New-Sample($Relative, $Body, $Encoding=$utf) {
    $file = Join-Path $root $Relative
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
    [IO.File]::WriteAllText($file, $Body, $Encoding)
    return $file
}
function Get-Control($Name) { return $ui.Root.FindName($Name) }
function Invoke-Button($Name) {
    $button = Get-Control $Name
    if (!$button.IsEnabled) { throw "Disabled - $Name" }
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
}
function Update-View([int]$Width=1240, [int]$Height=770) {
    $ui.Root.Measure([Windows.Size]::new($Width,$Height))
    $ui.Root.Arrange([Windows.Rect]::new(0,0,$Width,$Height))
    $ui.Root.UpdateLayout()
    [Windows.Threading.Dispatcher]::CurrentDispatcher.Invoke([Action]{},[Windows.Threading.DispatcherPriority]::ApplicationIdle)
}
function Wait-Scan {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($ui.Busy -and $watch.Elapsed.TotalSeconds -lt 40) {
        Update-View
        Start-Sleep -Milliseconds 10
    }
    if ($ui.Busy) { throw 'Search timeout' }
    Update-View
}
function Save-View($Name,[int]$Width=1240,[int]$Height=770) {
    Update-View $Width $Height
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($Width,$Height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($ui.Root)
    if (!$Screens) { return }
    $png = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $out = [IO.File]::Open((Join-Path $Screens "$Name.png"), [IO.FileMode]::CreateNew)
    try { $png.Save($out) } finally { $out.Dispose() }
}
try {
    $binary = (Resolve-Path -LiteralPath $Exe).Path
    $app = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($binary))
    Assert-True ($app.GetName().Version.ToString() -eq '0.1.1.0' -and $app.GetName().ProcessorArchitecture -eq 'Amd64') 'version and architecture'
    $a = New-Sample 'Aurora\events.log' ("06:12:00   Session opened\n06:12:01   Read 24 packets from relay 07\n06:12:08   Timeout waiting for channel 03\n06:12:09   Reconnecting in 2 seconds\n06:12:11   Connection restored\n06:15:10   Received partial response\n06:15:18   Timeout after 8 seconds\n06:15:20   Retry succeeded" -replace '\\n',[Environment]::NewLine)
    $b = New-Sample 'Meridian\events.log' ("09:48:02   Station online\n09:48:05   Request queued on port 08\n09:48:13   TIMEOUT waiting for reply\n09:48:16   Retry succeeded" -replace '\\n',[char]10)
    $c = New-Sample 'Meridian\handover.md' ("# Shift notes\nCheck the timeout value before the next pass.\nKeep the payload under 128 KiB." -replace '\\n',[char]10) ([Text.Encoding]::Unicode)
    $d = New-Sample 'Summit\settings.ini' "[link]"
    $e = New-Sample 'Summit\archive.txt' '数据保留'
    $files = [string[]]@($a,$b,$c,$d,$e)
    $token = [Threading.CancellationToken]::None
    $scan = [Shoal.Engine]::Search($files,'timeout',$false,$token,$null)
    Assert-True ($scan.Hits.Count -eq 4 -and $scan.Files.Count -eq 5 -and $scan.Hits[2].Source.Path -eq $b) 'two namesakes and strict UTF-16'
    Assert-True ($scan.Hits[0].Line -eq 3 -and $scan.Hits[0].Before -like '*24 packets*' -and $scan.Hits[0].After -like '*2 seconds*') 'line and neighbors'
    Assert-True ([Shoal.Engine]::Search($files,'Timeout',$true,$token,$null).Hits.Count -eq 2) 'case-sensitive search'
    $edge = New-Sample 'edge.txt' ('A'+[char]13+('b'*32766)+[char]10+'timeout'+[char]13+[char]10+'next')
    $boundary = [Shoal.Engine]::Search(@($edge),'timeout',$false,$token,$null)
    Assert-True ($boundary.Hits[0].Line -eq 3 -and $boundary.Hits[0].After -ceq 'next') 'independent CR and LF at buffer boundary'
    $utf16 = New-Sample 'marked.txt' ('开头'+[char]13+'汉字'+[char]13+'结尾') ([Text.Encoding]::BigEndianUnicode)
    $east = [Shoal.Engine]::Search(@($utf16),'汉字',$false,$token,$null)
    Assert-True ($east.Hits[0].Line -eq 2 -and $east.Hits[0].After -ceq '结尾') 'big-endian UTF-16 Chinese and CR'
    $empty = New-Sample 'empty.txt' ''
    $emptyScan = [Shoal.Engine]::Search(@($empty),'timeout',$false,$token,$null)
    Assert-True ($emptyScan.Total -eq 0 -and $emptyScan.Skipped -eq 0) 'empty text is readable'
    $scope = Join-Path $root 'set.shoal'
    [Shoal.Engine]::SaveScope($scope,$files)
    $stored = [IO.File]::ReadAllLines($scope)
    Assert-True ($stored.Length -eq 6 -and ($stored[1..5] -join '|') -ceq ($files -join '|')) 'path-only scope'
    $unsafe = New-Sample 'unsafe.shoal' ($stored[0]+[char]10+'\\host\dir\log.txt')
    $rejected = $false
    try { [void][Shoal.Engine]::ReadScope($unsafe) } catch { $rejected = $true }
    Assert-True $rejected 'reject network paths before access'
    $out = Join-Path $root 'report.txt'
    [Shoal.Engine]::Export($out,$scan,$false)
    $report = [IO.File]::ReadAllText($out)
    Assert-True ($report.Contains($a) -and $report.Contains($b) -and $report.Contains('Line 3') -and $report.Contains('Reconnecting')) 'complete source references in export'
    $blocked = $false
    try { [Shoal.Engine]::Export($a,$scan,$false) } catch { $blocked = $true }
    Assert-True ($blocked -and [IO.File]::ReadAllText($a).StartsWith('06:12')) 'no overwrite of source'
    $bad = New-Sample 'broken.txt' ''
    [IO.File]::WriteAllBytes($bad,($utf.GetBytes('timeout'+[char]10+('a'*50000))+[byte]255))
    $bin = New-Sample 'binary.dat' ('timeout'+[char]0+'data')
    $long = New-Sample 'wide.txt' ('q'*65537)
    $huge = New-Sample 'oversize.log' ''
    $stream = [IO.File]::OpenWrite($huge)
    try { $stream.SetLength(257MB) } finally { $stream.Dispose() }
    $errors = [string[]]@($bad,$bin,$long,$huge)
    $lock = [IO.File]::Open($e,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::None)
    try {
        $locked = [Shoal.Engine]::Search(@($e),'数据',$false,$token,$null)
        Assert-True ($locked.Files[0].Code -eq 'unreadable') 'exclusive lock reported'
    } finally { $lock.Dispose() }
    $failed = [Shoal.Engine]::Search($errors,'timeout',$false,$token,$null)
    Assert-True ($failed.Hits.Count -eq 0 -and ($failed.Files.Code -join ',') -eq 'encoding,binary,wide,large') 'late decode failure discards hits, binary, line and size limits'
    $many = New-Sample 'dense.log' ''
    [IO.File]::WriteAllText($many,(('timeout timeout'+[char]10)*10001),$utf)
    $dense = [Shoal.Engine]::Search(@($many,$a),'timeout',$false,$token,$null)
    Assert-True ($dense.Hits.Count -eq 10000 -and $dense.Files[0].Count -eq 10001 -and $dense.Files[1].Count -eq 2 -and $dense.Limited) 'bounded storage still counts later files and repeated terms once per line'
    $log = New-Sample 'large.log' ''
    $writer = [IO.StreamWriter]::new($log,$false,$utf)
    try {
        $writer.WriteLine('timeout start')
        $block = (('r'*79+[char]10)*10000)
        for ($i=0; $i -lt 42; $i++) { $writer.Write($block) }
        $writer.Write('timeout end')
    } finally { $writer.Dispose() }
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $large = [Shoal.Engine]::Search(@($log),'timeout',$false,$token,$null)
    Write-Output "Large log $($watch.ElapsedMilliseconds) ms"
    Assert-True ($large.Hits.Count -eq 2 -and $large.Hits[1].Line -eq 420002 -and $null -eq $large.Hits[1].After) 'large log including last unterminated line'
    $pref = Join-Path $root 'language'
    [Threading.Thread]::CurrentThread.CurrentUICulture = [Globalization.CultureInfo]::GetCultureInfo('zh-CN')
    $ui = [Shoal.Workspace]::new($pref)
    Save-View en
    Assert-True (!$ui.Chinese -and (Get-Control Go).Content -eq 'Search' -and !(Test-Path $pref)) 'English first on Chinese UI culture'
    Save-View compact 924 520
    $box = Get-Control Empty
    Assert-True ($box.ActualHeight -le $box.Parent.ActualHeight) 'compact first view fits'
    # Raise the WPF event using an in-memory data object. No OS drag session.
    $drop = [Windows.DataObject]::new([Windows.DataFormats]::FileDrop,[string[]]($files + @($a)))
    $factory = [Windows.DragEventArgs].GetConstructors([Reflection.BindingFlags]'NonPublic,Instance') |
        Where-Object { $_.GetParameters().Length -eq 5 } | Select-Object -First 1
    $event = $factory.Invoke([object[]]@($drop,[Windows.DragDropKeyStates]::None,[Windows.DragDropEffects]::Copy,$ui.Root,[Windows.Point]::new(20,110)))
    $event.RoutedEvent = [Windows.DragDrop]::PreviewDropEvent
    $ui.Root.RaiseEvent($event)
    Assert-True ($event.Handled -and (Get-Control Sources).Items.Count -eq 5) 'in-memory WPF file drop'
    (Get-Control Query).Text = 'timeout'
    Invoke-Button Go
    Wait-Scan
    Assert-True ($ui.Result.Hits.Count -eq 4 -and (Get-Control Sources).Items.Count -eq 5) 'real GUI search and deduplication'
    Save-View action
    (Get-Control Sources).SelectedIndex = 0
    (Get-Control Results).SelectedIndex = 1
    Invoke-Button Zh
    Save-View filtered 924 520
    Assert-True ($ui.Chinese -and (Get-Control Go).Content -eq '搜索' -and (Get-Control Query).Text -ceq 'timeout' -and (Get-Control Results).SelectedIndex -eq 1 -and (Get-Control Results).Items.Count -eq 2) 'language preserves filter, selection and text'
    Assert-True ([Shoal.Workspace]::new($pref).Chinese) 'choice survives reopen'
    Invoke-Button Detail
    Assert-True ((Get-Control DialogText).Text.Contains($a) -and (Get-Control DialogText).Text.Contains('8 seconds')) 'full context for selected line'
    Invoke-Button Back
    Invoke-Button FileInfo
    Assert-True ((Get-Control DialogText).Text.Contains($a)) 'inspect selected path by keyboard'
    Invoke-Button Back
    Invoke-Button All
    Assert-True ((Get-Control Results).Items.Count -eq 4) 'reset file filter'
    Invoke-Button En
    Assert-True (!$ui.Chinese -and ![Shoal.Workspace]::new($pref).Chinese) 'return to English'
    [IO.File]::Move($a,$a+'.moved')
    $ui.Review($unsafe)
    Assert-True ($ui.Result.Hits.Count -eq 4 -and (Get-Control Overlay).Visibility -eq 'Collapsed') 'reject invalid scope without losing work'
    $ui.Review($scope)
    Assert-True ((Get-Control Overlay).IsVisible -or (Get-Control Overlay).Visibility -eq 'Visible') 'path confirmation visible'
    Invoke-Button Back
    Assert-True ($ui.Result.Hits.Count -eq 4) 'dismiss preserves previous work'
    $ui.Review($scope)
    Invoke-Button Confirm
    Invoke-Button Go
    Wait-Scan
    Assert-True ($ui.Result.Files[0].Code -eq 'missing' -and $ui.Result.Hits.Count -eq 2) 'moved source marked without guessing replacement'
    Invoke-Button Zh
    [Shoal.Engine]::Export($out,$ui.Result,$true)
    Assert-True ([IO.File]::ReadAllText($out).Contains('缺失')) 'localized missing status in export'
    Save-View zh
    Update-View 960 570
    (Get-Control Query).Text = 'unmatched-marker'
    Assert-True (!(Get-Control Export).IsEnabled) 'editing query invalidates stale export'
    Invoke-Button Go
    Wait-Scan
    Assert-True ($ui.Result.Total -eq 0 -and (Get-Control EmptyTitle).Text -eq '没有命中行') 'empty results in Chinese'
    (Get-Control Query).Text = 'timeout'
    $ui.Add($errors)
    Invoke-Button Go
    Wait-Scan
    Save-View errors 924 520
    Assert-True ($ui.Result.Skipped -eq 5) 'all exclusions surfaced'
    $ui.Add(@($log))
    Invoke-Button Go
    Invoke-Button En
    Invoke-Button Go
    Wait-Scan
    Assert-True (!$ui.Chinese -and $null -eq $ui.Result -and !(Get-Control Export).IsEnabled) 'cancel and switch languages during async search'
    Invoke-Button Clear
    Invoke-Button Back
    Assert-True ((Get-Control Sources).Items.Count -eq 10) 'cancel clear'
    Invoke-Button Clear
    Invoke-Button Confirm
    Assert-True ((Get-Control Sources).Items.Count -eq 0 -and [IO.File]::Exists($b)) 'clear keeps originals'
    $ui.Add(@($b,$c))
    (Get-Control Sources).SelectedIndex = 1
    Invoke-Button Remove
    Assert-True ((Get-Control Sources).Items.Count -eq 1 -and [IO.File]::Exists($c)) 'remove only the selected entry'
    (Get-Control Query).Text = 'timeout'
    Invoke-Button Go
    Wait-Scan
    [IO.File]::AppendAllText($b,([char]10+'timeout'),$utf)
    Invoke-Button Go
    Wait-Scan
    Assert-True ($ui.Result.Total -eq 2) 'rescan reads changed contents'
    [IO.File]::WriteAllText($pref,'invalid')
    Assert-True (![Shoal.Workspace]::new($pref).Chinese) 'invalid preference fallback'
    $ui = [Shoal.Workspace]::new((Join-Path $pref 'blocked'))
    Invoke-Button Zh
    Assert-True ($ui.Chinese) 'read-only preference fallback'
    'PASS LXLineShoal'
} finally {
    if ([IO.Path]::GetDirectoryName($root) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($root) -match '^shoal-[a-f0-9]{32}$') {
        [IO.Directory]::Delete($root,$true)
    }
}
