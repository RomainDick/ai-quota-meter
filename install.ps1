$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12

$Repo = if ($env:AIQUOTAMETER_REPO) { $env:AIQUOTAMETER_REPO } else { 'RomainDick/ai-quota-meter' }
$ZipUrl = "https://github.com/$Repo/releases/latest/download/AIQuotaMeter-windows-x64.zip"
$Dest = Join-Path $env:LOCALAPPDATA 'Programs\AIQuotaMeter'
$Exe = Join-Path $Dest 'AIQuotaMeter.exe'
$Work = Join-Path ([IO.Path]::GetTempPath()) ("ai-quota-meter-" + [Guid]::NewGuid().ToString('N'))

New-Item -ItemType Directory -Path $Work | Out-Null
try {
    Write-Host "Téléchargement de $ZipUrl"
    $Zip = Join-Path $Work 'AIQuotaMeter-windows-x64.zip'
    Invoke-WebRequest -UseBasicParsing -Uri $ZipUrl -OutFile $Zip
    $Expected = ((Invoke-WebRequest -UseBasicParsing -Uri "$ZipUrl.sha256").Content -split '\s+')[0].ToLowerInvariant()
    $Actual = (Get-FileHash -Algorithm SHA256 -Path $Zip).Hash.ToLowerInvariant()
    if ($Expected -ne $Actual) { throw 'Somme de contrôle invalide, installation annulée.' }
    Expand-Archive -Path $Zip -DestinationPath (Join-Path $Work 'extracted')

    $Quit = $null
    if ([Threading.EventWaitHandle]::TryOpenExisting('Local\AIQuotaMeter.Quit', [ref]$Quit)) {
        [void]$Quit.Set()
        $Quit.Dispose()
    }
    Get-Process -Name AIQuotaMeter -ErrorAction SilentlyContinue | ForEach-Object {
        if (-not $_.WaitForExit(5000)) { $_.Kill() }
    }

    New-Item -ItemType Directory -Force -Path $Dest | Out-Null
    Copy-Item -Force (Join-Path $Work 'extracted\AIQuotaMeter.exe') $Exe
    Unblock-File -Path $Exe

    $Shortcut = (New-Object -ComObject WScript.Shell).CreateShortcut((Join-Path ([Environment]::GetFolderPath('Programs')) 'AI Quota Meter.lnk'))
    $Shortcut.TargetPath = $Exe
    $Shortcut.WorkingDirectory = $Dest
    $Shortcut.Save()

    Start-Process -FilePath $Exe
    Write-Host "AI Quota Meter installé dans $Dest et lancé. Son icône est dans la zone de notification."
}
finally {
    Remove-Item -Recurse -Force -Path $Work -ErrorAction SilentlyContinue
}
