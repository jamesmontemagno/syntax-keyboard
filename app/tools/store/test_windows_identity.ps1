$ErrorActionPreference = 'Stop'
$file = [IO.Path]::GetTempFileName()
$keys = @('MICROSOFT_STORE_IDENTITY_NAME', 'MICROSOFT_STORE_PUBLISHER', 'MICROSOFT_STORE_PUBLISHER_DISPLAY_NAME')
$original = @{}
foreach ($key in $keys) { $original[$key] = [Environment]::GetEnvironmentVariable($key) }
try {
    Copy-Item (Join-Path $PSScriptRoot '..\..\src\SyntaxKeyboard.App\Platforms\Windows\Package.appxmanifest') $file
    $env:MICROSOFT_STORE_IDENTITY_NAME = 'TestPublisher.SyntaxKeyboard'
    $env:MICROSOFT_STORE_PUBLISHER = 'CN=Test Publisher, O=Test & Tools'
    $env:MICROSOFT_STORE_PUBLISHER_DISPLAY_NAME = 'Test & Tools'
    & (Join-Path $PSScriptRoot 'Set-WindowsIdentity.ps1') -Manifest $file -Version '1.2.3'
    [xml]$result = Get-Content -LiteralPath $file -Raw
    if ($result.Package.Identity.Name -ne $env:MICROSOFT_STORE_IDENTITY_NAME -or
        $result.Package.Identity.Publisher -ne $env:MICROSOFT_STORE_PUBLISHER -or
        $result.Package.Identity.Version -ne '1.2.3.0' -or
        $result.Package.Properties.PublisherDisplayName -ne 'Test & Tools') {
        throw 'Store identity/version did not round-trip through the namespaced XML manifest.'
    }
    Remove-Item Env:\MICROSOFT_STORE_IDENTITY_NAME
    $rejected = $false
    try {
        & (Join-Path $PSScriptRoot 'Set-WindowsIdentity.ps1') -Manifest $file -Version '1.2.3'
    } catch [System.Management.Automation.RuntimeException] {
        if ($_.Exception.Message -notlike '*Set repository variable MICROSOFT_STORE_IDENTITY_NAME*') { throw }
        $rejected = $true
    }
    if (-not $rejected) { throw 'Missing Store identity should have blocked packaging.' }
    Write-Host 'Store manifest identity, XML escaping, revision 0, and missing-configuration rejection passed.'
} finally {
    foreach ($key in $keys) { [Environment]::SetEnvironmentVariable($key, $original[$key]) }
    Remove-Item -LiteralPath $file
}
