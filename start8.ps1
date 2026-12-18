$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if ([int]((dotnet --version).Split('.')[0]) -ne 10) { throw 'Install .NET SDK 10 and restart VS Code.' }
if ((Get-Service MongoDB).Status -ne 'Running') { throw 'Start the MongoDB service.' }
$admin = Read-Host 'First run: enter HR email. Later runs: press Enter'
try {
    if ($admin) {
        $env:Bootstrap__Email = $admin.Trim()
        $secret = Read-Host 'New HR password (10+ characters, max 72 bytes)' -AsSecureString
        $env:Bootstrap__Password = [System.Net.NetworkCredential]::new('', $secret).Password
    }
    dotnet run --project backend/HrApp.Api --launch-profile http
} finally {
    Remove-Item Env:Bootstrap__Password, Env:Bootstrap__Email -ErrorAction SilentlyContinue
}
