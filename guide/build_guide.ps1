# Builds dist\Guide.pdf from guide.html (inserts the prompt texts, prints with Microsoft Edge).
$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = Resolve-Path (Join-Path $here "..")
function Get-Prompt($name) {
  $t = [IO.File]::ReadAllText((Join-Path $root "workspace\$name"), [Text.Encoding]::UTF8)
  return [System.Net.WebUtility]::HtmlEncode($t.TrimEnd())
}
$html = [IO.File]::ReadAllText((Join-Path $here "guide.html"), [Text.Encoding]::UTF8)
$html = $html.Replace("{{STARTER_PROMPT}}", (Get-Prompt "Starter Prompt.txt")).Replace("{{CONTINUE_PROMPT}}", (Get-Prompt "Continue Prompt.txt"))
$built = Join-Path $here "_built.html"
[IO.File]::WriteAllText($built, $html, (New-Object Text.UTF8Encoding $false))

$edge = @("${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe", "$env:ProgramFiles\Microsoft\Edge\Application\msedge.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $edge) { throw "Microsoft Edge not found" }
New-Item -ItemType Directory -Force (Join-Path $root "dist") | Out-Null
$out = Join-Path $root "dist\Guide.pdf"
$profileDir = Join-Path $env:TEMP "guide-edge-profile"
$url = "file:///" + ($built -replace "\\", "/")
Start-Process $edge -ArgumentList "--headless=new", "--disable-gpu", "--no-pdf-header-footer", "--user-data-dir=`"$profileDir`"", "--print-to-pdf=`"$out`"", "`"$url`"" -Wait
Remove-Item $built
if (-not (Test-Path $out)) { throw "PDF was not created" }
"Built: $out"
