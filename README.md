# WINsnap

Captura de tela para Windows 11 com edição no local. O nome do produto fica em `src/WINsnap.Core/AppInfo.cs`.

**Estado:** Fase 1 de 7 (bandeja, atalho global, overlay, seleção, copiar e salvar).

## Compilar, testar e executar

Requer Windows 11 e o SDK do .NET 10.

```powershell
dotnet build WINsnap.sln -c Release
dotnet run --project tests/WINsnap.Tests
.\src\WINsnap.App\bin\Release\net10.0-windows10.0.26100.0\WINsnap.exe
```

`RealScreenTests` captura os monitores reais para comparar os dois métodos de captura; nenhuma imagem é gravada.

## Teclas no overlay

| Tecla | Ação |
|---|---|
| Clique / arrastar | Seleciona a janela destacada / uma área livre |
| Setas | Move a seleção em 1 px (com Ctrl, 10 px) |
| Shift + setas | Redimensiona pela borda direita ou inferior |
| Ctrl+C | Copia e fecha |
| Ctrl+S | Salva na pasta padrão e fecha |
| F12 | Salvar como |
| Esc | Cancela o arrasto; depois fecha |

## Estrutura

- `WINsnap.Core`: geometria, sessão do overlay, imagem, configurações. Sem interface gráfica.
- `WINsnap.Capture`: Windows.Graphics.Capture, GDI de reserva, HDR, monitores e janelas.
- `WINsnap.Imaging`: codificação dos arquivos e da área de transferência.
- `WINsnap.App`: bandeja, atalho, overlay e textos (`Resources/Texts.resx`).

## Dados locais

Configurações e log técnico ficam em `%APPDATA%\WINsnap`. O log guarda tempos e tipos de erro, nunca o conteúdo da tela. A variável `WINSNAP_DATA` troca essa pasta. O app não acessa a rede.

## Dependências

| Pacote | Licença | Uso |
|---|---|---|
| Vortice.Direct3D11 | MIT | Ler os quadros capturados |
| CommunityToolkit.Mvvm | MIT | MVVM |
| xunit.v3 | Apache-2.0 | Somente testes |
