param(
    [Parameter(Mandatory)][string]$Manifest,
    [Parameter(Mandatory)][string]$Version
)
$ErrorActionPreference = 'Stop'
foreach ($key in @('MICROSOFT_STORE_IDENTITY_NAME', 'MICROSOFT_STORE_PUBLISHER', 'MICROSOFT_STORE_PUBLISHER_DISPLAY_NAME')) {
    if ([string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($key))) {
        throw "Set repository variable $key to the value from Partner Center's Product identity page."
    }
}
if ($Version -notmatch '^[1-9]\d*\.\d+\.\d+$' -or ($Version.Split('.') | Where-Object { [int]$_ -gt 65535 })) {
    throw 'Use an MSIX-compatible three-part version. The Store-reserved fourth component is always 0.'
}
[xml]$xml = Get-Content -LiteralPath $Manifest -Raw
$xml.Package.Identity.Name = $env:MICROSOFT_STORE_IDENTITY_NAME
$xml.Package.Identity.Publisher = $env:MICROSOFT_STORE_PUBLISHER
$xml.Package.Identity.Version = "$Version.0"
$xml.Package.Properties.PublisherDisplayName = $env:MICROSOFT_STORE_PUBLISHER_DISPLAY_NAME
$xml.Save((Resolve-Path -LiteralPath $Manifest))
