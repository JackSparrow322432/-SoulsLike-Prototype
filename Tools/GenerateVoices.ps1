# Озвучка голосами Windows (Microsoft Pavel / Irina, ru-RU).
#  * Реплики «на ходу»: <уровень>/Dialogue/*Barks.json (голос, высота, темп для каждого жителя)
#    -> <уровень>/Audio/Barks/<key>_before_<n>.wav и <key>_after_<n>.wav
#  * Диалоги: строки .yarn с меткой #line:<id> -> <уровень>/Audio/Voice/<id>.wav;
#    голос берётся по имени говорящего из "speakers" в *Barks.json, варианты ответа (без имени) озвучивает Эйден.
# После генерации пересоберите уровень (Tools ▸ SoulsLike ▸ Build Village / Build Dungeon) — клипы подхватятся.
#   powershell -ExecutionPolicy Bypass -File Tools\GenerateVoices.ps1

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$levels = @(
    @{ Barks = 'Village\Dialogue\VillageBarks.json'; Out = 'Village\Audio' },
    @{ Barks = 'Dungeon\Dialogue\DungeonBarks.json'; Out = 'Dungeon\Audio'; Yarn = 'Dungeon\Dialogue\Dungeon.yarn' }
)
$gameplay = Join-Path $root 'Assets\_Project\Gameplay'

Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Media.SpeechSynthesis.SpeechSynthesizer, Windows.Media.SpeechSynthesis, ContentType = WindowsRuntime]
$null = [Windows.Storage.Streams.DataReader, Windows.Storage.Streams, ContentType = WindowsRuntime]
$asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object {
    $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
function Wait-Op($op, [Type]$type) {
    $task = $asTask.MakeGenericMethod($type).Invoke($null, @($op))
    $task.Wait(-1) | Out-Null
    $task.Result
}

$synth = New-Object Windows.Media.SpeechSynthesis.SpeechSynthesizer
$voices = [Windows.Media.SpeechSynthesis.SpeechSynthesizer]::AllVoices

function Save-Line([string]$path, $voice, [string]$text) {
    $v = $voices | Where-Object { $_.DisplayName -like "*$($voice.name)*" } | Select-Object -First 1
    if ($null -eq $v) { throw "Нет голоса $($voice.name) (нужен русский языковой пакет Windows)" }
    $synth.Voice = $v
    $escaped = [System.Security.SecurityElement]::Escape($text)
    $ssml = "<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='ru-RU'>" +
            "<prosody pitch='$($voice.pitch)' rate='$($voice.rate)'>$escaped</prosody></speak>"
    $stream = Wait-Op ($synth.SynthesizeSsmlToStreamAsync($ssml)) ([Windows.Media.SpeechSynthesis.SpeechSynthesisStream])
    $size = [uint32]$stream.Size
    $reader = New-Object Windows.Storage.Streams.DataReader($stream.GetInputStreamAt(0))
    $null = Wait-Op ($reader.LoadAsync($size)) ([uint32])
    $bytes = New-Object byte[] $size
    $reader.ReadBytes($bytes)
    [IO.File]::WriteAllBytes($path, $bytes)
}

$count = 0
foreach ($level in $levels) {
    $data = Get-Content (Join-Path $gameplay $level.Barks) -Raw -Encoding UTF8 | ConvertFrom-Json
    $barksDir = Join-Path $gameplay ($level.Out + '\Barks')
    New-Item -ItemType Directory -Force $barksDir | Out-Null
    foreach ($npc in $data.npcs) {
        foreach ($set in 'before', 'after') {
            $lines = @($npc.$set)
            for ($i = 0; $i -lt $lines.Count; $i++) {
                Save-Line (Join-Path $barksDir ("{0}_{1}_{2}.wav" -f $npc.key, $set, ($i + 1))) $npc.voice $lines[$i]
                $count++
            }
        }
        Write-Output ("{0}: {1} {2} {3}" -f $npc.key, $npc.voice.name, $npc.voice.pitch, $npc.voice.rate)
    }

    if (-not $level.Yarn) { continue }
    $speakers = @{}
    foreach ($sp in $data.speakers) { $speakers[$sp.name] = $sp.voice }
    $voiceDir = Join-Path $gameplay ($level.Out + '\Voice')
    New-Item -ItemType Directory -Force $voiceDir | Out-Null
    foreach ($raw in Get-Content (Join-Path $gameplay $level.Yarn) -Encoding UTF8) {
        $m = [regex]::Match($raw, '#line:(\S+)')
        if (-not $m.Success) { continue }
        $id = $m.Groups[1].Value
        $text = ($raw -replace '#\S+', '' -replace '<<[^>]*>>', '').Trim()
        $speaker = 'Эйден'
        if ($text.StartsWith('->')) {
            $text = $text.Substring(2).Trim()
        } else {
            $colon = $text.IndexOf(':')
            if ($colon -lt 0) { continue }
            $speaker = $text.Substring(0, $colon).Trim()
            $text = $text.Substring($colon + 1).Trim()
        }
        $text = ($text -replace '\([^)]*\)', '').Trim()   # ремарки в скобках не произносятся
        $voice = $speakers[$speaker]
        if ($null -eq $voice -or $text.Length -eq 0) { continue }
        Save-Line (Join-Path $voiceDir "$id.wav") $voice $text
        $count++
    }
    Write-Output ("{0}: диалог озвучен" -f $level.Yarn)
}
Write-Output "Готово: $count файлов"
