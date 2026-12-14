# Hilfsfunktionen für den Build (PowerShell 7): ffmpeg vom gyan.dev-Spiegel laden, prüfen und Programme mit Zeitgrenze starten.
# Einbinden mit: . ./.github/scripts/ffmpeg.ps1

$FfmpegRepo = 'GyanD/codexffmpeg'

# Prüfliste wie FfmpegUpdate.WantedEncoders / WantedFilters / WantedBsfs; ohne die Pflichtteile scheitert der Build.
$FfmpegWantedEnc = 'hevc_nvenc','hevc_amf','hevc_qsv','libx265','h264_nvenc','h264_amf','h264_qsv','libx264','av1_nvenc','av1_amf','av1_qsv','libsvtav1','libmp3lame','aac','ac3','eac3','flac'
$FfmpegWantedFlt = 'scale','zscale','tonemap','bwdif','ssim','scale_cuda','bwdif_cuda','libplacebo'
$FfmpegWantedBsf = 'dovi_rpu','hevc_metadata','h264_metadata'
$FfmpegRequired  = 'libsvtav1','libplacebo','scale_cuda','bwdif_cuda','hevc_nvenc','av1_nvenc','libx265','libx264','zscale','dovi_rpu'
# DLLs des shared-Builds, ohne die ffmpeg.exe/ffprobe.exe nicht starten (Versionsnummer im Namen wechselt).
$FfmpegDllPatterns = 'avcodec-*.dll','avformat-*.dll','avutil-*.dll','avfilter-*.dll','avdevice-*.dll','swscale-*.dll','swresample-*.dll'

# Wiederholt einen Schritt bei Fehlern (Netz), mit wachsender Pause.
function Invoke-Retry([scriptblock]$Action, [string]$What, [int]$Tries = 4) {
  for ($i = 1; ; $i++) {
    try { return & $Action }
    catch {
      if ($i -ge $Tries) { throw "$What nach $Tries Versuchen gescheitert: $($_.Exception.Message)" }
      $wait = [Math]::Min(60, 5 * [Math]::Pow(2, $i - 1))
      # Write-Host statt Write-Output: die Meldung darf nicht im Rückgabewert landen.
      Write-Host "::warning::$What (Versuch $i von $Tries): $($_.Exception.Message), neuer Versuch in $wait s"
      Start-Sleep -Seconds $wait
    }
  }
}

# Startet ein Programm mit Zeitgrenze; hängt es, wird es samt Unterprozessen beendet.
function Invoke-Tool([string]$Exe, [string[]]$Arguments, [int]$TimeoutSec = 120) {
  $psi = [System.Diagnostics.ProcessStartInfo]::new($Exe)
  foreach ($a in $Arguments) { $psi.ArgumentList.Add($a) }
  $psi.UseShellExecute = $false
  $psi.RedirectStandardOutput = $true
  $psi.RedirectStandardError = $true
  $psi.CreateNoWindow = $true
  $p = [System.Diagnostics.Process]::Start($psi)
  try {
    $out = $p.StandardOutput.ReadToEndAsync()
    $err = $p.StandardError.ReadToEndAsync()
    if (-not $p.WaitForExit($TimeoutSec * 1000)) {
      $p.Kill($true)
      throw "$([IO.Path]::GetFileName($Exe)) $($Arguments -join ' ') hängt (keine Antwort nach $TimeoutSec s), beendet"
    }
    $p.WaitForExit()
    [pscustomobject]@{ ExitCode = $p.ExitCode; Lines = @($out.Result -split "`r?`n"); Err = $err.Result }
  }
  finally { $p.Dispose() }
}

# Encoder, Filter und Bitstream-Filter eines ffmpeg (Auswertung wie FfmpegTools).
function Get-FfmpegFeatures([string]$Ffmpeg) {
  $enc = @((Invoke-Tool $Ffmpeg '-hide_banner', '-encoders').Lines | ForEach-Object { $p = $_.Trim() -split '\s+'; if ($p.Count -ge 2 -and $p[0].Length -eq 6) { $p[1] } })
  $flt = @((Invoke-Tool $Ffmpeg '-hide_banner', '-filters').Lines | ForEach-Object { $p = $_.Trim() -split '\s+'; if ($p.Count -ge 3 -and $p[0].Length -in 2..4) { $p[1] } })
  $bsf = @((Invoke-Tool $Ffmpeg '-hide_banner', '-bsfs').Lines | ForEach-Object { $_.Trim() } | Where-Object { $_ -and $_ -notmatch '[\s:]' })
  [pscustomobject]@{ Enc = $enc; Flt = $flt; Bsf = $bsf; All = @($enc) + @($flt) + @($bsf) }
}

