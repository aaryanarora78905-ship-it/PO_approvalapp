$ErrorActionPreference = 'Stop'
$cs = 'Server=.\SQLTEST;Database=MaterialProcessing;Integrated Security=true;TrustServerCertificate=true;'
$co = 'ZZ TEST WOVEN PVT LTD'
$items = @(
    @{ Code = 'RAW06298'; Name = 'PP' },
    @{ Code = 'RAW05270'; Name = 'LDPE' },
    @{ Code = 'RAW06013'; Name = 'Filler' },
    @{ Code = 'RAW06198'; Name = 'UV' },
    @{ Code = 'RAW06393'; Name = 'LLDPE' },
    @{ Code = 'RAW05951'; Name = 'Tapes' },
    @{ Code = 'FIG00003'; Name = 'LoomWIP' },
    @{ Code = 'WIP00023'; Name = 'Fabric' },
    @{ Code = 'WIP00025'; Name = 'Laminated' },
    @{ Code = 'WIP00032'; Name = 'Webbing' },
    @{ Code = 'FIG00001'; Name = 'FIBCWIP' },
    @{ Code = 'WIP00003'; Name = 'Bags' },
    @{ Code = 'WIP00031'; Name = 'Wastage' }
)
$dates = 15..22 | ForEach-Object { Get-Date "2026-12-$_" }

function Open-Conn {
    $c = New-Object System.Data.SqlClient.SqlConnection $cs
    $c.Open()
    return $c
}

function Invoke-Detail($conn, $item, $asOf) {
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = 'dbo.SP_STOCKANALYSIS_BOOK_DTL'
    $cmd.CommandType = [System.Data.CommandType]::StoredProcedure
    $cmd.CommandTimeout = 120
    $null =$cmd.Parameters.Add('@CompanyName', [System.Data.SqlDbType]::VarChar, 150).Value = $co
    $null =$cmd.Parameters.Add('@ItemCode', [System.Data.SqlDbType]::VarChar, 50).Value = $item
    $null =$cmd.Parameters.Add('@AsOf', [System.Data.SqlDbType]::Date).Value = $asOf
    $r = $cmd.ExecuteReader()
    $lines = @()
    $total = [decimal]0
    while ($r.Read()) {
        $place = [string]$r.GetValue(0)
        $kg = [decimal]$r.GetValue(1)
        if ($place -eq 'Total') { $total = $kg } else { $lines += [pscustomobject]@{ Place = $place; Kg = $kg } }
    }
    $rolls = @()
    if ($r.NextResult()) {
        while ($r.Read()) {
            $rolls += [pscustomobject]@{ Place = [string]$r.GetValue(0); Roll = [string]$r.GetValue(1); Kg = [decimal]$r.GetValue(2) }
        }
    }
    $r.Close()
    return [pscustomobject]@{ Total = $total; Lines = $lines; Rolls = $rolls }
}

function Invoke-Grid($conn, $from, $to) {
    $cmd = $conn.CreateCommand()
    $cmd.CommandText = 'dbo.SP_STOCKANALYSIS_RPT_ALL_BOOK'
    $cmd.CommandType = [System.Data.CommandType]::StoredProcedure
    $cmd.CommandTimeout = 180
    $tvp = New-Object System.Data.DataTable
    $null =$tvp.Columns.Add('StringValue', [string])
    $null =$tvp.Rows.Add($co)
    $p = $cmd.Parameters.Add('@companyname', [System.Data.SqlDbType]::Structured)
    $p.TypeName = 'dbo.StringArray'
    $p.Value = $tvp
    $null =$cmd.Parameters.Add('@DATEFROM', [System.Data.SqlDbType]::Date).Value = $from
    $null =$cmd.Parameters.Add('@DATEto', [System.Data.SqlDbType]::Date).Value = $to
    $null =$cmd.Parameters.Add('@RptType', [System.Data.SqlDbType]::Int).Value = 0
    $null =$cmd.Parameters.Add('@intOp', [System.Data.SqlDbType]::Int).Value = 0
    $null =$cmd.Parameters.Add('@SkipReady', [System.Data.SqlDbType]::Bit).Value = $true
    $r = $cmd.ExecuteReader()
    $rows = @()
    while ($r.Read()) {
        $code = [string]$r['ItemCode']
        if ([string]::IsNullOrWhiteSpace($code)) { continue }
        $rows += [pscustomobject]@{
            Item = $code.Trim()
            Owned = [decimal]$r['Cl.Factory Owned']
            Jw = [decimal]$r['Cl.Factory JW (Others)']
            Close = [decimal]$r['Cl.Factory Owned'] + [decimal]$r['Cl.Factory JW (Others)']
            OpenJw = [decimal]$r['Op.Factory JW (Others)']
        }
    }
    $r.Close()
    return $rows
}

