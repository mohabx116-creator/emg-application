$ErrorActionPreference = 'Stop'
$name = 'emg-pro08-reservation-qa'
$password = 'emg_pro08_qa_pw'
docker rm -f $name 2>$null | Out-Null
docker run --name $name -d -p 55439:5432 -e POSTGRES_DB=emg_reservation_qa -e POSTGRES_USER=emg_reservation_qa -e POSTGRES_PASSWORD=$password postgres:16.16-alpine | Out-Null
try {
    for ($i = 0; $i -lt 60; $i++) {
        docker exec $name pg_isready -U emg_reservation_qa -d emg_reservation_qa 2>$null
        if ($LASTEXITCODE -eq 0) { break }
        Start-Sleep -Seconds 1
    }
    Start-Sleep -Seconds 2
    $env:ConnectionStrings__EmgDb = "Host=127.0.0.1;Port=55439;Database=emg_reservation_qa;Username=emg_reservation_qa;Password=$password;Ssl Mode=Disable"
    $env:EMG_MIGRATION_HOST = '127.0.0.1'
    $env:EMG_MIGRATION_PORT = '55439'
    $env:EMG_MIGRATION_DATABASE = 'emg_reservation_qa'
    $env:EMG_MIGRATION_USERNAME = 'emg_reservation_qa'
    $env:EMG_MIGRATION_PASSWORD = $password
    dotnet ef database update --project BackEnd/src/EMG.Infrastructure/EMG.Infrastructure.csproj --startup-project BackEnd/src/EMG.WebApi/EMG.WebApi.csproj --configuration Release --no-build
    $env:ASPNETCORE_ENVIRONMENT = 'Development'
    $env:ASPNETCORE_URLS = 'http://127.0.0.1:5139'
    $env:Database__ApplyMigrations = 'false'
    $env:Security__BootstrapAdmin__Enabled = 'true'
    $partyMode = [bool]$env:EMG_PRO08_ACCEPTANCE_SCRIPT -and $env:EMG_PRO08_ACCEPTANCE_SCRIPT -like '*party*'
    $env:Security__BootstrapAdmin__Email = if ($partyMode) { 'pro071b@example.test' } else { 'pro073c-local@example.test' }
    $env:Security__BootstrapAdmin__UserName = if ($partyMode) { 'pro071b' } else { 'pro073clocal' }
    $env:Security__BootstrapAdmin__DisplayName = if ($partyMode) { 'PRO-07.1-B QA Admin' } else { 'PRO-07.3-C QA Admin' }
    $env:Security__BootstrapAdmin__Password = if ($partyMode) { 'Pro071B-Local-2026!Aa' } else { 'Pro073C-Local-2026!Aa' }
    $env:Security__AuthRateLimit = '200'
    if ($env:EMG_PRO08_DB_COMMAND_LOGGING -eq '1') {
        $env:Logging__LogLevel__Microsoft_EntityFrameworkCore_Database_Command = 'Information'
    }
    $env:EMG_RESERVATION_API_URL = 'http://127.0.0.1:5139/api'
    $env:EMG_RESERVATION_QA_EMAIL = $env:Security__BootstrapAdmin__Email
    $env:EMG_RESERVATION_QA_PASSWORD = $env:Security__BootstrapAdmin__Password
    $env:EMG_PARTY_API_URL = 'http://127.0.0.1:5139/api'
    $env:EMG_PARTY_QA_PASSWORD = 'Pro071B-Local-2026!Aa'
    $outLog = Join-Path $env:TEMP 'emg-pro08-reservation-api.out.log'
    $errLog = Join-Path $env:TEMP 'emg-pro08-reservation-api.err.log'
    $api = Start-Process dotnet -ArgumentList 'BackEnd/src/EMG.WebApi/bin/Release/net10.0/EMG.WebApi.dll' -PassThru -RedirectStandardOutput $outLog -RedirectStandardError $errLog
    try {
        for ($i = 0; $i -lt 60; $i++) {
            try { Invoke-WebRequest http://127.0.0.1:5139/api/health -UseBasicParsing -TimeoutSec 2 | Out-Null; break }
            catch { Start-Sleep -Seconds 1 }
        }
        $python = if ($env:EMG_PYTHON) { $env:EMG_PYTHON } elseif (Get-Command python -ErrorAction SilentlyContinue) { (Get-Command python).Source } else { 'C:\Users\pc\AppData\Local\Programs\Python\Python312\python.exe' }
        $env:PYTHONIOENCODING = 'utf-8'
        & $python -m pip install --disable-pip-version-check --quiet openpyxl
        $runnerOut = Join-Path $env:TEMP 'emg-pro08-reservation-runner.out.log'
        $runnerErr = Join-Path $env:TEMP 'emg-pro08-reservation-runner.err.log'
        $acceptanceScript = if ($env:EMG_PRO08_ACCEPTANCE_SCRIPT) { $env:EMG_PRO08_ACCEPTANCE_SCRIPT } else { 'BackEnd/tests/acceptance/supplier_material_reservations_http.py' }
        $runner = Start-Process $python -ArgumentList $acceptanceScript -Wait -PassThru -RedirectStandardOutput $runnerOut -RedirectStandardError $runnerErr
        if (Test-Path $runnerOut) { Get-Content $runnerOut }
        if (Test-Path $runnerErr) { Get-Content $runnerErr }
        if ($runner.ExitCode -ne 0) { throw "Acceptance failed with exit code $($runner.ExitCode)" }
        if ($env:EMG_PRO08_DB_COMMAND_LOGGING -eq '1') {
            $dbCommands = @()
            foreach ($log in @($outLog, $errLog)) {
                if (Test-Path $log) { $dbCommands += Select-String -Path $log -Pattern 'Executing DbCommand|Executed DbCommand' }
            }
            Write-Output "PRO-08 EF CORE COMMAND LOG TOTAL: $($dbCommands.Count) (includes startup and fixture setup)"
        }
        Write-Output 'PRO-08 ACCEPTANCE RUNNER: PASS'
    }
    finally { Stop-Process $api -Force -ErrorAction SilentlyContinue }
}
finally { docker rm -f $name 2>$null | Out-Null }
