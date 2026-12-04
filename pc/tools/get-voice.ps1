<#
  Installs the offline voice the agent speaks with (Piper + the "LJ Speech" US English voice) into
  %LOCALAPPDATA%\Synapse\voice. Run once; the agent uses it on its next start and falls back to
  the Windows voice if it is missing.

    - Piper 2023.11.14-2 (MIT): https://github.com/rhasspy/piper
    - Voice en_US-ljspeech-medium, trained on the LJ Speech dataset (https://keithito.com/LJ-Speech-Dataset/), which
      the voice model card gives as public domain; packaged by rhasspy/piper-voices. Newer voices (Alba,
      Cori and others) need Piper 1.5 or later and do not work with this Piper.

  Downloads are checked against SHA-256 values recorded when this script was written (the sources
  publish no checksums, so these detect change, not first-time tampering). Nothing is run from the
  download folder; files are unpacked into the voice folder only after the checks pass.
#>
param([string]$Target = (Join-Path $env:LOCALAPPDATA 'Synapse\voice'))
$ErrorActionPreference = 'Stop'

$base = 'https://huggingface.co/rhasspy/piper-voices/resolve/main/en/en_US/ljspeech/medium'
$files = @(
  @{ Url = 'https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip'; Name = 'piper_windows_amd64.zip'; Sha256 = 'F3C58906402B24F3A96D92145F58ACBA6D86C9B5DB896D207F78DC80811EFCEA' },
  @{ Url = "$base/en_US-ljspeech-medium.onnx";      Name = 'en_US-ljspeech-medium.onnx';      Sha256 = '6F52A751E2349ABE7A76735EB09DC1875298C77EA2342FFD2FEF79FF81B87F22' },
  @{ Url = "$base/en_US-ljspeech-medium.onnx.json"; Name = 'en_US-ljspeech-medium.onnx.json'; Sha256 = '141D612CC0A95ED7EFC1CA936B845C2364967F2E9217C5DBFCF69FC4D6C65860' }
)

$work = Join-Path ([IO.Path]::GetTempPath()) ("synapse-voice-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $work | Out-Null
try {
  foreach ($f in $files) {
    $path = Join-Path $work $f.Name
    Invoke-WebRequest -Uri $f.Url -OutFile $path -UseBasicParsing
    $hash = (Get-FileHash $path -Algorithm SHA256).Hash
    if ($hash -ne $f.Sha256) { throw "$($f.Name): checksum $hash does not match the expected $($f.Sha256). Nothing was installed." }
  }
  New-Item -ItemType Directory -Force $Target | Out-Null
  $piper = Join-Path $Target 'piper'
  if (Test-Path $piper) { Remove-Item $piper -Recurse -Force }
  $tmp = Join-Path $work 'unzipped'
  Expand-Archive (Join-Path $work 'piper_windows_amd64.zip') -DestinationPath $tmp
  Move-Item (Join-Path $tmp 'piper') $piper
  Copy-Item (Join-Path $work 'en_US-ljspeech-medium.onnx') $Target -Force
  Copy-Item (Join-Path $work 'en_US-ljspeech-medium.onnx.json') $Target -Force
  @"
Voice: LJ Speech (US English, female), model en_US-ljspeech-medium.
Dataset: LJ Speech, https://keithito.com/LJ-Speech-Dataset/ , public domain (as stated on the model card in
https://huggingface.co/rhasspy/piper-voices). Packaged for Piper by rhasspy/piper-voices.
Engine: Piper, MIT licence, https://github.com/rhasspy/piper (includes eSpeak NG, GPL-3.0, run as a
separate program).
"@ | Set-Content -Path (Join-Path $Target 'CREDITS.txt') -Encoding utf8
  Write-Host "Installed to $Target"
}
finally { Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue }


