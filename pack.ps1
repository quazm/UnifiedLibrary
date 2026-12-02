<# Pack-VSProject.ps1 — проект Visual Studio -> один .txt для загрузки в модель #>
[CmdletBinding()]
param(
  [string]$Root = ".",
  [string]$Out,
  [int]$MaxKB = 100,
  [string[]]$Include = @(),   # добавить типы файлов, напр. *.resx
  [string[]]$Exclude = @(),   # выкинуть, напр. "*Migrations*","*Tests*/*"
  [switch]$OnlySolutionProjects
)
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path -LiteralPath $Root).Path.TrimEnd('\')
$rootName = Split-Path $Root -Leaf
if (-not $Out) { $Out = Join-Path (Split-Path $Root -Parent) "$rootName-for-llm.txt" }
if (-not [IO.Path]::IsPathRooted($Out)) { $Out = Join-Path (Get-Location) $Out }
$outFull = [IO.Path]::GetFullPath($Out)

# каталоги, которые не нужны модели
$skipDirs = @('.git','.vs','.svn','.hg','bin','obj','node_modules','packages','TestResults',
  'artifacts','publish','dist','build','out','Debug','Release','x64','x86','ipch',
  'AppPackages','BundleArtifacts','.idea','.vscode','coverage','__pycache__','.venv','venv','logs','tmp')

# что считаем исходниками
$exts = @('.cs','.vb','.fs','.cpp','.cc','.cxx','.c','.h','.hpp','.hxx','.inl','.rc',
  '.xaml','.axaml','.razor','.cshtml','.aspx','.ascx','.js','.ts','.jsx','.tsx','.css','.scss','.html',
  '.sql','.py','.sh','.bat','.cmd','.json','.xml','.config','.yaml','.yml','.toml','.ini',
  '.props','.targets','.csproj','.vbproj','.fsproj','.vcxproj','.filters','.sln','.slnx','.dcproj',
  '.md','.txt','.http','.proto','.editorconfig','.gitignore','.gitattributes')
$names = @('Dockerfile','docker-compose.yml','global.json','nuget.config','Directory.Build.props',
  'Directory.Packages.props','.env.example')

# генерённый код и секреты
$skipMasks = @('*.g.cs','*.g.i.cs','*.designer.cs','Reference.cs','*ModelSnapshot.cs',
  '*.min.js','*.min.css','*.map','*.user','*.suo','*.cache','project.assets.json','*.nuget.g.*',
  '*.AssemblyInfo.cs','*.AssemblyAttributes.cs','secrets.json','*.pfx','*.snk','*.pem','*.key',
  'appsettings.Development.json','appsettings.Production.json')

function Read-SmartText([string]$path) {
  $b = [IO.File]::ReadAllBytes($path)
  if ($b.Length -eq 0) { return "" }
  if ($b.Length -ge 3 -and $b[0] -eq 0xEF -and $b[1] -eq 0xBB -and $b[2] -eq 0xBF) { return [Text.Encoding]::UTF8.GetString($b,3,$b.Length-3) }
  if ($b.Length -ge 2 -and $b[0] -eq 0xFF -and $b[1] -eq 0xFE) { return [Text.Encoding]::Unicode.GetString($b,2,$b.Length-2) }
  if ($b.Length -ge 2 -and $b[0] -eq 0xFE -and $b[1] -eq 0xFF) { return [Text.Encoding]::BigEndianUnicode.GetString($b,2,$b.Length-2) }
  $n = [Math]::Min(8192, $b.Length)
  if ([Array]::IndexOf($b, [byte]0, 0, $n) -ge 0) { return $null }   # бинарник
  try { return (New-Object Text.UTF8Encoding($false,$true)).GetString($b) }
  catch { return [Text.Encoding]::GetEncoding(1251).GetString($b) }  # старые файлы в cp1251
}
function Add-ToTree($tree, [string[]]$parts) {
  $node = $tree
  for ($i = 0; $i -lt $parts.Count - 1; $i++) {
    $k = $parts[$i] + '/'
    if (-not $node.ContainsKey($k)) { $node[$k] = @{} }
    $node = $node[$k]
  }
  $node[$parts[-1]] = $null
}
function Write-TreeNode($node, [string]$prefix, $sb) {
  $dirs  = @($node.Keys | Where-Object { $node[$_] -is [hashtable] } | Sort-Object)
  $leafs = @($node.Keys | Where-Object { $node[$_] -isnot [hashtable] } | Sort-Object)
  $all = $dirs + $leafs
  for ($i = 0; $i -lt $all.Count; $i++) {
    $last = ($i -eq $all.Count - 1); $name = $all[$i]
    [void]$sb.AppendLine($prefix + $(if ($last) {'└── '} else {'├── '}) + $name)
    if ($node[$name] -is [hashtable]) {
      Write-TreeNode $node[$name] ($prefix + $(if ($last) {'    '} else {'│   '})) $sb
    }
  }
}

# только проекты из .sln / .slnx (полезно для больших решений)
$prefixes = @()
if ($OnlySolutionProjects) {
  $projPaths = @()
  Get-ChildItem -LiteralPath $Root -Filter *.sln -File | ForEach-Object {
    Get-Content -LiteralPath $_.FullName | ForEach-Object {
      if ($_ -match '^\s*Project\("\{[^}]+\}"\)\s*=\s*"[^"]*",\s*"([^"]+)"') { $projPaths += $Matches[1] }
    }
  }
  Get-ChildItem -LiteralPath $Root -Filter *.slnx -File | ForEach-Object {
    [xml]$x = Get-Content -LiteralPath $_.FullName -Raw
    $projPaths += @($x.SelectNodes('//Project') | ForEach-Object { $_.Path })
  }
  $prefixes = @($projPaths | Where-Object { $_ } |
    ForEach-Object { Split-Path ($_ -replace '\\','/') -Parent } |
    Where-Object { $_ -and $_ -ne '.' } | Sort-Object -Unique)
  Write-Host "Проектов из solution: $($prefixes.Count)"
}

# обход с отсечением мусорных каталогов
$files = New-Object System.Collections.Generic.List[object]
$big   = New-Object System.Collections.Generic.List[string]
$stack = New-Object System.Collections.Stack
$stack.Push($Root)
while ($stack.Count) {
  $dir = $stack.Pop()
  try { $items = Get-ChildItem -LiteralPath $dir -Force -ErrorAction Stop } catch { continue }
  foreach ($i in $items) {
    if ($i.PSIsContainer) {
      if ($skipDirs -contains $i.Name) { continue }
      if ($i.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
      $stack.Push($i.FullName); continue
    }
    if ($i.FullName -eq $outFull) { continue }
    $rel = ($i.FullName.Substring($Root.Length).TrimStart('\')) -replace '\\','/'
    $ok = ($exts -contains [IO.Path]::GetExtension($i.Name).ToLowerInvariant()) -or ($names -contains $i.Name)
    if (-not $ok) { foreach ($p in $Include) { if ($i.Name -like $p -or $rel -like $p) { $ok = $true; break } } }
    if (-not $ok) { continue }
    foreach ($p in $skipMasks) { if ($i.Name -like $p) { $ok = $false; break } }
    if ($ok) { foreach ($p in $Exclude) { if ($i.Name -like $p -or $rel -like $p) { $ok = $false; break } } }
    if (-not $ok) { continue }
    if ($prefixes.Count -and $rel.Contains('/')) {
      $in = $false
      foreach ($p in $prefixes) { if ($rel -like "$p/*") { $in = $true; break } }
      if (-not $in) { continue }
    }
    if ($i.Length -gt $MaxKB * 1KB) { $big.Add("$rel ($([int]($i.Length/1KB)) KB)"); continue }
    $files.Add([pscustomobject]@{ Rel = $rel; Full = $i.FullName })
  }
}
if (-not $files.Count) { throw "Ни один файл не подошёл под фильтры" }

$sep = '=' * 70
$tree = @{}
$body = New-Object Text.StringBuilder
$total = 0; $count = 0
foreach ($f in ($files | Sort-Object Rel)) {
  $text = Read-SmartText $f.Full
  if ($null -eq $text) { continue }
  $text = ($text -replace "`r`n", "`n") -replace "`r", "`n"
  if (-not $text.EndsWith("`n")) { $text += "`n" }
  Add-ToTree $tree ($f.Rel -split '/')
  [void]$body.AppendLine($sep); [void]$body.AppendLine("FILE: $($f.Rel)"); [void]$body.AppendLine($sep)
  [void]$body.Append($text); [void]$body.AppendLine()
  $total += $text.Length; $count++
}

$sb = New-Object Text.StringBuilder
[void]$sb.AppendLine($sep)
[void]$sb.AppendLine("PROJECT: $rootName (Visual Studio)")
[void]$sb.AppendLine("FILES: $count | CHARS: $total | ~TOKENS: $([int]($total/3.5))")
[void]$sb.AppendLine($sep); [void]$sb.AppendLine("")
[void]$sb.AppendLine("DIRECTORY STRUCTURE:"); [void]$sb.AppendLine("$rootName/")
Write-TreeNode $tree "" $sb
[void]$sb.AppendLine("")
[void]$sb.AppendLine("Each file below starts with a '=' separator and 'FILE: <relative path>'.")
[void]$sb.AppendLine("")
[void]$sb.Append($body.ToString())
[IO.File]::WriteAllText($outFull, $sb.ToString(), (New-Object Text.UTF8Encoding($false)))

Write-Host "Готово: $outFull" -ForegroundColor Green
Write-Host ("Файлов: {0} | Символов: {1:N0} | ~Токенов: {2:N0}" -f $count, $total, [int]($total/3.5))
if ($big.Count) {
  Write-Host "Пропущено по размеру (> $MaxKB KB): $($big.Count)"
  $big | Select-Object -First 5 | ForEach-Object { Write-Host "  $_" }
}
Write-Host "Проверьте результат на секреты перед отправкой в модель!" -ForegroundColor Yellow