$conn = Open-Conn
$fail = New-Object System.Collections.Generic.List[string]
$log = New-Object System.Collections.Generic.List[string]

# Discover closing column name once.
$probe = $conn.CreateCommand()
$probe.CommandText = 'dbo.SP_STOCKANALYSIS_RPT_ALL_BOOK'
$probe.CommandType = [System.Data.CommandType]::StoredProcedure
$tvp = New-Object System.Data.DataTable
$null =$tvp.Columns.Add('StringValue', [string])
$null =$tvp.Rows.Add($co)
$p = $probe.Parameters.Add('@companyname', [System.Data.SqlDbType]::Structured)
$p.TypeName = 'dbo.StringArray'
$p.Value = $tvp
$null =$probe.Parameters.Add('@DATEFROM', [System.Data.SqlDbType]::Date).Value = [datetime]'2026-12-22'
$null =$probe.Parameters.Add('@DATEto', [System.Data.SqlDbType]::Date).Value = [datetime]'2026-12-22'
$null =$probe.Parameters.Add('@RptType', [System.Data.SqlDbType]::Int).Value = 0
$null =$probe.Parameters.Add('@SkipReady', [System.Data.SqlDbType]::Bit).Value = $true
$pr = $probe.ExecuteReader()
$cols = @()
for ($i = 0; $i -lt $pr.FieldCount; $i++) { $cols += $pr.GetName($i) }
$pr.Close()
$log.Add('GRID COLS: ' + ($cols -join ' | '))

foreach ($d in $dates) {
    $day = $d.ToString('dd-MMM')
    foreach ($it in $items) {
        $det = Invoke-Detail $conn $it.Code $d
        $neg = @($det.Lines | Where-Object { $_.Kg -lt -0.001 })
        $lineSum = [decimal]0
        foreach ($ln in $det.Lines) { $lineSum += $ln.Kg }
        $rollKg = [decimal]0
        foreach ($rl in $det.Rolls) { $rollKg += $rl.Kg }
        $places = ($det.Lines | ForEach-Object { '{0}={1}' -f $_.Place, $_.Kg }) -join '; '
        $rollList = ($det.Rolls | ForEach-Object { $_.Roll }) -join ','
        $log.Add(("DTL {0} {1} total={2} lines={3} rolls={4} rollKg={5} [{6}] {7}" -f $day, $it.Name, $det.Total, $lineSum, $det.Rolls.Count, $rollKg, $places, $rollList))
        if ($neg.Count -gt 0) { $fail.Add("$day $($it.Name) negative godown") }
        if ([math]::Abs($lineSum - $det.Total) -gt 0.05) { $fail.Add("$day $($it.Name) godown sum $lineSum != total $($det.Total)") }
    }
}

$expect = @{
    '15' = @{ PP = 0; LDPE = 0; Filler = 0; UV = 0; LLDPE = 0; Fabric = 0; LoomWIP = 0; Laminated = 0; Webbing = 0; Tapes = 0 }
    '16' = @{ PP = 10000; LDPE = 10000; Filler = 5000; UV = 10000; LLDPE = 10000; Fabric = 1000 }
    '17' = @{ PP = 12000; LDPE = 10200; Fabric = 1000 }
    '18' = @{ PP = 11000; UV = 9800; Fabric = 1000; Tapes = 0 }
    '19' = @{ PP = 4200; LoomWIP = 7000; Fabric = 1000; Wastage = 50; Tapes = 0 }
    '20' = @{ LoomWIP = 1900; Fabric = 6000; Wastage = 150 }
    '21' = @{ Fabric = 5500; Laminated = 625; Webbing = 500; LoomWIP = 1380; PP = 4100; LDPE = 10150; Wastage = 195 }
    '22' = @{ Fabric = 4500; Laminated = 312; Webbing = 300; FIBCWIP = 413; Bags = 500; Wastage = 295; PP = 3200; LDPE = 10050 }
}

