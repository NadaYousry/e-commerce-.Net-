# Starts Mailpit: a fake mail server for development. The API sends its emails here instead of to real inboxes,
# and you read them at http://localhost:8025. Nothing ever leaves your machine.
#
# Usage (from the repository root):   powershell -ExecutionPolicy Bypass -File tools/mailpit.ps1
# The first run downloads Mailpit (one .exe, about 10 MB) into tools/mailpit/, which git ignores.

$ErrorActionPreference = 'Stop'
$folder = Join-Path $PSScriptRoot 'mailpit'
$exe = Join-Path $folder 'mailpit.exe'

if (-not (Test-Path $exe)) {
    New-Item -ItemType Directory -Force $folder | Out-Null
    $zip = Join-Path $folder 'mailpit.zip'
    Write-Host 'Downloading Mailpit from github.com/axllent/mailpit ...'
    Invoke-WebRequest 'https://github.com/axllent/mailpit/releases/latest/download/mailpit-windows-amd64.zip' -OutFile $zip
    Expand-Archive $zip -DestinationPath $folder -Force
    Remove-Item $zip
}

Write-Host 'Mailpit is running. Inbox: http://localhost:8025   SMTP: localhost:1025   (Ctrl+C to stop)'
& $exe --smtp 127.0.0.1:1025 --listen 127.0.0.1:8025
