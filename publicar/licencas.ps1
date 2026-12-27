# Junta em um arquivo as licenças do que vai dentro do pacote. Os textos vêm dos próprios pacotes NuGet.
param([Parameter(Mandatory)][string]$Destino, [Parameter(Mandatory)][string]$Assets)
$ErrorActionPreference = 'Stop'
$raiz = (Get-Content $Assets -Raw | ConvertFrom-Json)
$pasta = @($raiz.packageFolders.PSObject.Properties.Name)[0]
$pacotes = [ordered]@{}
foreach ($l in $raiz.libraries.PSObject.Properties) { if ($l.Value.type -eq 'package') { $pacotes[$l.Name] = Join-Path $pasta $l.Value.path } }
foreach ($d in $raiz.project.frameworks.PSObject.Properties.Value.downloadDependencies) {
    if ($d.name -notmatch 'App\.Runtime\.win-x64|Windows\.SDK\.NET\.Ref' -or $d.name -match 'AspNetCore') { continue }
    $v = ($d.version -replace '[\[\]\s]').Split(',')[0]
    $pacotes["$($d.name)/$v"] = Join-Path $pasta "$($d.name.ToLower())/$v"
}
$saida = [Text.StringBuilder]::new()
[void]$saida.AppendLine("Componentes de terceiros distribuídos com este programa e as licenças de cada um.`n")
$textos = @{ 'Apache-2.0' = Get-Content "$PSScriptRoot/Apache-2.0.txt" -Raw; 'MIT' = Get-Content "$PSScriptRoot/MIT.txt" -Raw }
$usadas = @{}; $corpo = [Text.StringBuilder]::new()
foreach ($p in $pacotes.GetEnumerator()) {
    $spec = Get-ChildItem $p.Value -Filter *.nuspec | Select-Object -First 1
    $m = ([xml](Get-Content $spec.FullName -Raw)).package.metadata
    $lic = if ($m.license.type -eq 'expression') { $m.license.'#text' } elseif ($m.license) { 'texto abaixo' } else { $m.licenseUrl }
    [void]$saida.AppendLine("- $($p.Key): $lic. $($m.copyright) $($m.authors) $($m.projectUrl)")
    if ($textos.ContainsKey([string]$lic)) { $usadas[[string]$lic] = $true }
    foreach ($f in Get-ChildItem $p.Value -File | Where-Object Name -Match 'licen|notice') { [void]$corpo.AppendLine("`n===== $($p.Key): $($f.Name) =====`n`n$(Get-Content $f.FullName -Raw)") }
}
[void]$saida.AppendLine("- Modelos PP-OCRv5 (PaddleOCR, PaddlePaddle Authors), dentro do RapidOcrNet: Apache-2.0. https://github.com/PaddlePaddle/PaddleOCR")
[void]$saida.AppendLine("- OpenCV, dentro do OpenCvSharp: Apache-2.0. https://opencv.org")
foreach ($k in $usadas.Keys | Sort-Object) { [void]$saida.AppendLine("`n===== $k =====`n`n$($textos[$k])") }
[void]$saida.AppendLine("`n===== OpenCV =====`n`n$(Get-Content "$PSScriptRoot/nativas.txt" -Raw)")
[void]$saida.Append($corpo)
[IO.File]::WriteAllText($Destino, $saida.ToString(), [Text.UTF8Encoding]::new($true))
