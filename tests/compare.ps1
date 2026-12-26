param([Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference = 'Stop'
[void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Exe).Path))
$root = Join-Path ([IO.Path]::GetTempPath()) ('compare-' + [guid]::NewGuid().ToString('N'))
$utf = [Text.UTF8Encoding]::new($false)
[void][IO.Directory]::CreateDirectory($root)
try {
    $paths = [string[]]@(foreach ($i in 1..8) {
        $folder = [IO.Directory]::CreateDirectory((Join-Path $root "group$i"))
        $file = Join-Path $folder.FullName 'events.log'
        $body = (('s'*79+[char]10)*2500)+'timeout'+[char]10+'next'
        [IO.File]::WriteAllText($file,$body,$utf)
        $file
    })
    $set = Join-Path $root 'files.shoal'
    $list = Join-Path $root 'files.txt'
    [Shoal.Engine]::SaveScope($set,$paths)
    [IO.File]::WriteAllLines($list,$paths,$utf)
    $runs = @{app=@();shell=@()}
    $token = [Threading.CancellationToken]::None
    foreach ($i in 0..10) {
        $order = if ($i % 2) { 'app','shell' } else { 'shell','app' }
        foreach ($method in $order) {
            $watch = [Diagnostics.Stopwatch]::StartNew()
            if ($method -eq 'app') {
                $files = [Shoal.Engine]::ReadScope($set)
                foreach ($file in $files) { [void][Shoal.Engine]::Inspect($file) }
                $n = [Shoal.Engine]::Search($files,'timeout',$false,$token,$null).Total
            } else {
                $files = [IO.File]::ReadAllLines($list,$utf)
                $n = @(Select-String -LiteralPath $files -Encoding UTF8 -Pattern 'timeout' -SimpleMatch -Context 1,1).Count
            }
            $watch.Stop()
            if ($n -ne 8) { throw 'Wrong match count' }
            if ($i) { $runs[$method] += $watch.Elapsed.TotalMilliseconds }
        }
    }
    foreach ($method in 'app','shell') {
        $times = $runs[$method] | Sort-Object
        '{0}  median {1:N2} ms  range {2:N2} - {3:N2}' -f $method,(($times[4]+$times[5])/2),$times[0],$times[9]
    }
} finally {
    if ([IO.Path]::GetDirectoryName($root) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and [IO.Path]::GetFileName($root) -match '^compare-[a-f0-9]{32}$') {
        [IO.Directory]::Delete($root,$true)
    }
}
