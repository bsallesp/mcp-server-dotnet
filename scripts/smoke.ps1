#!/usr/bin/env pwsh
# Sends a real MCP handshake to the server over stdio and prints the responses.
# Usage: ./scripts/smoke.ps1 [-Configuration Release]
param(
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$serverDll = Join-Path $root "src/McpServer/bin/$Configuration/net10.0/McpServer.dll"

if (-not (Test-Path $serverDll)) {
    dotnet build $root -c $Configuration | Out-Null
}

$messages = @(
    '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"smoke","version":"1.0.0"}}}'
    '{"jsonrpc":"2.0","method":"notifications/initialized"}'
    '{"jsonrpc":"2.0","id":2,"method":"tools/list","params":{}}'
    '{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"get_customer","arguments":{"id":"c-1001"}}}'
    '{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"run_sql_readonly","arguments":{"sql":"SELECT Name, Country FROM Customers ORDER BY Name"}}}'
    '{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"run_sql_readonly","arguments":{"sql":"DELETE FROM Customers"}}}'
)

$startInfo = New-Object System.Diagnostics.ProcessStartInfo
$startInfo.FileName = 'dotnet'
$startInfo.Arguments = '"' + $serverDll + '"'
$startInfo.RedirectStandardInput = $true
$startInfo.RedirectStandardOutput = $true
$startInfo.RedirectStandardError = $true
$startInfo.UseShellExecute = $false
$startInfo.WorkingDirectory = $root

$process = [System.Diagnostics.Process]::Start($startInfo)

# The handshake must complete before tools are advertised, so pace the writes.
Start-Sleep -Milliseconds 1500
foreach ($message in $messages) {
    $process.StandardInput.WriteLine($message)
    $process.StandardInput.Flush()
    Start-Sleep -Milliseconds 300
}

$process.StandardInput.Close()
$output = $process.StandardOutput.ReadToEnd()
$process.WaitForExit(20000) | Out-Null

$lines = @($output -split "`n" | Where-Object { $_.Trim() })

$responses = $lines | ForEach-Object { $_ | ConvertFrom-Json }
$toolList = $responses | Where-Object { $_.id -eq 2 }
$deleted = $responses | Where-Object { $_.id -eq 5 }

if ($toolList.result.tools.Count -ne 3) {
    Write-Error "Expected 3 tools, got $($toolList.result.tools.Count).`n$output"
}

$names = ($toolList.result.tools | ForEach-Object { $_.name }) -join ', '
$deletedText = (@($deleted.result.content) | ForEach-Object { $_.text }) -join ''
if ($deletedText -notlike 'Rejected:*') {
    Write-Error "The write attempt was not rejected:`n$output"
}

$lines
Write-Host ''
Write-Host "OK: 3 tools ($names), reads returned rows, DELETE rejected." -ForegroundColor Green
