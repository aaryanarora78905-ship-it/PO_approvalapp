# Aditya, 16 Dec 2026. Builds a real KP_Rolls.xlsx and hands it to Database Mail.
param(
    [switch]$Prepared,
    [string]$OnlyTo
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$dir = 'C:\ProgramData\KP'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$xlsx = Join-Path $dir 'KP_Rolls.xlsx'

$cn = New-Object System.Data.SqlClient.SqlConnection 'Server=localhost\MSSQL2022;Database=MaterialProcessing;Integrated Security=SSPI'
$cn.Open()

if (-not $Prepared) {
    $prep = $cn.CreateCommand()
    $prep.CommandTimeout = 0
    $who = ''
    if ($OnlyTo) { $who = ", @OnlyTo=N'" + $OnlyTo.Replace("'", "") + "'" }
    $prep.CommandText = "EXEC dbo.SP_KP_ROLL_MAIL @Send=0$who"
    $daPrep = New-Object System.Data.SqlClient.SqlDataAdapter $prep
    $dsPrep = New-Object System.Data.DataSet
    [void]$daPrep.Fill($dsPrep)
}

$cmd = $cn.CreateCommand()
$cmd.CommandTimeout = 0
$cmd.CommandText = @"
SELECT Sort, Kind, CONVERT(varchar(10), OnDate, 105) AS OnDate, CompanyName, LoomType, ItemCode, RollNo, Quality,
       FromGodown, ToGodown, Kg, Metre, Note
FROM dbo.KP_RollMailLine
ORDER BY Sort, CompanyName, RollNo
"@
$da = New-Object System.Data.SqlClient.SqlDataAdapter $cmd
$dt = New-Object System.Data.DataTable
[void]$da.Fill($dt)

function XmlText($v) {
    if ($null -eq $v -or $v -is [DBNull]) { return '' }
    $s = [regex]::Replace([string]$v, '[\x00-\x08\x0B\x0C\x0E-\x1F]', '')
    return $s.Replace('&','&amp;').Replace('<','&lt;').Replace('>','&gt;')
}
function NumText($v, $fmt) {
    if ($null -eq $v -or $v -is [DBNull]) { return '' }
    return ([decimal]$v).ToString($fmt, [Globalization.CultureInfo]::InvariantCulture)
}

$kindIndex = @{
    'Stock' = 0; 'Inward' = 2; 'Outward' = 3; 'Production' = 4
    'Consumption' = 5; 'Purchase' = 6; 'Sales' = 7
}
function StyleId($kind, $col, $excelRow) {
    $idx = 0
    if ($kindIndex.ContainsKey($kind)) { $idx = $kindIndex[$kind] }
    if ($kind -eq 'Stock' -and ($excelRow % 2 -eq 0)) { $idx = 1 }
    if ($col -eq 10) { return (10 + $idx) }
    if ($col -eq 11) { return (18 + $idx) }
    return (2 + $idx)
}

$last = $dt.Rows.Count + 1
$sb = New-Object System.Text.StringBuilder
[void]$sb.Append('<?xml version="1.0" encoding="UTF-8" standalone="yes"?>')
[void]$sb.Append('<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">')
[void]$sb.Append('<sheetPr><tabColor rgb="FF0F2744"/></sheetPr>')
[void]$sb.Append("<dimension ref=`"A1:L$last`"/>")
[void]$sb.Append('<sheetViews><sheetView workbookViewId="0" tabSelected="1">')
[void]$sb.Append('<pane ySplit="1" topLeftCell="A2" activePane="bottomLeft" state="frozen"/>')
[void]$sb.Append('<selection pane="bottomLeft" activeCell="A2" sqref="A2"/>')
[void]$sb.Append('</sheetView></sheetViews>')
[void]$sb.Append('<sheetFormatPr defaultRowHeight="18"/>')
[void]$sb.Append('<cols>')
[void]$sb.Append('<col min="1" max="1" width="16" customWidth="1"/>')
[void]$sb.Append('<col min="2" max="2" width="14" customWidth="1"/>')
[void]$sb.Append('<col min="3" max="3" width="46" customWidth="1"/>')
[void]$sb.Append('<col min="4" max="4" width="16" customWidth="1"/>')
[void]$sb.Append('<col min="5" max="5" width="14" customWidth="1"/>')
[void]$sb.Append('<col min="6" max="6" width="26" customWidth="1"/>')
[void]$sb.Append('<col min="7" max="7" width="42" customWidth="1"/>')
[void]$sb.Append('<col min="8" max="8" width="26" customWidth="1"/>')
[void]$sb.Append('<col min="9" max="9" width="26" customWidth="1"/>')
[void]$sb.Append('<col min="10" max="10" width="14" customWidth="1"/>')
[void]$sb.Append('<col min="11" max="11" width="12" customWidth="1"/>')
[void]$sb.Append('<col min="12" max="12" width="55" customWidth="1"/>')
[void]$sb.Append('</cols><sheetData>')

$headers = @('Kind','Date','Company','Type','Item Code','Roll No','Quality','From','To','Kg','Metre','Note')
$cols = @('A','B','C','D','E','F','G','H','I','J','K','L')
[void]$sb.Append('<row r="1" ht="22" customHeight="1">')
for ($c = 0; $c -lt 12; $c++) {
    [void]$sb.Append("<c r=`"$($cols[$c])1`" t=`"inlineStr`" s=`"1`"><is><t>$($headers[$c])</t></is></c>")
}
[void]$sb.Append('</row>')

$excelRow = 2
foreach ($row in $dt.Rows) {
    $kind = [string]$row['Kind']
    $vals = @(
        (XmlText $row['Kind']),
        (XmlText $row['OnDate']),
        (XmlText $row['CompanyName']),
        (XmlText $row['LoomType']),
        (XmlText $row['ItemCode']),
        (XmlText $row['RollNo']),
        (XmlText $row['Quality']),
        (XmlText $row['FromGodown']),
        (XmlText $row['ToGodown']),
        (NumText $row['Kg'] '0.000'),
        (NumText $row['Metre'] '0.0'),
        (XmlText $row['Note'])
    )
    [void]$sb.Append("<row r=`"$excelRow`">")
    for ($c = 0; $c -lt 12; $c++) {
        $s = StyleId $kind ($c + 1) $excelRow
        $ref = "$($cols[$c])$excelRow"
        if ($c -eq 9 -or $c -eq 10) {
            if ($vals[$c] -eq '') { [void]$sb.Append("<c r=`"$ref`" s=`"$s`"/>") }
            else { [void]$sb.Append("<c r=`"$ref`" s=`"$s`"><v>$($vals[$c])</v></c>") }
        } else {
            [void]$sb.Append("<c r=`"$ref`" t=`"inlineStr`" s=`"$s`"><is><t xml:space=`"preserve`">$($vals[$c])</t></is></c>")
        }
    }
    [void]$sb.Append('</row>')
    $excelRow++
}
[void]$sb.Append("</sheetData><autoFilter ref=`"A1:L$last`"/></worksheet>")

$fills = @(
    'FFFFFFFF','FFF4F7FA','FFE5F6EC','FFFFF3E0','FFE7F1FB','FFFDECEA','FFF3EEFB','FFE6F7F6'
)
$xf = New-Object System.Text.StringBuilder
[void]$xf.Append('<cellXfs count="26">')
[void]$xf.Append('<xf numFmtId="0" fontId="0" fillId="0" borderId="0"/>')
[void]$xf.Append('<xf numFmtId="0" fontId="1" fillId="2" borderId="1" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left" vertical="center"/></xf>')
foreach ($block in 0,1,2) {
    $fmt = '0'
    if ($block -eq 1) { $fmt = '164' }
    if ($block -eq 2) { $fmt = '165' }
    $font = '2'
    if ($block -ne 0) { $font = '0' }
    $align = 'left'
    if ($block -ne 0) { $align = 'right' }
    for ($i = 0; $i -lt 8; $i++) {
        $fill = 3 + $i
        [void]$xf.Append("<xf numFmtId=`"$fmt`" fontId=`"$font`" fillId=`"$fill`" borderId=`"1`" applyNumberFormat=`"1`" applyFont=`"1`" applyFill=`"1`" applyBorder=`"1`" applyAlignment=`"1`"><alignment horizontal=`"$align`" vertical=`"center`"/></xf>")
    }
}
[void]$xf.Append('</cellXfs>')

$fillXml = New-Object System.Text.StringBuilder
[void]$fillXml.Append('<fills count="11"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>')
[void]$fillXml.Append('<fill><patternFill patternType="solid"><fgColor rgb="FF0F2744"/></patternFill></fill>')
foreach ($rgb in $fills) {
    [void]$fillXml.Append("<fill><patternFill patternType=`"solid`"><fgColor rgb=`"$rgb`"/></patternFill></fill>")
}
[void]$fillXml.Append('</fills>')

$styles = @"
<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
<numFmts count="2"><numFmt numFmtId="164" formatCode="0.000"/><numFmt numFmtId="165" formatCode="0.0"/></numFmts>
<fonts count="3">
<font><sz val="11"/><name val="Calibri"/></font>
<font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font>
<font><b/><sz val="11"/><name val="Calibri"/></font>
</fonts>
$fillXml
<borders count="2">
<border><left/><right/><top/><bottom/><diagonal/></border>
<border>
<left style="thin"><color rgb="FFD5DEE8"/></left>
<right style="thin"><color rgb="FFD5DEE8"/></right>
<top style="thin"><color rgb="FFD5DEE8"/></top>
<bottom style="thin"><color rgb="FFD5DEE8"/></bottom>
<diagonal/>
</border>
</borders>
$xf
</styleSheet>
"@

$contentTypes = @'
<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
<Default Extension="xml" ContentType="application/xml"/>
<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
<Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
</Types>
'@
$rootRels = @'
<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
</Relationships>
'@
$wbRels = @'
<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
<Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
</Relationships>
'@
$workbook = @'
<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
<sheets><sheet name="KP Rolls" sheetId="1" r:id="rId1"/></sheets>
</workbook>
'@

if (Test-Path $xlsx) { Remove-Item $xlsx -Force }
$zip = [System.IO.Compression.ZipFile]::Open($xlsx, [System.IO.Compression.ZipArchiveMode]::Create)
function Add-Part($name, $text) {
    $entry = $zip.CreateEntry($name, [System.IO.Compression.CompressionLevel]::Optimal)
    $utf8 = New-Object System.Text.UTF8Encoding $false
    $writer = New-Object System.IO.StreamWriter($entry.Open(), $utf8)
    $writer.Write($text)
    $writer.Dispose()
}
Add-Part '[Content_Types].xml' $contentTypes
Add-Part '_rels/.rels' $rootRels
Add-Part 'xl/workbook.xml' $workbook
Add-Part 'xl/_rels/workbook.xml.rels' $wbRels
Add-Part 'xl/styles.xml' $styles
Add-Part 'xl/worksheets/sheet1.xml' $sb.ToString()
$zip.Dispose()
icacls $dir /grant '*S-1-1-0:(OI)(CI)R' | Out-Null
icacls $xlsx /grant '*S-1-1-0:R' | Out-Null

$meta = $cn.CreateCommand()
$meta.CommandText = 'SELECT Subject, Recipients, CopyRecipients, Body FROM dbo.KP_RollMailOut'
$r = $meta.ExecuteReader()
if (-not $r.Read()) { throw 'The mail text was not prepared.' }
$subject = [string]$r['Subject']
$to = [string]$r['Recipients']
$cc = [string]$r['CopyRecipients']
$body = [string]$r['Body']
$r.Close()

$send = $cn.CreateCommand()
$send.CommandTimeout = 120
if ([string]::IsNullOrWhiteSpace($cc)) {
    $send.CommandText = @"
DECLARE @rc int;
EXEC @rc = msdb.dbo.sp_send_dbmail
    @profile_name = N'ERP',
    @recipients = @to,
    @subject = @subject,
    @body = @body,
    @body_format = N'HTML',
    @file_attachments = @file;
SELECT @rc;
"@
} else {
    $send.CommandText = @"
DECLARE @rc int;
EXEC @rc = msdb.dbo.sp_send_dbmail
    @profile_name = N'ERP',
    @recipients = @to,
    @copy_recipients = @cc,
    @subject = @subject,
    @body = @body,
    @body_format = N'HTML',
    @file_attachments = @file;
SELECT @rc;
"@
    $pCc = $send.Parameters.Add('@cc', [System.Data.SqlDbType]::NVarChar, 300)
    $pCc.Value = $cc
}
$pTo = $send.Parameters.Add('@to', [System.Data.SqlDbType]::NVarChar, 300)
$pTo.Value = $to
$pSub = $send.Parameters.Add('@subject', [System.Data.SqlDbType]::NVarChar, 200)
$pSub.Value = $subject
$pBody = $send.Parameters.Add('@body', [System.Data.SqlDbType]::NVarChar, -1)
$pBody.Value = $body
$pFile = $send.Parameters.Add('@file', [System.Data.SqlDbType]::NVarChar, 400)
$pFile.Value = $xlsx
$rc = $send.ExecuteScalar()
$cn.Close()
if ([int]$rc -ne 0) { throw "Database Mail returned $rc" }
Write-Output 'MAIL_OK'
