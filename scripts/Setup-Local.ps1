$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '..\ProofTrail.csproj'
$email = Read-Host 'First Admin email'
$password = Read-Host 'First Admin password (8+ characters with upper, lower, digit and symbol)' -AsSecureString
$credential = New-Object System.Management.Automation.PSCredential($email,$password)
try {
    @{ 'Admin:Email' = $email; 'Admin:Password' = $credential.GetNetworkCredential().Password } |
        ConvertTo-Json -Compress | dotnet user-secrets set --project $project
    if ($LASTEXITCODE -ne 0) { throw 'Could not save user secrets.' }
} finally {
    $credential = $null
    $password.Dispose()
}