foreach ($d in $dates) {
    $key = $d.Day.ToString()
    foreach ($it in $items) {
        if (-not $expect[$key].ContainsKey($it.Name)) { continue }
        $det = Invoke-Detail $conn $it.Code $d
        $want = [decimal]$expect[$key][$it.Name]
        if ([math]::Abs($det.Total - $want) -gt 0.05) {
            $fail.Add(("{0} {1} detail total {2} expected {3}" -f $d.ToString('dd-MMM'), $it.Name, $det.Total, $want))
        }
    }
}

# Grid close must equal detail total for every item and every single day, and every from-to pair.
$pairs = @()
foreach ($a in 15..22) {
    foreach ($b in $a..22) { $pairs += ,@($a, $b) }
}
foreach ($pair in $pairs) {
    $from = Get-Date ("2026-12-{0}" -f $pair[0])
    $to = Get-Date ("2026-12-{0}" -f $pair[1])
    $grid = Invoke-Grid $conn $from $to
    foreach ($it in $items) {
        $det = Invoke-Detail $conn $it.Code $to
        $g = $grid | Where-Object { $_.Item -eq $it.Code } | Select-Object -First 1
        $close = if ($g) { $g.Close } else { [decimal]0 }
        $owned = if ($g) { $g.Owned } else { [decimal]0 }
        $jw = if ($g) { $g.Jw } else { [decimal]0 }
        $log.Add(("GRID {0:dd}-{1:dd} {2} close={3} owned={4} jw={5} detail={6}" -f $from, $to, $it.Name, $close, $owned, $jw, $det.Total))
        if ([math]::Abs($close - $det.Total) -gt 0.05) {
            $fail.Add(("{0:dd}-{1:dd} {2} grid close {3} != detail {4}" -f $from, $to, $it.Name, $close, $det.Total))
        }
        if ($g -and [math]::Abs(($owned + $jw) - $close) -gt 0.05 -and [math]::Abs($close) -gt 0.05) {
            $fail.Add(("{0:dd}-{1:dd} {2} owned {3} + jw {4} != close {5}" -f $from, $to, $it.Name, $owned, $jw, $close))
        }
        if ($close -lt -0.05 -or $owned -lt -0.05 -or $jw -lt -0.05) {
            $fail.Add(("{0:dd}-{1:dd} {2} negative close/owned/jw {3}/{4}/{5}" -f $from, $to, $it.Name, $close, $owned, $jw))
        }
    }
}

# Fabric card checks
$cardExpect = @{
    16 = @{ Count = 4; Kg = 1000; Place = 'Roll Material Godown' }
    20 = @{ Count = 24; Kg = 6000; Place = 'Roll Material Godown' }
    21 = @{ Count = 22; Kg = 5500; Place = 'Roll Material Godown' }
    22 = @{ Count = 14; Kg = 3500; Place = 'Roll Material Godown' }
}
foreach ($day in $cardExpect.Keys) {
    $det = Invoke-Detail $conn 'WIP00023' (Get-Date "2026-12-$day")
    $want = $cardExpect[$day]
    $kg = [decimal]0
    foreach ($rl in $det.Rolls) { $kg += $rl.Kg }
    $badPlace = @($det.Rolls | Where-Object { $_.Place -ne $want.Place })
    if ($det.Rolls.Count -ne $want.Count -or [math]::Abs($kg - $want.Kg) -gt 0.05 -or $badPlace.Count -gt 0) {
        $fail.Add(("Fabric {0} cards {1}/{2} kg expected {3}/{4} on {5}" -f $day, $det.Rolls.Count, $kg, $want.Count, $want.Kg, $want.Place))
    }
    $rm = ($det.Lines | Where-Object { $_.Place -eq 'Roll Material Godown' } | Select-Object -First 1)
    $rmKg = if ($rm) { $rm.Kg } else { [decimal]0 }
    if ($day -eq 22) {
        if ([math]::Abs($rmKg - 4500) -gt 0.05) { $fail.Add("Fabric 22 Roll Material $rmKg expected 4500") }
    } elseif ([math]::Abs($rmKg - $want.Kg) -gt 0.05) {
        $fail.Add(("Fabric {0} Roll Material {1} expected {2}" -f $day, $rmKg, $want.Kg))
    }
}

