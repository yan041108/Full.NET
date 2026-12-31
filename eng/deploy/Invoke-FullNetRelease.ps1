#Requires -Version 7.0
<#
.SYNOPSIS
  Full.NET 生产发布顺序：Migrator Job 完成 -> Worker 就绪 -> API 滚动就绪。
.DESCRIPTION
  先离线渲染同一 Chart 的三个独立 Release，核对数据库配置，再按角色升级。任一阶段失败立即停止。
  数据库变更遵循 Expand/Contract；本脚本不自动回滚已完成的 Migrator。
  报表输出身份切版使用 -ReportingOutputCutover，新 API 保持暂停接收导出，放行步骤见 docs/operations/reporting-output-cutover.md。
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $Namespace,

    [Parameter(Mandatory = $true)]
    [string] $ImageTag,

    [string] $ChartPath = (Join-Path $PSScriptRoot '..\..\deploy\helm\fullnet'),

    [string] $ValuesFile = (Join-Path $PSScriptRoot '..\..\deploy\helm\fullnet\values.yaml'),

    [string] $ProviderValuesFile,

    [string] $EdgeAndDpValuesFile = (Join-Path $PSScriptRoot '..\..\deploy\helm\fullnet\ci\values-role-api.yaml'),

    [int] $TimeoutSeconds = 1800,

    [string] $KubeContext,
    [string] $RelationalEvidenceDirectory,

    [ValidatePattern('\A(?=.{1,253}\z)(?-i:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]*[a-z0-9])?)*)\z')]
    [string] $ApiDatabaseSecretName,

    [ValidatePattern('\A(?=.{1,253}\z)(?-i:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]*[a-z0-9])?)*)\z')]
    [string] $WorkerDatabaseSecretName,

    [ValidatePattern('\A(?=.{1,253}\z)(?-i:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]*[a-z0-9])?)*)\z')]
    [string] $MigratorDatabaseSecretName,

    [switch] $ReportingOutputCutover,

    [ValidateSet('SqlServer', 'MySql', 'PostgreSql', 'Oracle')] [string] $ReportingDatabaseProvider,
    [string] $ReportingDatabaseServer,
    [string] $ReportingDatabaseName,
    [string] $ReportingMySqlLoginPath,
    [string] $ReportingMySqlCaFile,
    [ValidateRange(1, 65535)] [int] $ReportingMySqlPort = 3306,
    [string] $ReportingRelationalQueryTool,
    [ValidateRange(0, 65535)] [int] $ReportingRelationalPort,
    [string] $ReportingOracleSchema
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Assert-Command {
    param([string] $Name)
    if (-not (Get-Command $Name -ErrorAction SilentlyContinue)) {
        throw "Required command '$Name' was not found on PATH."
    }
}

function Get-HelmRoleValues {
    param(
        [string] $ReleaseName,
        [string] $RoleValuesFile,
        [string] $DatabaseSecretName
    )

    $args = @('-f', $ValuesFile)
    if ($ProviderValuesFile) { $args += @('-f', $ProviderValuesFile) }
    $args += @(
        '-f', $EdgeAndDpValuesFile,
        '-f', $RoleValuesFile,
        '--set', "image.tag=$ImageTag"
    )
    # 角色的连接串与各自连接池预算成对配置，Helm 仅接收 Secret 名称。
    if ($DatabaseSecretName) { $args += @('--set-string', "database.connectionSecretName=$DatabaseSecretName") }
    # 新 API 在原结果复核期间维持暂停，运行就绪后由发布负责人单独恢复接收。
    if ($ReportingOutputCutover -and $ReleaseName -ceq 'fullnet-api') {
        $args += @('--set', 'api.reportingExportAdmissionEnabled=false')
    }
    return $args
}

