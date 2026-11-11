param([Parameter(Mandatory=$true)][string]$LogPath)
$ErrorActionPreference = 'Stop'
$lines = Get-Content -LiteralPath $LogPath
$before = [regex]::Match(($lines -join "`n"), 'TEST before logical=(\d+)')
if (-not $before.Success) { throw 'Missing initial logical state' }
$logical = [int]$before.Groups[1].Value
$reports = @($lines | Select-String 'SET accepted ([0-9A-F-]+);.*logical=(\d+)')
if ($reports.Count -ne 3) { throw "Expected ON, OFF, restore; got $($reports.Count) reports" }
for ($index = 0; $index -lt $reports.Count; $index++) {
    $match = $reports[$index].Matches[0]
    $bytes = @($match.Groups[1].Value.Split('-') | ForEach-Object { [Convert]::ToInt32($_,16) })
    $flags = $bytes[2] -bor ($bytes[3] -shl 8)
    if (($flags -band 6) -ne ($logical -band 6)) { throw "Report $index changed Num/Caps LED bits: flags=$flags logical=$logical" }
    if ([int]$match.Groups[2].Value -ne $logical) { throw "Report $index changed logical toggle snapshot" }
    $expectedScroll = @(1,0,($logical -band 1))[$index]
    if (($flags -band 1) -ne $expectedScroll) { throw "Report $index has wrong Scroll LED bit" }
}
Write-Output 'PASS: ON/OFF/restore retained Num/Caps bits and logical snapshots. Physical observation is still required.'
