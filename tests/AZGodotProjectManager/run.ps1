param([Parameter(Mandatory)][string]$Editor)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$source = Join-Path $repo 'AZGodotProjectManager'
$work = Join-Path $repo ('.build/manager-tests/' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)

# Use a private project and configuration, even if the user has the manager open.
foreach ($name in 'models', 'application', 'services', 'scripts', 'ui', 'templates', 'i18n', 'project.godot', 'Main.tscn', 'main.gd') {
    Copy-Item -LiteralPath (Join-Path $source $name) -Destination $work -Recurse
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'run.gd') -Destination $work
$log = Join-Path $work 'tests.log'
& $Editor --headless --path $work --log-file $log --quit-after 3600 --script res://run.gd
if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $log)) {
    throw "Manager tests failed. See $log"
}
if ((Select-String -LiteralPath $log -Pattern 'ERROR:|SCRIPT ERROR:' -Quiet) -or
    -not (Select-String -LiteralPath $log -Pattern '^PASS manager tests' -Quiet)) {
    throw "Manager tests failed or timed out. See $log"
}