# Prüft einen Ordner mit ffmpeg.exe, ffprobe.exe und DLLs: alles da, beide starten von dort, Pflichtteile vorhanden.
# Gibt die Liste der Mängel zurück (leer = in Ordnung).
function Test-FfmpegFolder([string]$Dir) {
  $problems = [System.Collections.Generic.List[string]]::new()
  foreach ($exe in 'ffmpeg.exe', 'ffprobe.exe') {
    if (-not (Test-Path (Join-Path $Dir $exe))) { $problems.Add("$exe fehlt") }
  }
  foreach ($pattern in $FfmpegDllPatterns) {
    if (-not (Get-ChildItem -Path $Dir -Filter $pattern -File -ErrorAction SilentlyContinue)) { $problems.Add("DLL $pattern fehlt") }
  }
  if ($problems.Count -gt 0) { return $problems }
  foreach ($exe in 'ffmpeg.exe', 'ffprobe.exe') {
    $r = Invoke-Tool (Join-Path $Dir $exe) '-hide_banner', '-version'
    if ($r.ExitCode -ne 0) { $problems.Add("$exe startet nicht (Exit-Code $($r.ExitCode), fehlende DLL?) $($r.Err)") }
  }
  if ($problems.Count -gt 0) { return $problems }
  $have = (Get-FfmpegFeatures (Join-Path $Dir 'ffmpeg.exe')).All
  $missing = @($FfmpegRequired | Where-Object { $have -notcontains $_ })
  if ($missing.Count -gt 0) { $problems.Add("es fehlt: $($missing -join ', ')") }
  return $problems
}

function Get-GitHubJson([string]$Path) {
  $headers = @{ Accept = 'application/vnd.github+json'; 'User-Agent' = 'gimbo-build' }
  if ($env:GH_TOKEN) { $headers.Authorization = "Bearer $env:GH_TOKEN" }
  # ForEach-Object packt Listen aus (Windows PowerShell liefert sie als ein Objekt).
  Invoke-Retry { Invoke-RestMethod -Uri "https://api.github.com$Path" -Headers $headers -TimeoutSec 60 } "GitHub-Abfrage $Path" | ForEach-Object { $_ }
}

# Kandidaten in Reihenfolge: feste Version (FFMPEG_VERSION) allein, sonst die neueste und als Rückfall die vorletzte Version.
# Die täglichen git-Builds des Spiegels (Tags wie 2026-11-30-git-…) zählen nicht.
function Get-FfmpegCandidates([string]$Version) {
  if ($Version) { return @(Get-GitHubJson "/repos/$FfmpegRepo/releases/tags/$Version") }
  $latest = Get-GitHubJson "/repos/$FfmpegRepo/releases/latest"
  # Zwischen zwei Versionen liegen viele tägliche Builds: seitenweise suchen, bis die vorige Version auftaucht.
  $previous = $null
  for ($page = 1; $page -le 5 -and -not $previous; $page++) {
    $batch = @(Get-GitHubJson "/repos/$FfmpegRepo/releases?per_page=100&page=$page")
    if ($batch.Count -eq 0) { break }
    $previous = $batch |
      Where-Object { -not $_.draft -and -not $_.prerelease -and $_.tag_name -match '^\d+(\.\d+)+$' -and $_.tag_name -ne $latest.tag_name } |
      Where-Object { [datetime]$_.published_at -lt [datetime]$latest.published_at } |
      Sort-Object { [datetime]$_.published_at } -Descending |
      Select-Object -First 1
  }
  @($latest) + @($previous | Where-Object { $_ })
}

# Lädt das full_build-shared-ZIP eines Releases (SHA256 aus dem Asset-Digest), entpackt es und prüft den bin-Ordner.
# Gibt den bin-Ordner zurück oder wirft mit dem Grund.
function Install-FfmpegRelease($Release) {
  $name = "ffmpeg-$($Release.tag_name)-full_build-shared.zip"
  $asset = @($Release.assets | Where-Object { $_.name -eq $name }) | Select-Object -First 1
  if (-not $asset) { throw "$name fehlt im Release $($Release.tag_name)" }
  if ("$($asset.digest)" -notmatch '^sha256:([0-9a-fA-F]{64})$') { throw "Keine SHA256-Prüfsumme für $name (digest: '$($asset.digest)')" }
  $sha = $Matches[1].ToLowerInvariant()
  # Fest hinterlegte Prüfsumme (FFMPEG_SHA256): GitHubs digest prüft nur die Übertragung, nicht, ob die Datei noch die erwartete ist.
  if ($env:FFMPEG_SHA256 -and $sha -ne $env:FFMPEG_SHA256.Trim().ToLowerInvariant()) {
    throw "Prüfsumme von $name ist $sha, festgelegt ist $($env:FFMPEG_SHA256) (FFMPEG_SHA256)"
  }
  $zip = Join-Path $env:RUNNER_TEMP $name
  Invoke-Retry {
    Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $zip -UseBasicParsing -TimeoutSec 900
    $actual = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $sha) { Remove-Item $zip -Force; throw "Prüfsumme von $name stimmt nicht: $actual statt $sha" }
  } "Download $name" | Out-Null
  $dest = Join-Path $env:RUNNER_TEMP "ffmpeg-shared-$($Release.tag_name)"
  Expand-Archive -Path $zip -DestinationPath $dest -Force
  $bin = Get-ChildItem $dest -Recurse -Filter ffprobe.exe | Where-Object { $_.Directory.Name -eq 'bin' } | Select-Object -First 1
  if (-not $bin) { throw "bin\ffprobe.exe fehlt in $name" }
  $problems = @(Test-FfmpegFolder $bin.DirectoryName)
  if ($problems.Count -gt 0) { throw "$name unbrauchbar: $($problems -join '; ')" }
  "$name ($([Math]::Round($asset.size / 1MB)) MB), SHA256 $sha" | Write-Host
  [pscustomobject]@{ Bin = $bin.DirectoryName; Build = $name -replace '^ffmpeg-(.+)\.zip$', '$1' }
}
