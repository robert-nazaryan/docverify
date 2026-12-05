# downloads the english traineddata for tesseract into tessdata/ (gitignored)
#   powershell -ExecutionPolicy Bypass -File tools/get-tessdata.ps1

$ErrorActionPreference = "Stop"

$target = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\tessdata"))
New-Item -ItemType Directory -Force $target | Out-Null

# tessdata (not tessdata_fast/best) has both the legacy and the lstm model, works with any engine mode
$url = "https://github.com/tesseract-ocr/tessdata/raw/main/eng.traineddata"
$file = Join-Path $target "eng.traineddata"

if (Test-Path $file) {
    Write-Host "already there: $file"
    exit 0
}

Write-Host "downloading $url"
Invoke-WebRequest -Uri $url -OutFile $file -UseBasicParsing
Write-Host "saved to $file ($([math]::Round((Get-Item $file).Length / 1MB, 1)) MB)"