function Get-HelmReleaseDatabaseProvider {
    param(
        [string] $ReleaseName,
        [string] $RoleValuesFile,
        [string] $DatabaseSecretName,
        [string] $WorkloadTemplate,
        [string] $ExpectedDatabaseProvider,
        [string] $RenderedPath
    )

    # 与实际发布使用同一组角色参数。只在本地渲染，校验失败时隐藏清单和 Helm 原始诊断。
    $args = @('template', $ReleaseName, $ChartPath, '--namespace', $Namespace, '--is-upgrade',
        '--show-only', 'templates/configmap.yaml', '--show-only', "templates/$WorkloadTemplate")
    $args += @(Get-HelmRoleValues $ReleaseName $RoleValuesFile $DatabaseSecretName)
    $PSNativeCommandUseErrorActionPreference = $false
    $manifest = & helm @args 2>$null
    if ($LASTEXITCODE -ne 0) { throw "Release preflight could not render the chart for '$ReleaseName'." }

    $documents = ($manifest -join "`n") -split '(?m)^---[ \t]*\r?$'
    $configMaps = @($documents | Where-Object { $_ -match '(?m)^kind: ConfigMap\r?$' })
    $workloads = @($documents | Where-Object { $_ -match '(?m)^kind: (Deployment|Job)\r?$' })
    if ($configMaps.Count -ne 1 -or $workloads.Count -ne 1) {
        throw "Release preflight must render exactly one ConfigMap and workload for '$ReleaseName'."
    }

    $providers = [regex]::Matches($configMaps[0], '(?m)^  Database__Provider:[ \t]*"(?<value>SqlServer|MySql|PostgreSql|Oracle)"[ \t]*\r?$')
    if ($providers.Count -ne 1) { throw "Release chart must render exactly one supported database provider for '$ReleaseName'." }
    $provider = $providers[0].Groups['value'].Value
    if ($ExpectedDatabaseProvider -and $provider -cne $ExpectedDatabaseProvider) {
        $expectedSource = if ($ReportingOutputCutover) { 'probe' } else { 'Migrator' }
        throw "Release chart database provider does not match the $expectedSource for '$ReleaseName'."
    }

    $role = $ReleaseName.Substring('fullnet-'.Length)
    $containerPattern = "(?m)^(?<indent> +)containers:[ \t]*\r?\n\k<indent>  - name: $role[ \t]*\r?$"
    $container = [regex]::Matches($workloads[0], $containerPattern)
    if ($container.Count -ne 1) {
        throw "Release chart must render exactly one named application container for '$ReleaseName'."
    }
    $indent = $container[0].Groups['indent'].Length + 2
    $remainder = $workloads[0].Substring($container[0].Index + $container[0].Length)
    $containerBody = [regex]::Match($remainder, "(?ms)^\n(?<body>.*?)(?=^[ ]{0,$indent}\S|\z)").Groups['body'].Value

    # 核对容器显式读取本 Release 的 ConfigMap，避免仅预览 ConfigMap 却实际从 envFrom 取值。
    $configName = [regex]::Match($configMaps[0], '(?m)^metadata:[ \t]*\r?\n  name:[ \t]*(?<quote>["'']?)(?<name>[a-z0-9][a-z0-9.-]*)\k<quote>[ \t]*\r?$')
    $providerPattern = @'
(?mx)
^(?<indent>[ ]+)-[ ]name:[ ]Database__Provider[ \t]*\r?$
(?:
    \n\k<indent>[ ]{2}valueFrom:[ \t]*\r?
    \n\k<indent>[ ]{4}configMapKeyRef:[ \t]*\r?
    \n\k<indent>[ ]{6}name:[ \t]*(?<quote>["']?)(?<name>[a-z0-9][a-z0-9.-]*)\k<quote>[ \t]*\r?
    \n\k<indent>[ ]{6}key:[ \t]*Database__Provider[ \t]*\r?$
)?
'@
    $binding = [regex]::Matches($containerBody, $providerPattern)
    if (-not $configName.Success -or $binding.Count -ne 1 -or
        $binding[0].Groups['name'].Value -cne $configName.Groups['name'].Value) {
        throw "Release chart must bind the database provider from its ConfigMap for '$ReleaseName'."
    }
    # 核对容器的实际 Secret 引用。显式角色覆盖必须落到对应的 workload。
    $connectionPattern = @'
(?mx)
^(?<indent>[ ]+)-[ ]name:[ ]Database__ConnectionString[ \t]*\r?$
(?:
    \n\k<indent>[ ]{2}valueFrom:[ \t]*\r?
    \n\k<indent>[ ]{4}secretKeyRef:[ \t]*\r?
    \n\k<indent>[ ]{6}name:[ \t]*(?<nameQuote>["']?)(?<name>[a-z0-9][a-z0-9.-]*)\k<nameQuote>[ \t]*\r?
    \n\k<indent>[ ]{6}key:[ \t]*(?<keyQuote>["']?)[a-zA-Z0-9_.-]+\k<keyQuote>[ \t]*\r?$
)?
'@
    $connection = [regex]::Matches($containerBody, $connectionPattern)
    if ($connection.Count -ne 1 -or -not $connection[0].Groups['name'].Success) {
        throw "Release chart must render exactly one database connection Secret reference for '$ReleaseName'."
    }
    if ($DatabaseSecretName -and $connection[0].Groups['name'].Value -cne $DatabaseSecretName) {
        throw "Release chart does not use the requested database Secret for '$ReleaseName'."
    }
    if ($ReportingOutputCutover -and $ReleaseName -ceq 'fullnet-api') {
        $admission = [regex]::Matches($containerBody, '(?m)^(?<indent> +)- name: FullNet__Reporting__Export__AdmissionEnabled[ \t]*\r?$(?:\n\k<indent>  value:[ \t]*(?<value>[^\r\n]*))?')
        if ($admission.Count -ne 1 -or $admission[0].Groups['value'].Value.Trim() -cne '"false"') {
            throw 'Reporting cutover chart must render exactly one disabled API export admission setting.'
        }
    }
    if ($RenderedPath) { [IO.File]::WriteAllText($RenderedPath, ($manifest -join "`n"), [Text.UTF8Encoding]::new($false)) }
    return $provider
}

function Invoke-HelmUpgrade {
    param(
        [string] $ReleaseName,
        [string] $RoleValuesFile,
        [string] $DatabaseSecretName
    )

    $args = @('upgrade', '--install', $ReleaseName, $ChartPath, '--namespace', $Namespace, '--create-namespace',
        '--wait', '--wait-for-jobs', '--timeout', "${TimeoutSeconds}s")
    $args += @(Get-HelmRoleValues $ReleaseName $RoleValuesFile $DatabaseSecretName)
    if ($KubeContext) { $args += @('--kube-context', $KubeContext) }

    Write-Host ">>> helm $($args -join ' ')"
    & helm @args
    if ($LASTEXITCODE -ne 0) {
        throw "Helm release '$ReleaseName' failed with exit code $LASTEXITCODE."
    }
}

Assert-Command helm
Assert-Command kubectl

$chart = Resolve-Path $ChartPath
$ValuesFile = (Resolve-Path $ValuesFile).Path
if ($ProviderValuesFile) { $ProviderValuesFile = (Resolve-Path $ProviderValuesFile).Path }
$EdgeAndDpValuesFile = (Resolve-Path $EdgeAndDpValuesFile).Path
$ChartPath = $chart.Path

if ($ReportingOutputCutover -and (-not $KubeContext -or -not $ReportingDatabaseProvider -or -not $ReportingDatabaseServer -or -not $ReportingDatabaseName)) {
    throw 'Reporting cutover requires an explicit Kubernetes context, database provider, server and database name.'
}

# 角色渲染和实际 Helm 更新使用本轮独占的同一份 Chart 与 values。
if ($IsWindows) {
    $stagingPath = Join-Path ([IO.Path]::GetTempPath()) ('fullnet-release-' + [Guid]::NewGuid().ToString('N'))
    $staging = [IO.Directory]::CreateDirectory($stagingPath)
} else {
    $stagingPath = & mktemp -d (Join-Path ([IO.Path]::GetTempPath()) 'fullnet-release-XXXXXXXX')
    if ($LASTEXITCODE -ne 0 -or -not $stagingPath) { throw 'Could not create a private Helm release directory.' }
    $staging = [IO.DirectoryInfo]::new($stagingPath)
}
try {
    $frozenChart = Join-Path $staging.FullName 'chart'
    Copy-Item -LiteralPath $ChartPath -Destination $frozenChart -Recurse
    $ChartPath = $frozenChart
    $valueCopies = @{ ValuesFile = 'common.yaml'; ProviderValuesFile = 'provider.yaml'; EdgeAndDpValuesFile = 'edge.yaml' }
    foreach ($valueName in $valueCopies.Keys) {
        $sourceFile = Get-Variable -Name $valueName -ValueOnly
        if ($sourceFile) {
            $targetFile = Join-Path $staging.FullName $valueCopies[$valueName]
            Copy-Item -LiteralPath $sourceFile -Destination $targetFile
            Set-Variable -Name $valueName -Value $targetFile
        }
    }
    $roleRoot = Join-Path $ChartPath 'ci'
    $migratorValues = Join-Path $roleRoot 'values-role-migrator.yaml'
    $workerValues = Join-Path $roleRoot 'values-role-worker.yaml'
    $apiValues = Join-Path $roleRoot 'values-role-api.yaml'
    $migratorRender = Join-Path $staging.FullName 'migrator.rendered.yaml'
    $workerRender = Join-Path $staging.FullName 'worker.rendered.yaml'
    $apiRender = Join-Path $staging.FullName 'api.rendered.yaml'
    $expectedProvider = if ($ReportingOutputCutover) { $ReportingDatabaseProvider }
    $provider = Get-HelmReleaseDatabaseProvider 'fullnet-migrator' $migratorValues $MigratorDatabaseSecretName 'migrator-job.yaml' $expectedProvider $migratorRender
    $null = Get-HelmReleaseDatabaseProvider 'fullnet-worker' $workerValues $WorkerDatabaseSecretName 'worker-deployment.yaml' $provider $workerRender
    $null = Get-HelmReleaseDatabaseProvider 'fullnet-api' $apiValues $ApiDatabaseSecretName 'api-deployment.yaml' $provider $apiRender
    if ($provider -cin @('PostgreSql', 'Oracle')) {
        if (-not $RelationalEvidenceDirectory) { throw 'release_relational_evidence_required' }
        $python = Get-Command python3, python -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if (-not $python) { throw 'Python 3 is required for the PostgreSQL and Oracle release evidence gate.' }
        $verifier = Join-Path $PSScriptRoot 'ubuntu/Verify-RelationalRelease.py'
        $gateArgs = @('-IB', $verifier, '--tag', $ImageTag, '--evidence', $RelationalEvidenceDirectory,
            '--rendered', 'migrator', $migratorRender, '--rendered', 'worker', $workerRender, '--rendered', 'api', $apiRender)
        $PSNativeCommandUseErrorActionPreference = $false
        $gate = & $python.Source @gateArgs
        if ($LASTEXITCODE -ne 0) { throw 'PostgreSQL and Oracle release evidence gate rejected this release.' }
        Write-Host ($gate -join "`n")
    }
    Write-Host "Helm preflight passed for database provider $provider."

    if ($ReportingOutputCutover) {
        & (Join-Path $PSScriptRoot 'reporting-cutover/Assert-ReportingCutover.ps1') `
            -Context $KubeContext -Namespace $Namespace -Provider $ReportingDatabaseProvider `
            -Server $ReportingDatabaseServer -Database $ReportingDatabaseName `
            -MySqlLoginPath $ReportingMySqlLoginPath -MySqlCaFile $ReportingMySqlCaFile -MySqlPort $ReportingMySqlPort `
            -RelationalQueryTool $ReportingRelationalQueryTool -RelationalPort $ReportingRelationalPort -OracleSchema $ReportingOracleSchema
    }

    Write-Host 'Stage 1/3: Migrator Job (Expand/Contract gate)'
    Invoke-HelmUpgrade -ReleaseName 'fullnet-migrator' -RoleValuesFile $migratorValues -DatabaseSecretName $MigratorDatabaseSecretName

    Write-Host 'Stage 2/3: Worker consumers'
    Invoke-HelmUpgrade -ReleaseName 'fullnet-worker' -RoleValuesFile $workerValues -DatabaseSecretName $WorkerDatabaseSecretName

    Write-Host 'Stage 3/3: API rolling readiness'
    Invoke-HelmUpgrade -ReleaseName 'fullnet-api' -RoleValuesFile $apiValues -DatabaseSecretName $ApiDatabaseSecretName
} finally {
    $staging.Delete($true)
}

Write-Host 'Full.NET release order completed successfully.'
Write-Host 'Capacity status remains Capacity-not-verified until dedicated hardware certification.'
