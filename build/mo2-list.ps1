param([string]$data, [string]$out)
# every file below $data: its path, size and SHA-256 (of a big one: of its first and last 64 KB)
$sha = [Security.Cryptography.SHA256]::Create(); $rows = New-Object Collections.Generic.List[string]
function Walk($dir) {
  foreach ($f in [IO.Directory]::GetFiles($dir)) {
    try { $fs = New-Object IO.FileStream($f, 'Open', 'Read', 'ReadWrite') } catch { $rows.Add($f.Substring($data.Length + 1) + "`tcan't be opened"); continue }
    $n = $fs.Length
    if ($n -le 131072) { $b = New-Object byte[] $n; [void]$fs.Read($b, 0, $n) } else { $b = New-Object byte[] 131072; [void]$fs.Read($b, 0, 65536); [void]$fs.Seek(-65536, 'End'); [void]$fs.Read($b, 65536, 65536) }
    $fs.Close(); $rows.Add($f.Substring($data.Length + 1) + "`t" + $n + "`t" + [BitConverter]::ToString($sha.ComputeHash($b)).Replace('-', '').Substring(0, 24))
  }
  foreach ($d in [IO.Directory]::GetDirectories($dir)) { Walk $d }
}
Walk $data
[IO.File]::WriteAllLines($out, $rows, (New-Object Text.UTF8Encoding($false)))
$p = Join-Path $env:LOCALAPPDATA 'Skyrim Special Edition\plugins.txt'
[IO.File]::WriteAllText($out + '.plugins', $(if (Test-Path $p) { [IO.File]::ReadAllText($p) } else { 'none' }))
$i = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'My Games\Skyrim Special Edition\Skyrim.ini'
[IO.File]::WriteAllText($out + '.ini', $(if (Test-Path $i) { [IO.File]::ReadAllText($i) } else { 'none' }))
