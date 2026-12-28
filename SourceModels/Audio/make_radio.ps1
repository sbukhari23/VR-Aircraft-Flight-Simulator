# Speaks radio_lines.json with the voices that come with Windows (David, Mark, Zira) into raw\*.wav. No voice actors.
$dir = Split-Path -Parent $MyInvocation.MyCommand.Path; $raw = "$dir\raw"
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Media.SpeechSynthesis.SpeechSynthesizer, Windows.Media.SpeechSynthesis, ContentType = WindowsRuntime]
$null = [Windows.Storage.Streams.DataReader, Windows.Storage.Streams, ContentType = WindowsRuntime]
$as = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
function Wait-Op($op, $type) { $k = $as.MakeGenericMethod($type).Invoke($null, @($op)); $k.Wait(); $k.Result }
$all = [Windows.Media.SpeechSynthesis.SpeechSynthesizer]::AllVoices; $s = New-Object Windows.Media.SpeechSynthesis.SpeechSynthesizer
$use = @{ T = @('David', 1.15); L = @('Mark', 1.2); W = @('David', 1.45); C = @('Zira', 1.15); A = @('Mark', 1.3); B = @('Zira', 1.2) }
$lines = (Get-Content -Raw "$dir\radio_lines.json" | ConvertFrom-Json).lines
foreach ($l in $lines) {
  $v = $use[$l.voice]; $s.Voice = $all | Where-Object { $_.DisplayName -match $v[0] } | Select-Object -First 1; $s.Options.SpeakingRate = $v[1]
  $st = Wait-Op ($s.SynthesizeTextToStreamAsync($l.spoken)) ([Windows.Media.SpeechSynthesis.SpeechSynthesisStream])
  $r = New-Object Windows.Storage.Streams.DataReader($st.GetInputStreamAt(0)); $null = Wait-Op ($r.LoadAsync([uint32]$st.Size)) ([uint32])
  $b = New-Object byte[] $st.Size; $r.ReadBytes($b); [IO.File]::WriteAllBytes("$raw\$($l.id).wav", $b)
}
"$($lines.Count) spoken"
