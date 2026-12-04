# StickyChecklist.ps1 を埋め込んだ StickyChecklist.exe と、
# それを埋め込んだインストーラー StickyChecklistSetup.exe（配布用）を作成する。
# StickyChecklist.ps1 を変更したら、このスクリプトを実行して exe を作り直す。
#   powershell -ExecutionPolicy Bypass -File build.ps1

$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$csc  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sma  = Get-ChildItem (Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL\System.Management.Automation') -Recurse -Filter 'System.Management.Automation.dll' |
        Select-Object -First 1 -ExpandProperty FullName
$out  = Join-Path $here 'StickyChecklist.exe'

# 起動中の exe は上書きできないが名前は変えられるので、古い方を .old に退避してから作る
$old = "$out.old"
if (Test-Path $old) { Remove-Item $old -Force -ErrorAction SilentlyContinue }
if (Test-Path $out) { Move-Item $out $old -Force }

# StickyChecklist.ps1 の中の C#（Add-Type -TypeDefinition @'…'@）を取り出して exe に一緒に入れる。
# 起動のたびに C# をコンパイルすると 1 秒以上かかるため（スクリプトは、型が exe に入っていれば Add-Type を飛ばす）
$csDir = Join-Path ([System.IO.Path]::GetTempPath()) 'StickyChecklistBuild'
if (Test-Path $csDir) { Remove-Item $csDir -Recurse -Force }
New-Item -ItemType Directory $csDir | Out-Null
$psText = [System.IO.File]::ReadAllText((Join-Path $here 'StickyChecklist.ps1'), [System.Text.Encoding]::UTF8)
$blocks = [regex]::Matches($psText, "(?ms)-TypeDefinition @'\r?\n(.*?)\r?\n'@")
$csFiles = @()
for ($i = 0; $i -lt $blocks.Count; $i++) {
    $f = Join-Path $csDir "Inline$i.cs"
    [System.IO.File]::WriteAllText($f, $blocks[$i].Groups[1].Value, (New-Object System.Text.UTF8Encoding($true)))
    $csFiles += $f
}
"スクリプトの中の C#: $($blocks.Count) 個を exe に入れます"

& $csc /nologo /target:winexe /optimize+ /codepage:65001 `
    "/out:$out" `
    "/win32icon:$(Join-Path $here 'StickyChecklist.ico')" `
    "/resource:$(Join-Path $here 'StickyChecklist.ps1'),StickyChecklist.ps1" `
    "/resource:$(Join-Path $here 'StickyChecklist.ico'),HarryMarr.ico" `
    "/reference:$sma" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Core.dll `
    (Join-Path $here 'Launcher.cs') (Join-Path $here 'Shortcut.cs') @csFiles
if ($LASTEXITCODE -ne 0) { throw 'ビルドに失敗しました' }
"作成しました: $out"

# インストーラー（本体 exe と、あれば ini のひな形 StickyChecklist.default.ini を中に入れる）
$setup = Join-Path $here 'StickyChecklistSetup.exe'
$defaultIni = Join-Path $here 'StickyChecklist.default.ini'
$iniRes = @()
if (Test-Path $defaultIni) { $iniRes = @("/resource:$defaultIni,StickyChecklist.default.ini") }
& $csc /nologo /target:winexe /optimize+ /codepage:65001 `
    "/out:$setup" `
    "/win32icon:$(Join-Path $here 'StickyChecklist.ico')" `
    "/resource:$out,StickyChecklist.exe" @iniRes `
    "/resource:$(Join-Path $here 'StickyChecklist.ico'),HarryMarr.ico" `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll `
    (Join-Path $here 'Setup.cs') (Join-Path $here 'Shortcut.cs')
if ($LASTEXITCODE -ne 0) { throw 'インストーラーのビルドに失敗しました' }
"作成しました: $setup"