$lam21 = Invoke-Detail $conn 'WIP00025' (Get-Date '2026-12-21')
$lam22 = Invoke-Detail $conn 'WIP00025' (Get-Date '2026-12-22')
$web21 = Invoke-Detail $conn 'WIP00032' (Get-Date '2026-12-21')
$web22 = Invoke-Detail $conn 'WIP00032' (Get-Date '2026-12-22')
$fab15 = Invoke-Detail $conn 'WIP00023' (Get-Date '2026-12-15')
if ($lam21.Rolls.Count -ne 2) { $fail.Add("Laminated 21 rolls $($lam21.Rolls.Count) expected 2") }
if ($lam22.Rolls.Count -ne 1) { $fail.Add("Laminated 22 rolls $($lam22.Rolls.Count) expected 1") }
if ($web21.Rolls.Count -ne 2) { $fail.Add("Webbing 21 rolls $($web21.Rolls.Count) expected 2") }
if ($web22.Rolls.Count -ne 1) { $fail.Add("Webbing 22 rolls $($web22.Rolls.Count) expected 1") }
if (@($fab15.Lines | Where-Object { $_.Kg -lt -0.001 }).Count -gt 0) { $fail.Add('Fabric 15 has a negative godown') }

# JW fabric must stay 0 until 22 Dec, then 1000. PP/LDPE 22 Dec JW 1100 and 100.
foreach ($day in 16..21) {
    $g = Invoke-Grid $conn (Get-Date "2026-12-$day") (Get-Date "2026-12-$day")
    $fab = $g | Where-Object { $_.Item -eq 'WIP00023' } | Select-Object -First 1
    if ($fab -and [math]::Abs($fab.Jw) -gt 0.05) { $fail.Add("Fabric $day JW $($fab.Jw) expected 0") }
}
$g22 = Invoke-Grid $conn (Get-Date '2026-12-22') (Get-Date '2026-12-22')
$fab22 = $g22 | Where-Object { $_.Item -eq 'WIP00023' } | Select-Object -First 1
$pp22 = $g22 | Where-Object { $_.Item -eq 'RAW06298' } | Select-Object -First 1
$ld22 = $g22 | Where-Object { $_.Item -eq 'RAW05270' } | Select-Object -First 1
if (-not $fab22 -or [math]::Abs($fab22.Jw - 1000) -gt 0.05 -or [math]::Abs($fab22.Owned - 3500) -gt 0.05) {
    $fail.Add(("Fabric 22 owned/jw {0}/{1} expected 3500/1000" -f $(if ($fab22) { $fab22.Owned } else { 'missing' }), $(if ($fab22) { $fab22.Jw } else { 'missing' })))
}
if (-not $pp22 -or [math]::Abs($pp22.Jw - 1100) -gt 0.05) { $fail.Add(("PP 22 JW {0} expected 1100" -f $(if ($pp22) { $pp22.Jw } else { 'missing' }))) }
if (-not $ld22 -or [math]::Abs($ld22.Jw - 100) -gt 0.05) { $fail.Add(("LDPE 22 JW {0} expected 100" -f $(if ($ld22) { $ld22.Jw } else { 'missing' }))) }

$conn.Close()
$out = 'c:\Users\Admin\Desktop\approval\PO_approvalapp\MRNGodown_Fixes\dated-walk-date-check.txt'
$log | Set-Content -Path $out -Encoding UTF8
Write-Output ("CHECKS {0}  FAILURES {1}" -f $log.Count, $fail.Count)
$fail | ForEach-Object { Write-Output $_ }

