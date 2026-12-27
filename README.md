# WINsnap

Captura de tela para Windows 11 com edição no local. O nome do produto fica em `src/WINsnap.Core/AppInfo.cs`.

**Estado:** Fase 2 de 7 (captura, barra no local, anotações, desfazer/refazer, fixar na tela e copiar a cor de um pixel).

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
| Clique | Copia o código hex da cor do pixel e fecha |
| Arrastar | Seleciona uma área |
| Ctrl+clique | Seleciona a janela destacada |
| V, A, L, R, E, P, M, T, N | Selecionar, seta, linha, retângulo, elipse, caneta, marca-texto, texto, passos (a mesma tecla desliga) |
| Shift ao desenhar | Quadrado, círculo ou linha em ângulos de 45° |
| Duplo clique em um texto | Edita o texto (Esc ou Ctrl+Enter conclui) |
| Delete | Exclui o objeto selecionado |
| Ctrl+Z / Ctrl+Y | Desfaz / refaz, sem limite |
| Setas | Move o objeto selecionado ou a seleção em 1 px (com Ctrl, 10 px) |
| Shift + setas | Redimensiona pela borda direita ou inferior |
| Ctrl+C | Copia e fecha |
| Ctrl+S | Salva na pasta padrão e fecha |
| Ctrl+P | Fixa na tela (duplo clique ou Esc fecha a janela fixada) |
| F12 | Salvar como |
| Esc | Sai do texto, da ferramenta e do objeto; depois fecha |

## Estrutura

- `WINsnap.Core`: geometria, sessão do overlay, anotações, imagem, configurações. Sem interface gráfica.
- `WINsnap.Capture`: Windows.Graphics.Capture, GDI de reserva, HDR, monitores e janelas.
- `WINsnap.Imaging`: desenho das anotações, codificação dos arquivos e da área de transferência.
- `WINsnap.App`: bandeja, atalho, overlay, barra, janela fixada e textos (`Resources/Texts.resx`).

## Dados locais

Configurações e log técnico ficam em `%APPDATA%\WINsnap`. O log guarda tempos e tipos de erro, nunca o conteúdo da tela. A variável `WINSNAP_DATA` troca essa pasta. O app não acessa a rede.

## Dependências

| Pacote | Licença | Uso |
|---|---|---|
| Vortice.Direct3D11 | MIT | Ler os quadros capturados |
| CommunityToolkit.Mvvm | MIT | MVVM |
| xunit.v3 | Apache-2.0 | Somente testes |
