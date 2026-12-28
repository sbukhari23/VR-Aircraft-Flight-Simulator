Add-Type -AssemblyName System.Speech
$dir = "D:\AeroSimVR\02_Models\Audio\raw"; New-Item -ItemType Directory -Force $dir | Out-Null
$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
$names = $s.GetInstalledVoices() | Where-Object { $_.Enabled -and $_.VoiceInfo.Culture.Name -like 'en*' } | ForEach-Object { $_.VoiceInfo.Name }
"voices: " + ($names -join ', ')
$m = $names | Where-Object { $_ -match 'David|Mark|George' } | Select-Object -First 1; $f = $names | Where-Object { $_ -match 'Zira|Hazel' } | Select-Object -First 1
if (-not $m) { $m = $names[0] }; if (-not $f) { $f = $names[0] }
$lines = Get-Content -Raw "D:\AeroSimVR\02_Models\Audio\radio_lines.json" | ConvertFrom-Json
foreach ($l in $lines) {
  if ($l[3] -eq 'C') { $s.SelectVoice($f); $s.Rate = 1 } elseif ($l[3] -eq 'B') { $s.SelectVoice($m); $s.Rate = 4 } else { $s.SelectVoice($m); $s.Rate = 1 }
  $s.SetOutputToWaveFile("$dir\$($l[0]).wav"); $s.Speak($l[2])
}
$s.Dispose()
