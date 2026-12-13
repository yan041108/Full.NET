function Read-ReportingCutoverQuery {
    param(
        [string] $Provider, [string] $Server, [string] $Database,
        [string] $MySqlLoginPath, [string] $MySqlCaFile, [int] $MySqlPort,
        [string] $QueryFile, [string] $EvidenceQuery,
        [string] $RelationalQueryTool, [int] $RelationalPort, [string] $OracleSchema
    )

    $PSNativeCommandUseErrorActionPreference = $false
    if ($Provider -eq 'SqlServer') {
        $arguments = @('-S', $Server, '-d', $Database, '-N', '-b', '-h', '-1', '-W', '-l', '10', '-t', '15')
        if ($EvidenceQuery) { $arguments += @('-x', '-w', '2000', '-Q', $EvidenceQuery) }
        else { $arguments += @('-i', $QueryFile) }
        $result = & sqlcmd @arguments 2>$null
    } elseif ($Provider -eq 'MySql') {
        if (-not $MySqlLoginPath -or -not $MySqlCaFile -or -not (Test-Path -LiteralPath $MySqlCaFile -PathType Leaf)) {
            throw 'Reporting cutover requires a MySQL login path and a trusted CA file.'
        }
        $query = if ($EvidenceQuery) { $EvidenceQuery } else { Get-Content -LiteralPath $QueryFile -Raw }
        $result = & mysql --no-defaults "--login-path=$MySqlLoginPath" --protocol=TCP "--host=$Server" "--port=$MySqlPort" `
            "--database=$Database" --ssl-mode=VERIFY_IDENTITY "--ssl-ca=$MySqlCaFile" --batch --raw --skip-column-names `
            --connect-timeout=10 --skip-reconnect --execute $query 2>$null
    } else {
        if (-not $RelationalQueryTool -or -not (Test-Path -LiteralPath $RelationalQueryTool -PathType Leaf)) {
            throw 'Reporting cutover requires the published relational query tool DLL.'
        }
        if ($Provider -eq 'Oracle' -and $OracleSchema -cnotmatch '\A[A-Z][A-Z0-9_]{0,127}\z') {
            throw 'Reporting cutover requires the Oracle application schema in uppercase.'
        }
        $query = if ($EvidenceQuery) { $EvidenceQuery } else { Get-Content -LiteralPath $QueryFile -Raw }
        $port = if ($RelationalPort) { $RelationalPort } elseif ($Provider -eq 'Oracle') { 2484 } else { 5432 }
        $schema = if ($Provider -eq 'Oracle') { $OracleSchema } else { '-' }
        $tool = (Resolve-Path -LiteralPath $RelationalQueryTool).ProviderPath
        $result = $query | & dotnet $tool $Provider $Server $Database $port $schema 2>$null
    }
    if ($LASTEXITCODE -ne 0) { throw 'Reporting cutover could not read the export state from the configured database.' }
    return ($result -join "`n").Trim()
}
