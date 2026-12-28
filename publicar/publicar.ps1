# Gera em artifacts\ a versão portátil (.zip) e, se o Inno Setup 6 estiver instalado, o instalador.
# Uso: pwsh publicar\publicar.ps1
$ErrorActionPreference = 'Stop'
$raiz = Split-Path $PSScriptRoot
$saida = Join-Path $raiz 'artifacts'
$versao = ([xml](Get-Content "$raiz/Directory.Build.props")).Project.PropertyGroup.Version
$nome = [regex]::Match((Get-Content "$raiz/src/WINscreenShot.Core/AppInfo.cs" -Raw), 'Name = "([^"]+)"').Groups[1].Value
$info = Get-Content "$raiz/src/WINscreenShot.Core/AppInfo.cs" -Raw
$autor = [regex]::Match($info, 'Author = "([^"]+)"').Groups[1].Value
$canal = [regex]::Match($info, 'Channel = "([^"]+)"').Groups[1].Value
$app = Join-Path $saida $nome

# Só apaga o que este próprio roteiro gera.
$zip = "$saida/$nome-$versao-portatil.zip"
foreach ($antigo in $app, $zip) { if (Test-Path $antigo) { Remove-Item $antigo -Recurse -Force } }

dotnet publish "$raiz/src/WINscreenShot.App" -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -p:DebugType=none -o $app
if ($LASTEXITCODE) { throw 'A publicação falhou.' }
Remove-Item "$app/*.lib" # só servem para compilar
Copy-Item "$raiz/LICENSE" "$app/LICENSE.txt"
& "$PSScriptRoot/licencas.ps1" -Destino "$app/LICENCAS.txt" -Assets "$raiz/src/WINscreenShot.App/obj/project.assets.json"

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if ($iscc) {
    & $iscc /Qp "/DNome=$nome" "/DVersao=$versao" "/DAutor=$autor" "/DCanal=$canal" "/DOrigem=$app" "/DDestino=$saida" "$PSScriptRoot/instalador.iss"
    if ($LASTEXITCODE) { throw 'O instalador falhou.' }
} else { Write-Warning 'Inno Setup 6 não encontrado: só a versão portátil foi gerada.' }

# A pasta Dados ao lado do programa é o que o torna portátil; por isso ela só entra no .zip.
New-Item -ItemType Directory "$app/Dados" | Out-Null
Set-Content "$app/Dados/LEIA-ME.txt" "Com esta pasta aqui, o $nome guarda nela as configurações, e não no perfil do Windows." -Encoding utf8BOM
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($app, $zip, 'Optimal', $true)
Get-ChildItem $saida -File | ForEach-Object { '{0}  {1:n1} MB' -f $_.Name, ($_.Length / 1MB) }
