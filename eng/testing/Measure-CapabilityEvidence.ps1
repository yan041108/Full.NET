# 只汇总受控执行器保存的原始 TRX。发布方独立提供候选摘要，不接受报告自行指定的范围。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{64}$')][string]$CandidateSha256,
    [Parameter(Mandatory)][string]$Receipt,
    [switch]$RequireAll
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$matrix = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'security-controls.json') -Raw | ConvertFrom-Json
$inputFile = Get-Item -LiteralPath $Receipt
$run = Get-Content -LiteralPath $inputFile.FullName -Raw | ConvertFrom-Json
if ($run.schemaVersion -ne 1 -or $run.candidateSha256 -cne $CandidateSha256 -or
    $run.runtime -cne 'Jit' -or $run.client -cne 'DotNetTests' -or $run.reports -isnot [array]) {
    throw '验收输入与候选或测试范围不一致。'
}
$runFailed = $false
$results = [Collections.Hashtable]::new([StringComparer]::Ordinal)
$hashes = [Collections.Generic.HashSet[string]]::new()
foreach ($report in $run.reports) {
    if ($report.file -cnotmatch '^[a-zA-Z0-9_-]+\.trx$' -or
        $report.sha256 -cnotmatch '^[a-f0-9]{64}$' -or !$hashes.Add($report.sha256)) {
        throw '报告名称无效、摘要无效或重复。'
    }
    $file = Get-Item -LiteralPath (Join-Path $inputFile.DirectoryName $report.file)
    if ($file.LinkType -or $file.Length -gt 64MB) { throw '仅接收本次选择范围内的普通 TRX 文件。' }
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant() -cne $report.sha256) {
        throw '原始 TRX 与执行回执不一致。'
    }
    $stream = [IO.MemoryStream]::new($bytes, $false)
    $reader = [Xml.XmlReader]::Create($stream, [Xml.XmlReaderSettings]@{ DtdProcessing = 'Prohibit'; XmlResolver = $null })
    try { $doc = [Xml.Linq.XDocument]::Load($reader) }
    finally { $reader.Dispose(); $stream.Dispose() }
    $ns = $doc.Root.Name.Namespace
    if ($doc.Root.Name.LocalName -cne 'TestRun' -or $ns.NamespaceName -cne 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010') { throw '无效 TRX。' }
    $definitions = [Collections.Hashtable]::new([StringComparer]::Ordinal)
    foreach ($item in $doc.Root.Element($ns + 'TestDefinitions').Elements($ns + 'UnitTest')) {
        $method = $item.Element($ns + 'TestMethod')
        $definitions.Add($item.Attribute('id').Value, $method.Attribute('className').Value + '.' + $method.Attribute('name').Value)
    }
    $count = 0
    foreach ($item in $doc.Root.Element($ns + 'Results').Elements($ns + 'UnitTestResult')) {
        $key = $definitions[$item.Attribute('testId').Value]
        if (!$key) { throw '结果未绑定测试定义。' }
        $name = $item.Attribute('testName').Value
        $outcome = $item.Attribute('outcome').Value
        if ($outcome -cne 'Passed') { $runFailed = $true }
        $results[$key] += @([pscustomobject]@{ name = $name; outcome = $outcome; report = $report.file })
        $count++
    }
    $summary = $doc.Root.Element($ns + 'ResultSummary')
    if (!$count -or $count -ne [int]$summary.Element($ns + 'Counters').Attribute('total').Value) {
        throw 'TRX 结果不完整。'
    }
    if ($summary.Attribute('outcome').Value -cnotin @('Passed','Completed','Failed','Inconclusive','NotExecuted')) {
        throw '执行未正常完成。'
    }
    if ($summary.Attribute('outcome').Value -cnotin @('Passed','Completed')) { $runFailed = $true }
}
$rows = foreach ($control in $matrix.controls) {
    $type = $control.testFile.Substring(6).Replace('/', '.') -creplace '\.cs$', ''
    $key = $type + '.' + $control.method
    foreach ($provider in $control.providers) {
        $matchesForTest = @($results[$key] | Where-Object {
            $_ -and ($provider -ceq 'None' -or $_.name -cmatch ('\(\s*' + [regex]::Escape($provider) + '\s*\)$'))
        })
        # 同一参数的重试或不同显示名称不能覆盖另一个数据行。
        $missingCases = @()
        if ($control.PSObject.Properties['arguments']) {
            $missingCases = @($control.arguments | Where-Object {
                $pattern = '\(\s*' + [regex]::Escape($_) + '\s*\)$'
                !($matchesForTest | Where-Object { $_.name -match $pattern })
            })
        }
        $status = if (!$matchesForTest.Count) { 'NotRun' }
            elseif ($matchesForTest | Where-Object { $_.outcome -cnotin @('Passed','NotExecuted','Inconclusive','Skipped') }) { 'Failed' }
            elseif ($matchesForTest | Where-Object { $_.outcome -cne 'Passed' }) { 'Skipped' }
            elseif ($missingCases.Count -or @($matchesForTest.name | Sort-Object -CaseSensitive -Unique).Count -lt $control.minimum) { 'Incomplete' }
            else { 'Passed' }
        [pscustomobject]@{ control = $control.id; provider = $provider; status = $status; test = $key
            reports = @($matchesForTest | ForEach-Object { $_.report } | Sort-Object -Unique) }
    }
}
$complete = !$runFailed -and !($rows | Where-Object { $_.status -cne 'Passed' })
[pscustomobject]@{ schemaVersion = 1; candidateSha256 = $CandidateSha256; runtime = $run.runtime
    runSucceeded = !$runFailed -and $run.reports.Count -gt 0
    client = $run.client; reports = $run.reports; results = $rows; allSelectedChecksPassed = $complete
    capacity = 'Capacity-not-verified'; recovery = 'NotEvaluated' } | ConvertTo-Json -Depth 6
if ($RequireAll -and !$complete) { exit 1 }
